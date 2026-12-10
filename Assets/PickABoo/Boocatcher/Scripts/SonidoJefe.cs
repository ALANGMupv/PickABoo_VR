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
        /// <summary>
        /// Feria = vals de caja de música (Booboo). Electro = 4/4 rápido con bombo y arpegio (Boozy).
        /// Travieso = pizzicato de puntillas en swing con xilófono, de dibujo animado (Boobert).
        /// </summary>
        public enum Estilo { Feria, Electro, Travieso }

        [Range(0, 1)] public float volumen = 0.22f;
        public Estilo estilo = Estilo.Feria;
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

        const float k_BpmElectro = 150f;
        // electro en Mi menor: un acorde por compás (Em, Em, C, D), arpegio en semicorcheas
        static readonly int[] k_RaizElectro = { 40, 40, 36, 38 };
        static readonly int[][] k_AcordeElectro =
        {
            new[] { 64, 67, 71, 76 }, new[] { 64, 67, 71, 79 }, new[] { 60, 64, 67, 72 }, new[] { 62, 66, 69, 74 },
        };
        static readonly int[] k_Arpegio = { 0, 1, 2, 3, 2, 1, 2, 3, 0, 1, 2, 3, 3, 2, 1, 0 };

        const float k_BpmTravieso = 124f;
        // travieso en Do menor: corcheas en swing (8 por compás, 4 compases); -1 = silencio
        static readonly int[] k_MelodiaTravieso =
        {
            72, -1, 75, -1, 77, 78, 79, -1,
            82, -1, 79, -1, 75, -1, 72, -1,
            72, -1, 75, -1, 77, 78, 79, 82,
            84, 83, 82, -1, 79, -1, -1, -1,
        };
        static readonly int[] k_BajoTravieso = { 36, 41, 36, 43 };

        enum Tipo { Campana, Bajo, Clic, Barrido, Puf, Metal, Trombon, Bombo, Charles, Caja, Cuadrada, Sierra }

        struct Voz
        {
            public bool activa, musica;
            public Tipo tipo;
            public int retraso, n, largo;
            public float f0, f1, amp, decay, fase, lp, vibrato;
        }

        readonly Voz[] m_Voces = new Voz[28];
        float m_Fs = 48000f;
        System.Random m_Rnd;

        // del hilo principal al de audio
        volatile int m_Modo;
        volatile float m_Intensidad, m_Tempo = 1f;
        volatile int m_Div, m_Rev, m_Aci, m_Fal, m_Cho, m_Reb, m_Chi, m_Tru;
        int m_TruV;
        volatile int m_Boo, m_Asu, m_Ped, m_Con;
        int m_BooV, m_AsuV, m_PedV, m_ConV;
        volatile int m_Estilo;
        int m_DivV, m_RevV, m_AciV, m_FalV, m_ChoV, m_RebV, m_ChiV;

        // secuenciador
        double m_Beat;
        int m_BeatEntero = -1;
        float m_Vol;

        public void Division() => m_Div++;
        public void Revelar() => m_Rev++;
        public void Acierto() => m_Aci++;
        public void Fallo() => m_Fal++;
        /// <summary>Se estampa: ¡crash! grave y un "boing" que baja.</summary>
        public void Choque() => m_Cho++;
        /// <summary>Rebote del pinball: zap corto.</summary>
        public void Rebote() => m_Reb++;
        /// <summary>Te ha dado una descarga.</summary>
        public void Chispazo() => m_Chi++;
        /// <summary>Trueno lejano que retumba.</summary>
        public void Trueno() => m_Tru++;
        /// <summary>¡BOO!: golpe de susto (stab de metales y caída).</summary>
        public void Boo() => m_Boo++;
        /// <summary>Lo asustaste tú: silbato que sube, platillo y fanfarria corta.</summary>
        public void Asustado() => m_Asu++;
        /// <summary>Pedorreta burlona.</summary>
        public void Pedorreta() => m_Ped++;
        /// <summary>Matasuegras de fiesta con confeti.</summary>
        public void Confeti() => m_Con++;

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
            m_Estilo = (int)estilo;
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

        void GolpeChoque()
        {
            Tocar(Tipo.Puf, 0f, 0f, 0.8f, 1.3f, 4.5f);
            Tocar(Tipo.Bombo, 140f, 32f, 0.6f, 1f, 5f);
            Tocar(Tipo.Charles, 0f, 0f, 0.35f, 0.7f, 10f);
            Tocar(Tipo.Barrido, 720f, 160f, 0.7f, 0.3f, 0f, 0.12f, false, 0.08f);   // boiiing
        }

        void GolpeTrueno()
        {
            Tocar(Tipo.Puf, 0f, 0f, 2.6f, 1.6f, 1.4f);
            Tocar(Tipo.Bombo, 70f, 28f, 1.6f, 0.9f, 2f, 0.05f);
            Tocar(Tipo.Charles, 0f, 0f, 0.3f, 0.6f, 12f);
            Tocar(Tipo.Charles, 0f, 0f, 0.3f, 0.45f, 14f, 0.09f);
            Tocar(Tipo.Charles, 0f, 0f, 0.4f, 0.35f, 10f, 0.25f);
            Tocar(Tipo.Puf, 0f, 0f, 1.8f, 0.9f, 2f, 0.6f);
        }

        void GolpeRebote()
        {
            Tocar(Tipo.Barrido, 380f, 1900f, 0.13f, 0.3f, 0f);
            Tocar(Tipo.Charles, 0f, 0f, 0.1f, 0.5f, 35f);
            Tocar(Tipo.Bombo, 110f, 45f, 0.2f, 0.6f, 14f);
        }

        void GolpeChispazo()
        {
            Tocar(Tipo.Charles, 0f, 0f, 0.45f, 1f, 7f);
            Tocar(Tipo.Sierra, 1500f, 160f, 0.35f, 0.3f, 6f);
            Tocar(Tipo.Sierra, 1580f, 170f, 0.35f, 0.25f, 6f);
        }

        void GolpeBoo()
        {
            Tocar(Tipo.Puf, 0f, 0f, 0.5f, 1.2f, 6f);
            foreach (int m in new[] { 61, 67, 70, 76 }) Tocar(Tipo.Metal, Hz(m), Hz(m - 1), 0.45f, 0.2f, 0f);
            Tocar(Tipo.Barrido, 1100f, 140f, 0.55f, 0.35f, 0f, 0.05f);
            Tocar(Tipo.Bombo, 120f, 35f, 0.5f, 1f, 6f);
        }

        void GolpeAsustado()
        {
            Tocar(Tipo.Barrido, 420f, 2300f, 0.45f, 0.35f, 0f, 0f, false, 0.03f);   // silbato que sube
            Tocar(Tipo.Charles, 0f, 0f, 0.9f, 0.8f, 4f, 0.4f);
            int[] arp = { 72, 76, 79, 84 };
            for (int i = 0; i < arp.Length; i++) Tocar(Tipo.Campana, Hz(arp[i]), Hz(arp[i]), 0.5f, 0.3f, 6f, 0.4f + i * 0.07f);
        }

        void GolpePedorreta()
        {
            Tocar(Tipo.Trombon, 95f, 82f, 0.7f, 0.55f, 0f, 0f, false, 0.14f);
            Tocar(Tipo.Sierra, 98f, 85f, 0.7f, 0.2f, 2f, 0f, false, 0.12f);
        }

        void GolpeConfeti()
        {
            Tocar(Tipo.Cuadrada, 500f, 560f, 0.45f, 0.4f, 1f, 0f, false, 0.02f);   // matasuegras
            for (int i = 0; i < 6; i++) Tocar(Tipo.Clic, 2400f + i * 300f, 2400f + i * 300f, 0.05f, 0.25f, 60f, 0.05f + i * 0.045f);
        }

        /// <summary>Una corchea del travieso (8 por compás, 4 compases); las de contratiempo van retrasadas (swing).</summary>
        void PasoTravieso(int paso, int modo)
        {
            int i = paso % 32;
            int compas = i / 8, s = i % 8;
            float corchea = 60f / (k_BpmTravieso * Mathf.Clamp(m_Tempo, 0.3f, 3f)) / 2f;
            float swing = s % 2 == 1 ? corchea * 0.33f : 0f;
            float raiz = Hz(k_BajoTravieso[compas]);
            if (modo == (int)Modo.Vals)
            {
                // pizzicato "bum" en los tiempos y "chic" de madera a contratiempo
                if (s == 0 || s == 4) Tocar(Tipo.Bajo, raiz, raiz, 0.3f, 0.6f, 12f, swing, true);
                if (s == 2 || s == 6) Tocar(Tipo.Clic, 1600f, 1600f, 0.06f, 0.3f, 50f, swing, true);
                if (s == 3 || s == 7) Tocar(Tipo.Bajo, raiz * 1.5f, raiz * 1.5f, 0.2f, 0.3f, 16f, swing, true);
                int nota = k_MelodiaTravieso[i];
                if (nota >= 0 && (m_Intensidad > 0.5f || s % 2 == 0))
                    Tocar(Tipo.Campana, Hz(nota), Hz(nota), 0.35f, 0.32f, 11f, swing, true);   // xilófono
                if (m_Intensidad > 0.75f && s % 2 == 1) Tocar(Tipo.Charles, 0f, 0f, 0.04f, 0.18f, 70f, swing, true);
            }
            else if (modo == (int)Modo.Suspense)
            {
                // de puntillas: pizzicato cromático que sube y un clic en cada paso
                if (s % 2 == 0)
                {
                    float n = Hz(36 + (i / 2) % 8);
                    Tocar(Tipo.Bajo, n, n, 0.18f, 0.45f, 18f, 0f, true);
                    Tocar(Tipo.Clic, 900f, 900f, 0.04f, 0.2f, 60f, 0f, true);
                }
                if (i == 30) Tocar(Tipo.Campana, Hz(84), Hz(83), 0.8f, 0.12f, 4f, 0f, true);
            }
        }

        /// <summary>Un paso de semicorchea del electro (16 por compás, 4 compases).</summary>
        void PasoElectro(int paso, int modo)
        {
            int i = paso % 64;
            int compas = i / 16, s = i % 16;
            float raiz = Hz(k_RaizElectro[compas]);
            var acorde = k_AcordeElectro[compas];
            float fuerte = m_Intensidad;
            if (modo == (int)Modo.Vals)
            {
                if (s % 4 == 0) Tocar(Tipo.Bombo, 150f, 45f, 0.35f, 0.95f, 9f, 0f, true);
                if (s == 4 || s == 12) Tocar(Tipo.Caja, 190f, 190f, 0.2f, 0.5f, 18f, 0f, true);
                if (s % 4 == 2) Tocar(Tipo.Charles, 0f, 0f, 0.09f, 0.45f, 40f, 0f, true);
                else if (fuerte > 0.7f && s % 2 == 1) Tocar(Tipo.Charles, 0f, 0f, 0.05f, 0.22f, 60f, 0f, true);
                if (s % 4 == 2 || s % 4 == 3) Tocar(Tipo.Cuadrada, raiz, raiz, 0.16f, 0.4f, 10f, 0f, true);
                if (fuerte > 0.5f || s % 2 == 0)
                {
                    int nota = acorde[k_Arpegio[s]];
                    Tocar(Tipo.Sierra, Hz(nota), Hz(nota), 0.22f, 0.16f, 12f, 0f, true);
                }
            }
            else if (modo == (int)Modo.Suspense)
            {
                // tensión: bajo pulsando en cada semicorchea, charles y bombo a medio tiempo, sin melodía
                if (s % 8 == 0) Tocar(Tipo.Bombo, 150f, 45f, 0.35f, 0.9f, 9f, 0f, true);
                Tocar(Tipo.Charles, 0f, 0f, 0.04f, s % 4 == 0 ? 0.35f : 0.15f, 70f, 0f, true);
                float r = Hz(k_RaizElectro[0]);
                Tocar(Tipo.Cuadrada, r, r, 0.1f, 0.3f, 16f, 0f, true);
                if (s == 0) Tocar(Tipo.Sierra, Hz(83), Hz(83), 0.5f, 0.08f, 5f, 0f, true);
            }
        }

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
            int cho = m_Cho, rb = m_Reb, cz = m_Chi;
            if (cho != m_ChoV) { m_ChoV = cho; GolpeChoque(); }
            if (rb != m_RebV) { m_RebV = rb; GolpeRebote(); }
            if (cz != m_ChiV) { m_ChiV = cz; GolpeChispazo(); }
            int tr = m_Tru;
            if (tr != m_TruV) { m_TruV = tr; GolpeTrueno(); }
            int bo = m_Boo, asu = m_Asu, pe = m_Ped, co = m_Con;
            if (bo != m_BooV) { m_BooV = bo; GolpeBoo(); }
            if (asu != m_AsuV) { m_AsuV = asu; GolpeAsustado(); }
            if (pe != m_PedV) { m_PedV = pe; GolpePedorreta(); }
            if (co != m_ConV) { m_ConV = co; GolpeConfeti(); }
            bool electro = m_Estilo == (int)Estilo.Electro;
            bool travieso = m_Estilo == (int)Estilo.Travieso;

            int modo = m_Modo;
            float objetivoVol = modo == (int)Modo.Silencio ? 0f : m_Intensidad;
            float paso = electro
                ? Mathf.Clamp(m_Tempo, 0.3f, 3f) * k_BpmElectro / 60f * 4f / m_Fs   // en semicorcheas
                : travieso
                ? Mathf.Clamp(m_Tempo, 0.3f, 3f) * k_BpmTravieso / 60f * 2f / m_Fs   // en corcheas
                : (modo == (int)Modo.Suspense ? 0.75f : 1f) * Mathf.Clamp(m_Tempo, 0.3f, 3f) * k_Bpm / 60f / m_Fs;
            float pasoVol = 1f / (0.6f * m_Fs);
            const float dosPi = Mathf.PI * 2f;

            for (int i = 0; i < data.Length; i += canales)
            {
                // secuenciador (solo avanza mientras suena algo)
                if (objetivoVol > 0f || m_Vol > 0.001f)
                {
                    m_Beat += paso;
                    int b = (int)m_Beat;
                    if (b != m_BeatEntero) { m_BeatEntero = b; if (electro) PasoElectro(b, modo); else if (travieso) PasoTravieso(b, modo); else Pulso(b, modo); }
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
                    float fr = vz.tipo == Tipo.Barrido ? vz.f0 * Mathf.Pow(vz.f1 / vz.f0, k)
                             : vz.tipo == Tipo.Bombo ? vz.f1 + (vz.f0 - vz.f1) * Mathf.Exp(-t * 28f)
                             : Mathf.Lerp(vz.f0, vz.f1, k);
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
                        case Tipo.Bombo:
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.002f);
                            x = Mathf.Sin(ph) * 1.3f;
                            break;
                        case Tipo.Charles:   // ruido con paso alto
                        {
                            float rn = (float)m_Rnd.NextDouble() * 2f - 1f;
                            float alto = rn - vz.lp;
                            vz.lp += 0.35f * (rn - vz.lp);
                            env = Mathf.Exp(-vz.decay * t);
                            x = alto;
                            break;
                        }
                        case Tipo.Caja:
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.002f);
                            x = ((float)m_Rnd.NextDouble() * 2f - 1f) * 0.8f + Mathf.Sin(ph) * 0.5f;
                            break;
                        case Tipo.Cuadrada:  // cuadrada suave (pocos armónicos)
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.004f);
                            x = Mathf.Sin(ph) + Mathf.Sin(3f * ph) / 3f + Mathf.Sin(5f * ph) / 5f;
                            break;
                        case Tipo.Sierra:
                            env = Mathf.Exp(-vz.decay * t) * Mathf.Min(1f, t / 0.003f);
                            x = Mathf.Sin(ph) + Mathf.Sin(2f * ph) / 2f + Mathf.Sin(3f * ph) / 3f + Mathf.Sin(4f * ph) / 4f;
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
