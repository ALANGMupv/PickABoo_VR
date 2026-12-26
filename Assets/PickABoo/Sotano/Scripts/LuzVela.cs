using UnityEngine;

namespace PickABoo.Sotano
{
    /// <summary>Temblor suave de vela para una luz en tiempo real. Barato: solo cambia la intensidad.</summary>
    [RequireComponent(typeof(Light))]
    public class LuzVela : MonoBehaviour
    {
        [Range(0, 1)] public float temblor = 0.3f;
        public float velocidad = 3f;

        Light m_Luz;
        float m_Base, m_Semilla;

        void Awake()
        {
            m_Luz = GetComponent<Light>();
            m_Base = m_Luz.intensity;
            m_Semilla = Random.value * 100f;
        }

        void Update() =>
            m_Luz.intensity = m_Base * (1f - temblor * Mathf.PerlinNoise(m_Semilla, Time.time * velocidad));
    }
}
