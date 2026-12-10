using System.Collections;
using System.Collections.Generic;
using PickABoo.Jugador;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Captura
{
    /// <summary>
    /// La aspiradora caza-fantasmas. Se coge con cualquier mano; el gatillo de esa mano (analógico) aspira.
    ///
    /// - Sin fantasma enganchado: un cono tenue muestra a dónde apunta; el primer fantasma que entra en él queda enganchado.
    /// - Con fantasma enganchado: una cuerda de succión los une, salen partículas del fantasma hacia la boquilla,
    ///   y sus tirones inclinan la aspiradora (hay que tirar en sentido contrario para ganarlos).
    /// - Peso: todas las piezas cuelgan de un pivote en la empuñadura que sigue a la mano con algo de inercia,
    ///   retrocede al arrancar el motor y tiembla con él. El motor tarda un poco en coger fuerza.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Boocatcher : MonoBehaviour
    {
        [Header("Succión")]
        [Tooltip("Punta de la boquilla; su eje Z es la dirección en la que aspira")]
        public Transform boquilla;
        [Tooltip("Distancia máxima a la que engancha un fantasma (m)")]
        public float alcance = 3.5f;
        [Tooltip("Medio ángulo del cono para enganchar (grados)")]
        [Range(5, 45)] public float anguloCono = 18f;
        [Tooltip("Con el fantasma enganchado, desviación máxima de la boquilla que aún aspira (grados)")]
        [Range(20, 90)] public float anguloMaxEnganchado = 70f;
        [Tooltip("Por debajo de este valor el gatillo no aspira")]
        [Range(0, 0.5f)] public float zonaMuerta = 0.08f;
        [Tooltip("Capas que tapan la succión (paredes, muebles)")]
        public LayerMask obstaculos = 1;
        [Tooltip("Segundos que tarda el motor en coger toda su fuerza / en pararse")]
        public float arranqueMotor = 0.3f, paradaMotor = 0.15f;

        [Header("Peso")]
        [Tooltip("Escala de las piezas: más grande se lee como más pesado")]
        public float escalaVisual = 1.35f;
        [Tooltip("Rapidez con la que sigue el giro de la mano (más bajo = más pesado). En reposo / aspirando")]
        public float rigidezReposo = 22f, rigidezAspirando = 9f;
        [Tooltip("Retraso máximo respecto a la mano (grados)")]
        public float inerciaMaxima = 12f;
        [Tooltip("Cabeceo hacia arriba al arrancar el motor (grados)")]
        public float retroceso = 5f;
        [Tooltip("Lo máximo que el fantasma puede inclinar el arma al tirar (grados), sea cual sea el fantasma")]
        public float inclinacionMaxima = 15f;
        [Tooltip("Temblor del aparato con el motor a tope (grados)")]
        public float temblorMotor = 0.7f;

        [Header("Aspecto")]
        public Transform cono;                  // malla del cono: punta en el origen, base en z=1 con radio 1
        public Renderer conoRenderer;
        [ColorUsage(true, true)] public Color colorCono = new Color(0.75f, 0.95f, 1f, 0.12f);
        [Tooltip("Enseña la zona de succión como un torbellino de anillos en espiral (en vez del cono) y una mira sobre lo que vas a aspirar")]
        public bool usarTorbellino = true;
        [ColorUsage(true, true)] public Color colorMiraFantasma = new Color(0.5f, 1f, 0.95f, 1f);
        [ColorUsage(true, true)] public Color colorMiraAtaque = new Color(1f, 0.4f, 0.75f, 1f);
        public Transform barraRelleno;          // se escala en X con la resistencia del fantasma
        public float anchoBarra = 0.066f;
        public Transform deposito;              // da un salto al capturar
        public Renderer depositoRenderer;
        [ColorUsage(true, true)] public Color colorCaptura = new Color(1f, 0.74f, 0.35f, 1f);
        [Tooltip("Material de la cuerda y de las partículas (Chispas_Ectoplasma del menú)")]
        public Material materialCuerda;
        [ColorUsage(true, true)] public Color colorCuerda = new Color(0.55f, 1f, 0.9f, 0.9f);
        [ColorUsage(true, true)] public Color colorCuerdaTensa = new Color(1f, 0.25f, 0.2f, 1f);
        [ColorUsage(true, true)] public Color colorCuerdaRemate = new Color(1f, 0.8f, 0.25f, 1f);
        [Tooltip("Fuente de los textos (¡PERFECTO!, combo, ¡TIRA!)")]
        public TMP_FontAsset fuente;

        [Header("Golpe al ganar")]
        [Tooltip("Congelado al ganar un tirón (s, tiempo real). 0 = sin congelado")]
        public float congelado = 0.07f;
        [Tooltip("Cámara lenta al capturar en el remate (s, tiempo real) y su velocidad")]
        public float camaraLenta = 0.5f;
        [Range(0.05f, 1f)] public float velocidadCamaraLenta = 0.3f;

        [Header("Vibración")]
        [Range(0, 1)] public float vibracionMotor = 0.12f;      // zumbido base mientras aspiras
        [Range(0, 1)] public float vibracionTension = 0.35f;    // se suma según la tensión
        [Range(0, 1)] public float vibracionTiron = 0.75f;      // mientras el fantasma tira
        [Range(0, 1)] public float vibracionGanar = 1f;
        [Range(0, 1)] public float vibracionClic = 0.55f;     // cada clic de carraca al jalar
        [Range(0, 1)] public float vibracionCaptura = 1f;

        [Header("Al soltarla")]
        public bool volverAlSoltar = true;
        public float duracionVuelta = 0.6f;

        public int Capturados { get; private set; }
        /// <summary>Velocidad de la mano que la sostiene (m/s), suavizada.</summary>
        public Vector3 VelocidadMano { get; private set; }
        /// <summary>Cuánto está estirado el brazo hacia el fantasma enganchado (m, desde la cabeza).</summary>
        public float Alcance { get; private set; } = 1f;
        /// <summary>El arma está pegada al cuerpo: no queda recorrido para tirar.</summary>
        public bool BrazoRecogido { get; private set; }

        [Header("Ayudas para entenderlo")]
        [Tooltip("Por debajo de esta distancia cabeza→arma (hacia el fantasma) el brazo cuenta como recogido")]
        public float alcanceMinimo = 0.3f;
        float m_TVibrarEstira, m_TTiroAntes = -10f;
        float m_Fuerza = 1f;   // baja en el berrinche: el arma pierde fuerza
        float m_TCalambre, m_TemblorExtra;
        static readonly Color k_AmarilloRayo = new Color(1f, 0.9f, 0.25f);
        /// <summary>Cargas de rayo robadas a Boozy (aspirando sus bolas eléctricas).</summary>
        public int CargaRayo { get; private set; }
        float m_BloqueoBusqueda;   // tras dividirse Booboo, un momento sin enganchar nada
        GuiaTiron m_Guia;
        /// <summary>Potencia real del motor (0-1).</summary>
        public float Motor01 => m_Motor;

        XRGrabInteractable m_Agarre;
        IXRSelectInteractor m_Mano;
        InputAction m_Gatillo;
        Vector3 m_PosReposo;
        Quaternion m_RotReposo;
        MaterialPropertyBlock m_Mpb;
        Vector3 m_EscalaDeposito;
        Color m_ColorDeposito;
        Coroutine m_Vuelta, m_Salto;

        FantasmaCapturable m_Enganchado;
        float m_Motor, m_Visibilidad, m_Barra = 1f;
        bool m_MotorEncendido;

        // peso
        Transform m_Pivote;
        Vector3 m_PosPivote;
        Quaternion m_RotSuave;
        float m_ArrastreArma, m_Retroceso;
        Vector3 m_PosManoAnterior;
        bool m_HayPosAnterior;

        // efectos
        LineRenderer m_Cuerda, m_Nucleo;
        Material m_MatCuerda, m_MatNucleo;
        float m_Flujo;
        BrilloBoocatcher m_Brillo;
        const int k_PuntosCuerda = 28;
        readonly Vector3[] m_PuntosCuerda = new Vector3[k_PuntosCuerda];
        readonly Vector3[] m_Cuerdasim = new Vector3[k_PuntosCuerda];      // simulación (sin la ondulación)
        readonly Vector3[] m_CuerdaPrev = new Vector3[k_PuntosCuerda];
        bool m_CuerdaLista;
        float m_HolguraExtra;
        float m_Golpecito;
        ParticleSystem m_Particulas;
        TorbellinoSuccion m_Torbellino;
        float m_AcumMotas;
        ParticleSystem.Particle[] m_BufferParticulas;
        float m_AcumEmision;
        SonidoMotor m_Sonido;
        TextMeshPro m_TextoCombo;
        int m_ComboMostrado;
        float m_SaltoCombo;
        Coroutine m_Tiempo;
        float m_DestelloCuerda;

        /// <summary>El Boocatcher de la escena (para los ataques de los jefes).</summary>
        public static Boocatcher Activo { get; private set; }

        void Awake()
        {
            Activo = this;
            m_Agarre = GetComponent<XRGrabInteractable>();
            m_Agarre.selectEntered.AddListener(AlCoger);
            m_Agarre.selectExited.AddListener(AlSoltar);
            m_PosReposo = transform.position;
            m_RotReposo = transform.rotation;
            m_RotSuave = transform.rotation;
            m_Mpb = new MaterialPropertyBlock();
            if (deposito) m_EscalaDeposito = deposito.localScale;
            if (depositoRenderer && depositoRenderer.sharedMaterial && depositoRenderer.sharedMaterial.HasProperty("_BaseColor"))
                m_ColorDeposito = depositoRenderer.sharedMaterial.GetColor("_BaseColor");

            if (fuente) TextoFlotante.Fuente = fuente;
            IndicadoresFantasma.MaterialBrillo = materialCuerda;
            CrearPivote();
            CrearTextoCombo();
            CrearCuerda();
            CrearParticulas();
            CrearSonido();
            m_Brillo = gameObject.AddComponent<BrilloBoocatcher>();
            m_Brillo.boquilla = boquilla;
            m_Brillo.deposito = deposito;
            m_Brillo.materialBase = materialCuerda;
            m_Brillo.colorBrillo = colorCuerda;
            m_Brillo.Iniciar();
            AjustarCono();
            if (usarTorbellino && materialCuerda) m_Torbellino = TorbellinoSuccion.Crear(boquilla, materialCuerda, colorCuerda);
            PintarCono(0f);
            PintarBarra(1f);
        }

        void OnDestroy()
        {
            SoltarGatillo();
            if (m_Torbellino) Destroy(m_Torbellino.gameObject);
            if (m_MatCuerda) Destroy(m_MatCuerda);
            if (m_MatNucleo) Destroy(m_MatNucleo);
        }

        void OnDisable()
        {
            if (m_Tiempo != null) { StopCoroutine(m_Tiempo); m_Tiempo = null; }
            Time.timeScale = 1f;
        }

        // ---------------------------------------------------------------- coger y soltar

        void AlCoger(SelectEnterEventArgs a)
        {
            m_Mano = a.interactorObject;
            if (m_Vuelta != null) { StopCoroutine(m_Vuelta); m_Vuelta = null; }
            var t = m_Mano.transform;
            var mano = t.GetComponentInParent<ManoMando>();
            bool derecha = mano != null ? mano.derecha : !t.name.ToLowerInvariant().Contains("left");
            SoltarGatillo();
            m_Gatillo = new InputAction("GatilloBoocatcher", InputActionType.Value,
                "<XRController>{" + (derecha ? "RightHand" : "LeftHand") + "}/{Trigger}");
            m_Gatillo.Enable();
            m_RotSuave = transform.rotation;
            m_HayPosAnterior = false;
            VibracionMando.Pulso(m_Mano, 0.35f, 0.06f);
        }

        void AlSoltar(SelectExitEventArgs a)
        {
            if (a.interactorObject != m_Mano) return;
            m_Mano = null;
            SoltarGatillo();
            if (volverAlSoltar) m_Vuelta = StartCoroutine(Volver());
        }

        void SoltarGatillo()
        {
            if (m_Gatillo == null) return;
            m_Gatillo.Disable();
            m_Gatillo.Dispose();
            m_Gatillo = null;
        }

        // ---------------------------------------------------------------- cada frame

        void Update()
        {
            float dt = Time.deltaTime;
            MedirMano(Time.unscaledDeltaTime);

            float gatillo = m_Gatillo != null ? m_Gatillo.ReadValue<float>() : 0f;
            float pedido = gatillo < zonaMuerta ? 0f : Mathf.InverseLerp(zonaMuerta, 1f, gatillo);
            if (m_TCalambre > 0f) { m_TCalambre -= Time.unscaledDeltaTime; pedido = 0f; }   // calambre: el arma se apaga
            // el motor tarda en coger fuerza y se para antes
            m_Motor = Mathf.MoveTowards(m_Motor, pedido, dt / Mathf.Max(0.01f, pedido > m_Motor ? arranqueMotor : paradaMotor));
            if (!m_MotorEncendido && m_Motor > 0.05f) { m_MotorEncendido = true; m_Retroceso = 1f; VibracionMando.Pulso(m_Mano, 0.4f, 0.07f); }
            else if (m_MotorEncendido && m_Motor < 0.02f) m_MotorEncendido = false;

            if (m_Enganchado != null && m_Enganchado.EstadoActual != FantasmaCapturable.Estado.Libre
                                     && m_Enganchado.EstadoActual != FantasmaCapturable.Estado.Atrapado) m_Enganchado = null;
            MedirAlcance();
            m_BloqueoBusqueda -= Time.unscaledDeltaTime;

            FantasmaCapturable objetivo = null;
            float centrado = 0f;
            if (m_Motor > 0.02f && boquilla != null)
            {
                if (m_Enganchado != null)
                {
                    float ang = Vector3.Angle(boquilla.forward, m_Enganchado.transform.position - boquilla.position);
                    if (ang < anguloMaxEnganchado) { objetivo = m_Enganchado; centrado = 1f - ang / anguloMaxEnganchado; }
                }
                else if (m_BloqueoBusqueda <= 0f) objetivo = Buscar(out centrado);
            }

            if (objetivo != null)
            {
                objetivo.Succionar(this, boquilla, m_Motor * Mathf.Lerp(0.35f, 1f, centrado));
                m_Enganchado = objetivo;
            }

            // vibración
            if (m_Enganchado != null && m_Motor > 0.02f)
            {
                var f = m_Enganchado;
                float amp = m_Motor * vibracionMotor + f.Tension01 * vibracionTension + (1f - f.Resistencia01) * 0.15f;
                if (f.Tirando)
                {
                    amp = Mathf.Max(amp, vibracionTiron * (1f - f.ProgresoContra * 0.6f) * (0.6f + 0.4f * Mathf.PerlinNoise(Time.time * 20f, 0.3f)));
                    // cuanto más rápido tiras hacia ti, más fuerte: notas que estás haciendo fuerza
                    Vector3 eje = (f.transform.position - boquilla.position).normalized;
                    float fuerza = Mathf.Clamp01(Vector3.Dot(VelocidadMano, -eje) / 1.5f);
                    amp = Mathf.Max(amp, Mathf.Lerp(0.3f, 1f, fuerza) * fuerza);
                }
                VibracionMando.Continuo(m_Mano, amp);
            }
            else if (m_Motor > 0.02f) VibracionMando.Continuo(m_Mano, m_Motor * vibracionMotor);
            if (m_TemblorExtra > 0f)
            {
                VibracionMando.Continuo(m_Mano, Mathf.Max(m_TemblorExtra, m_Motor * vibracionMotor));
                m_TemblorExtra = 0f;
            }
            // berrinche: el fantasma te jala a tirones y el arma pierde fuerza
            bool enojado = m_Enganchado != null && m_Enganchado.Enojado;
            float fuerzaObjetivo = enojado ? 0.4f + 0.25f * Mathf.PerlinNoise(Time.unscaledTime * 9f, 0.7f) : 1f;
            m_Fuerza = Mathf.Lerp(m_Fuerza, fuerzaObjetivo, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            if (enojado)
            {
                m_TVibrarEstira -= Time.unscaledDeltaTime;
                if (m_TVibrarEstira <= 0f)
                {
                    m_TVibrarEstira = 0.35f;
                    VibracionMando.Pulso(m_Mano, 0.7f, 0.08f);
                    ImpulsoCuerda(Vector3.up, 0.8f);
                    if (m_Sonido) m_Sonido.Tic(0f);   // el motor tose
                }
            }
            // esperando a que estires el brazo: toques suaves
            else if (m_Enganchado != null && m_Enganchado.EsperandoBrazo)
            {
                m_TVibrarEstira -= Time.unscaledDeltaTime;
                if (m_TVibrarEstira <= 0f) { m_TVibrarEstira = 0.8f; VibracionMando.Pulso(m_Mano, 0.2f, 0.05f); }
            }
            else m_TVibrarEstira = 0.4f;

            // aspecto
            m_Barra = m_Enganchado != null ? m_Enganchado.Resistencia01 : Mathf.MoveTowards(m_Barra, 1f, dt * 2f);
            m_Visibilidad = Mathf.Lerp(m_Visibilidad, m_Enganchado == null ? m_Motor : 0f, 1f - Mathf.Exp(-12f * dt));
            PintarCono(m_Visibilidad);
            ActualizarMira();
            PintarBarra(m_Barra);
            ActualizarCuerda();
            if (m_Guia == null) m_Guia = new GuiaTiron(transform, materialCuerda);
            m_Guia.Actualizar(m_Enganchado != null && m_Cuerda != null && m_Cuerda.enabled ? m_Enganchado : null, m_PuntosCuerda);
            ActualizarParticulas(dt);
            ActualizarCombo();
            if (m_Brillo) m_Brillo.Actualizar(m_Motor * m_Fuerza);
            if (m_Sonido)
            {
                m_Sonido.Motor = m_Motor * m_Fuerza;
                m_Sonido.Remate = m_Enganchado != null && m_Enganchado.EnRemate ? 1f : 0f;
                m_Sonido.Tension = m_Enganchado != null ? Mathf.Max(m_Enganchado.Tension01, m_Enganchado.Tirando ? 0.5f * (1f - m_Enganchado.ProgresoContra) : 0f) : 0f;
            }
        }

        void LateUpdate() => ActualizarPeso(Time.deltaTime);

        /// <summary>Distancia horizontal cabeza→arma en dirección al fantasma enganchado, con histéresis.</summary>
        void MedirAlcance()
        {
            var cam = Camera.main;
            if (m_Enganchado == null || m_Mano == null || cam == null) { BrazoRecogido = false; Alcance = 1f; return; }
            Vector3 cabeza = cam.transform.position;
            Vector3 haciaFantasma = m_Enganchado.transform.position - cabeza; haciaFantasma.y = 0f;
            if (haciaFantasma.sqrMagnitude < 0.0001f) return;
            Vector3 arma = transform.position - cabeza; arma.y = 0f;
            Alcance = Vector3.Dot(arma, haciaFantasma.normalized);
            if (BrazoRecogido) BrazoRecogido = Alcance < alcanceMinimo + 0.08f;
            else BrazoRecogido = Alcance < alcanceMinimo;
        }

        /// <summary>El fantasma se enoja y empieza a jalarte.</summary>
        public void EmpiezaBerrinche(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.8f, 0.15f);
            m_TVibrarEstira = 0.35f;
            ImpulsoCuerda(Vector3.up, 2f);
        }

        /// <summary>Estiraste el brazo: el arma recupera la fuerza.</summary>
        public void FinBerrinche(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.5f, 0.05f);
            m_DestelloCuerda = 1f;
            if (m_Sonido) m_Sonido.Recompensa(2, 0);   // campanita: ¡eso es!
        }

        // ---------------------------------------------------------------- trucos de jefe

        /// <summary>Suelta el fantasma enganchado (Booboo al dividirse) y no engancha nada durante un momento.</summary>
        public void Soltar(FantasmaCapturable f)
        {
            if (m_Enganchado == f) m_Enganchado = null;
            m_BloqueoBusqueda = 0.7f;
            VibracionMando.Pulso(m_Mano, 0.6f, 0.1f);
            if (m_Sonido) m_Sonido.Rotura();
        }

        /// <summary>La copia de Booboo que enganchaste se ha descubierto: se suelta y no engancha otra al momento.</summary>
        public void CopiaFalsa(FantasmaCapturable copia)
        {
            if (m_Enganchado == copia) m_Enganchado = null;
            m_BloqueoBusqueda = 0.8f;
            StartCoroutine(DobleToqueFlojo());
            if (m_Sonido) m_Sonido.Pop(false);
        }

        /// <summary>Enganchaste a la Booboo real.</summary>
        public void Encontrado(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.6f, 0.1f);
            m_DestelloCuerda = 1f;
            if (m_Sonido) m_Sonido.Recompensa(3, 0);
        }

        /// <summary>Tiraste en un amago de Boobert.</summary>
        public void CayoEnAmago(FantasmaCapturable f)
        {
            StartCoroutine(DobleToqueFlojo());
        }

        /// <summary>Aguantaste el amago sin tirar.</summary>
        public void AmagoAguantado(FantasmaCapturable f) { }

        /// <summary>Boozy cambia de lado a mitad del tirón: sacudida en la mano y en la cuerda.</summary>
        public void Quiebro(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.65f, 0.06f);
            ImpulsoCuerda(f.DireccionTiron, 4f);
            if (m_Sonido) m_Sonido.Tic(0.9f);
        }

        /// <summary>El punto está dentro del cono de succión con el motor encendido (para aspirar ataques).</summary>
        public bool EnCono(Vector3 punto, float radio = 0.1f, float gradosExtra = 0f)
        {
            if (m_Motor < 0.05f || boquilla == null) return false;
            Vector3 d = punto - boquilla.position;
            float dist = d.magnitude;
            if (dist > alcance || dist < 0.01f) return false;
            float margen = Mathf.Rad2Deg * Mathf.Atan2(radio, dist);
            return Vector3.Angle(boquilla.forward, d) <= anguloCono + margen + gradosExtra;
        }

        /// <summary>Calambre del escudo eléctrico: sacudida, chispas y el arma se apaga un momento.</summary>
        public void Calambre()
        {
            if (m_TCalambre > 0f) return;
            m_TCalambre = 0.7f;
            m_Motor = 0f;
            m_Retroceso = 1f;
            VibracionMando.Pulso(m_Mano, 1f, 0.25f);
            if (m_Sonido) m_Sonido.Clac();
            if (m_Brillo) m_Brillo.Destello(k_AmarilloRayo, 1.3f, false);
            if (m_Particulas && boquilla) for (int i = 0; i < 18; i++) EmitirEn(boquilla.position, 0.04f, 2.5f);
        }

        /// <summary>Vibración extra este frame (ej. Boozy cargando una embestida).</summary>
        public void Temblor(float amp) => m_TemblorExtra = Mathf.Max(m_TemblorExtra, amp);

        /// <summary>¡Atrapado al vuelo!: congelado, cámara lenta, golpe fuerte y campana.</summary>
        public void AlVuelo()
        {
            VibracionMando.Pulso(m_Mano, 1f, 0.35f);
            m_DestelloCuerda = 1f;
            m_Retroceso = 1f;
            if (m_Sonido) { m_Sonido.Pop(true); m_Sonido.Recompensa(4, 3); }
            if (m_Brillo) m_Brillo.Destello(k_AmarilloRayo, 1.6f, true);
            StartCoroutine(CongelarYLenta());
        }

        IEnumerator CongelarYLenta()
        {
            CambiarTiempo(0.02f, 0.09f);
            yield return new WaitForSecondsRealtime(0.1f);
            CambiarTiempo(0.35f, 0.6f);
        }

        /// <summary>Suma una carga de rayo (máx 'max'). Devuelve si ha cabido.</summary>
        public bool CargarRayo(int max)
        {
            if (CargaRayo >= max) return false;
            CargaRayo++;
            if (m_Brillo) { m_Brillo.FijarCargas(CargaRayo, k_AmarilloRayo); m_Brillo.Destello(k_AmarilloRayo, 0.8f + 0.3f * CargaRayo, CargaRayo >= max); }
            if (m_Sonido) m_Sonido.Recompensa(Mathf.Clamp(CargaRayo + 1, 2, 4), CargaRayo);
            VibracionMando.Pulso(m_Mano, 0.4f + 0.2f * CargaRayo, 0.08f);
            return true;
        }

        public bool RayoLleno(int max) => CargaRayo >= max;

        /// <summary>Quita las cargas sin efectos (se acabó la pelea).</summary>
        public void GastarRayoSinEfecto()
        {
            CargaRayo = 0;
            if (m_Brillo) m_Brillo.FijarCargas(0, k_AmarilloRayo);
        }

        /// <summary>Suelta toda la carga por la cuerda (descarga sobre Boozy).</summary>
        public void GastarRayo()
        {
            CargaRayo = 0;
            if (m_Brillo) { m_Brillo.FijarCargas(0, k_AmarilloRayo); m_Brillo.Destello(k_AmarilloRayo, 1.8f, true); }
            m_DestelloCuerda = 1f;
            m_Retroceso = 1f;
            VibracionMando.Pulso(m_Mano, 1f, 0.4f);
            if (m_Sonido) m_Sonido.Pop(true);
        }

        public Vector3 PosicionBoquilla => boquilla != null ? boquilla.position : transform.position;

        /// <summary>Aspiraste un ataque del jefe: sorbo, campanita y chispas.</summary>
        public void AtaqueAbsorbido(Vector3 donde)
        {
            VibracionMando.Pulso(m_Mano, 0.7f, 0.1f);
            m_DestelloCuerda = 1f;
            m_Retroceso = 0.6f;
            if (m_Sonido) { m_Sonido.Pop(false); m_Sonido.Recompensa(2, 0); }
            if (m_Particulas) for (int i = 0; i < 25; i++) EmitirEn(donde, 0.1f, 1.5f);
        }

        /// <summary>Un ataque del jefe te ha dado: golpe fuerte en la mano.</summary>
        public void Golpeado()
        {
            VibracionMando.Pulso(m_Mano, 1f, 0.3f);
            m_Retroceso = 1f;
            if (m_Sonido) m_Sonido.Clac();
        }

        /// <summary>Sonido y vibración de cada estrella del panel de resultado.</summary>
        public void SonarEstrella(int indice)
        {
            VibracionMando.Pulso(m_Mano, 0.3f + 0.15f * indice, 0.05f);
            if (m_Sonido) m_Sonido.Recompensa(Mathf.Clamp(indice + 2, 2, 4), indice + 1);
        }

        /// <summary>Tiró antes de tiempo o hacia otro lado: dos toques flojitos y rápidos (distintos del aviso).</summary>
        public void TiroAntes()
        {
            if (Time.unscaledTime - m_TTiroAntes < 0.6f) return;
            m_TTiroAntes = Time.unscaledTime;
            StartCoroutine(DobleToqueFlojo());
        }

        IEnumerator DobleToqueFlojo()
        {
            VibracionMando.Pulso(m_Mano, 0.22f, 0.025f);
            yield return new WaitForSecondsRealtime(0.06f);
            VibracionMando.Pulso(m_Mano, 0.22f, 0.025f);
        }

        void MedirMano(float dt)
        {
            if (m_Mano == null) { VelocidadMano = Vector3.zero; m_HayPosAnterior = false; return; }
            Vector3 p = transform.position;
            if (m_HayPosAnterior && dt > 0f)
                VelocidadMano = Vector3.Lerp(VelocidadMano, (p - m_PosManoAnterior) / dt, 1f - Mathf.Exp(-25f * dt));
            m_PosManoAnterior = p;
            m_HayPosAnterior = true;
        }

        /// <summary>
        /// Mira de fijado del torbellino: sobre un corazón que puedes aspirar (rosa) o, si no, sobre el fantasma
        /// que vas a enganchar / casi en la zona (cian). Se oculta al enganchar.
        /// </summary>
        void ActualizarMira()
        {
            if (m_Torbellino == null) return;
            if (boquilla == null || (m_Mano == null && m_Motor < 0.02f))
            { m_Torbellino.Mira(false, Vector3.zero, 0f, Color.clear); return; }

            // corazones primero: son lo urgente
            ProyectilFantasma mejorAtaque = null;
            float angMejor = anguloCono * 1.8f;
            foreach (var p in ProyectilFantasma.Activos)
            {
                if (p == null || !p.Absorbible) continue;
                Vector3 d = p.transform.position - boquilla.position;
                if (d.magnitude > alcance) continue;
                float ang = Vector3.Angle(boquilla.forward, d);
                if (ang < angMejor) { angMejor = ang; mejorAtaque = p; }
            }
            if (mejorAtaque != null)
            {
                m_Torbellino.Mira(true, mejorAtaque.transform.position, 0.13f, colorMiraAtaque);
                return;
            }
            if (m_Enganchado == null)
            {
                var f = Buscar(out _, anguloCono * 0.6f);
                if (f != null)
                {
                    m_Torbellino.Mira(true, f.transform.position, f.transform.lossyScale.y * 0.42f, colorMiraFantasma);
                    return;
                }
            }
            m_Torbellino.Mira(false, Vector3.zero, 0f, Color.clear);
        }

        /// <summary>El fantasma más centrado dentro del cono y sin nada en medio.</summary>
        FantasmaCapturable Buscar(out float centradoMejor, float extra = 0f)
        {
            FantasmaCapturable mejor = null;
            float puntuacionMejor = float.MinValue;
            centradoMejor = 0f;
            Vector3 origen = boquilla.position;
            Vector3 eje = boquilla.forward;
            foreach (var f in FantasmaCapturable.Activos)
            {
                if (f == null || f.Intocable || f.EstadoActual == FantasmaCapturable.Estado.Capturado || f.EstadoActual == FantasmaCapturable.Estado.Escapado) continue;
                Vector3 d = f.transform.position - origen;
                float dist = d.magnitude;
                if (dist > alcance || dist < 0.01f) continue;
                float angulo = Vector3.Angle(eje, d);
                float margen = Mathf.Rad2Deg * Mathf.Atan2(f.transform.lossyScale.y * 0.25f, dist);
                if (angulo > anguloCono + margen + extra) continue;
                if (Tapado(origen, d / dist, dist, f)) continue;
                float centrado = 1f - Mathf.Clamp01(angulo / (anguloCono + margen + extra));
                float puntuacion = centrado - dist / alcance * 0.3f;
                if (puntuacion > puntuacionMejor) { puntuacionMejor = puntuacion; mejor = f; centradoMejor = centrado; }
            }
            return mejor;
        }

        readonly RaycastHit[] m_Golpes = new RaycastHit[8];

        // Algo fijo (pared, mueble) entre la boquilla y el fantasma. No cuentan el jugador ni los objetos que se cogen.
        readonly Collider[] m_Solapes = new Collider[8];

        /// <summary>
        /// Hay algo fijo entre la boquilla y el fantasma. El rayo se queda a un radio del fantasma y no cuentan
        /// los objetos en los que el fantasma está metido (si atraviesa un mueble, se le puede seguir enganchando).
        /// </summary>
        bool Tapado(Vector3 origen, Vector3 dir, float dist, FantasmaCapturable f)
        {
            float radio = f.perfil ? f.perfil.altura * 0.5f : 0.3f;
            float hasta = dist - radio;
            if (hasta <= 0f) return false;
            int n = Physics.RaycastNonAlloc(origen, dir, m_Golpes, hasta, obstaculos, QueryTriggerInteraction.Ignore);
            if (n == 0) return false;
            int solapes = Physics.OverlapSphereNonAlloc(f.transform.position, radio, m_Solapes, obstaculos, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = m_Golpes[i].collider;
                if (c == null || c is CharacterController || c.attachedRigidbody != null) continue;
                bool envuelve = false;
                for (int k = 0; k < solapes; k++) if (m_Solapes[k] == c) { envuelve = true; break; }
                if (envuelve) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- peso

        void CrearPivote()
        {
            var agarre = m_Agarre.attachTransform != null ? m_Agarre.attachTransform : transform;
            m_Pivote = new GameObject("Pivote").transform;
            m_Pivote.SetParent(transform, false);
            m_Pivote.localPosition = transform.InverseTransformPoint(agarre.position);
            m_Pivote.localRotation = Quaternion.identity;
            var hijos = new List<Transform>();
            foreach (Transform c in transform) if (c != m_Pivote && c != agarre) hijos.Add(c);
            foreach (var c in hijos) c.SetParent(m_Pivote, true);
            m_Pivote.localScale = Vector3.one * escalaVisual;
            m_PosPivote = m_Pivote.localPosition;
        }

        void ActualizarPeso(float dt)
        {
            if (m_Pivote == null) return;
            if (m_Mano == null)
            {
                m_RotSuave = transform.rotation;
                m_ArrastreArma = 0f;
                m_Pivote.localRotation = Quaternion.Slerp(m_Pivote.localRotation, Quaternion.identity, 1f - Mathf.Exp(-10f * dt));
                m_Pivote.localPosition = m_PosPivote;
                return;
            }

            // inercia: el aparato sigue el giro de la mano con retraso
            float rigidez = Mathf.Lerp(rigidezReposo, rigidezAspirando, m_Motor);
            m_RotSuave = Quaternion.Slerp(m_RotSuave, transform.rotation, 1f - Mathf.Exp(-rigidez * dt));
            if (Quaternion.Angle(m_RotSuave, transform.rotation) > inerciaMaxima)
                m_RotSuave = Quaternion.RotateTowards(transform.rotation, m_RotSuave, inerciaMaxima);
            Quaternion mundo = m_RotSuave;

            // el fantasma tira del aparato hacia donde se escapa
            var f = m_Enganchado;
            float objetivo = f != null && f.Tirando && m_Motor > 0.02f ? 1f - f.ProgresoContra : 0f;
            m_ArrastreArma = Mathf.Lerp(m_ArrastreArma, objetivo, 1f - Mathf.Exp(-(objetivo > m_ArrastreArma ? 14f : 6f) * dt));
            if (f != null && m_ArrastreArma > 0.001f && f.perfil != null)
            {
                // la boquilla se va hacia donde tira (de lado) y cabecea hacia abajo, como si te la arrancara
                Vector3 adelante = mundo * Vector3.forward;
                Vector3 lateral = f.DireccionTiron - Vector3.Project(f.DireccionTiron, adelante);
                Vector3 eje = Vector3.Cross(adelante, lateral);
                float g = m_ArrastreArma * Mathf.Min(inclinacionMaxima, f.perfil.fuerzaSobreArma * (f.TironEpico ? 1.25f : 1f));
                if (eje.sqrMagnitude > 0.0001f) mundo = Quaternion.AngleAxis(g * Mathf.Clamp01(lateral.magnitude * 2f), eje.normalized) * mundo;
                mundo = Quaternion.AngleAxis(g * 0.7f, mundo * Vector3.right) * mundo;
            }

            // retroceso al arrancar (la boquilla sube y el aparato va hacia atrás) y temblor del motor
            m_Retroceso = Mathf.MoveTowards(m_Retroceso, 0f, dt * 4f);
            m_Golpecito = Mathf.MoveTowards(m_Golpecito, 0f, Time.unscaledDeltaTime * 14f);
            float rec = m_Retroceso * m_Retroceso;
            float t = Time.time;
            float temblor = temblorMotor * m_Motor * (1f + (f != null ? f.Tension01 * 2f : 0f));
            mundo *= Quaternion.Euler(-retroceso * rec - 1.8f * m_Golpecito + (Mathf.PerlinNoise(t * 37f, 0f) - 0.5f) * 2f * temblor,
                                      (Mathf.PerlinNoise(0f, t * 37f) - 0.5f) * 2f * temblor, 0f);

            m_Pivote.localRotation = Quaternion.Inverse(transform.rotation) * mundo;
            m_Pivote.localPosition = m_PosPivote + new Vector3(0f, 0f, -0.02f * rec - 0.006f * m_Golpecito + 0.035f * m_ArrastreArma);
        }

        // ---------------------------------------------------------------- cuerda y partículas

        void CrearCuerda()
        {
            var go = new GameObject("CuerdaSuccion");
            go.transform.SetParent(transform, false);
            m_Cuerda = go.AddComponent<LineRenderer>();
            m_Cuerda.useWorldSpace = true;
            m_Cuerda.positionCount = k_PuntosCuerda;
            // cuerda de energía: capa de color ancha + núcleo blanco fino, con vetas que fluyen hacia la boquilla
            var energia = BrilloBoocatcher.TexturaEnergia();
            if (materialCuerda)
            {
                m_MatCuerda = new Material(materialCuerda) { name = "CuerdaEnergia" };
                m_MatCuerda.SetTexture("_BaseMap", energia);
                m_MatCuerda.SetTextureScale("_BaseMap", new Vector2(1.3f, 1f));
                m_MatNucleo = new Material(materialCuerda) { name = "CuerdaNucleo" };
                m_MatNucleo.SetTexture("_BaseMap", energia);
                m_MatNucleo.SetTextureScale("_BaseMap", new Vector2(2.1f, 1f));
            }
            m_Cuerda.sharedMaterial = m_MatCuerda;
            m_Cuerda.textureMode = LineTextureMode.Tile;
            m_Cuerda.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.5f, 0.08f), new Keyframe(1f, 0.13f));
            m_Cuerda.numCapVertices = 4;
            m_Cuerda.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Cuerda.receiveShadows = false;
            m_Cuerda.enabled = false;

            m_Nucleo = new GameObject("CuerdaNucleo").AddComponent<LineRenderer>();
            m_Nucleo.transform.SetParent(go.transform, false);
            m_Nucleo.useWorldSpace = true;
            m_Nucleo.positionCount = k_PuntosCuerda;
            m_Nucleo.sharedMaterial = m_MatNucleo;
            m_Nucleo.textureMode = LineTextureMode.Tile;
            m_Nucleo.widthCurve = new AnimationCurve(new Keyframe(0f, 0.018f), new Keyframe(0.5f, 0.028f), new Keyframe(1f, 0.04f));
            m_Nucleo.numCapVertices = 4;
            m_Nucleo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Nucleo.receiveShadows = false;
            m_Nucleo.enabled = false;
        }

        void ActualizarCuerda()
        {
            var f = m_Enganchado;
            if (m_Cuerda == null) return;
            if (f == null || boquilla == null || materialCuerda == null || m_Motor < 0.02f) { m_Cuerda.enabled = false; if (m_Nucleo) m_Nucleo.enabled = false; m_CuerdaLista = false; return; }
            m_Cuerda.enabled = true;

            Vector3 a = boquilla.position, b = f.transform.position;
            Vector3 ab = b - a;
            float largo = ab.magnitude;
            if (largo < 0.001f) return;
            SimularCuerda(a, b, f, Time.deltaTime);

            // ondulación de energía por encima de la simulación (más fuerte con tensión)
            Vector3 dir = ab / largo;
            Vector3 p1 = Vector3.Cross(dir, Vector3.up);
            p1 = p1.sqrMagnitude > 0.0001f ? p1.normalized : Vector3.right;
            Vector3 p2 = Vector3.Cross(dir, p1);
            float amp = 0.008f + 0.035f * f.Tension01 + (f.Tirando ? 0.015f : 0f);
            float t = Time.time;
            for (int i = 0; i < k_PuntosCuerda; i++)
            {
                float u = i / (k_PuntosCuerda - 1f);
                float envolvente = Mathf.Sin(u * Mathf.PI);
                m_PuntosCuerda[i] = m_Cuerdasim[i] + (p1 * Mathf.Sin(u * 15f - t * 22f) + p2 * Mathf.Cos(u * 11f - t * 17f)) * amp * envolvente;
            }
            m_Cuerda.SetPositions(m_PuntosCuerda);
            if (m_Nucleo) { m_Nucleo.enabled = true; m_Nucleo.SetPositions(m_PuntosCuerda); }
            // las vetas fluyen hacia la boquilla, más rápido con más succión
            m_Flujo += Time.deltaTime * (1.2f + 3.5f * m_Motor);
            if (m_MatCuerda) m_MatCuerda.SetTextureOffset("_BaseMap", new Vector2(m_Flujo, 0f));
            if (m_MatNucleo) m_MatNucleo.SetTextureOffset("_BaseMap", new Vector2(m_Flujo * 1.7f, 0f));

            m_DestelloCuerda = Mathf.MoveTowards(m_DestelloCuerda, 0f, Time.unscaledDeltaTime * 4f);
            Color c = f.EnRemate || f.TironDeRemate ? colorCuerdaRemate : Color.Lerp(colorCuerda, colorCuerdaTensa, f.Tension01);
            if (f.Avisando) c = Color.Lerp(c, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 40f));
            c = Color.Lerp(c, Color.white, m_DestelloCuerda);
            c.a *= Mathf.Lerp(0.5f, 1f, m_Motor);
            if (f.Enojado) c = Color.Lerp(c, new Color(1f, 0.35f, 0.2f, c.a), 0.5f);
            c.a *= m_Fuerza;   // parpadea al perder fuerza
            m_Cuerda.startColor = c;
            m_Cuerda.endColor = c * new Color(1f, 1f, 1f, 0.6f);
            m_Cuerda.widthMultiplier = Mathf.Lerp(1f, 0.55f, f.Tension01);   // más fina cuanto más tensa
            if (m_Nucleo)
            {
                Color n = Color.Lerp(new Color(1f, 1f, 1f, 1f), Color.white * 1.3f, m_DestelloCuerda);
                n.a = Mathf.Lerp(0.35f, 0.6f, m_Motor) * m_Fuerza;
                m_Nucleo.startColor = m_Nucleo.endColor = n;
                m_Nucleo.widthMultiplier = Mathf.Lerp(1f, 0.7f, f.Tension01) * (1f + 0.3f * m_DestelloCuerda);
            }
        }

        /// <summary>
        /// Cuerda como una goma: puntos con inercia unidos por distancias (verlet). Los extremos van pegados a la boquilla
        /// y al fantasma; al mover el arma de golpe la cuerda hace ondas, y con holgura extra rebota.
        /// </summary>
        void SimularCuerda(Vector3 a, Vector3 b, FantasmaCapturable f, float dt)
        {
            int n = k_PuntosCuerda;
            if (!m_CuerdaLista)
            {
                for (int i = 0; i < n; i++) m_Cuerdasim[i] = m_CuerdaPrev[i] = Vector3.Lerp(a, b, i / (n - 1f));
                m_CuerdaLista = true;
            }
            dt = Mathf.Min(dt, 1f / 30f);

            // tensa = recta; en calma o tras ganar un tirón, floja (cuelga y rebota)
            float tensa = f.Enojado ? 1f : Mathf.Max(f.Tension01, f.Tirando ? 0.8f * (1f - f.ProgresoContra) : 0f);
            m_HolguraExtra = Mathf.MoveTowards(m_HolguraExtra, 0f, dt * 0.9f);
            if (f.Enojado) m_HolguraExtra = 0f;
            else if (f.EsperandoBrazo) m_HolguraExtra = Mathf.Max(m_HolguraExtra, 0.05f);   // floja: no hay tensión hasta que estiras
            float holgura = Mathf.Lerp(1.015f, 1.0f, tensa) + m_HolguraExtra;
            float segmento = Vector3.Distance(a, b) * holgura / (n - 1);
            Vector3 gravedad = Vector3.down * 1.2f * (1f - tensa);
            Vector3 viento = f.Tirando ? f.DireccionTiron * 6f * (1f - f.ProgresoContra) : Vector3.zero;   // se curva hacia donde tira

            for (int i = 1; i < n - 1; i++)
            {
                Vector3 p = m_Cuerdasim[i];
                Vector3 v = (p - m_CuerdaPrev[i]) * 0.97f;
                m_CuerdaPrev[i] = p;
                float u = i / (n - 1f);
                m_Cuerdasim[i] = p + v + (gravedad + viento * Mathf.Sin(u * Mathf.PI)) * dt * dt;
            }
            m_Cuerdasim[0] = m_CuerdaPrev[0] = a;
            m_Cuerdasim[n - 1] = m_CuerdaPrev[n - 1] = b;

            for (int it = 0; it < 14; it++)
            {
                for (int i = 0; i < n - 1; i++)
                {
                    Vector3 d = m_Cuerdasim[i + 1] - m_Cuerdasim[i];
                    float dist = d.magnitude;
                    if (dist < 0.00001f) continue;
                    Vector3 corr = d * ((dist - segmento) / dist);
                    if (i == 0) m_Cuerdasim[i + 1] -= corr;
                    else if (i + 1 == n - 1) m_Cuerdasim[i] += corr;
                    else { m_Cuerdasim[i] += corr * 0.5f; m_Cuerdasim[i + 1] -= corr * 0.5f; }
                }
            }
        }

        /// <summary>Sacude la cuerda (la parte central se mueve más).</summary>
        void ImpulsoCuerda(Vector3 direccion, float velocidad)
        {
            if (!m_CuerdaLista) return;
            for (int i = 1; i < k_PuntosCuerda - 1; i++)
            {
                float u = i / (k_PuntosCuerda - 1f);
                m_CuerdaPrev[i] -= direccion * velocidad * Mathf.Sin(u * Mathf.PI) * Time.deltaTime;
            }
        }

        void CrearParticulas()
        {
            if (materialCuerda == null) return;
            var go = new GameObject("ParticulasSuccion");
            go.transform.SetParent(transform, false);
            m_Particulas = go.AddComponent<ParticleSystem>();
            m_Particulas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = m_Particulas.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.6f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 1f, 0.9f, 0.9f), new Color(1f, 1f, 1f, 0.8f));
            main.maxParticles = 400;
            var emision = m_Particulas.emission;
            emision.enabled = false;
            var forma = m_Particulas.shape;
            forma.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = materialCuerda;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_BufferParticulas = new ParticleSystem.Particle[main.maxParticles];
            m_Particulas.Play();
        }

        void ActualizarParticulas(float dt)
        {
            if (m_Particulas == null || boquilla == null) return;
            var f = m_Enganchado;
            if (f != null && m_Motor > 0.05f)
            {
                // trozos de ectoplasma que se arrancan del fantasma: más cuanto más se aspira y menos resistencia le queda
                m_AcumEmision += (15f + 70f * m_Motor * (1.3f - f.Resistencia01)) * dt;
                int n = (int)m_AcumEmision;
                m_AcumEmision -= n;
                for (int i = 0; i < n; i++) EmitirEn(f.transform.position, f.transform.lossyScale.y * 0.3f, 0.3f);
            }

            else if (m_Motor > 0.05f && m_Torbellino != null)
            {
                // motas de polvo dentro de la zona que se ven succionadas hacia la boquilla
                m_AcumMotas += 28f * m_Motor * dt;
                int n = (int)m_AcumMotas;
                m_AcumMotas -= n;
                float tan = Mathf.Tan(anguloCono * Mathf.Deg2Rad);
                for (int i = 0; i < n; i++)
                {
                    float d = Random.Range(0.6f, alcance);
                    Vector2 c = Random.insideUnitCircle * d * tan;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = boquilla.position + boquilla.rotation * new Vector3(c.x, c.y, d),
                        velocity = Vector3.zero,
                        startSize = Random.Range(0.012f, 0.03f),
                        startLifetime = 2.2f,
                        applyShapeToPosition = false
                    };
                    m_Particulas.Emit(ep, 1);
                }
            }

            int cuantas = m_Particulas.GetParticles(m_BufferParticulas);
            if (cuantas == 0) return;
            Vector3 destino = boquilla.position;
            Vector3 eje = boquilla.forward;
            float rapidez = 1.2f + 3.5f * m_Motor;
            float k = 1f - Mathf.Exp(-7f * dt);
            for (int i = 0; i < cuantas; i++)
            {
                var p = m_BufferParticulas[i];
                Vector3 d = destino - p.position;
                float dist = d.magnitude;
                if (dist < 0.05f) { p.remainingLifetime = 0f; m_BufferParticulas[i] = p; continue; }
                Vector3 dirP = d / dist;
                Vector3 giro = Vector3.Cross(dirP, eje);
                Vector3 objetivo = dirP * rapidez + giro * 1.2f * Mathf.Clamp01(dist);   // espiral hacia la boquilla
                p.velocity = Vector3.Lerp(p.velocity, objetivo, k);
                if (dist < 0.25f) p.startSize *= 0.92f;                                  // se encogen al entrar
                m_BufferParticulas[i] = p;
            }
            m_Particulas.SetParticles(m_BufferParticulas, cuantas);
        }

        void EmitirEn(Vector3 centro, float radio, float velocidad)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = centro + Random.insideUnitSphere * radio,
                velocity = Random.insideUnitSphere * velocidad,
                applyShapeToPosition = false
            };
            m_Particulas.Emit(ep, 1);
        }

        void CrearSonido()
        {
            var go = new GameObject("SonidoMotor");
            go.transform.SetParent(boquilla != null ? boquilla : transform, false);
            go.AddComponent<AudioSource>();
            m_Sonido = go.AddComponent<SonidoMotor>();
        }

        // ---------------------------------------------------------------- cono y barra

        void AjustarCono()
        {
            if (cono == null) return;
            float escala = cono.parent != null ? Mathf.Max(0.0001f, cono.parent.lossyScale.x) : 1f;
            float r = Mathf.Tan(anguloCono * Mathf.Deg2Rad) * alcance / escala;
            cono.localScale = new Vector3(r, r, alcance / escala);
        }

        void OnValidate() => AjustarCono();

        void PintarCono(float v)
        {
            if (m_Torbellino != null)
            {
                if (conoRenderer) conoRenderer.enabled = false;
                m_Torbellino.Pintar(v, m_Motor, alcance, anguloCono);
                return;
            }
            if (conoRenderer == null) return;
            conoRenderer.enabled = v > 0.01f;
            if (!conoRenderer.enabled) return;
            var c = colorCono;
            c.a *= Mathf.Clamp01(v) * (0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
            conoRenderer.GetPropertyBlock(m_Mpb);
            m_Mpb.SetColor("_BaseColor", c);
            conoRenderer.SetPropertyBlock(m_Mpb);
        }

        void PintarBarra(float valor)
        {
            if (barraRelleno == null) return;
            valor = Mathf.Clamp01(valor);
            var s = barraRelleno.localScale; s.x = Mathf.Max(0.0001f, anchoBarra * valor); barraRelleno.localScale = s;
            var p = barraRelleno.localPosition; p.x = -anchoBarra * (1f - valor) * 0.5f; barraRelleno.localPosition = p;
        }

        // ---------------------------------------------------------------- avisos del fantasma

        public void AvisoTiron(FantasmaCapturable f)
        {
            StartCoroutine(DobleToque(f.TironDeRemate || f.TironEpico ? 0.7f : 0.4f));
        }

        IEnumerator DobleToque(float amp)
        {
            VibracionMando.Pulso(m_Mano, amp, 0.04f);
            yield return new WaitForSecondsRealtime(0.09f);
            VibracionMando.Pulso(m_Mano, amp, 0.04f);
        }

        /// <summary>Cada ~3 cm que jalas durante un tirón: clic de carraca que sube de tono.</summary>
        public void ClicProgreso(FantasmaCapturable f, float progreso)
        {
            VibracionMando.Pulso(m_Mano, vibracionClic + 0.4f * progreso, 0.015f);
            m_Golpecito = 1f;
            ImpulsoCuerda(Vector3.up, 0.6f);
            if (m_Sonido) m_Sonido.Tic(progreso);
            if (m_Particulas) for (int i = 0; i < 3; i++) EmitirEn(f.transform.position, f.transform.lossyScale.y * 0.3f, 0.8f);
        }

        public void TironGanado(FantasmaCapturable f, bool perfecto, bool remate)
        {
            VibracionMando.Pulso(m_Mano, vibracionGanar, perfecto ? 0.16f : 0.12f);
            m_Retroceso = 0.8f;
            m_DestelloCuerda = 1f;
            if (m_Brillo) m_Brillo.Destello(perfecto ? new Color(1f, 0.85f, 0.3f) : colorCuerda, f.TironEpico ? 0.6f : 0.35f, f.TironEpico);
            m_HolguraExtra = f.TironEpico ? 0.35f : 0.22f;   // la cuerda se afloja de golpe y rebota
            ImpulsoCuerda(Vector3.up, 3f);
            if (m_Sonido)
            {
                m_Sonido.Clac();
                // campanitas: 2 notas si bien, arpegio de 3 si perfecto (sube con el combo), acorde grande si épico
                m_Sonido.Recompensa(f.TironEpico ? 4 : perfecto ? 3 : 2, perfecto ? f.Combo : 0);
            }
            if (m_Particulas) for (int i = 0; i < (perfecto ? 45 : 25); i++) EmitirEn(f.transform.position, f.transform.lossyScale.y * 0.35f, perfecto ? 2.2f : 1.5f);
            Vector3 sobre = f.transform.position + Vector3.up * (f.perfil ? f.perfil.altura : 0.7f) * 0.7f;
            if (f.TironEpico)
                TextoFlotante.Lanzar(sobre, perfecto ? "¡ÉPICO PERFECTO!" : "¡ÉPICO!", new Color(1f, 0.5f, 0.9f), 2.2f, 1.1f);
            else if (perfecto && !remate)
                TextoFlotante.Lanzar(sobre, f.Combo >= 2 ? $"¡PERFECTO! x{f.Combo}" : "¡PERFECTO!", new Color(1f, 0.85f, 0.2f), 1.8f);
            else if (!remate)
                TextoFlotante.Lanzar(sobre, "¡BIEN!", new Color(0.6f, 1f, 0.9f), 1.4f, 0.7f);
            if (!remate && congelado > 0f) CambiarTiempo(0.02f, congelado * (f.TironEpico ? 1.6f : 1f));
            Debug.Log($"[Boocatcher] Tirón ganado{(perfecto ? " PERFECTO" : "")}{(remate ? " (remate)" : "")}. Resistencia de {Nombre(f)}: {f.Resistencia01:P0}, combo {f.Combo}");
        }

        public void TironPerdido(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.5f, 0.15f);
            Debug.Log($"[Boocatcher] Tirón perdido. Tensión: {f.Tension01:P0}");
        }

        public void FantasmaCapturado(FantasmaCapturable f, bool remate)
        {
            Capturados++;
            m_Enganchado = null;
            VibracionMando.Pulso(m_Mano, vibracionCaptura, remate ? 0.3f : 0.15f);
            if (m_Sonido) m_Sonido.Pop(remate);
            if (m_Particulas) for (int i = 0; i < (remate ? 90 : 40); i++) EmitirEn(f.transform.position, f.transform.lossyScale.y * 0.3f, remate ? 3f : 2f);
            if (remate)
            {
                Vector3 sobre = f.transform.position + Vector3.up * (f.perfil ? f.perfil.altura : 0.7f) * 0.7f;
                string texto = f.ComboMaximo >= 2 ? $"¡ATRAPADO!\ncombo x{f.ComboMaximo}" : "¡ATRAPADO!";
                TextoFlotante.Lanzar(sobre, texto, new Color(1f, 0.8f, 0.25f), 2f, 1.4f, 0.4f);
                if (camaraLenta > 0f) CambiarTiempo(velocidadCamaraLenta, camaraLenta);
            }
            if (m_Salto != null) StopCoroutine(m_Salto);
            Color colorFantasma = f.perfil ? f.perfil.color : Color.white;
            if (m_Brillo) m_Brillo.Destello(colorCaptura, remate ? 1f : 0.8f, true);
            m_Salto = StartCoroutine(SaltoDeposito(colorFantasma));
            Debug.Log($"[Boocatcher] ¡Capturado {Nombre(f)}! Combo máximo {f.ComboMaximo}. Total: {Capturados}");
        }

        public void FantasmaEscapado(FantasmaCapturable f, bool cuerdaRota)
        {
            if (m_Enganchado == f) m_Enganchado = null;
            if (cuerdaRota)
            {
                VibracionMando.Pulso(m_Mano, 0.85f, 0.25f);
                m_Retroceso = 1f;
                if (m_Sonido) m_Sonido.Rotura();
                TextoFlotante.Lanzar(f.transform.position + Vector3.up * 0.3f, "¡SE SOLTÓ!", new Color(1f, 0.35f, 0.3f), 1.6f, 1f);
            }
            else VibracionMando.Pulso(m_Mano, 0.2f, 0.05f);
            Debug.Log($"[Boocatcher] Se escapó {Nombre(f)}{(cuerdaRota ? " (cuerda rota)" : "")}");
        }

        // ---------------------------------------------------------------- congelado y cámara lenta

        void CambiarTiempo(float escala, float duracionReal)
        {
            if (m_Tiempo != null) StopCoroutine(m_Tiempo);
            m_Tiempo = StartCoroutine(Tiempo(escala, duracionReal));
        }

        IEnumerator Tiempo(float escala, float duracionReal)
        {
            Time.timeScale = escala;
            yield return new WaitForSecondsRealtime(duracionReal);
            // vuelve a la velocidad normal en un instante, no de golpe
            for (float t = 0; t < 0.08f; t += Time.unscaledDeltaTime)
            {
                Time.timeScale = Mathf.Lerp(escala, 1f, t / 0.08f);
                yield return null;
            }
            Time.timeScale = 1f;
            m_Tiempo = null;
        }

        // ---------------------------------------------------------------- combo en el arma

        void CrearTextoCombo()
        {
            var padre = barraRelleno != null && barraRelleno.parent != null ? barraRelleno.parent : m_Pivote;
            m_TextoCombo = TextoFlotante.CrearTexto("Combo", padre, 0.35f, new Color(1f, 0.85f, 0.2f));
            m_TextoCombo.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            m_TextoCombo.transform.localRotation = Quaternion.identity;
            m_TextoCombo.gameObject.SetActive(false);
        }

        void ActualizarCombo()
        {
            if (m_TextoCombo == null) return;
            int combo = m_Enganchado != null ? m_Enganchado.Combo : 0;
            if (combo != m_ComboMostrado)
            {
                if (combo > m_ComboMostrado) m_SaltoCombo = 1f;
                m_ComboMostrado = combo;
                m_TextoCombo.text = "x" + combo;
            }
            m_TextoCombo.gameObject.SetActive(combo >= 2);
            m_SaltoCombo = Mathf.MoveTowards(m_SaltoCombo, 0f, Time.unscaledDeltaTime * 4f);
            m_TextoCombo.transform.localScale = Vector3.one * (1f + 0.6f * m_SaltoCombo);
        }

        static string Nombre(FantasmaCapturable f) => f.perfil ? f.perfil.nombre : f.name;

        IEnumerator SaltoDeposito(Color colorFantasma)
        {
            yield return new WaitForSeconds(0.3f);   // cuando el fantasma termina de entrar
            if (m_Brillo) m_Brillo.AgregarBolita(colorFantasma);
            VibracionMando.Pulso(m_Mano, 0.4f, 0.05f);
            const float dur = 0.35f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                float salto = Mathf.Sin(k * Mathf.PI) * (1f - k) * 0.35f;
                if (deposito) deposito.localScale = m_EscalaDeposito * (1f + salto);
                if (depositoRenderer)
                {
                    depositoRenderer.GetPropertyBlock(m_Mpb);
                    m_Mpb.SetColor("_BaseColor", Color.Lerp(colorCaptura, m_ColorDeposito, k));
                    depositoRenderer.SetPropertyBlock(m_Mpb);
                }
                yield return null;
            }
            if (deposito) deposito.localScale = m_EscalaDeposito;
            if (depositoRenderer) depositoRenderer.SetPropertyBlock(null);
            m_Salto = null;
        }

        IEnumerator Volver()
        {
            yield return new WaitForSeconds(0.4f);
            Vector3 p0 = transform.position; Quaternion r0 = transform.rotation;
            for (float t = 0; t < duracionVuelta; t += Time.deltaTime)
            {
                if (m_Agarre.isSelected) yield break;
                float k = Mathf.SmoothStep(0, 1, t / duracionVuelta);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, m_PosReposo, k), Quaternion.Slerp(r0, m_RotReposo, k));
                yield return null;
            }
            transform.SetPositionAndRotation(m_PosReposo, m_RotReposo);
            m_Vuelta = null;
        }

        void OnDrawGizmosSelected()
        {
            if (boquilla == null) return;
            Gizmos.color = new Color(0.5f, 0.9f, 1f, 0.6f);
            float r = Mathf.Tan(anguloCono * Mathf.Deg2Rad) * alcance;
            Vector3 fin = boquilla.position + boquilla.forward * alcance;
            Gizmos.DrawLine(boquilla.position, fin + boquilla.up * r);
            Gizmos.DrawLine(boquilla.position, fin - boquilla.up * r);
            Gizmos.DrawLine(boquilla.position, fin + boquilla.right * r);
            Gizmos.DrawLine(boquilla.position, fin - boquilla.right * r);
        }
    }
}
