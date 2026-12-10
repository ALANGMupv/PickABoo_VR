using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Sonido PROVISIONAL del Boocatcher generado por código (no necesita archivos de audio):
    /// motor de aspiradora (soplido + zumbido) que sube de tono con la succión y con la tensión,
    /// y efectos cortos: tic de carraca (mientras jalas), clac (tirón ganado), pop (captura) y chasquido (cuerda rota).
    /// Se cambiará por sonidos reales cuando los tengamos.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SonidoMotor : MonoBehaviour
    {
        [Range(0, 1)] public float volumen = 0.6f;

        /// <summary>Potencia del motor (0-1). Se lee desde el hilo de audio.</summary>
        public float Motor { get; set; }
        /// <summary>Tensión de la cuerda (0-1).</summary>
        public float Tension { get; set; }
        /// <summary>Fantasma agotado (0-1): latido grave de tensión, "¡ya casi!".</summary>
        public float Remate { get; set; }
        float m_RemateSuave, m_FaseLatido;

        // contadores que el hilo de audio compara para lanzar efectos
        volatile int m_Golpes, m_Pops, m_Roturas, m_Tics;
        volatile float m_TonoTic, m_TamanoPop = 1f;
        int m_GolpesVistos, m_PopsVistos, m_RoturasVistas, m_TicsVistos;

        float m_Fs = 48000f;
        System.Random m_Rnd;
        float m_Lp1, m_Lp2, m_FaseHum, m_FaseSil, m_FasePop, m_FaseRot, m_FaseTic, m_FrecTic, m_EscalaPop = 1f;
        float m_MotorSuave, m_TensionSuave;
        int m_GolpeN = -1, m_PopN = -1, m_RotN = -1, m_TicN = -1;
        volatile int m_Recompensas, m_NotasPedidas, m_ComboPedido;
        int m_RecompensasVistas, m_Notas, m_RecN = -1;
        float m_BaseRec;
        readonly float[] m_FasesRec = new float[4];

        /// <summary>Campanitas de recompensa: 2 notas = bien, 3 = perfecto, 4 = épico. El combo sube el tono.</summary>
        public void Recompensa(int notas, int combo) { m_NotasPedidas = notas; m_ComboPedido = combo; m_Recompensas++; }

        /// <summary>Golpe seco: tirón ganado.</summary>
        public void Clac() => m_Golpes++;
        /// <summary>Clic de carraca; tono 0-1 (sube según el progreso).</summary>
        public void Tic(float tono) { m_TonoTic = tono; m_Tics++; }
        /// <summary>Pop de captura; grande = el del remate.</summary>
        public void Pop(bool grande = false) { m_TamanoPop = grande ? 1.6f : 1f; m_Pops++; }
        public void Rotura() => m_Roturas++;

        void Awake()
        {
            m_Fs = AudioSettings.outputSampleRate;
            m_Rnd = new System.Random();
            var fuente = GetComponent<AudioSource>();
            // un clip en silencio en bucle: el sonido lo escribe OnAudioFilterRead
            fuente.clip = AudioClip.Create("SilencioMotor", (int)m_Fs, 1, (int)m_Fs, false);
            fuente.loop = true;
            fuente.playOnAwake = false;
            fuente.spatialBlend = 1f;
            fuente.minDistance = 0.4f;
            fuente.maxDistance = 10f;
            fuente.dopplerLevel = 0f;
            fuente.Play();
        }

        float Ruido() => (float)(m_Rnd.NextDouble() * 2.0 - 1.0);

        void OnAudioFilterRead(float[] data, int canales)
        {
            if (m_Rnd == null) return;
            float motorObj = Mathf.Clamp01(Motor), tensionObj = Mathf.Clamp01(Tension), remateObj = Mathf.Clamp01(Remate);
            int g = m_Golpes, p = m_Pops, r = m_Roturas, tc = m_Tics, rc = m_Recompensas;
            if (rc != m_RecompensasVistas)
            {
                m_RecompensasVistas = rc; m_RecN = 0; m_Notas = Mathf.Clamp(m_NotasPedidas, 1, 4);
                // cada combo sube un tono entero (máx. una octava)
                m_BaseRec = 784f * Mathf.Pow(2f, Mathf.Min(Mathf.Max(0, m_ComboPedido - 1) * 2, 12) / 12f);
                for (int k = 0; k < 4; k++) m_FasesRec[k] = 0f;
            }
            if (tc != m_TicsVistos) { m_TicsVistos = tc; m_TicN = 0; m_FaseTic = 0f; m_FrecTic = 700f + 900f * m_TonoTic; }
            if (g != m_GolpesVistos) { m_GolpesVistos = g; m_GolpeN = 0; }
            if (p != m_PopsVistos) { m_PopsVistos = p; m_PopN = 0; m_FasePop = 0f; m_EscalaPop = m_TamanoPop; }
            if (r != m_RoturasVistas) { m_RoturasVistas = r; m_RotN = 0; m_FaseRot = 0f; }

            const float dosPi = Mathf.PI * 2f;
            for (int i = 0; i < data.Length; i += canales)
            {
                m_MotorSuave += (motorObj - m_MotorSuave) * 0.0004f;
                m_TensionSuave += (tensionObj - m_TensionSuave) * 0.0004f;
                float m = m_MotorSuave, te = m_TensionSuave;
                float ruido = Ruido();

                // soplido: ruido filtrado, más agudo con más potencia y tensión
                float corte = 250f + 2600f * m + 1800f * te;
                float a = Mathf.Clamp01(dosPi * corte / m_Fs);
                m_Lp1 += a * (ruido - m_Lp1);
                m_Lp2 += a * (m_Lp1 - m_Lp2);

                // zumbido del motor (diente de sierra) y silbido de la turbina
                float fHum = 60f + 140f * m + 90f * te;
                m_FaseHum += fHum / m_Fs; if (m_FaseHum > 1f) m_FaseHum -= 1f;
                float fSil = fHum * 7.3f;
                m_FaseSil += fSil / m_Fs; if (m_FaseSil > 1f) m_FaseSil -= 1f;

                float s = (m_Lp2 * 1.4f + (m_FaseHum * 2f - 1f) * 0.22f + Mathf.Sin(dosPi * m_FaseSil) * 0.05f) * m;

                // latido del remate (pum-pum, 100 lpm)
                m_RemateSuave += (remateObj - m_RemateSuave) * 0.0002f;
                if (m_RemateSuave > 0.001f)
                {
                    const float periodo = 0.6f;
                    m_FaseLatido += 1f / (periodo * m_Fs); if (m_FaseLatido > 1f) m_FaseLatido -= 1f;
                    float t1 = m_FaseLatido * periodo, t2 = t1 - 0.17f;
                    float latido = Mathf.Sin(dosPi * 52f * t1) * Mathf.Exp(-t1 * 22f)
                                 + (t2 > 0f ? Mathf.Sin(dosPi * 46f * t2) * Mathf.Exp(-t2 * 26f) * 0.75f : 0f);
                    s += latido * 0.9f * m_RemateSuave;
                }

                // tic de carraca (mientras jalas)
                if (m_TicN >= 0)
                {
                    float t = m_TicN / m_Fs;
                    m_FaseTic += m_FrecTic / m_Fs;
                    s += (Mathf.Sin(dosPi * m_FaseTic) * 0.5f + ruido * 0.4f) * Mathf.Exp(-t * 220f);
                    if (++m_TicN > m_Fs * 0.03f) m_TicN = -1;
                }
                // CLAC: chasquido seco + golpe grave (tirón ganado)
                if (m_GolpeN >= 0)
                {
                    float t = m_GolpeN / m_Fs;
                    s += Mathf.Sin(dosPi * 70f * t) * Mathf.Exp(-t * 16f) * 1.0f + ruido * Mathf.Exp(-t * 60f) * 0.7f
                       + Mathf.Sin(dosPi * 1800f * t) * Mathf.Exp(-t * 120f) * 0.4f;
                    if (++m_GolpeN > m_Fs * 0.45f) m_GolpeN = -1;
                }
                // pop con barrido hacia abajo (captura)
                if (m_PopN >= 0)
                {
                    float t = m_PopN / m_Fs;
                    float e = m_EscalaPop;
                    float f = (1100f * Mathf.Exp(-t * 16f / e) + 110f) / e;
                    m_FasePop += f / m_Fs;
                    s += Mathf.Sin(dosPi * m_FasePop) * Mathf.Exp(-t * 9f / e) * 0.7f * e + ruido * Mathf.Exp(-t * 70f) * 0.25f * e;
                    if (++m_PopN > m_Fs * 0.5f * e) m_PopN = -1;
                }
                // campanitas de recompensa: notas de un acorde mayor que entran una tras otra
                if (m_RecN >= 0)
                {
                    float t = m_RecN / m_Fs;
                    const float separacion = 0.07f;
                    for (int k = 0; k < m_Notas; k++)
                    {
                        float tk = t - k * separacion;
                        if (tk < 0f) continue;
                        // do-mi-sol-do (relativo a la base)
                        float intervalo = k == 0 ? 1f : k == 1 ? 1.26f : k == 2 ? 1.5f : 2f;
                        float f = m_BaseRec * intervalo;
                        m_FasesRec[k] += f / m_Fs;
                        if (m_FasesRec[k] > 1f) m_FasesRec[k] -= 1f;
                        float ph = dosPi * m_FasesRec[k];
                        float campana = Mathf.Sin(ph) + 0.35f * Mathf.Sin(2.76f * ph) + 0.15f * Mathf.Sin(5.4f * ph);
                        s += campana * Mathf.Exp(-tk * 7f) * Mathf.Min(1f, tk * 400f) * 0.28f;
                    }
                    if (++m_RecN > m_Fs * (0.8f + m_Notas * separacion)) m_RecN = -1;
                }
                // chasquido y silbido que cae (cuerda rota)
                if (m_RotN >= 0)
                {
                    float t = m_RotN / m_Fs;
                    float f = 1600f * Mathf.Exp(-t * 5f) + 200f;
                    m_FaseRot += f / m_Fs;
                    s += ruido * Mathf.Exp(-t * 40f) * 0.6f + Mathf.Sin(dosPi * m_FaseRot) * Mathf.Exp(-t * 4f) * 0.2f;
                    if (++m_RotN > m_Fs * 0.8f) m_RotN = -1;
                }

                s *= volumen;
                s = s / (1f + Mathf.Abs(s));   // limitador suave
                for (int c = 0; c < canales; c++) data[i + c] = s;
            }
        }
    }
}
