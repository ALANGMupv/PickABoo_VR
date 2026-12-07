using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Complemento de la mano del jugador. Los dedos los mueve el Animator de la mano (Blend Tree Grip/Trigger
    /// con <see cref="AnimateHandOnInput"/>, como en el PDF del profesor); este script, al sostener algo,
    /// mantiene la mano cerrada y frena cada dedo justo al tocar la superficie del objeto para no atravesarlo.
    /// Los objetos con <see cref="AgarreMano"/> se colocan apoyados en la palma.
    /// Va en el GameObject del mando (Left/Right Controller); la mano es hija de su Controller Visual.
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
        [Tooltip("Parámetro del Animator que cierra la mano")]
        public string parametroGrip = "Grip";
        [Header("Dedos")]
        [Tooltip("Distancia mínima entre los dedos y el objeto sostenido")]
        public float holguraDedos = 0.006f;
        [Tooltip("Grosor de la piel desde el hueso de la palma hasta su superficie")]
        public float pielPalma = 0.016f;
        [Tooltip("Tiempo que tarda un objeto en llegar a la palma")]
        public float tiempoLlegada = 0.12f;

        Animator m_Animator;
        Transform[][] m_Dedos;       // [dedo][articulación]
        Transform[][] m_Puntos;      // puntos de cada dedo que no pueden entrar en el objeto
        Quaternion[][] m_Abierta;    // pose abierta (la del modelo)
        readonly Quaternion[] m_Animada = new Quaternion[3];
        Transform m_Palma;

        // objeto sostenido
        XRGrabInteractable m_Objeto;
        Transform m_Contacto;
        bool m_Colocando, m_Fijo;
        float m_Llegada;
        Vector3 m_PosInicio; Quaternion m_RotInicio;
        readonly List<Collider> m_Colisiones = new List<Collider>();
        readonly Dictionary<Collider, bool> m_EraTrigger = new Dictionary<Collider, bool>();

        static readonly string[] k_Nombres = { "Thumb", "Index", "Middle", "Ring", "Little" };

        public bool Sostiene(Object o) => m_Objeto != null && (m_Objeto == o || m_Objeto.gameObject == o);

        void Awake()
        {
            if (mano == null) { Debug.LogError("ManoMando: falta asignar la mano", this); enabled = false; return; }
            m_Animator = mano.GetComponentInChildren<Animator>();
            if (visualMando) visualMando.SetActive(false);

            string p = derecha ? "R_" : "L_";
            m_Palma = Buscar(mano, p + "Palm");
            m_Dedos = new Transform[5][]; m_Abierta = new Quaternion[5][]; m_Puntos = new Transform[5][];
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
                m_Puntos[d] = new[] { m_Dedos[d][1], m_Dedos[d][2], punta };
            }

            if (interactor)
            {
                interactor.selectEntered.AddListener(AlCoger);
                interactor.selectExited.AddListener(AlSoltar);
            }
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
            ActualizarColisiones();
            var agarre = g.GetComponent<AgarreMano>();
            m_Contacto = agarre ? agarre.Contacto(derecha) : null;
            // si nadie más controla su posición (la cámara, por ejemplo, la mueve ella sola), la coloca la mano
            m_Colocando = m_Contacto != null && g.trackPosition && g.trackRotation;
            if (m_Colocando)
            {
                g.trackPosition = g.trackRotation = false;
                m_PosInicio = g.transform.position; m_RotInicio = g.transform.rotation; m_Llegada = 0f;
            }
        }

        void AlSoltar(SelectExitEventArgs a)
        {
            if (m_Fijo || m_Objeto == null || (Object)a.interactableObject != m_Objeto) return;
            if (m_Colocando) m_Objeto.trackPosition = m_Objeto.trackRotation = true;
            m_Objeto = null; m_Contacto = null; m_Colocando = false;
            m_Colisiones.Clear();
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
            Vector3 pos = MarcoPalma(out var rot);
            // pose del objeto para que su contacto coincida con la palma
            Quaternion rObj = rot * Quaternion.Inverse(Quaternion.Inverse(t.rotation) * m_Contacto.rotation);
            Vector3 desplazamiento = rObj * Quaternion.Inverse(t.rotation) * (m_Contacto.position - t.position);
            Vector3 pObj = pos - desplazamiento;
            m_Llegada = Mathf.Min(1f, m_Llegada + Time.deltaTime / Mathf.Max(0.01f, tiempoLlegada));
            float k = Mathf.SmoothStep(0, 1, m_Llegada);
            t.SetPositionAndRotation(Vector3.Lerp(m_PosInicio, pObj, k), Quaternion.Slerp(m_RotInicio, rObj, k));
            if (m_Llegada >= 1f) { m_PosInicio = t.position; m_RotInicio = t.rotation; }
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

        bool Toca(int d)
        {
            foreach (var p in m_Puntos[d])
            {
                if (p == null) continue;
                foreach (var c in m_Colisiones)
                {
                    if (c == null) continue;
                    Vector3 cerca = c.ClosestPoint(p.position);
                    if ((cerca - p.position).sqrMagnitude < holguraDedos * holguraDedos) return true;
                }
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
            if (Toca(d)) return; // ya toca abierto: se queda abierto
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * 0.5f;
                AplicarDedo(d, mid);
                if (Toca(d)) hi = mid; else lo = mid;
            }
            AplicarDedo(d, lo);
        }

        void Update()
        {
            // sosteniendo algo la mano se mantiene cerrada aunque se suelte el botón (p. ej. objeto fijado)
            if (m_Objeto != null && m_Animator) m_Animator.SetFloat(parametroGrip, 1f);
        }

        // LateUpdate: el Animator ya ha colocado los dedos este frame
        void LateUpdate()
        {
            ColocarObjeto();
            if (m_Objeto == null) return;
            ActualizarColisiones();
            if (m_Colisiones.Count == 0) return;
            for (int d = 0; d < 5; d++) FrenarDedo(d);
        }
    }
}
