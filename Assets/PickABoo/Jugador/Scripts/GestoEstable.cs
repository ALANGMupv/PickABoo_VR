using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Convierte la detección de cada fotograma (que parpadea) en un gesto firme: la confianza sube mientras se ve
    /// el gesto y baja (más despacio) mientras no, así que perderlo un instante no obliga a empezar de cero.
    /// Se cumple una sola vez; para repetirlo hay que deshacer el gesto.
    /// </summary>
    public struct FiltroGesto
    {
        float m_Confianza, m_SinVerlo;
        bool m_Hecho;

        /// <summary>Devuelve true en el fotograma en el que el gesto se da por hecho.</summary>
        public bool Paso(bool visto, float dt, float espera, float soltar)
        {
            dt = Mathf.Min(dt, 0.05f); // un tirón de la carga no cuenta como tiempo de gesto
            if (visto) { m_Confianza += dt; m_SinVerlo = 0f; }
            else { m_Confianza = Mathf.Max(0f, m_Confianza - dt * 0.5f); m_SinVerlo += dt; }
            if (m_Hecho)
            {
                m_Confianza = 0f;
                if (m_SinVerlo >= soltar) m_Hecho = false;
                return false;
            }
            if (m_Confianza < espera) return false;
            m_Hecho = true;
            return true;
        }

        /// <summary>Vuelve a contar desde cero, sin gastarlo.</summary>
        public void Reiniciar() => m_Confianza = 0f;

        /// <summary>Lo da por gastado: si se está haciendo ahora, hay que deshacerlo para que vuelva a contar.</summary>
        public void Anular() { m_Hecho = true; m_Confianza = 0f; m_SinVerlo = 0f; }
    }

    /// <summary>
    /// Gesto estático (Hand Shape / Hand Pose del PDF "09-detección de manos"), como el StaticHandGesture de la
    /// muestra pero tolerante a los parpadeos del sensor y sin repeticiones involuntarias.
    /// </summary>
    public class GestoEstable : MonoBehaviour
    {
        public enum Grupo { Moverse, Usar, Pausa }
        public enum Pulgar { DaIgual, LejosDelIndice }

        public XRHandTrackingEvents rastreo;
        [Tooltip("Decide si el gesto se puede hacer ahora, para que no se mezcle con otros")]
        public GestosMano gestos;
        [Tooltip("Moverse: con las dos manos libres. Usar: actúa sobre lo que sostiene la otra mano. Pausa: con esta mano libre")]
        public Grupo grupo;
        [Tooltip("LejosDelIndice: no vale un pellizco")]
        public Pulgar pulgar;
        [Tooltip("Metros mínimos entre las puntas del pulgar y el índice")]
        public float distanciaPulgar = 0.035f;
        [Tooltip("XRHandShape o XRHandPose que hay que hacer. Vacío: cuernos (FormaCuernos)")]
        public ScriptableObject forma;
        [Tooltip("Segundos que hay que mantenerlo")]
        public float espera = 0.25f;
        [Tooltip("Segundos sin verse para poder repetirlo")]
        public float soltar = 0.3f;
        public UnityEvent alHacerlo = new UnityEvent();

        FiltroGesto m_Filtro;
        bool m_Visto;

        void OnEnable()
        {
            m_Filtro = default;
            m_Visto = false;
            rastreo.jointsUpdated.AddListener(AlMoverse);
        }

        void OnDisable() => rastreo.jointsUpdated.RemoveListener(AlMoverse);

        void AlMoverse(XRHandJointsUpdatedEventArgs datos)
        {
            if (!forma) { m_Visto = FormaCuernos.Es(datos.hand); return; }
            m_Visto = forma is XRHandShape f ? f.CheckConditions(datos)
                    : forma is XRHandPose p && p.CheckConditions(datos);
            if (!m_Visto || pulgar == Pulgar.DaIgual) return;
            m_Visto = datos.hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var a)
                   && datos.hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var b)
                   && Vector3.Distance(a.position, b.position) > distanciaPulgar;
        }

        void Update()
        {
            if (!gestos.Puede(grupo))
            {
                // girar o pasar página no deben saltar solos al terminar otra cosa: hay que rehacer el gesto
                if (grupo == Grupo.Pausa) m_Filtro.Reiniciar(); else m_Filtro.Anular();
                return;
            }
            if (m_Filtro.Paso(m_Visto && rastreo.handIsTracked, Time.deltaTime, espera, soltar)) alHacerlo.Invoke();
        }
    }
}
