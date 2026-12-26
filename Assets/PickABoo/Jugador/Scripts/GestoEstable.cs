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
    }

    /// <summary>
    /// Gesto estático (Hand Shape / Hand Pose del PDF "09-detección de manos"), como el StaticHandGesture de la
    /// muestra pero tolerante a los parpadeos del sensor y sin repeticiones involuntarias.
    /// </summary>
    public class GestoEstable : MonoBehaviour
    {
        public XRHandTrackingEvents rastreo;
        [Tooltip("XRHandShape o XRHandPose que hay que hacer")]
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
            m_Visto = forma is XRHandShape f ? f.CheckConditions(datos)
                    : forma is XRHandPose p && p.CheckConditions(datos);
        }

        void Update()
        {
            if (m_Filtro.Paso(m_Visto && rastreo.handIsTracked, Time.deltaTime, espera, soltar)) alHacerlo.Invoke();
        }
    }
}
