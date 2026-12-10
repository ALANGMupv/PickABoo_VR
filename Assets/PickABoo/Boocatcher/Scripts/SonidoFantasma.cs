using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Voz PROVISIONAL del fantasma generada por código (sin archivos de audio), en 3D desde el propio fantasma:
    /// chillido que sube ("¡iiih!") cuando va a tirar, y quejido que baja con temblor cuando le ganas un tirón.
    /// Se cambiará por las voces reales de cada fantasma.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SonidoFantasma : MonoBehaviour
    {
        [Range(0, 1)] public float volumen = 0.18f;
        [Tooltip("1 = normal; más alto = más agudo (fantasmas pequeños)")]
        public float tono = 1f;

        volatile int m_Chillidos, m_Quejidos;
        volatile bool m_Fuerte;
        int m_ChillidosVistos, m_QuejidosVistos;

        float m_Fs = 48000f;
        float m_Tono = 1f;
        System.Random m_Rnd;
        // voz actual
        int m_N = -1, m_Largo;
        float m_Fase, m_F0, m_F1, m_Vib, m_Amp;
        float m_Lp;

        public void Chillido(bool fuerte = false) { m_Fuerte = fuerte; m_Chillidos++; }
        public void Quejido() => m_Quejidos++;
        /// <summary>Gruñido grave y áspero (berrinche).</summary>
        public void Grunido() => m_Grunidos++;
        /// <summary>Risita "je-je-je" que baja (amagos, copias, cuando te gana).</summary>
        public void Risa() => m_Risas++;
        /// <summary>Zumbido que sube: va a lanzar un ataque.</summary>
        public void Carga() => m_Cargas++;
        volatile int m_Cargas;
        int m_CargasVistas;

        /// <summary>Zumbido de aire que sube y baja (al cruzarse con otro en los vasos).</summary>
        public void Silbido() { m_TipoRuidoPedido = 0; m_Ruidos++; }
        /// <summary>"¡Puf!" de humo (al aparecer una copia).</summary>
        public void Puf() { m_TipoRuidoPedido = 1; m_Ruidos++; }
        /// <summary>"¡Ptú!": escupe el ataque.</summary>
        public void Escupir() { m_TipoRuidoPedido = 2; m_Ruidos++; }
        /// <summary>Pitido que sube durante 'segundos': el ataque está a punto de salir.</summary>
        public void Pitido(float segundos) { m_DurPitidoPedida = segundos; m_Pitidos++; }
        /// <summary>Zumbido eléctrico que sube durante 'segundos' (carga de la embestida de Boozy).</summary>
        public void Zumbido(float segundos) { m_DurZumbidoPedida = segundos; m_Zumbidos++; }
        /// <summary>Corta el zumbido (le has interrumpido).</summary>
        public void CortarZumbido() => m_CortesZumbido++;
        volatile int m_Zumbidos, m_CortesZumbido;
        volatile float m_DurZumbidoPedida;
        int m_ZumbidosVistos, m_CortesVistos, m_ZuN = -1, m_ZuLargo;
        float m_ZuFase, m_ZuFaseMod;
        volatile int m_Ruidos, m_TipoRuidoPedido, m_Pitidos;
        volatile float m_DurPitidoPedida;
        int m_RuidosVistos, m_PitidosVistos;
        // ruido (silbido / puf / ptú): ruido filtrado con un filtro de estado variable
        int m_RuN = -1, m_RuLargo, m_RuTipo;
        float m_SvfBajo, m_SvfBanda;
        // pitido
        int m_PiN = -1, m_PiLargo;
        float m_PiFase;

        volatile int m_Grunidos, m_Risas;
        int m_GrunidosVistos, m_RisasVistas, m_JesPendientes, m_Pausa;
        float m_Aspereza, m_FaseAspera, m_FrecJe;

        void Awake()
        {
            m_Fs = AudioSettings.outputSampleRate;
            m_Rnd = new System.Random(GetInstanceID());
            var fuente = GetComponent<AudioSource>();
            fuente.clip = AudioClip.Create("SilencioFantasma", (int)m_Fs, 1, (int)m_Fs, false);
            fuente.loop = true;
            fuente.playOnAwake = false;
            fuente.spatialBlend = 1f;
            fuente.minDistance = 0.6f;
            fuente.maxDistance = 15f;
            fuente.dopplerLevel = 0f;
            fuente.Play();
        }

        void Update() => m_Tono = tono;   // copia para el hilo de audio

        void OnAudioFilterRead(float[] data, int canales)
        {
            if (m_Rnd == null) return;
            int c = m_Chillidos, q = m_Quejidos;
            float variar = 0.9f + 0.2f * (float)m_Rnd.NextDouble();   // que no suenen todos igual
            if (c != m_ChillidosVistos)
            {
                m_ChillidosVistos = c;
                bool fuerte = m_Fuerte;
                Empezar(fuerte ? 0.4f : 0.25f, 380f * m_Tono * variar, (fuerte ? 820f : 700f) * m_Tono * variar, 7f, fuerte ? 0.8f : 0.6f);
            }
            if (q != m_QuejidosVistos)
            {
                m_QuejidosVistos = q;
                Empezar(0.35f, 520f * m_Tono * variar, 240f * m_Tono * variar, 10f, 0.6f);
            }
            int gr = m_Grunidos, ri = m_Risas, ca = m_Cargas;
            if (ca != m_CargasVistas)
            {
                m_CargasVistas = ca;
                Empezar(0.45f, 220f * m_Tono, 900f * m_Tono, 16f, 0.55f);
                m_Aspereza = 0.25f;
            }
            if (gr != m_GrunidosVistos)
            {
                m_GrunidosVistos = gr;
                Empezar(0.6f, 170f * m_Tono * variar, 120f * m_Tono * variar, 5f, 0.9f);
                m_Aspereza = 1f;
            }
            if (ri != m_RisasVistas)
            {
                m_RisasVistas = ri;
                m_JesPendientes = 4;
                m_FrecJe = 640f * m_Tono * variar;
                m_Pausa = 0;
            }
            int ru = m_Ruidos, pi = m_Pitidos;
            if (ru != m_RuidosVistos)
            {
                m_RuidosVistos = ru;
                m_RuTipo = m_TipoRuidoPedido;
                m_RuLargo = (int)((m_RuTipo == 0 ? 0.55f : m_RuTipo == 1 ? 0.4f : 0.16f) * m_Fs);
                m_RuN = 0;
            }
            if (pi != m_PitidosVistos)
            {
                m_PitidosVistos = pi;
                m_PiLargo = Mathf.Max(1, (int)(Mathf.Max(0.1f, m_DurPitidoPedida) * m_Fs));
                m_PiN = 0;
            }
            int zu = m_Zumbidos, cz = m_CortesZumbido;
            if (zu != m_ZumbidosVistos)
            {
                m_ZumbidosVistos = zu;
                m_ZuLargo = Mathf.Max(1, (int)(Mathf.Max(0.2f, m_DurZumbidoPedida) * m_Fs));
                m_ZuN = 0;
            }
            if (cz != m_CortesVistos) { m_CortesVistos = cz; m_ZuN = -1; }
            if (m_N < 0 && m_JesPendientes <= 0 && m_RuN < 0 && m_PiN < 0 && m_ZuN < 0) { for (int i = 0; i < data.Length; i++) data[i] = 0f; return; }

            const float dosPi = Mathf.PI * 2f;
            for (int i = 0; i < data.Length; i += canales)
            {
                float s = 0f;
                // risa: "je" cortos con pausa, cada uno más grave
                if (m_N < 0 && m_JesPendientes > 0 && --m_Pausa <= 0)
                {
                    m_JesPendientes--;
                    m_Aspereza = 0f;
                    Empezar(0.08f, m_FrecJe, m_FrecJe * 0.85f, 0f, 0.7f);
                    m_FrecJe *= 0.88f;
                    m_Pausa = (int)(0.06f * m_Fs);
                }
                if (m_N >= 0)
                {
                    float k = m_N / (float)m_Largo;
                    // curva de tono: el chillido sube rápido; el quejido baja
                    float f = Mathf.Lerp(m_F0, m_F1, 1f - (1f - k) * (1f - k));
                    f *= 1f + 0.035f * Mathf.Sin(dosPi * m_Vib * m_N / m_Fs);   // vibrato
                    m_Fase += f / m_Fs;
                    if (m_Fase > 1f) m_Fase -= 1f;
                    float ph = dosPi * m_Fase;
                    // voz de dibujo: fundamental + armónicos y un poco de aire
                    float voz = Mathf.Sin(ph) + 0.45f * Mathf.Sin(2f * ph) + 0.2f * Mathf.Sin(3f * ph) + 0.08f * Mathf.Sin(5f * ph);
                    voz += ((float)m_Rnd.NextDouble() * 2f - 1f) * 0.08f;
                    if (m_Aspereza > 0f)
                    {
                        // gruñido: modulación rápida a ~35 Hz que lo hace rasposo
                        m_FaseAspera += 35f / m_Fs; if (m_FaseAspera > 1f) m_FaseAspera -= 1f;
                        voz *= 1f - m_Aspereza * 0.7f * (0.5f + 0.5f * Mathf.Sin(dosPi * m_FaseAspera));
                        voz += ((float)m_Rnd.NextDouble() * 2f - 1f) * 0.35f * m_Aspereza;
                    }
                    float env = Mathf.Min(1f, k / 0.06f) * Mathf.Min(1f, (1f - k) / 0.25f);
                    s = voz * env * m_Amp;
                    if (++m_N >= m_Largo) { m_N = -1; m_Aspereza = 0f; }
                }
                m_Lp += 0.18f * (s - m_Lp);          // suaviza lo más chillón
                float extra = 0f;
                if (m_RuN >= 0)
                {
                    float k = m_RuN / (float)m_RuLargo;
                    float ruido = (float)m_Rnd.NextDouble() * 2f - 1f;
                    float fc, qf, env, amp;
                    if (m_RuTipo == 0) { fc = 350f + 2400f * Mathf.Sin(k * Mathf.PI); qf = 0.35f; env = Mathf.Sin(k * Mathf.PI); amp = 1.1f; }      // fiuuuu
                    else if (m_RuTipo == 1) { fc = 900f * (1f - 0.7f * k); qf = 1f; env = Mathf.Min(1f, k / 0.03f) * (1f - k) * (1f - k); amp = 1.6f; } // puf
                    else { fc = 1800f; qf = 0.6f; env = Mathf.Min(1f, k / 0.02f) * (1f - k); amp = 1.3f; }                                            // ptú
                    float fsv = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(fc, m_Fs * 0.2f) / m_Fs);
                    m_SvfBajo += fsv * m_SvfBanda;
                    float alto = ruido - m_SvfBajo - qf * m_SvfBanda;
                    m_SvfBanda += fsv * alto;
                    extra += (m_RuTipo == 1 ? m_SvfBajo : m_SvfBanda) * env * amp;
                    if (m_RuTipo == 2) extra += Mathf.Sin(dosPi * 140f * m_RuN / m_Fs) * env * 0.8f;   // golpe grave del escupitajo
                    if (++m_RuN >= m_RuLargo) { m_RuN = -1; m_SvfBajo = m_SvfBanda = 0f; }
                }
                if (m_PiN >= 0)
                {
                    float k = m_PiN / (float)m_PiLargo;
                    float f = Mathf.Lerp(900f, 2000f, k * k) * m_Tono;
                    m_PiFase += f / m_Fs; if (m_PiFase > 1f) m_PiFase -= 1f;
                    float trino = 0.6f + 0.4f * Mathf.Sin(dosPi * 18f * m_PiN / m_Fs);
                    extra += Mathf.Sin(dosPi * m_PiFase) * 0.35f * trino * Mathf.Min(1f, k / 0.05f);
                    if (++m_PiN >= m_PiLargo) m_PiN = -1;
                }
                if (m_ZuN >= 0)
                {
                    // diente de sierra que sube de 70 a 240 Hz con un chisporroteo que se acelera
                    float k = m_ZuN / (float)m_ZuLargo;
                    float f = Mathf.Lerp(70f, 240f, k * k);
                    m_ZuFase += f / m_Fs; if (m_ZuFase > 1f) m_ZuFase -= 1f;
                    m_ZuFaseMod += Mathf.Lerp(8f, 40f, k) / m_Fs; if (m_ZuFaseMod > 1f) m_ZuFaseMod -= 1f;
                    float sierra = m_ZuFase * 2f - 1f;
                    float crepita = (float)m_Rnd.NextDouble() < 0.002f + 0.02f * k ? ((float)m_Rnd.NextDouble() * 2f - 1f) * 1.5f : 0f;
                    float mod = 0.55f + 0.45f * Mathf.Sin(dosPi * m_ZuFaseMod);
                    extra += (sierra * 0.35f * mod + crepita) * Mathf.Lerp(0.25f, 0.8f, k) * Mathf.Min(1f, k / 0.05f);
                    if (++m_ZuN >= m_ZuLargo) m_ZuN = -1;
                }
                float o = (m_Lp + extra) * volumen;
                o = o / (1f + Mathf.Abs(o));
                for (int ch = 0; ch < canales; ch++) data[i + ch] = o;
            }
        }

        void Empezar(float segundos, float desde, float hasta, float vibrato, float amp)
        {
            m_Largo = Mathf.Max(1, (int)(segundos * m_Fs));
            m_N = 0;
            m_F0 = desde; m_F1 = hasta; m_Vib = vibrato; m_Amp = amp;
        }
    }
}
