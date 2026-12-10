using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Música y golpes de sonido de la pelea de jefe, generados por código (PROVISIONAL, sin archivos de audio).
    /// - Vals de feria tipo caja de música (3/4, bajo "um-pa-pa"), más fuerte o más flojo según la fase y con
    ///   el tempo que se acelera mientras se barajan los vasos.
    /// - Suspense: "tic-tac" de madera con un bajo pizzicato mientras tienes que elegir.
    /// - Golpes: división (glissando + ¡puf!), ta-dá (la real enseña su flor), fanfarria (la encontraste)
    ///   y trombón triste "wah-wah-wah-waaah" (enganchaste una copia).
    /// Se maneja desde el hilo principal con <see cref="modo"/>, <see cref="intensidad"/> y <see cref="tempo"/>.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SonidoJefe : MonoBehaviour
    {
        public enum Modo { Silencio, Vals, Suspense }

        [Range(0, 1)] public float volumen = 0.22f;
        public Modo modo = Modo.Silencio;
        [Range(0, 1)] public float intensidad = 0.35f;
        [Range(0.5f, 2f)] public float tempo = 1f;

        const float k_Bpm = 138f;
        // melodía en La menor, una nota por tiempo (8 compases de 3/4); -1 = deja sonar la anterior
        static readonly int[] k_Melodia =
        {
            76, 72, 76,   81, 76, 72,   71, 68, 71,   76, -1, 74,
            74, 77, 81,   76, 72, 69,   71, 74, 68,   69, -1, -1,
        };
        // acorde de cada compás: bajo y dos notas de los "pa-pa"
        static readonly int[] k_Bajo = { 45, 45, 40, 40, 38, 45, 40, 45 };
        static readonly int[] k_PaPa1 = { 60, 60, 59, 59, 62, 60, 59, 60 };
        static readonly int[] k_PaPa2 = { 64, 64, 64, 64, 65, 64, 62, 64 };

        enum Tipo { Campana, Bajo, Clic, Barrido, Puf, Metal, Trombon }

        struct Voz
        {
            public bool activa, musica;
            public Tipo tipo;
            public int retraso, n, largo;
            public float f0, f1, amp, decay, fase, lp, vibrato;
        }

        readonly Voz[] m_Voces = new Voz[20];
        float m_Fs = 48000f;
        System.Random m_Rnd;

        // del hilo principal al de audio
        volatile int m_Modo;
        volatile float m_Intensidad, m_Tempo = 1f;
        volatile int m_Div, m_Rev, m_Aci, m_Fal;
        int m_DivV, m_RevV, m_AciV, m_FalV;

        // secuenciador
        double m_Beat;
        int m_BeatEntero = -1;
        float m_Vol;

        public void Division() => m_Div++;
        public void Revelar() => m_Rev++;
        public void Acierto() => m_Aci++;
        public void Fallo() => m_Fal++;

        public static SonidoJefe Crear(string nombre)
        {
            var go = new GameObject(nombre);
            go.AddComponent<AudioSource>();
            return go.AddComponent<SonidoJefe>();
        }

        void Awake()
        {
            m_Fs = AudioSettings.outputSampleRate;
            m_Rnd = new System.Random(1234);
            var fuente = GetComponent<AudioSource>();
            fuente.clip = AudioClip.Create("SilencioJefe", (int)m_Fs, 1, (int)m_Fs, false);
            fuente.loop = true;
            fuente.playOnAwake = false;
            fuente.spatialBlend = 0f;   // música: suena "en la sala", no en un punto
            fuente.dopplerLevel = 0f;
            fuente.priority = 32;
            fuente.Play();
        }

        void Update()
        {
            m_Modo = (int)modo;
            m_Intensidad = intensidad;
            m_Tempo = tempo;
        }

        static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        void Tocar(Tipo tipo, float f0, float f1, float segundos, float amp, float decay, float retraso = 0f, bool musica = false, float vibrato = 0f)
        {
            int libre = -1, masVieja = 0, nMax = -1;
            for (int i = 0; i < m_Voces.Length; i++)
            {
                if (!m_Voces[i].activa) { libre = i; break; }
                if (m_Voces[i].musica && m_Voces[i].n > nMax) { nMax = m_Voces[i].n; masVieja = i; }
            }
            int k = libre >= 0 ? libre : masVieja;
            m_Voces[k] = new Voz
            {
                activa = true, musica = musica, tipo = tipo,
                retraso = (int)(retraso * m_Fs), n = 0, largo = Mathf.Max(1, (int)(segundos * m_Fs)),
                f0 = f0, f1 = f1, amp = amp, decay = decay, vibrato = vibrato,
            };
        }

        // ---------------------------------------------------------------- golpes

        void GolpeDivision()
        {
            Tocar(Tipo.Barrido, 260f, 1700f, 0.5f, 0.45f, 0f);
            Tocar(Tipo.Barrido, 390f, 2550f, 0.5f, 0.2f, 0f);
            Tocar(Tipo.Puf, 0f, 0f, 0.55f, 0.9f, 6f, 0.42f);
            Tocar(Tipo.Campana, Hz(93), Hz(93), 0.8f, 0.25f, 5f, 0.45f);
        }

        void GolpeRevelar()
        {
            // "ta" corto y "dá" largo
            foreach (int m in new[] { 76, 80, 83 }) Tocar(Tipo.Metal, Hz(m), Hz(m), 0.13f, 0.16f, 0f);
            foreach (int m in new[] { 69, 81, 85, 88 }) Tocar(Tipo.Metal, Hz(m), Hz(m), 0.9f, 0.14f, 0f, 0.17f);
            Tocar(Tipo.Campana, Hz(93), Hz(93), 1.2f, 0.25f, 3f, 0.17f);
            Tocar(Tipo.Campana, Hz(100), Hz(100), 1.2f, 0.18f, 3f, 0.27f);
        }

        void GolpeAcierto()
        {
            int[] arpegio = { 69, 73, 76, 81 };
            for (int i = 0; i < arpegio.Length; i++) Tocar(Tipo.Metal, Hz(arpegio[i]), Hz(arpegio[i]), 0.14f, 0.22f, 0f, i * 0.09f);
            foreach (int m in new[] { 69, 81, 85, 88 }) Tocar(Tipo.Metal, Hz(m), Hz(m), 1.1f, 0.15f, 0f, 0.38f, false, 0.006f);
            Tocar(Tipo.Campana, Hz(93), Hz(93), 1.4f, 0.3f, 2.5f, 0.42f);
            Tocar(Tipo.Campana, Hz(97), Hz(97), 1.4f, 0.25f, 2.5f, 0.52f);
            Tocar(Tipo.Campana, Hz(100), Hz(100), 1.4f, 0.22f, 2.5f, 0.62f);
        }

        void GolpeFallo()
        {
            // wah - wah - wah - waaaah (trombón triste)
            Tocar(Tipo.Trombon, Hz(58), Hz(58), 0.38f, 0.42f, 0f, 0f);
            Tocar(Tipo.Trombon, Hz(57), Hz(57), 0.38f, 0.42f, 0f, 0.42f);
            Tocar(Tipo.Trombon, Hz(56), Hz(56), 0.38f, 0.42f, 0f, 0.84f);
            Tocar(Tipo.Trombon, Hz(55), Hz(54.6f), 1.15f, 0.45f, 0f, 1.26f, false, 0.03f);
        }

        static float Hz(float midi) => 440f * Mathf.Pow(2f, (midi - 69f) / 12f);

        // ---------------------------------------------------------------- secuenciador

        void Pulso(int beat, int modo)
        {
            if (modo == (int)Modo.Vals)
            {
                int i = beat % k_Melodia.Length;
                int compas = i / 3, tiempo = i % 3;
                int nota = k_Melodia[i];
                if (nota >= 0) Tocar(Tipo.Campana, Hz(nota), Hz(nota), 1.3f, 0.42f, 3.2f, 0f, true);
                if (tiempo == 0) Tocar(Tipo.Bajo, Hz(k_Bajo[compas]), Hz(k_Bajo[compas]), 0.7f, 0.55f, 3.5f, 0f, true);
                else
                {
                    Tocar(Tipo.Campana, Hz(k_PaPa1[compas]), Hz(k_PaPa1[compas]), 0.35f, 0.13f, 8f, 0f, true);
                    Tocar(Tipo.Campana, Hz(k_PaPa2[compas]), Hz(k_PaPa2[compas]), 0.35f, 0.13f, 8f, 0f, true);
                }
                // adorno: un brillito agudo al final de cada frase
                if (i == 11 || i == 23) Tocar(Tipo.Campana, Hz(nota >= 0 ? nota + 12 : 93), Hz(93), 1f, 0.12f, 4f, 0.22f, true);
            }
            else if (modo == (int)Modo.Suspense)
            {
                // tic - tac de madera y un bajo pizzicato que alterna La / Mi
                bool tic = beat % 2 == 0;
                Tocar(Tipo.Clic, tic ? 1900f : 1250f, tic ? 1900f : 1250f, 0.08f, 0.38f, 45f, 0f, true);
                float raiz = Hz((beat / 4) % 2 == 0 ? 45 : 40);
                if (beat % 4 == 0) Tocar(Tipo.Bajo, raiz, raiz, 0.4f, 0.5f, 9f, 0f, true);
                if (beat % 16 == 10) Tocar(Tipo.Campana, Hz(88), Hz(88), 1.2f, 0.1f, 3f, 0f, true);
                if (beat % 16 == 11) Tocar(Tipo.Campana, Hz(87), Hz(87), 1.2f, 0.1f, 3f, 0f, true);
            }
        }

        void OnAudioFilterRead(float[] data, int canales)
        {
            if (m_Rnd == null) return;
            int d = m_Div, r = m_Rev, a = m_Aci, f = m_Fal;
            if (d != m_DivV) { m_DivV = d; GolpeDivision(); }
            if (r != m_RevV) { m_RevV = r; GolpeRevelar(); }
            if (a != m_AciV) { m_AciV = a; GolpeAcierto(); }
            if (f != m_FalV) { m_FalV = f; GolpeFallo(); }

            int modo = m_Modo;
            float objetivoVol = modo == (int)Modo.Silencio ? 0f : m_Intensidad;
            float paso = (modo == (int)Modo.Suspense ? 0.75f : 1f) * Mathf.Clamp(m_Tempo, 0.3f, 3f) * k_Bpm / 60f / m_Fs;
            float pasoVol = 1f / (0.6f * m_Fs);
            const float dosPi = Mathf.PI * 2f;

            for (int i = 0; i < data.Length; i += canales)
            {
                // secuenciador (solo avanza mientras suena algo)
                if (objetivoVol > 0f || m_Vol > 0.001f)
                {
                    m_Beat += paso;
                    int b = (int)m_Beat;
                    if (b != m_BeatEntero) { m_BeatEntero = b; Pulso(b, modo); }
                }
                m_Vol = Mathf.MoveTowards(m_Vol, objetivoVol, pasoVol);

                float musica = 0f, golpes = 0f;
                for (int v = 0; v < m_Voces.Length; v++)
                {
                    if (!m_Voces[v].activa) continue;
                    ref Voz vz = ref m_Voces[v];
                    if (vz.retraso > 0) { vz.retraso--; continue; }
                    float t = vz.n / m_Fs;
                    float k = vz.n / (float)vz.largo;
                    float fr = vz.tipo == Tipo.Barrido ? vz.f0 * Mathf.Pow(vz.f1 / vz.f0, k) : Mathf.Lerp(vz.f0, vz.f1, k);
                    if (vz.vibrato > 0f) fr *= 1f + vz.vibrato * Mathf.Sin(dosPi * 5.5f * t) * Mathf.Min(1f, t / 0.25f);
                    vz.fase += fr / m_Fs;
                    if (vz.fase > 1f) vz.fase -= 1f;
                    float ph = dosPi * vz.fase;
                    float x, env;
                    switch (vz.tipo)
                    {
                        case Tipo.Campana:   // caja de música: fundamental + armónicos que se apagan antes
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.002f);
                            x = Mathf.Sin(ph) + 0.4f * Mathf.Sin(2f * ph) * Mathf.Exp(-t * 7f) + 0.15f * Mathf.Sin(4f * ph) * Mathf.Exp(-t * 12f);
                            break;
                        case Tipo.Bajo:
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.008f);
                            x = Mathf.Sin(ph) + 0.35f * Mathf.Sin(2f * ph) + 0.12f * Mathf.Sin(3f * ph);
                            break;
                        case Tipo.Clic:      // bloque de madera
                            env = Mathf.Exp(-vz.decay * t);
                            x = Mathf.Sin(ph) + ((float)m_Rnd.NextDouble() * 2f - 1f) * 0.4f * Mathf.Exp(-vz.decay * t);
                            break;
                        case Tipo.Barrido:
                            env = Mathf.Sin(k * Mathf.PI);
                            x = Mathf.Sin(ph) + 0.3f * Mathf.Sin(2f * ph);
                            break;
                        case Tipo.Puf:
                            vz.lp += 0.06f * (((float)m_Rnd.NextDouble() * 2f - 1f) - vz.lp);
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.01f);
                            x = vz.lp * 4f;
                            break;
                        case Tipo.Metal:     // metales de fanfarria
                            env = Mathf.Min(1f, t / 0.02f) * Mathf.Min(1f, (1f - k) / 0.2f);
                            x = Mathf.Sin(ph) + 0.5f * Mathf.Sin(2f * ph) + 0.33f * Mathf.Sin(3f * ph) + 0.22f * Mathf.Sin(4f * ph) + 0.15f * Mathf.Sin(5f * ph);
                            break;
                        default:             // trombón con "wah": los armónicos altos se abren y se cierran
                        {
                            env = Mathf.Min(1f, t / 0.03f) * Mathf.Min(1f, (1f - k) / 0.12f);
                            float wah = Mathf.Sin(Mathf.Min(1f, k * 1.4f) * Mathf.PI) * 0.8f + 0.2f;
                            x = Mathf.Sin(ph) + 0.7f * wah * Mathf.Sin(2f * ph) + 0.5f * wah * Mathf.Sin(3f * ph) + 0.35f * wah * wah * Mathf.Sin(4f * ph) + 0.25f * wah * wah * Mathf.Sin(5f * ph);
                            break;
                        }
                    }
                    float sOut = x * env * vz.amp;
                    if (vz.musica) musica += sOut; else golpes += sOut;
                    if (++vz.n >= vz.largo) vz.activa = false;
                }
                float o = (musica * m_Vol + golpes) * volumen;
                o = o / (1f + Mathf.Abs(o));
                for (int ch = 0; ch < canales; ch++) data[i + ch] = o;
            }
        }
    }
}
