using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Complemento de la mano del jugador. Los dedos los mueve el Animator de la mano (Blend Tree Grip/Trigger
    /// con <see cref="AnimateHandOnInput"/>, como en el PDF del profesor).
    /// Al coger un objeto con <see cref="AgarreMano"/> se oculta la mano y se muestra la copia ya posada que lleva
    /// dentro (agarre personalizado del profesor). Con los demás objetos, la mano se cierra y frena cada dedo
    /// justo al tocar la superficie para no atravesarla.
    /// Va en el GameObject del mando (Left/Right Controller); la mano es hija de su Controller Visual.
    /// También va en las manos detectadas por las gafas (Left/Right Hand, con <see cref="rastreo"/> asignado):
    /// ahí los dedos los mueve el jugador y el objeto se coloca respecto a la muñeca real.
    /// </summary>
    [DefaultExecutionOrder(100)] // después de AnimateHandOnInput, para poder forzar el Grip al sostener
    public class ManoMando : MonoBehaviour
    {
        public bool derecha = true;
        [Tooltip("Mano de la escena (LeftHand/RightHand) con su Animator")]
        public Transform mano;
        [Tooltip("Modelo del mando que se oculta")]
        public GameObject visualMando;
        public NearFarInteractor interactor;
        [Tooltip("Solo en las manos detectadas sin mando: el XR Hand Tracking Events de la mano")]
        public XRHandTrackingEvents rastreo;
        [Tooltip("Solo en las manos detectadas: el pellizco con el que se coge")]
        public PellizcoEstable pellizco;
        [Tooltip("Solo en las manos detectadas: se apaga al sostener algo, para que el índice no toque sus botones")]
        public XRPokeInteractor dedo;
        [Tooltip("Parámetro del Animator que cierra la mano")]
        public string parametroGrip = "Grip";
        [Header("Dedos y palma")]
        [Tooltip("Distancia del hueso del dedo a su piel (más un pequeño margen): ningún punto del dedo se acerca más al objeto")]
        public float radioDedo = 0.009f;
        [Tooltip("Grosor de la piel desde el hueso de la palma hasta su superficie")]
        public float pielPalma = 0.016f;
        [Tooltip("Ancho y largo de la palma, para que los objetos no se metan dentro de ella")]
        public Vector2 tamanoPalma = new Vector2(0.065f, 0.07f);
        [Tooltip("Tiempo que tarda un objeto en llegar a la palma")]
        public float tiempoLlegada = 0.12f;

        Animator m_Animator;
        Transform[][] m_Dedos;       // [dedo][articulación]
        Transform[][] m_Cadena;      // [dedo] huesos que se mueven + punta, para muestrear el dedo entero
        Quaternion[][] m_Abierta;    // pose abierta (la del modelo)
        readonly Quaternion[] m_Animada = new Quaternion[3];
        Transform m_Palma, m_Muneca;

        // objeto sostenido
        XRGrabInteractable m_Objeto;
        Transform m_Contacto, m_ContactoAuto;
        AgarreMano m_Agarre;         // agarre personalizado del objeto (null: agarre automático)
        bool m_Sustituida;           // la mano del jugador está oculta y se ve la copia del objeto
        Renderer[] m_Visuales;
        // objeto que llevaba cuando las gafas dejaron de ver la mano
        XRGrabInteractable m_Perdido;
        float m_PerdidoEn;
        static readonly List<ManoMando> s_Manos = new List<ManoMando>();
        /// <summary>Segundos que un objeto espera en el aire a que las gafas vuelvan a ver la mano.</summary>
        public const float EsperaMano = 1.5f;
        bool m_Colocando, m_Fijo, m_Ajustando;
        float m_Llegada, m_EsperaAjuste;
        Vector3 m_PosInicio; Quaternion m_RotInicio;
        readonly List<Collider> m_Colisiones = new List<Collider>();
        readonly Dictionary<Collider, bool> m_EraTrigger = new Dictionary<Collider, bool>();

        static readonly string[] k_Nombres = { "Thumb", "Index", "Middle", "Ring", "Little" };

        public bool Sostiene(Object o) => m_Objeto != null && (m_Objeto == o || m_Objeto.gameObject == o);

        /// <summary>Tiene cogido algo que se puede soltar (el Bootector fijado durante la partida no cuenta).</summary>
        public bool Ocupada => m_Objeto != null && !m_Fijo;

        /// <summary>Lo que se puede usar o soltar de la mano (null si no hay nada).</summary>
        public XRGrabInteractable Objeto => Ocupada ? m_Objeto : null;

        /// <summary>Usa el objeto sostenido, igual que el gatillo del mando.</summary>
        public void Activar()
        {
            if (!Ocupada) return;
            m_Objeto.activated.Invoke(new ActivateEventArgs { interactorObject = interactor, interactableObject = m_Objeto });
        }

        void Awake()
        {
            if (mano == null) { Debug.LogError("ManoMando: falta asignar la mano", this); enabled = false; return; }
            m_Animator = mano.GetComponentInChildren<Animator>();
            if (visualMando) visualMando.SetActive(false);

            m_Visuales = mano.GetComponentsInChildren<Renderer>(true);

            string p = derecha ? "R_" : "L_";
            m_Palma = Buscar(mano, p + "Palm");
            m_Muneca = Buscar(mano, p + "Wrist");
            m_Dedos = new Transform[5][]; m_Abierta = new Quaternion[5][]; m_Cadena = new Transform[5][];
            for (int d = 0; d < 5; d++)
            {
                string[] art = d == 0 ? new[] { "Metacarpal", "Proximal", "Distal" } : new[] { "Proximal", "Intermediate", "Distal" };
                m_Dedos[d] = new Transform[3]; m_Abierta[d] = new Quaternion[3];
                for (int a = 0; a < 3; a++)
                {
                    var t = Buscar(mano, p + k_Nombres[d] + art[a]);
                    m_Dedos[d][a] = t;
                    m_Abierta[d][a] = t ? t.localRotation : Quaternion.identity;
                }
                var punta = Buscar(mano, p + k_Nombres[d] + "Tip");
                m_Cadena[d] = new[] { m_Dedos[d][0], m_Dedos[d][1], m_Dedos[d][2], punta };
            }

            if (interactor)
            {
                interactor.selectEntered.AddListener(AlCoger);
                interactor.selectExited.AddListener(AlSoltar);
                // con el Bootector fijado, esta mano no coge nada más (las notas, con la otra); puertas y menús sí
                interactor.selectFilters.Add(new XRSelectFilterDelegate((_, o) => !(m_Fijo && o is XRGrabInteractable)));
                interactor.hoverFilters.Add(new XRHoverFilterDelegate((_, o) => !(m_Fijo && o is XRGrabInteractable)));
                if (rastreo)
                {
                    // pellizcar cerca de lo que sostiene la otra mano no se lo quita
                    interactor.selectFilters.Add(new XRSelectFilterDelegate((_, o) => !LoLlevaLaOtra(o)));
                    interactor.hoverFilters.Add(new XRHoverFilterDelegate((_, o) => !LoLlevaLaOtra(o)));
                }
            }
            s_Manos.Add(this);
        }

        void OnDestroy() => s_Manos.Remove(this);

        bool LoLlevaLaOtra(object objeto)
        {
            foreach (var m in s_Manos)
                if (m != this && m.m_Objeto && ReferenceEquals(m.m_Objeto, objeto)) return true;
            return false;
        }

        // La mano ha reaparecido enseguida: vuelve a tener lo que llevaba
        IEnumerator Recuperar(XRGrabInteractable objeto)
        {
            pellizco.Mantener(0.4f);
            yield return null; // el interactor se registra al activarse
            if (objeto && objeto.isActiveAndEnabled && !objeto.isSelected && !m_Objeto)
                interactor.interactionManager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)objeto);
        }

        // Al dejar los mandos (o volver a cogerlos) se activa la otra versión de la misma mano:
        // si el Bootector estaba fijado, pasa a ella. Si la mano deja de verse, el Bootector se oculta con ella.
        void OnEnable()
        {
            if (m_Perdido && Time.time - m_PerdidoEn < EsperaMano) StartCoroutine(Recuperar(m_Perdido));
            m_Perdido = null;
            if (m_Fijo) { if (m_Objeto) m_Objeto.gameObject.SetActive(true); return; }
            var origen = GetComponentInParent<XROrigin>();
            if (origen == null) return;
            foreach (var otra in origen.GetComponentsInChildren<ManoMando>(true))
                if (otra != this && otra.derecha == derecha && otra.m_Fijo && otra.m_Objeto) { Heredar(otra); break; }
        }

        void OnDisable()
        {
            if (m_Fijo && m_Objeto && gameObject.scene.isLoaded) m_Objeto.gameObject.SetActive(false);
        }

        void Heredar(ManoMando otra)
        {
            m_Objeto = otra.m_Objeto;
            m_Agarre = otra.m_Agarre;
            m_Contacto = m_Agarre ? ContactoDe(m_Agarre) : otra.m_Contacto;
            m_Fijo = m_Colocando = true;
            m_Ajustando = false;
            m_Llegada = 1f;
            otra.Sustituir(false);
            otra.m_Objeto = null; otra.m_Agarre = null; otra.m_Contacto = otra.m_ContactoAuto = null;
            otra.m_Fijo = otra.m_Colocando = otra.m_Ajustando = false;
            otra.m_Colisiones.Clear();
            m_Objeto.gameObject.SetActive(true);
        }

        // Punto de la copia posada que tiene que coincidir con la mano: con mando, la raíz del modelo;
        // con la mano detectada, la muñeca (es lo que siguen las gafas)
        Transform ContactoDe(AgarreMano agarre)
        {
            var copia = agarre.Mano(derecha).transform;
            return rastreo ? Buscar(copia, m_Muneca.name) : copia;
        }

        static Transform Buscar(Transform t, string nombre)
        {
            if (t.name == nombre) return t;
            foreach (Transform c in t) { var r = Buscar(c, nombre); if (r) return r; }
            return null;
        }

        // ---------- sostener ----------

        void AlCoger(SelectEnterEventArgs a)
        {
            if (m_Fijo) return;
            var g = a.interactableObject as XRGrabInteractable;
            if (g == null) return;
            m_Objeto = g;
            if (dedo) dedo.enabled = false;
            ActualizarColisiones();
            m_Agarre = g.GetComponent<AgarreMano>();
            if (m_Agarre && !m_Agarre.Mano(derecha)) m_Agarre = null;
            m_Contacto = m_Agarre ? ContactoDe(m_Agarre) : null;
            if (m_Agarre && !m_Agarre.sigueALaMano)
            {
                // se mueve solo (la cámara va a la cara): la mano posada viaja con él
                m_Colocando = m_Ajustando = false;
                Sustituir(true);
                return;
            }
            // si nadie más controla su posición, lo coloca la mano
            bool libre = g.trackPosition && g.trackRotation;
            m_Colocando = m_Contacto != null && libre;
            if (m_Colocando) TomarControl();
            // sin contacto definido: cuando el XR lo haya colocado, se comprueba que no se meta en la palma
            m_Ajustando = m_Contacto == null && libre;
            m_EsperaAjuste = g.attachEaseInTime + 0.05f;
        }

        // Cambia la mano del jugador por la copia posada del objeto, o al revés
        void Sustituir(bool sustituir)
        {
            if (m_Sustituida == sustituir) return;
            m_Sustituida = sustituir;
            foreach (var v in m_Visuales) if (v) v.enabled = !sustituir && (!rastreo || rastreo.handIsTracked);
            if (m_Agarre == null) return;
            if (sustituir) m_Agarre.Mostrar(derecha); else m_Agarre.Ocultar();
        }

        void TomarControl()
        {
            m_Objeto.trackPosition = m_Objeto.trackRotation = false;
            m_PosInicio = m_Objeto.transform.position; m_RotInicio = m_Objeto.transform.rotation; m_Llegada = 0f;
        }

        void AlSoltar(SelectExitEventArgs a)
        {
            if (m_Fijo || m_Objeto == null || (Object)a.interactableObject != m_Objeto) return;
            if (m_Colocando) m_Objeto.trackPosition = m_Objeto.trackRotation = true;
            if (dedo) dedo.enabled = true;
            if (rastreo && !interactor.gameObject.activeInHierarchy) { m_Perdido = m_Objeto; m_PerdidoEn = Time.time; }
            if (m_ContactoAuto) Destroy(m_ContactoAuto.gameObject);
            Sustituir(false);
            m_Agarre = null;
            m_Objeto = null; m_Contacto = m_ContactoAuto = null; m_Colocando = m_Ajustando = false;
            m_Colisiones.Clear();
        }

        // ---------- palma ----------

        bool Dentro(Vector3 p, float margen)
        {
            foreach (var c in m_Colisiones)
            {
                if (c == null) continue;
                if ((c.ClosestPoint(p) - p).sqrMagnitude < margen * margen) return true;
            }
            return false;
        }

        // Cuánto hay que separar el objeto de la palma (en su normal) para que ningún punto de la piel de la palma quede dentro
        float PenetracionPalma()
        {
            Vector3 centro = MarcoPalma(out var rot);
            Vector3 n = rot * Vector3.up, lado = rot * Vector3.right, largo = rot * Vector3.forward;
            const float margen = 0.002f;
            bool Choca(float d)
            {
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                        if (Dentro(centro + lado * (i * tamanoPalma.x * 0.5f) + largo * (j * tamanoPalma.y * 0.5f) - n * d, margen)) return true;
                return false;
            }
            if (!Choca(0f)) return 0f;
            float lo = 0f, hi = 0.15f;
            if (Choca(hi)) return hi; // objeto enorme: se separa lo máximo
            for (int k = 0; k < 10; k++) { float mid = (lo + hi) * 0.5f; if (Choca(mid)) lo = mid; else hi = mid; }
            return hi;
        }

        // Objeto sin AgarreMano: el XR lo deja en el origen del mando (a la altura de los dedos).
        // Cuando termina de colocarlo, la mano lo lleva a la palma con la misma orientación y lo apoya sobre la piel.
        void AjustarAPalma()
        {
            if (!m_Ajustando || m_Objeto == null) return;
            m_EsperaAjuste -= Time.deltaTime;
            if (m_EsperaAjuste > 0f) return;
            m_Ajustando = false;
            if (!m_Objeto.trackPosition || !m_Objeto.trackRotation || m_Colisiones.Count == 0) return;

            var t = m_Objeto.transform;
            Vector3 origen = t.position;
            Physics.SyncTransforms(); // el XR acaba de moverlo: que las cajas de colisión estén al día
            Bounds caja = m_Colisiones[0].bounds;
            foreach (var c in m_Colisiones) if (c) caja.Encapsulate(c.bounds);
            Vector3 pos = MarcoPalma(out var rot);
            Vector3 n = rot * Vector3.up;

            // centro del objeto en la piel de la palma y, desde ahí, se separa lo justo para no meterse en ella
            t.position = origen + (pos - caja.center);
            Physics.SyncTransforms();
            float d = PenetracionPalma();
            t.position += n * d;
            Physics.SyncTransforms();

            m_ContactoAuto = new GameObject("ContactoMano").transform;
            m_ContactoAuto.SetParent(t, false);
            m_ContactoAuto.SetPositionAndRotation(pos, rot);
            t.position = origen; // vuelve a donde estaba y llega a la palma suavemente
            Physics.SyncTransforms();

            m_Contacto = m_ContactoAuto;
            m_Colocando = true;
            TomarControl();
        }

        /// <summary>
        /// Deja el objeto que sostiene la mano pegado a ella para siempre (no se puede soltar ni lo puede coger la otra mano).
        /// Sus colisiones pasan a ser triggers para no empujar al jugador.
        /// </summary>
        public void Fijar()
        {
            if (m_Objeto == null) return;
            m_Fijo = true;
            foreach (var c in m_Colisiones) { if (c && !m_EraTrigger.ContainsKey(c)) m_EraTrigger[c] = c.isTrigger; if (c) c.isTrigger = true; }
            var rb = m_Objeto.GetComponent<Rigidbody>();
            if (rb) { rb.isKinematic = true; rb.useGravity = false; }
            if (!m_Colocando && m_Contacto == null)
            {
                // sin contacto definido: se queda donde está respecto a la mano
                var c = new GameObject("ContactoFijo").transform;
                c.SetParent(m_Objeto.transform, false);
                c.SetPositionAndRotation(MarcoPalma(out var r), r);
                m_Contacto = c;
            }
            m_Colocando = true;
            m_Llegada = 1f;
            m_Objeto.enabled = false; // nadie más puede cogerlo; la mano lo sigue colocando
        }

        // Todas las colisiones activas del objeto (incluidas las que aparecen al abrir el libro)
        void ActualizarColisiones()
        {
            m_Colisiones.Clear();
            if (m_Objeto == null) return;
            m_Objeto.GetComponentsInChildren(false, m_Colisiones);
            m_Colisiones.RemoveAll(c => !c.enabled);
        }

        // Marco de la palma: Z hacia los dedos, Y desde la palma hacia fuera (hacia lo que se sostiene)
        Vector3 MarcoPalma(out Quaternion rot)
        {
            Vector3 normal = -m_Palma.up;
            rot = Quaternion.LookRotation(m_Palma.forward, normal);
            return m_Palma.position + normal * pielPalma;
        }

        void ColocarObjeto()
        {
            if (!m_Colocando || m_Objeto == null || m_Contacto == null) return;
            var t = m_Objeto.transform;
            Vector3 pos; Quaternion rot;
            if (m_Agarre)
            {
                // la copia posada cae justo sobre la mano real. Los ejes se toman ya transformados porque
                // el visual del mando derecho está en espejo (escala X -1)
                var real = rastreo ? m_Muneca : mano;
                pos = real.position;
                rot = Quaternion.LookRotation(real.TransformVector(Vector3.forward), real.TransformVector(Vector3.up));
            }
            else pos = MarcoPalma(out rot);
            // pose del objeto para que su contacto coincida con la mano
            Quaternion rObj = rot * Quaternion.Inverse(Quaternion.Inverse(t.rotation) * m_Contacto.rotation);
            Vector3 desplazamiento = rObj * Quaternion.Inverse(t.rotation) * (m_Contacto.position - t.position);
            Vector3 pObj = pos - desplazamiento;
            m_Llegada = Mathf.Min(1f, m_Llegada + Time.deltaTime / Mathf.Max(0.01f, tiempoLlegada));
            float k = Mathf.SmoothStep(0, 1, m_Llegada);
            t.SetPositionAndRotation(Vector3.Lerp(m_PosInicio, pObj, k), Quaternion.Slerp(m_RotInicio, rObj, k));
            if (m_Llegada >= 1f)
            {
                m_PosInicio = t.position; m_RotInicio = t.rotation;
                if (m_Agarre) Sustituir(true); // ya ha llegado a la mano: el cambio no se nota
            }
        }

        // ---------- dedos ----------

        // Mezcla cada articulación del dedo entre la pose abierta (0) y la que ha puesto el Animator (1)
        void AplicarDedo(int d, float k)
        {
            for (int a = 0; a < 3; a++)
            {
                var t = m_Dedos[d][a];
                if (t) t.localRotation = Quaternion.Slerp(m_Abierta[d][a], m_Animada[a], k);
            }
        }

        static readonly float[] k_Muestras = { 0.33f, 0.66f, 1f };

        // ¿Algún punto del dedo (a lo largo de sus tres falanges, hasta la punta) está a menos de su radio del objeto?
        // No se mira el nudillo (inicio de la cadena) porque no se mueve al cerrar el dedo.
        bool Toca(int d)
        {
            var cadena = m_Cadena[d];
            for (int s = 0; s < 3; s++)
            {
                var a = cadena[s]; var b = cadena[s + 1];
                if (a == null || b == null) continue;
                foreach (float t in k_Muestras)
                    if (Dentro(Vector3.Lerp(a.position, b.position, t), radioDedo)) return true;
            }
            return false;
        }

        // Deja el dedo como lo animó el Animator, salvo que atraviese el objeto: entonces lo abre lo justo.
        void FrenarDedo(int d)
        {
            for (int a = 0; a < 3; a++) m_Animada[a] = m_Dedos[d][a] ? m_Dedos[d][a].localRotation : Quaternion.identity;
            if (!Toca(d)) return;
            float lo = 0f, hi = 1f;
            AplicarDedo(d, 0f);
            if (Toca(d)) { Apartar(d); return; } // ya toca abierto (p. ej. el pulgar): se aparta del objeto
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + hi) * 0.5f;
                AplicarDedo(d, mid);
                if (Toca(d)) hi = mid; else lo = mid;
            }
            AplicarDedo(d, lo);
        }

        static readonly Vector3[] k_Ejes = { Vector3.left, Vector3.forward, Vector3.back, Vector3.up, Vector3.down };

        // El dedo atraviesa el objeto incluso abierto: se gira su base (las dos primeras articulaciones)
        // alejándolo del objeto, probando varios ejes, hasta que deja de tocarlo. Si no se consigue, queda abierto.
        void Apartar(int d)
        {
            foreach (var eje in k_Ejes)
            {
                for (int paso = 1; paso <= 8; paso++)
                {
                    var giro = Quaternion.AngleAxis(paso * 7f, eje);
                    for (int a = 0; a < 2; a++) if (m_Dedos[d][a]) m_Dedos[d][a].localRotation = m_Abierta[d][a] * giro;
                    if (!Toca(d)) return;
                }
            }
            AplicarDedo(d, 0f);
        }

        void Update()
        {
            // sosteniendo algo la mano se mantiene cerrada aunque se suelte el botón (p. ej. objeto fijado)
            if (m_Objeto != null && m_Animator) m_Animator.SetFloat(parametroGrip, 1f);
        }

        // LateUpdate: el Animator ya ha colocado los dedos este frame
        void LateUpdate()
        {
            if (m_Objeto != null) ActualizarColisiones();
            AjustarAPalma();
            ColocarObjeto();
            if (m_Objeto == null)
            {
                if (m_Sustituida) Sustituir(false); // el objeto ha desaparecido (cambio de escena): vuelve la mano
                return;
            }
            // el seguimiento vuelve a encender la malla de la mano cuando la recupera
            if (rastreo && m_Sustituida) foreach (var v in m_Visuales) if (v) v.enabled = false;
            if (m_Agarre || m_Colisiones.Count == 0) return;
            for (int d = 0; d < 5; d++) FrenarDedo(d);
        }
    }
}
