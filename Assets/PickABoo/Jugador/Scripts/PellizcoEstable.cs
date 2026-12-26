using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Pellizco de la mano detectada por las gafas. Al coger responde igual que el lector de la muestra de XRIT, pero
    /// con algo en la mano no lo suelta porque el pellizco se afloje o el sensor lo pierda un momento: hay que
    /// separar de verdad el índice y el pulgar.
    /// </summary>
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_XRInputDeviceButtonReader + 1)] // después del lector original
    public class PellizcoEstable : MonoBehaviour, IXRInputButtonReader
    {
        [Tooltip("Lector original del pellizco (ReleaseThresholdButtonReader)")]
        public MonoBehaviour origen;
        public ManoMando mano;
        [Tooltip("Metros entre las puntas del índice y el pulgar para dar la mano por abierta")]
        public float distanciaSoltar = 0.05f;
        [Tooltip("Segundos con la mano abierta para soltar el objeto")]
        public float tiempoSoltar = 0.2f;

        IXRInputButtonReader m_Origen;
        bool m_Pulsado, m_Empieza, m_Acaba, m_Separados;
        float m_Abierta, m_MantenerHasta;

        /// <summary>Punto medio entre las puntas del índice y el pulgar, en el espacio de las gafas.</summary>
        public Vector3 Punto { get; private set; }

        void Awake() => m_Origen = (IXRInputButtonReader)origen;
        void OnEnable() => mano.rastreo.jointsUpdated.AddListener(AlMoverse);

        void OnDisable()
        {
            mano.rastreo.jointsUpdated.RemoveListener(AlMoverse);
            m_Separados = m_Empieza = m_Acaba = false;
            m_Abierta = 0f;
        }

        /// <summary>Sigue cerrado durante estos segundos (la mano acaba de reaparecer con algo cogido).</summary>
        public void Mantener(float segundos) { m_Pulsado = true; m_MantenerHasta = Time.time + segundos; }

        void AlMoverse(XRHandJointsUpdatedEventArgs datos)
        {
            m_Separados = false;
            if (!datos.hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var a) ||
                !datos.hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var b)) return;
            Punto = (a.position + b.position) * 0.5f;
            m_Separados = Vector3.Distance(a.position, b.position) > distanciaSoltar;
        }

        void Update()
        {
            bool antes = m_Pulsado, cerrado = m_Origen.ReadIsPerformed();
            if (antes && mano.Ocupada)
            {
                bool abierta = m_Separados && !cerrado && mano.rastreo.handIsTracked;
                m_Abierta = abierta ? m_Abierta + Mathf.Min(Time.deltaTime, 0.05f) : 0f;
                m_Pulsado = m_Abierta < tiempoSoltar;
            }
            else
            {
                m_Abierta = 0f;
                m_Pulsado = cerrado;
            }
            if (Time.time < m_MantenerHasta) m_Pulsado = true;
            m_Empieza = !antes && m_Pulsado;
            m_Acaba = antes && !m_Pulsado;
        }

        public bool ReadIsPerformed() => m_Pulsado;
        public bool ReadWasPerformedThisFrame() => m_Empieza;
        public bool ReadWasCompletedThisFrame() => m_Acaba;
        public float ReadValue() => m_Pulsado ? 1f : m_Origen.ReadValue();
        public bool TryReadValue(out float valor) { valor = ReadValue(); return true; }
    }
}
