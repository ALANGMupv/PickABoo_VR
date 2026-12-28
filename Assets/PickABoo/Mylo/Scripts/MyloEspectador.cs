using UnityEngine;

namespace PickABoo.Mylo
{
    /// <summary>
    /// Mylo en el sótano: está siempre sentado mirando la pelea. Se ríe la primera vez que lo ves
    /// y, de vez en cuando, si te acercas.
    /// </summary>
    [RequireComponent(typeof(MyloPersonaje))]
    public class MyloEspectador : MonoBehaviour
    {
        [Tooltip("Margen para que termine el fundido de la bajada")]
        public float esperaAlLlegar = 3f;
        [Tooltip("Tiempo que lo tienes delante antes de la primera risa")]
        public float esperaPrimeraRisa = 0.7f;
        public float distanciaRisa = 2f;
        [Tooltip("Segundos mínimos entre dos risas")]
        public float descanso = 25f;

        MyloPersonaje m_Mylo;
        float m_Visto, m_Siguiente;
        bool m_Saludado;

        void Awake() => m_Mylo = GetComponent<MyloPersonaje>();
        void OnEnable() { m_Visto = 0; m_Saludado = false; m_Siguiente = Time.time + esperaAlLlegar; m_Mylo.Sentar(); }

        void Update()
        {
            var cam = Camera.main;
            if (!cam || Time.time < m_Siguiente) return;
            bool cerca = (cam.transform.position - transform.position).sqrMagnitude < distanciaRisa * distanciaRisa;
            if (m_Saludado && !cerca) return;
            m_Visto = m_Mylo.LoVe(cam.transform, 25f) ? m_Visto + Time.deltaTime : 0;
            if (m_Visto < esperaPrimeraRisa) return;
            m_Saludado = true;
            m_Visto = 0;
            m_Siguiente = Time.time + descanso;
            m_Mylo.Reir();
        }
    }
}
