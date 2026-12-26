using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Teletransporte sin mando: mano en L (índice y pulgar estirados, el resto cerrados) con la palma hacia arriba
    /// o de lado (como una pistola). Mirando a la cara no: las gafas reservan esa postura con pellizco para su menú. Sale el rayo, se apunta moviendo la mano y se viaja al pellizcar y soltar.
    /// Se cancela abriendo la mano o dejando el gesto. Parte del TeleportHandGesture de la muestra de XRIT, que solo
    /// admitía la palma hacia el techo y apuntaba con el giro de la muñeca.
    /// </summary>
    [DefaultExecutionOrder(-29995)] // el rayo se coloca antes de que lo use el XR
    public class TeletransporteMano : MonoBehaviour
    {
        public XRHandTrackingEvents rastreo;
        public XRHandShape forma;
        public XRHandShape formaCancelar;
        public XRRayInteractor rayo;
        [Tooltip("Se apaga mientras se apunta, para que el pellizco no coja nada")]
        public NearFarInteractor agarre;
        [Tooltip("Ángulo máximo entre la palma y el techo (más de 90: también vale de lado, pero no hacia el suelo)")]
        public float margenPalma = 105f;
        [Tooltip("Ángulo mínimo entre la palma y la cara (gesto reservado por las gafas)")]
        public float margenCara = 30f;
        public float espera = 0.15f;
        [Tooltip("Segundos sin el gesto ni pellizco para guardar el rayo")]
        public float abandono = 0.9f;
        [Tooltip("Hombro respecto a la cabeza: el rayo va del hombro a la mano")]
        public Vector3 hombro = new Vector3(0.16f, -0.2f, 0f);

        XROrigin m_Origen;
        GestosMano m_Gestos;
        FiltroGesto m_Filtro, m_FiltroCancelar;
        bool m_Forma, m_Palma, m_Abierta, m_Apuntando;
        float m_SinGesto;
        Vector3 m_Mano; // nudillo del índice, en el espacio de las gafas

        public bool Apuntando => m_Apuntando;
        /// <summary>Pellizcando el destino: al soltar, viaja.</summary>
        public bool Viajando => m_Apuntando && rayo.hasSelection;

        void Awake()
        {
            m_Origen = GetComponentInParent<XROrigin>();
            m_Gestos = GetComponentInParent<GestosMano>();
        }

        void OnEnable()
        {
            m_Filtro = m_FiltroCancelar = default;
            m_Forma = m_Palma = m_Abierta = m_Apuntando = false;
            rayo.gameObject.SetActive(false);
            rastreo.jointsUpdated.AddListener(AlMoverse);
        }

        void OnDisable()
        {
            rastreo.jointsUpdated.RemoveListener(AlMoverse);
            if (m_Apuntando && agarre) agarre.enabled = true;
            m_Apuntando = false;
        }

        void AlMoverse(XRHandJointsUpdatedEventArgs datos)
        {
            m_Forma = forma.CheckConditions(datos) && !FormaCuernos.Es(datos.hand);
            m_Abierta = formaCancelar.CheckConditions(datos);
            var raiz = datos.hand.rootPose;
            m_Mano = datos.hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var p) ? p.position : raiz.position;
            Vector3 palma = raiz.rotation * Vector3.down;
            Vector3 cabeza = Espacio.InverseTransformPoint(m_Origen.Camera.transform.position);
            m_Palma = Vector3.Angle(palma, Vector3.up) < margenPalma && Vector3.Angle(palma, cabeza - raiz.position) > margenCara;
        }

        Transform Espacio => m_Origen.CameraFloorOffsetObject.transform;

        void Update()
        {
            bool vista = rastreo.handIsTracked;
            float dt = Time.deltaTime;
            if (!m_Apuntando)
            {
                if (!m_Gestos.Puede(GestoEstable.Grupo.Moverse)) { m_Filtro.Anular(); return; }
                if (m_Filtro.Paso(vista && m_Forma && m_Palma, dt, espera, 0.1f)) Apuntar(true);
                return;
            }
            if (rayo.hasSelection) { m_SinGesto = 0f; return; } // pellizcando: el destino queda quieto

            Colocar();
            m_SinGesto = vista && m_Forma ? 0f : m_SinGesto + dt;
            if (m_FiltroCancelar.Paso(vista && m_Abierta, dt, 0.12f, 0.1f) || m_SinGesto > abandono) Apuntar(false);
        }

        void Apuntar(bool si)
        {
            m_Apuntando = si;
            m_SinGesto = 0f;
            m_Filtro = m_FiltroCancelar = default;
            if (si) Colocar();
            rayo.gameObject.SetActive(si);
            if (agarre) agarre.enabled = !si;
            if (!si) GestosMano.Reservar(0.7f); // al recoger la mano no debe girar ni abrir la pausa
        }

        // Del hombro a la mano: subirla lleva el destino más lejos y bajarla, más cerca, sin forzar la muñeca
        void Colocar()
        {
            var cam = m_Origen.Camera.transform;
            Vector3 mano = Espacio.TransformPoint(m_Mano);
            float lado = rastreo.handedness == Handedness.Left ? -1f : 1f;
            Vector3 frente = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            if (frente.sqrMagnitude < 0.01f) frente = Vector3.ProjectOnPlane(cam.up, Vector3.up);
            Vector3 origen = cam.position + Quaternion.LookRotation(frente) * new Vector3(hombro.x * lado, hombro.y, hombro.z);
            Vector3 dir = mano - origen;
            if (dir.sqrMagnitude < 0.0001f) return;
            rayo.transform.SetPositionAndRotation(mano, Quaternion.LookRotation(dir));
        }
    }
}
