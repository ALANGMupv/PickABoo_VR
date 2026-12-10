using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace PickABoo.Captura
{
    /// <summary>
    /// Un fantasma que se puede aspirar con el <see cref="Boocatcher"/>.
    ///
    /// Al aspirarlo queda enganchado por una cuerda de succión. Cada poco avisa ("!") y da un tirón alejándose:
    /// para ganarlo hay que TIRAR DEL BOOCATCHER HACIA TI. Mientras jalas notas clics y lo ves retroceder;
    /// al ganar queda mareado (aspirar le hace el doble). Si lo ganas muy rápido es PERFECTO y sube el combo.
    /// Cuando le queda poca resistencia entra en remate: un último jalón grande lo captura.
    /// Si no jalas, la tensión de la cuerda sube y al llegar a 1 se rompe y se escapa.
    ///
    /// Jerarquía: raíz (centro del fantasma) → estirador → orientacion → modelo.
    /// </summary>
    public class FantasmaCapturable : MonoBehaviour
    {
        public enum Estado { Libre, Atrapado, Capturado, Escapado }
        public enum Expresion { Chulo, Esforzandose, Asustado, Mareado, Agotado }

        /// <summary>Fantasmas que se pueden aspirar ahora mismo.</summary>
        public static readonly List<FantasmaCapturable> Activos = new List<FantasmaCapturable>();
        /// <summary>Zona de la que no puede salir al tirar (la pone la escena; null = sin límite).</summary>
        public static Bounds? LimitesZona;

        public PerfilFantasma perfil;
        [Tooltip("Se gira hacia la boquilla y se escala en Z para estirar el fantasma")]
        public Transform estirador;
        [Tooltip("Mantiene el modelo mirando al jugador dentro del estirador")]
        public Transform orientacion;
        [Tooltip("Altura del modelo dentro del prefab (para escalarlo a la del perfil)")]
        public float alturaModelo = 0.7f;
        [Tooltip("Giro extra si el modelo no mira hacia su +Z (90 o -90 si mira de lado)")]
        public float giroModelo = 90f;

        [Header("Glow")]
        [Tooltip("Capa de luz que se enciende al ganar tirones (shader PickABoo/Encantado, p. ej. Aura_Ectoplasma). " +
                 "Es una capa aparte que solo suma luz: el material del modelo no se toca")]
        public Material materialGlow;
        [Tooltip("Lo que abarca el glow: bajo = envuelve más el cuerpo, alto = solo el borde")]
        [Range(0.5f, 6f)] public float potenciaGlow = 1.2f;
        [Tooltip("Borde blanco siempre encendido (0 = sin borde en reposo)")]
        [Range(0f, 1f)] public float glowReposo = 0.35f;
        [Tooltip("Lo fino que es el borde en reposo (más alto = solo el contorno)")]
        [Range(0.5f, 6f)] public float potenciaReposo = 2.5f;

        [Tooltip("Prefab con el que Booboo saca sus copias (lo pone quien crea el fantasma)")]
        public GameObject prefabCopias;

        [Header("Berrinche (brazo recogido)")]
        [Tooltip("Segundos con el brazo pegado al cuerpo antes de que se enoje y te jale")]
        public float tiempoParaEnojarse = 1.3f;
        [Tooltip("Lo rápido que se aleja jalándote (m/s)")]
        public float velocidadBerrinche = 0.6f;
        [Tooltip("Tensión máxima de la cuerda en el berrinche (por debajo de 1 = nunca se escapa por esto)")]
        [Range(0f, 0.99f)] public float tensionMaxBerrinche = 0.85f;

        const float k_MetrosPorClic = 0.03f;
        const float k_SueloPasivo = 0.03f;   // aspirar sin más no lo captura: hace falta el remate

        public Estado EstadoActual { get; private set; } = Estado.Libre;
        public Expresion ExpresionActual { get; private set; } = Expresion.Chulo;
        /// <summary>Resistencia que le queda (1 = entera, 0 = vencido).</summary>
        public float Resistencia01 { get; private set; } = 1f;
        /// <summary>Tensión de la cuerda (a 1 se rompe y se escapa).</summary>
        public float Tension01 { get; private set; }
        /// <summary>Cuánto llevas ganado del tirón actual (0-1).</summary>
        public float ProgresoContra { get; private set; }
        public bool Tirando => m_Fase == FaseTiron.Tirando;
        /// <summary>En calma esperando a que el jugador vuelva a estirar el brazo (si lo tiene recogido no hay tirones).</summary>
        public bool EsperandoBrazo => m_Fase == FaseTiron.Calma && EstadoActual == Estado.Atrapado && m_Captor != null && m_Captor.BrazoRecogido;
        /// <summary>Momento (tiempo real) en que tiró antes de tiempo, durante el "!".</summary>
        public float TiempoTiroAntes { get; private set; } = -10f;
        /// <summary>Momento (tiempo real) en que movió el arma fuerte pero no hacia sí durante el "¡TIRA!".</summary>
        public float TiempoTiroMal { get; private set; } = -10f;
        /// <summary>Tirones ganados en toda la sesión (para que las ayudas se vayan haciendo discretas).</summary>
        public static int TironesGanadosSesion;
        /// <summary>Boquilla del Boocatcher que lo está aspirando (null si nadie).</summary>
        public Transform Boquilla => m_Boquilla;
        public bool Avisando => m_Fase == FaseTiron.Aviso;
        public bool Mareado => m_Fase == FaseTiron.Mareado;
        /// <summary>Berrinche: tenías el brazo recogido demasiado tiempo y te está jalando.</summary>
        public bool Enojado => m_Fase == FaseTiron.Berrinche && EstadoActual == Estado.Atrapado;
        /// <summary>Copia falsa de Booboo: al aspirarla revienta.</summary>
        public bool EsCopia { get; private set; }
        /// <summary>No se puede enganchar (jefe haciendo su truco).</summary>
        public bool Intocable { get; set; }
        /// <summary>Invisible (jefe teletransportándose): escala casi 0.</summary>
        public bool Oculto { get; set; }
        /// <summary>Cargando un ataque (0-1): se agacha, brilla y abre la boca. Lo pone el proyectil.</summary>
        public float CargandoAtaque { get; set; }
        /// <summary>Aturdido por el jefe (estrellas): se queda quieto.</summary>
        public bool Aturdido { get; set; }
        /// <summary>
        /// Tope de daño (0-1): la resistencia no baja de aquí. Lo pone un jefe para que cada fase haya que jugarla
        /// (al llegar al tope, el jefe cambia de fase). 0 = sin tope.
        /// </summary>
        public float SueloResistencia { get; set; }
        float TopeFase => Mathf.Min(Resistencia01, SueloResistencia);
        /// <summary>En pelea de jefe usa los límites de toda la sala (puede ponerse a tu lado o detrás).</summary>
        public bool UsarLimitesJefe { get; set; }
        /// <summary>Zona amplia para las peleas de jefe (la pone la escena; null = la normal).</summary>
        public static Bounds? LimitesJefe;
        /// <summary>Tirones (ganados o perdidos) desde que lo enganchaste esta vez.</summary>
        public int TironesDesdeEnganche { get; private set; }
        /// <summary>Enganchado y en calma, entre tirones.</summary>
        public bool EnCalma => EstadoActual == Estado.Atrapado && m_Fase == FaseTiron.Calma;
        /// <summary>Flor de Booboo (null en los demás).</summary>
        public FlorBooboo Flor { get; private set; }
        public Vector3 Ancla => m_Ancla;
        public SonidoFantasma Voz => m_Voz;
        public Boocatcher Captor => m_Captor;
        /// <summary>El aviso en curso es un amago de Boobert (no va a tirar).</summary>
        public bool EsAmago { get; private set; }
        /// <summary>Desde dónde suena la voz falsa del amago (null si no hay amago).</summary>
        public Vector3? PosicionEco => EsAmago && m_Eco != null ? m_Eco.transform.position : (Vector3?)null;
        /// <summary>Segundos atrapado sin recibir succión (no le estás apuntando).</summary>
        public float SinSuccion => m_SinSuccion;
        /// <summary>Agotado: el próximo tirón ganado lo captura.</summary>
        public bool EnRemate => EstadoActual == Estado.Atrapado && perfil != null && Resistencia01 <= perfil.umbralRemate;
        /// <summary>El tirón en curso es el del remate.</summary>
        public bool TironDeRemate { get; private set; }
        /// <summary>El tirón en curso es uno épico (grande).</summary>
        public bool TironEpico { get; private set; }
        /// <summary>Tirones perfectos seguidos.</summary>
        public int Combo { get; private set; }
        public int ComboMaximo { get; private set; }
        /// <summary>Hacia dónde tira (mundo).</summary>
        public Vector3 DireccionTiron => m_DirTiron;

        // estadísticas de la captura (para el registro de pruebas)
        public int TironesGanados { get; private set; }
        public int TironesPerdidos { get; private set; }
        public int Perfectos { get; private set; }
        public float TensionMaxima { get; private set; }
        public float TiempoEnganchado { get; private set; }
        public bool CuerdaRota { get; private set; }

        public event Action<FantasmaCapturable> AlCapturar;
        public event Action<FantasmaCapturable> AlEscapar;
        public event Action<FantasmaCapturable, Expresion> AlCambiarExpresion;

        enum FaseTiron { Calma, Aviso, Tirando, Mareado, Berrinche }
        FaseTiron m_Fase;
        float m_TFase, m_ProximoTiron;
        Vector3 m_DirTiron = Vector3.forward;
        float m_LadoFijo = 1f;
        float m_MetrosJalados, m_MetrosProximoClic;
        int m_NumTirones;

        Vector3 m_Ancla;
        float m_FaseFlotar, m_SinSuccion, m_SinAtacar;
        float m_Arrastre, m_Estiramiento, m_Hinchar, m_Inclinar;
        float m_SuccionFrame;
        Transform m_Boquilla;
        Boocatcher m_Captor;
        Transform m_Camara;
        float m_EscalaBase = 1f;
        // lo que se ve sigue al ancla con un muelle: se pasa de largo y rebota (latigazo)
        Vector3 m_PosVisual, m_VelVisual;
        bool m_VisualListo;
        SonidoFantasma m_Voz;
        float m_TMal, m_TRecogido, m_TDestelloEnojo, m_TGrunido;
        // trucos de jefe
        SonidoFantasma m_Eco;                // Boobert: voz falsa en otro sitio
        bool m_CayoEnAmago;
        int m_SiguienteUmbralCopias;         // Booboo
        PeleaBooboo m_Jefe;                  // el jefe de esta copia
        Vector3? m_DestinoInicial;
        float m_TRevelar;
        float m_Zigzag;                      // Boozy: peso del zigzag (entra y sale suave)
        AnimacionFantasma m_Anim;
        GestosFantasma m_Gestos;

        // glow: capa duplicada aditiva, apagada en reposo
        Material m_Glow;
        readonly List<Renderer> m_CapasGlow = new List<Renderer>();
        float m_GlowT = 99f, m_GlowDur = 0.4f, m_GlowPico, m_GlowTiempo;
        Color m_GlowColor;
        bool m_GlowVisible;
        static readonly Color k_GlowBien = new Color(0.5f, 1.6f, 1.3f);
        static readonly Color k_GlowPerfecto = new Color(2f, 1.5f, 0.4f);
        static readonly Color k_GlowEpico = new Color(2f, 0.6f, 1.6f);
        static readonly Color k_GlowEnojo = new Color(2f, 0.45f, 0.2f);    // berrinche
        static readonly Color k_GlowBlanco = new Color(1.3f, 1.4f, 1.5f);   // reposo, agotado y al tragárselo
        // glow "blanco" de este fantasma: si está pintado (Booboo rosa), un tono clarito de su color
        Color GlowBase => perfil != null && perfil.colorGlow.a > 0f
            ? new Color(perfil.colorGlow.r, perfil.colorGlow.g, perfil.colorGlow.b)
            : k_GlowBlanco;
        // los jefes pintados llevan la capa de glow más visible (es lo que los hace llamativos)
        float GlowReposo => glowReposo * (perfil != null && perfil.colorGlow.a > 0f ? 1.6f : 1f);

        void OnEnable() => Activos.Add(this);
        void OnDisable() => Activos.Remove(this);

        void OnDestroy()
        {
            if (m_Glow) Destroy(m_Glow);
            if (m_Eco) Destroy(m_Eco.gameObject);
        }

        // ---------------------------------------------------------------- glow

        /// <summary>Duplica las mallas del cuerpo (no ojos ni cejas) con el material del glow, apagadas.</summary>
        void CrearGlow()
        {
            if (materialGlow == null) return;
            m_Glow = new Material(materialGlow) { name = "Glow_" + name };
            m_Glow.SetFloat("_AmplitudPulso", 0f);
            m_Glow.SetFloat("_Potencia", potenciaGlow);
            m_Glow.SetFloat("_Realce", 0f);
            m_Glow.SetFloat("_Visibilidad", 0f);
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<Renderer>();
                if (mf.sharedMesh == null || r == null || EsOscura(r)) continue;
                var capa = new GameObject("Glow_" + mf.name);
                capa.transform.SetParent(mf.transform, false);
                // un pelín más grande desde su centro para no pelearse con la malla (parpadeo)
                const float inflar = 1.02f;
                Vector3 centro = mf.sharedMesh.bounds.center;
                capa.transform.localScale = Vector3.one * inflar;
                capa.transform.localPosition = centro - centro * inflar;
                capa.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var cr = capa.AddComponent<MeshRenderer>();
                var mats = new Material[mf.sharedMesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = m_Glow;
                cr.sharedMaterials = mats;
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                cr.receiveShadows = false;
                cr.enabled = false;
                m_CapasGlow.Add(cr);
            }
        }

        /// <summary>Piezas oscuras (ojos, cejas): no llevan glow. Solo lee el color, no copia el material.</summary>
        static bool EsOscura(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                if (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f >= 0.12f) return false;
            }
            return true;
        }

        /// <summary>Enciende el glow: entra rápido y se apaga en 'duracion' segundos (tiempo real).</summary>
        void Destello(Color color, float pico, float duracion)
        {
            // se mezcla con el color del fantasma (Boobert destella azulado, Booboo rosado...)
            if (perfil != null && !(perfil.color.r > 0.95f && perfil.color.g > 0.95f && perfil.color.b > 0.95f))
                color = Color.Lerp(color, perfil.color * 1.8f, 0.3f);
            m_GlowColor = color;
            m_GlowPico = pico;
            m_GlowDur = Mathf.Max(0.05f, duracion);
            m_GlowT = 0f;
        }

        void ActualizarGlow(float extra)
        {
            if (m_Glow == null) return;
            float dt = Time.unscaledDeltaTime;
            m_GlowT += dt;
            m_GlowTiempo += dt;
            float k = m_GlowT / m_GlowDur;
            float destello = k >= 1f ? 0f : m_GlowPico * (k < 0.12f ? k / 0.12f : Mathf.Pow(1f - (k - 0.12f) / 0.88f, 2f));
            // borde blanco siempre; agotado respira un poco más
            float reposo = GlowReposo * (EnRemate ? 1.4f + 0.4f * Mathf.Sin(m_GlowTiempo * 4f) : 1f);
            float flash = Mathf.Clamp01(Mathf.Max(destello, extra));     // 0 = reposo, 1 = destello del todo
            float nivel = Mathf.Max(reposo, destello) + extra;
            Color color = Color.Lerp(GlowBase, extra > 0f && m_GlowT > m_GlowDur ? GlowBase : m_GlowColor, Mathf.Clamp01(destello * 1.5f));

            bool visible = nivel > 0.01f;
            if (visible != m_GlowVisible)
            {
                m_GlowVisible = visible;
                foreach (var r in m_CapasGlow) if (r) r.enabled = visible;
            }
            if (!visible) return;
            m_Glow.SetColor("_Color", color);
            m_Glow.SetFloat("_Potencia", Mathf.Lerp(potenciaReposo, potenciaGlow, flash));   // en reposo solo el contorno
            m_Glow.SetFloat("_Intensidad", 1.4f);
            m_Glow.SetFloat("_Visibilidad", Mathf.Clamp01(nivel));
            m_Glow.SetFloat("_Realce", Mathf.Max(0f, nivel - 1f));
        }

        void Start()
        {
            m_Ancla = transform.position;
            if (m_DestinoInicial is Vector3 destino)
            {
                // copia de Booboo: sale disparada desde la real hasta su sitio
                m_Ancla = destino;
                LimitarAncla();
                m_PosVisual = transform.position;
                m_VelVisual = (m_Ancla - transform.position) * 4f;
                m_VisualListo = true;
            }
            m_FaseFlotar = Random.value * 10f;
            m_LadoFijo = Random.value < 0.5f ? -1f : 1f;
            if (Camera.main) m_Camara = Camera.main.transform;
            if (perfil != null)
            {
                m_EscalaBase = perfil.altura / Mathf.Max(0.01f, alturaModelo);
                transform.localScale = Vector3.one * m_EscalaBase;
                Tintar(perfil.color);
            }
            CrearGlow();
            if (perfil != null && perfil.truco == TrucoJefe.Copias)
            {
                // la real empieza con la flor abierta (rosa) para que se aprenda; las copias salen en capullo
                Flor = FlorBooboo.Crear(orientacion != null ? orientacion : transform, transform.position + Vector3.up * perfil.altura * 0.47f,
                                        perfil.altura * 0.075f, EsCopia ? PeleaBooboo.ColorFlorFalsa : PeleaBooboo.ColorFlorReal, !EsCopia);
                if (!EsCopia && !GetComponent<PeleaBooboo>()) gameObject.AddComponent<PeleaBooboo>();
            }
            if (perfil != null && perfil.truco == TrucoJefe.Zigzag && !EsCopia && !GetComponent<PeleaBoozy>())
                gameObject.AddComponent<PeleaBoozy>();
            if (perfil != null && perfil.truco == TrucoJefe.Amagos && !EsCopia && !GetComponent<PeleaBoobert>())
                gameObject.AddComponent<PeleaBoobert>();
            // la cara antes que la animación: necesita el modelo a su tamaño (el pop de aparición empieza en 0)
            m_Gestos = GetComponent<GestosFantasma>();
            if (!m_Gestos) m_Gestos = gameObject.AddComponent<GestosFantasma>();
            m_Anim = GetComponent<AnimacionFantasma>();
            if (!m_Anim) m_Anim = gameObject.AddComponent<AnimacionFantasma>();
            if (!GetComponent<IndicadoresFantasma>()) gameObject.AddComponent<IndicadoresFantasma>();
            m_Voz = GetComponent<SonidoFantasma>();
            if (!m_Voz) m_Voz = gameObject.AddComponent<SonidoFantasma>();
            // los grandes, más graves
            if (perfil != null) m_Voz.tono = Mathf.Lerp(1.35f, 0.75f, Mathf.InverseLerp(0.55f, 1.1f, perfil.altura));
        }

        void Tintar(Color c)
        {
            if (c == Color.white) return;
            var mpb = new MaterialPropertyBlock();
            var gestos = GetComponent<GestosFantasma>();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                // la cara (ojos, cejas, boca con sus dientes) se queda con sus colores
                if (perfil.fuerzaColor > 0f && (GestosFantasma.EsParteDeLaCara(r, gestos) || r.name.StartsWith("Glow_"))) continue;
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    var m = r.sharedMaterials[i];
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    r.GetPropertyBlock(mpb, i);
                    Color orig = m.GetColor("_BaseColor");
                    Color tinte = orig * c;
                    // pintado fuerte: las partes claras (el cuerpo) se pintan del todo; las oscuras (ojos, boca) se quedan
                    if (perfil.fuerzaColor > 0f && orig.grayscale > 0.35f)
                    {
                        tinte = Color.Lerp(tinte, c, perfil.fuerzaColor);
                        tinte.a = orig.a;
                        if (perfil.brilloColor > 0f && m.HasProperty("_EmissionColor"))
                        {
                            r.materials[i].EnableKeyword("_EMISSION");   // instancia propia: solo este fantasma brilla
                            mpb.SetColor("_EmissionColor", c * perfil.brilloColor);
                        }
                    }
                    mpb.SetColor("_BaseColor", tinte);
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        /// <summary>El Boocatcher lo llama cada frame que lo está aspirando.</summary>
        public void Succionar(Boocatcher captor, Transform boquilla, float fuerza)
        {
            if (EstadoActual == Estado.Capturado || EstadoActual == Estado.Escapado || Intocable) return;
            m_Captor = captor;
            m_Boquilla = boquilla;
            m_SuccionFrame = Mathf.Max(m_SuccionFrame, fuerza);
        }

        void Update()
        {
            if (EstadoActual == Estado.Capturado || EstadoActual == Estado.Escapado || perfil == null) return;
            float dt = Time.deltaTime;
            float s = m_SuccionFrame;
            m_SuccionFrame = 0f;

            if (s > 0f)
            {
                if (EstadoActual == Estado.Libre)
                {
                    EstadoActual = Estado.Atrapado;
                    TironesDesdeEnganche = 0;
                    CambiarFase(FaseTiron.Calma);
                    m_ProximoTiron = Random.Range(0.5f, 0.8f);   // el primer tirón llega pronto
                }
                m_SinSuccion = 0f;
                m_SinAtacar = 0f;
                float mult = Enojado ? 0f : Tirando ? 0.25f : Mareado ? 2f : 1f;
                float suelo = Mathf.Max(Mathf.Min(Resistencia01, k_SueloPasivo), TopeFase);
                Resistencia01 = Mathf.Max(suelo, Resistencia01 - s * mult * dt / Mathf.Max(0.1f, perfil.resistencia));
                // castigo del berrinche: recupera vida mientras te jala
                if (Enojado) Resistencia01 = Mathf.Min(1f, Resistencia01 + 2f * perfil.recuperacionPorSegundo * dt);
            }
            else if (EstadoActual == Estado.Atrapado)
            {
                m_SinSuccion += dt;
                if (m_SinSuccion > perfil.tiempoParaEscapar)
                {
                    // un jefe no se va: se suelta y sigue la pelea (fallar cuesta tiempo, no progreso)
                    if (EsJefe) SoltarCuerda(); else StartCoroutine(Escapar(false));
                    return;
                }
                // los jefes no se curan solos (solo si te dan, si fallas de copia o si pierdes un tirón)
                if (!EsJefe && !EsCopia) Resistencia01 = Mathf.Min(1f, Resistencia01 + perfil.recuperacionPorSegundo * dt);
            }
            else
            {
                m_SinAtacar += dt;
                if (m_SinAtacar > perfil.tiempoAburrido) { StartCoroutine(Escapar(false)); return; }
                if (!EsJefe && !EsCopia) Resistencia01 = Mathf.Min(1f, Resistencia01 + perfil.recuperacionPorSegundo * dt);
            }

            if (EstadoActual == Estado.Atrapado)
            {
                TiempoEnganchado += dt;
                ActualizarTiron(dt, s);
                TensionMaxima = Mathf.Max(TensionMaxima, Tension01);
                if (EstadoActual != Estado.Atrapado) return;   // capturado en el remate
                if (Tension01 >= 1f)
                {
                    if (EsJefe) { SoltarCuerda(); Curar(perfil.recuperaAlPerder); if (m_Captor) m_Captor.Golpeado(); }
                    else StartCoroutine(Escapar(true));
                    return;
                }
            }

            ActualizarExpresion();
            Mover(s, dt);
            ActualizarGlow(0f);
        }

        // ---------------------------------------------------------------- tirones

        void ActualizarTiron(float dt, float succion)
        {
            if (m_Boquilla == null) return;
            if (EsCopia)
            {
                // pillada cargando un ataque: revienta al momento y sin castigo (premio por leerla)
                if (CargandoAtaque > 0f) { Revelar(false); return; }
                // hace como que pelea un momento y se descubre
                Tension01 = Mathf.MoveTowards(Tension01, 0.4f, dt);
                m_TRevelar += dt;
                if (m_TRevelar >= 0.6f) Revelar(true);
                return;
            }
            m_TFase += dt;

            switch (m_Fase)
            {
                case FaseTiron.Calma:
                    Tension01 = Mathf.MoveTowards(Tension01, 0f, 0.15f * dt);
                    if (succion > 0f) Recoger(0.2f * succion * dt);
                    // con el brazo recogido no hay recorrido para tirar: espera a que lo estires (y luego un respiro)
                    if (m_Captor != null && m_Captor.BrazoRecogido)
                    {
                        m_TFase = Mathf.Min(m_TFase, m_ProximoTiron - 0.45f);
                        m_TRecogido += dt;
                        if (m_TRecogido >= tiempoParaEnojarse) { EmpezarBerrinche(); break; }
                    }
                    else m_TRecogido = 0f;
                    if (m_TFase >= m_ProximoTiron)
                    {
                        TironDeRemate = EnRemate;
                        m_NumTirones++;
                        TironEpico = !TironDeRemate && perfil.cadaCuantosEpico > 0 && m_NumTirones % perfil.cadaCuantosEpico == 0;
                        m_DirTiron = ElegirDireccion();
                        EsAmago = perfil.truco == TrucoJefe.Amagos && !TironDeRemate && !TironEpico && m_NumTirones > 1
                                  && Random.value < perfil.probabilidadAmago;
                        m_CayoEnAmago = false;
                        ProgresoContra = 0f;
                        m_MetrosJalados = 0f;
                        m_MetrosProximoClic = k_MetrosPorClic;
                        CambiarFase(FaseTiron.Aviso);
                        m_Captor?.AvisoTiron(this);
                        if (EsAmago) VozFalsa();
                        else if (m_Voz && (TironEpico || TironDeRemate)) m_Voz.Chillido(true);
                    }
                    break;

                case FaseTiron.Aviso:
                    // tira antes de tiempo: "¡ESPERA!"
                    if (m_Captor != null && m_Boquilla != null)
                    {
                        Vector3 ejeA = (transform.position - m_Boquilla.position).normalized;
                        if (Vector3.Dot(m_Captor.VelocidadMano, -ejeA) > 0.8f && Time.unscaledTime - TiempoTiroAntes > 1f)
                        {
                            TiempoTiroAntes = Time.unscaledTime;
                            if (EsAmago) { CaerEnAmago(); break; }
                            m_Captor.TiroAntes();
                        }
                    }
                    if (m_TFase >= DuracionAviso && EsAmago) { TerminarAmago(); break; }
                    if (m_TFase >= DuracionAviso)
                    {
                        CambiarFase(FaseTiron.Tirando);
                        m_VelVisual += m_DirTiron * (TironEpico ? 5.5f : 4f);   // sale disparado tras coger carrerilla
                    }
                    break;

                case FaseTiron.Tirando:
                {
                    float dur = Mathf.Max(0.1f, perfil.duracionTiron * (TironEpico ? 1.35f : 1f));
                    if (perfil.truco == TrucoJefe.Zigzag && perfil.quiebrosPorTiron > 0)
                    {
                        // quiebros a tiempos fijos: se ven venir y se notan en la mano
                        for (int q = 1; q <= perfil.quiebrosPorTiron; q++)
                        {
                            float tq = dur * q / (perfil.quiebrosPorTiron + 1f);
                            if (m_TFase - dt < tq && m_TFase >= tq) Quiebro();
                        }
                    }
                    else if (perfil.cambiosBruscos && Random.value < dt * 2.5f) m_DirTiron = ElegirDireccion();

                    // jalar hacia ti = mover la mano en sentido contrario a la línea boquilla → fantasma
                    Vector3 eje = transform.position - m_Boquilla.position;
                    eje = eje.sqrMagnitude > 0.0001f ? eje.normalized : m_DirTiron;
                    float necesario = perfil.distanciaParaGanar * (TironDeRemate ? perfil.multiplicadorRemate : TironEpico ? perfil.multiplicadorEpico : 1f);
                    float jalado = m_Captor != null ? Mathf.Max(0f, Vector3.Dot(m_Captor.VelocidadMano * Time.unscaledDeltaTime, -eje)) : 0f;
                    if (jalado > 0f)
                    {
                        m_MetrosJalados += jalado;
                        ProgresoContra = Mathf.Clamp01(m_MetrosJalados / Mathf.Max(0.02f, necesario));
                        m_Ancla -= eje * jalado * 1.5f;                         // se le ve retroceder mientras jalas
                        while (m_MetrosJalados >= m_MetrosProximoClic)
                        {
                            m_MetrosProximoClic += k_MetrosPorClic;
                            m_Captor?.ClicProgreso(this, ProgresoContra);
                        }
                    }
                    // mueve el arma con fuerza pero no hacia sí: "¡HACIA TI!"
                    if (m_Captor != null)
                    {
                        Vector3 vm = m_Captor.VelocidadMano;
                        float rapidez = vm.magnitude;
                        if (rapidez > 0.9f && Vector3.Dot(vm, -eje) < 0.35f * rapidez) m_TMal += dt; else m_TMal = 0f;
                        if (m_TMal > 0.15f && Time.unscaledTime - TiempoTiroMal > 1.2f) { TiempoTiroMal = Time.unscaledTime; m_Captor.TiroAntes(); }
                    }
                    if (ProgresoContra >= 1f) { GanarTiron(m_TFase <= perfil.ventanaPerfecto * (TironEpico ? 1.5f : 1f)); break; }

                    // tira fuerte al principio y se cansa; cuanto más le ganas, menos avanza
                    float resto = 1f - ProgresoContra;
                    float k = m_TFase / dur;
                    m_Ancla += m_DirTiron * (perfil.distanciaTiron * (TironEpico ? 1.4f : 1f) / dur) * Mathf.Lerp(1.6f, 0.4f, k) * resto * dt;
                    float subida = perfil.tensionPorTiron * (TironDeRemate ? 0.5f : 1f);
                    Tension01 += subida / dur * resto * dt;
                    if (TironDeRemate) Tension01 = Mathf.Min(Tension01, 0.9f);   // en el remate no se suelta
                    if (m_TFase >= dur) PerderTiron();
                    break;
                }

                case FaseTiron.Berrinche:
                {
                    // te jala: se aleja de la boquilla con la cuerda tensa
                    Vector3 ejeB = transform.position - m_Boquilla.position;
                    ejeB = ejeB.sqrMagnitude > 0.0001f ? ejeB.normalized : Vector3.forward;
                    m_Ancla += ejeB * velocidadBerrinche * dt;
                    Tension01 = Mathf.MoveTowards(Tension01, tensionMaxBerrinche, 0.4f * dt);
                    m_TDestelloEnojo -= dt;
                    if (m_TDestelloEnojo <= 0f) { m_TDestelloEnojo = 0.4f; Destello(k_GlowEnojo, 0.9f, 0.38f); }
                    m_TGrunido -= dt;
                    if (m_TGrunido <= 0f) { m_TGrunido = 1.3f; if (m_Voz) m_Voz.Grunido(); }
                    if (m_Captor == null || !m_Captor.BrazoRecogido) CalmarBerrinche();
                    break;
                }

                case FaseTiron.Mareado:
                    Tension01 = Mathf.MoveTowards(Tension01, 0f, 0.8f * dt);
                    if (succion > 0f) Recoger(0.35f * succion * dt);
                    if (m_TFase >= 1f) Calmar();
                    break;
            }
            LimitarAncla();
        }

        void CambiarFase(FaseTiron f) { m_Fase = f; m_TFase = 0f; }

        /// <summary>Distancia mínima a la boquilla contando el tamaño del fantasma (se mide al borde, no al centro).</summary>
        float DistanciaMinima => perfil.distanciaMinima + perfil.altura * 0.5f;

        float DuracionAviso => perfil.avisoTiron * (TironEpico ? 1.4f : 1f);

        /// <summary>Final del aviso (0-1): se encoge y se acerca un poco a ti antes de salir disparado.</summary>
        public float Carrerilla => Avisando ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, m_TFase / Mathf.Max(0.01f, DuracionAviso))) : 0f;

        void Calmar()
        {
            EsAmago = false;
            CambiarFase(FaseTiron.Calma);
            // agotado: vuelve a intentarlo enseguida
            m_ProximoTiron = EnRemate
                ? Random.Range(0.5f, 0.8f)
                : Random.Range(perfil.pausaEntreTirones.x, Mathf.Max(perfil.pausaEntreTirones.x, perfil.pausaEntreTirones.y));
        }

        // ---------------------------------------------------------------- trucos de jefe

        /// <summary>Boobert: el chillido del amago suena en otro sitio (y él mira hacia allí).</summary>
        void VozFalsa()
        {
            if (m_Eco == null)
            {
                var go = new GameObject("VozFalsa_" + name);
                m_Eco = go.AddComponent<SonidoFantasma>();
                m_Eco.volumen = m_Voz ? m_Voz.volumen * 1.4f : 0.25f;
            }
            if (m_Voz) m_Eco.tono = m_Voz.tono;
            Vector3 alJugador = m_Camara ? m_Camara.position - transform.position : Vector3.back;
            alJugador.y = 0f;
            Vector3 lado = alJugador.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, alJugador.normalized) : Vector3.right;
            m_Eco.transform.position = transform.position + lado * (Random.value < 0.5f ? -1.8f : 1.8f) + Vector3.up * 0.3f;
            m_Eco.Chillido(true);
        }

        /// <summary>Tiraste en un amago: se ríe de ti y recupera un poco.</summary>
        void CaerEnAmago()
        {
            if (m_CayoEnAmago) return;
            m_CayoEnAmago = true;
            Combo = 0;
            Resistencia01 = Mathf.Min(1f, Resistencia01 + perfil.castigoAmago);
            if (m_Gestos) m_Gestos.Burla();
            if (m_Anim) m_Anim.Impulso(4f);
            if (m_Voz) m_Voz.Risa();
            m_Captor?.CayoEnAmago(this);
            EsAmago = false;
            CambiarFase(FaseTiron.Calma);
            m_ProximoTiron = Random.Range(0.6f, 0.9f);
        }

        /// <summary>El amago acaba sin tirar: se ríe y el tirón de verdad llega enseguida.</summary>
        void TerminarAmago()
        {
            if (m_Gestos) m_Gestos.Burla();
            if (m_Anim) m_Anim.Golpe(0.15f);
            if (m_Voz) m_Voz.Risa();
            m_Captor?.AmagoAguantado(this);
            EsAmago = false;
            CambiarFase(FaseTiron.Calma);
            m_ProximoTiron = Random.Range(0.35f, 0.6f);
        }

        /// <summary>Boozy: cambia de lado de golpe a mitad del tirón.</summary>
        void Quiebro()
        {
            if (m_Boquilla == null) return;
            Vector3 eje = transform.position - m_Boquilla.position; eje.y = 0f;
            Vector3 lado = eje.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, eje.normalized) : Vector3.right;
            float l = Vector3.Dot(m_DirTiron, lado);
            if (Mathf.Abs(l) < 0.2f) l = Random.value < 0.5f ? -0.4f : 0.4f;
            m_DirTiron = (m_DirTiron - lado * l * 2f).normalized;   // espejo: al otro lado
            m_VelVisual += m_DirTiron * 3.5f;
            if (m_Anim) m_Anim.Impulso(3f);
            m_Captor?.Quiebro(this);
        }

        /// <summary>Suelta la cuerda y queda libre (los jefes lo usan para escaparse y hacer su truco).</summary>
        public void SoltarCuerda()
        {
            if (EstadoActual != Estado.Atrapado) return;
            m_Captor?.Soltar(this);
            EstadoActual = Estado.Libre;
            CambiarFase(FaseTiron.Calma);
            Tension01 = 0f;
            m_SinAtacar = 0f;
            m_Boquilla = null;
            m_Arrastre = 0f;
            EsAmago = false;
            Destello(GlowBase, 1.2f, 0.5f);
            if (m_Anim) { m_Anim.Golpe(-0.4f); m_Anim.Impulso(6f); }
            if (m_Voz) m_Voz.Risa();
        }

        // ---- ganchos para PeleaBooboo

        /// <summary>Convierte un fantasma recién creado en copia de Booboo (antes de su Start).</summary>
        public void PrepararCopia(PeleaBooboo jefe, Vector3 destino, float resistencia)
        {
            EsCopia = true;
            m_Jefe = jefe;
            m_DestinoInicial = destino;
            Resistencia01 = resistencia;
        }

        /// <summary>Lleva el fantasma a un punto. inmediato = sin muelle (para el barajado).</summary>
        public void MoverA(Vector3 punto, bool inmediato)
        {
            m_Ancla = punto;
            LimitarAncla();
            if (inmediato && m_VisualListo)
            {
                m_PosVisual = m_Ancla;
                m_VelVisual = Vector3.zero;
            }
        }

        /// <summary>El jefe se cura (te ha dado un ataque).</summary>
        public void Curar(float cantidad)
        {
            Resistencia01 = Mathf.Min(1f, Resistencia01 + cantidad);
            if (m_Gestos) m_Gestos.Burla();
            if (m_Voz) m_Voz.Risa();
        }

        /// <summary>Daño directo (le devolviste un ataque). No baja de un poco para que el final sea el remate.</summary>
        public void Danar(float cantidad)
        {
            Resistencia01 = Mathf.Max(Mathf.Max(0.02f, TopeFase), Resistencia01 - cantidad);
            Destello(k_GlowBien, 1f, 0.4f);
            if (m_Anim) m_Anim.Golpe(-0.4f);
            if (m_Gestos) m_Gestos.Dolor(true);
            if (m_Voz) m_Voz.Quejido();
        }

        /// <summary>Es el jefe de una pelea de jefe (no la copia).</summary>
        public bool EsJefe => UsarLimitesJefe && !EsCopia;

        /// <summary>Enciende el glow de un color (para los avisos del jefe).</summary>
        public void Brillar(Color color, float pico, float duracion) => Destello(color, pico, duracion);

        /// <summary>Vuelve a aparecer con un pop (tras teletransportarse).</summary>
        public void Pop()
        {
            if (m_Anim) m_Anim.Reaparecer();
            Destello(GlowBase, 1f, 0.4f);
        }

        /// <summary>Mientras dura la pelea de jefe no se aburre ni se va.</summary>
        public void NoAburrirse() => m_SinAtacar = 0f;

        /// <summary>Enganchaste una copia: la real recupera algo y pierdes el combo.</summary>
        public void CastigoCopia()
        {
            Resistencia01 = Mathf.Min(1f, Resistencia01 + perfil.castigoCopia);
            Combo = 0;
            if (m_Gestos) m_Gestos.Burla();
            if (m_Voz) m_Voz.Risa();
        }

        /// <summary>La copia enganchada se descubre: flor azul, risa y aviso al jefe.</summary>
        void Revelar(bool castigo)
        {
            if (Flor) Flor.Abrir(true);
            if (m_Voz) m_Voz.Risa();
            if (m_Gestos) m_Gestos.Burla();
            m_Captor?.CopiaFalsa(this);
            m_Jefe?.CopiaRevelada(this, castigo);
            Desvanecer();
        }

        /// <summary>Desaparece con un "puf" (copias de Booboo).</summary>
        public void Desvanecer()
        {
            if (EstadoActual == Estado.Escapado || EstadoActual == Estado.Capturado) return;
            EstadoActual = Estado.Escapado;
            Activos.Remove(this);
            if (isActiveAndEnabled) StartCoroutine(Puf());
            else Destroy(gameObject);
        }

        IEnumerator Puf()
        {
            Destello(GlowBase, 1.5f, 0.3f);
            if (m_Gestos) m_Gestos.Burla();
            yield return new WaitForSecondsRealtime(0.15f);   // que se vea la flor azul
            for (float t = 0; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.3f;
                transform.localScale = Vector3.one * m_EscalaBase * (k < 0.4f ? Mathf.Lerp(1f, 1.35f, k / 0.4f) : Mathf.Lerp(1.35f, 0f, (k - 0.4f) / 0.6f));
                ActualizarGlow(1.2f);
                yield return null;
            }
            Destroy(gameObject);
        }

        void EmpezarBerrinche()
        {
            CambiarFase(FaseTiron.Berrinche);
            m_TRecogido = 0f;
            m_TDestelloEnojo = 0f;
            m_TGrunido = 0f;
            if (m_Boquilla != null) m_VelVisual += (transform.position - m_Boquilla.position).normalized * 3f;   // tirón hacia atrás
            m_Captor?.EmpiezaBerrinche(this);
        }

        /// <summary>Estiraste el brazo: se le pasa el berrinche y el siguiente tirón llega enseguida.</summary>
        void CalmarBerrinche()
        {
            if (m_Anim) m_Anim.Golpe(-0.3f);
            if (m_Gestos) m_Gestos.Dolor(false);
            CambiarFase(FaseTiron.Calma);
            m_ProximoTiron = Random.Range(0.5f, 0.7f);
            m_TRecogido = 0f;
            Destello(GlowBase, 0.6f, 0.3f);
            m_Captor?.FinBerrinche(this);
        }

        void GanarTiron(bool perfecto)
        {
            TironesGanados++;
            TironesGanadosSesion++;
            TironesDesdeEnganche++;
            if (perfecto) { Perfectos++; Combo++; ComboMaximo = Mathf.Max(ComboMaximo, Combo); }
            Tension01 = 0f;
            bool remate = TironDeRemate;
            m_Captor?.TironGanado(this, perfecto, remate);
            if (remate) Destello(GlowBase, 1.4f, 0.6f);
            else if (TironEpico) Destello(k_GlowEpico, 1.4f, 0.6f);
            else if (perfecto) Destello(k_GlowPerfecto, 1f + 0.1f * Mathf.Min(Combo, 5), 0.5f);
            else Destello(k_GlowBien, 0.75f, 0.35f);

            if (m_Anim) m_Anim.Golpe(remate || TironEpico ? -0.55f : perfecto ? -0.45f : -0.35f);   // aplastado como gelatina
            if (m_Gestos) m_Gestos.Dolor(perfecto || TironEpico || remate);
            if (remate)
            {
                Resistencia01 = 0f;
                StartCoroutine(Absorber(true));
                return;
            }

            float dano = perfil.danoAlGanar * (TironEpico ? 2f : 1f) * (perfecto ? 1.5f : 1f) * (1f + 0.15f * Mathf.Max(0, Combo - 1));
            // un tirón normal nunca lo captura: como mucho lo deja agotado para el remate
            Resistencia01 = Mathf.Max(Mathf.Max(Mathf.Min(perfil.umbralRemate * 0.8f, Resistencia01), TopeFase), Resistencia01 - dano);
            Recoger(0.35f * Vector3.Distance(m_Ancla, m_Boquilla.position));   // sale despedido hacia la boquilla
            m_Arrastre = Mathf.Min(perfil.arrastreMaximo, m_Arrastre + 0.2f);
            m_Hinchar = -0.35f;                                                 // aplastado del golpe
            if (m_Boquilla != null) m_VelVisual += (m_Boquilla.position - transform.position).normalized * (TironEpico ? 8.5f : 6.5f);   // latigazo hacia ti
            if (m_Voz) m_Voz.Quejido();
            CambiarFase(FaseTiron.Mareado);
        }

        void PerderTiron()
        {
            TironesPerdidos++;
            TironesDesdeEnganche++;
            Combo = 0;
            Resistencia01 = Mathf.Min(1f, Resistencia01 + perfil.recuperaAlPerder * (TironDeRemate ? 0.5f : 1f) * (1f - ProgresoContra));
            m_Hinchar = 0.12f;
            if (m_Anim) m_Anim.Impulso(4.5f);   // se estira chulo: te ha ganado
            if (m_Gestos) m_Gestos.Burla();
            if (m_Voz) m_Voz.Risa();
            Calmar();
            m_Captor?.TironPerdido(this);
        }

        /// <summary>Acerca el ancla a la boquilla sin pegarla a ella.</summary>
        void Recoger(float metros)
        {
            if (m_Boquilla == null) return;
            Vector3 d = m_Boquilla.position - m_Ancla;
            float dist = d.magnitude;
            float max = Mathf.Max(0f, dist - DistanciaMinima);
            if (max > 0f) m_Ancla += d / dist * Mathf.Min(metros, max);
        }

        /// <summary>Sobre todo alejándose de la boquilla, con algo de lado para que se vea moverse.</summary>
        Vector3 ElegirDireccion()
        {
            Vector3 eje = transform.position - m_Boquilla.position;
            eje = eje.sqrMagnitude > 0.0001f ? eje.normalized : Vector3.forward;
            Vector3 lateral = Vector3.Cross(Vector3.up, eje);
            lateral = lateral.sqrMagnitude > 0.0001f ? lateral.normalized : Vector3.right;
            float lado = Random.value < perfil.aleatoriedad ? (Random.value < 0.5f ? -1f : 1f) : m_LadoFijo;
            if (perfil.cambiosBruscos) m_LadoFijo = -m_LadoFijo;
            float vertical = Random.Range(-0.2f, 0.35f) * perfil.aleatoriedad;
            return (eje * 0.85f + lateral * lado * (0.35f + 0.3f * perfil.aleatoriedad) + Vector3.up * vertical).normalized;
        }

        void LimitarAncla()
        {
            if ((UsarLimitesJefe && LimitesJefe != null ? LimitesJefe : LimitesZona) is Bounds b)
            {
                m_Ancla = b.ClosestPoint(m_Ancla);
                // en altura cuenta su tamaño, y arriba deja hueco para los textos ("!", "¡TIRA!")
                float medio = perfil != null ? perfil.altura * 0.5f : 0.35f;
                float bajo = b.min.y + medio, alto = Mathf.Max(bajo, b.max.y - medio - 0.35f);
                m_Ancla.y = Mathf.Clamp(m_Ancla.y, bajo, alto);
            }
            SacarDeObjetos();
            // nunca pegado a la boquilla (si te acercas con el arma, se aparta)
            if (m_Boquilla != null)
            {
                Vector3 d = m_Ancla - m_Boquilla.position;
                float dist = d.magnitude;
                if (dist < DistanciaMinima)
                    m_Ancla = m_Boquilla.position + (dist > 0.001f ? d / dist : m_Boquilla.forward) * DistanciaMinima;
            }
        }

        static readonly Collider[] s_Solapes = new Collider[8];

        /// <summary>Si el ancla ha quedado dentro de un mueble o pared, la lleva al hueco libre más cercano hacia el jugador.</summary>
        void SacarDeObjetos()
        {
            float r = (perfil != null ? perfil.altura * 0.5f : 0.35f) * 0.6f;
            if (!Bloqueado(m_Ancla, r)) return;
            Vector3 inicio = m_Ancla;
            Vector3 hacia = m_Camara ? m_Camara.position : inicio + Vector3.back;
            hacia.y = inicio.y;
            if (Bloqueado(hacia, r)) return;   // todo ocupado (p. ej. un volumen grande): mejor no tocar nada
            for (int k = 1; k <= 12; k++)
            {
                Vector3 p = Vector3.Lerp(inicio, hacia, k / 12f);
                if (!Bloqueado(p, r)) { m_Ancla = p; return; }
            }
            for (int k = 1; k <= 8; k++)
            {
                Vector3 p = inicio + Vector3.up * 0.1f * k;
                if (!Bloqueado(p, r)) { m_Ancla = p; return; }
            }
        }

        static bool Bloqueado(Vector3 p, float r)
        {
            int n = Physics.OverlapSphereNonAlloc(p, r, s_Solapes, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_Solapes[i];
                if (c == null || c is CharacterController || c.attachedRigidbody != null) continue;
                return true;
            }
            return false;
        }

        void ActualizarExpresion()
        {
            Expresion e;
            if (EstadoActual == Estado.Libre) e = Expresion.Chulo;
            else if (Mareado) e = Expresion.Mareado;
            else if (EnRemate) e = Expresion.Agotado;
            else if (Avisando || Tirando) e = Expresion.Esforzandose;
            else e = Resistencia01 < 0.6f ? Expresion.Asustado : Expresion.Chulo;
            if (e == ExpresionActual) return;
            ExpresionActual = e;
            AlCambiarExpresion?.Invoke(this, e);
        }

        // ---------------------------------------------------------------- aspecto

        void Mover(float succion, float dt)
        {
            float t = Time.time + m_FaseFlotar;
            Vector3 reposo = m_Ancla + new Vector3(Mathf.Sin(t * 0.7f) * 0.04f, Mathf.Sin(t * 1.6f) * 0.05f, Mathf.Cos(t * 0.9f) * 0.03f);
            // Boozy: zigzag de lado a lado (en diagonal, con quiebros secos) cuando no está tirando
            bool zigzag = perfil.truco == TrucoJefe.Zigzag && !UsarLimitesJefe && (EstadoActual == Estado.Libre || m_Fase == FaseTiron.Calma);
            m_Zigzag = Mathf.MoveTowards(m_Zigzag, zigzag ? 1f : 0f, dt * 2.5f);
            if (m_Zigzag > 0f && m_Camara != null)
            {
                Vector3 alJugador = m_Camara.position - m_Ancla; alJugador.y = 0f;
                Vector3 lado = alJugador.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, alJugador.normalized) : Vector3.right;
                float x = Mathf.PingPong(t * perfil.frecuenciaZigzag, 1f) * 2f - 1f;               // diente de sierra ida y vuelta
                float y = Mathf.Abs(Mathf.PingPong(t * perfil.frecuenciaZigzag * 2f, 1f) - 0.5f);  // sube y baja en cada tramo
                reposo += (lado * x * perfil.amplitudZigzag + Vector3.up * (y - 0.25f) * 0.25f) * m_Zigzag;
            }

            float vencido = 1f - Resistencia01;
            float objetivoArrastre = succion > 0f ? Mathf.Lerp(0.03f, perfil.arrastreMaximo, vencido) * (Tirando ? 0.3f : 1f) : 0f;
            float objetivoEstirar = succion > 0f ? Mathf.Lerp(0.2f, 0.7f, vencido) * Mathf.Lerp(0.6f, 1f, succion) : 0f;
            if (Tirando) objetivoEstirar *= 0.5f;
            float k = 1f - Mathf.Exp(-6f * dt);
            m_Arrastre = Mathf.Lerp(m_Arrastre, objetivoArrastre, k);
            m_Estiramiento = Mathf.Lerp(m_Estiramiento, objetivoEstirar, k);

            Vector3 objetivo = reposo;
            if (m_Boquilla != null)
            {
                objetivo = Vector3.Lerp(reposo, m_Boquilla.position, m_Arrastre);
                // carrerilla: antes de tirar se acerca un poco a ti
                float carrerilla = Carrerilla;
                if (carrerilla > 0f) objetivo += (m_Boquilla.position - objetivo).normalized * (TironEpico ? 0.5f : 0.35f) * carrerilla;
            }

            // muelle poco amortiguado: llega, se pasa un poco y vuelve
            if (!m_VisualListo) { m_PosVisual = objetivo; m_VelVisual = Vector3.zero; m_VisualListo = true; }
            const float w = 11f, amort = 0.26f;
            Vector3 acel = (objetivo - m_PosVisual) * (w * w) - m_VelVisual * (2f * amort * w);
            m_VelVisual += acel * dt;
            m_PosVisual += m_VelVisual * dt;
            Vector3 pos = m_PosVisual;
            if (m_Boquilla != null)
            {
                // lo que se ve tampoco se pega (el latigazo puede pasarse un poco más)
                float minVisual = DistanciaMinima * 0.7f;
                Vector3 d = pos - m_Boquilla.position;
                if (d.magnitude < minVisual && d.sqrMagnitude > 0.000001f)
                {
                    pos = m_PosVisual = m_Boquilla.position + d.normalized * minVisual;
                    m_VelVisual = Vector3.Reflect(m_VelVisual, d.normalized) * 0.4f;   // rebota
                }
            }
            if (succion > 0f || Avisando || Tirando)
            {
                float sac = perfil.sacudida * Mathf.Lerp(0.5f, 1f, vencido) * (Avisando ? 2.5f : Tirando ? 1.8f : 1f);
                pos += new Vector3(Mathf.PerlinNoise(t * 9f, 0f) - 0.5f, Mathf.PerlinNoise(0f, t * 9f) - 0.5f, Mathf.PerlinNoise(t * 9f, t * 9f) - 0.5f) * 2f * sac;
            }
            transform.position = pos;

            // aviso: se hincha; al tirar se inclina; al ganarle queda aplastado
            // aviso: primero se hincha y al final se encoge (carrerilla) para salir disparado
            m_Hinchar = Mathf.Lerp(m_Hinchar, Avisando ? Mathf.Lerp(0.12f, -0.1f, Carrerilla) : 0f, 1f - Mathf.Exp(-18f * dt));
            m_Inclinar = Mathf.Lerp(m_Inclinar, Tirando ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));
            transform.localScale = Vector3.one * m_EscalaBase * (1f + m_Hinchar) * (Oculto ? 0.0001f : 1f);
            Orientar();
        }

        void Orientar()
        {
            Quaternion mirar = Quaternion.identity;
            if (m_Camara != null)
            {
                Vector3 h = m_Camara.position - transform.position; h.y = 0f;
                if (h.sqrMagnitude > 0.0001f) mirar = Quaternion.LookRotation(h);
            }
            if (m_Inclinar > 0.01f)
            {
                Vector3 eje = Vector3.Cross(Vector3.up, m_DirTiron);
                if (eje.sqrMagnitude > 0.0001f) mirar = Quaternion.AngleAxis(30f * m_Inclinar, eje.normalized) * mirar;
            }
            if (Mareado) mirar = Quaternion.AngleAxis(Mathf.Sin(Time.time * 9f) * 14f, mirar * Vector3.forward) * mirar;   // se bambolea
            mirar *= Quaternion.Euler(0f, giroModelo, 0f);

            if (estirador != null)
            {
                Vector3 haciaBoquilla = m_Boquilla != null ? m_Boquilla.position - transform.position : Vector3.forward;
                if (haciaBoquilla.sqrMagnitude > 0.0001f) estirador.rotation = Quaternion.LookRotation(haciaBoquilla);
                float e = m_Estiramiento;
                float ancho = 1f / Mathf.Sqrt(1f + e);
                estirador.localScale = new Vector3(ancho, ancho, 1f + e);
            }
            if (orientacion != null) orientacion.rotation = mirar;
        }

        // ---------------------------------------------------------------- final

        IEnumerator Absorber(bool remate)
        {
            EstadoActual = Estado.Capturado;
            Activos.Remove(this);
            m_Captor?.FantasmaCapturado(this, remate);
            Vector3 p0 = transform.position;
            float e0 = m_Estiramiento;
            float dur = remate ? 0.4f : 0.3f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                float k2 = k * k;
                Vector3 destino = m_Boquilla != null ? m_Boquilla.position : p0;
                transform.position = Vector3.Lerp(p0, destino, k2);
                transform.localScale = Vector3.one * m_EscalaBase * Mathf.Lerp(1f, 0.05f, k2);
                m_Estiramiento = Mathf.Lerp(e0, 3f, k);
                ActualizarGlow(1.5f * k);
                Orientar();
                yield return null;
            }
            AlCapturar?.Invoke(this);
            if (!EsCopia) PanelResultado.Mostrar(this, true, m_Captor);
            Destroy(gameObject);
        }

        IEnumerator Escapar(bool cuerdaRota)
        {
            EstadoActual = Estado.Escapado;
            CuerdaRota = cuerdaRota;
            Activos.Remove(this);
            m_Captor?.FantasmaEscapado(this, cuerdaRota);
            if (m_Anim) { m_Anim.Golpe(-0.3f); m_Anim.Impulso(7f); }   // se agacha y sale disparado hacia arriba
            Vector3 p0 = transform.position;
            Vector3 fuera = m_Camara ? (p0 - m_Camara.position) : Vector3.forward;
            fuera.y = 0f;
            if (fuera.sqrMagnitude < 0.0001f) fuera = Vector3.forward;
            Vector3 lejos = p0 + Vector3.up * 0.6f + (cuerdaRota ? m_DirTiron * 1.2f : fuera.normalized * 0.8f);
            m_Boquilla = null;
            float dur = cuerdaRota ? 0.7f : 0.5f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / dur);
                transform.position = Vector3.Lerp(p0, lejos, k);
                transform.localScale = Vector3.one * m_EscalaBase * Mathf.Lerp(1f, 0.01f, k * k);
                m_Estiramiento = Mathf.Lerp(m_Estiramiento, 0f, k);
                Orientar();
                yield return null;
            }
            AlEscapar?.Invoke(this);
            if (!EsCopia && TiempoEnganchado > 0f) PanelResultado.Mostrar(this, false, m_Captor);
            Destroy(gameObject);
        }
    }
}
