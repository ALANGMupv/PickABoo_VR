using PickABoo.AjustesSonido;
using PickABoo.Sonido;
using UnityEngine;

namespace PickABoo.Mylo
{
    /// <summary>
    /// Mylo: sus animaciones, su risa y la cabeza que sigue al jugador cuando está sentado.
    /// Quién decide cuándo aparece es <see cref="MyloSustos"/> (casa) o <see cref="MyloEspectador"/> (sótano).
    /// </summary>
    public class MyloPersonaje : MonoBehaviour
    {
        public Animator animador;
        public Transform cabeza;
        [Tooltip("Mancha oscura bajo los pies; solo se ve de pie")]
        public GameObject sombra;
        [Range(0, 1)] public float volumenRisa = 0.85f;
        [Tooltip("Distancia a la que deja de oírse la risa")]
        public float alcanceRisa = 16f;
        [Tooltip("Lo máximo que gira la cabeza para mirarte")]
        public float giroCabeza = 70f;
        [Tooltip("Lo que tapa la vista")]
        public LayerMask paredes = 1;

        static readonly int k_Correr = Animator.StringToHash("Correr");
        static readonly int k_Sentado = Animator.StringToHash("Sentado");
        static readonly int k_Reir = Animator.StringToHash("Reir");

        AudioSource m_Risa;
        bool m_Sentado;
        float m_Giro, m_Alza;

        void CrearRisa()
        {
            if (m_Risa) return;
            m_Risa = AudioDemo.CrearFuente(transform, "Risa de Mylo", CategoriaAudio.Efectos, volumenRisa, 1f, alcanceRisa);
            m_Risa.transform.localPosition = Vector3.up * 0.8f;
            m_Risa.minDistance = 1.5f;
            m_Risa.clip = AudioDemo.Clip("risaMylo");
        }

        public void Correr()
        {
            m_Sentado = false;
            if (sombra) sombra.SetActive(true);
            animador.Play(k_Correr, 0, 0);
        }

        public void Sentar()
        {
            m_Sentado = true;
            m_Giro = m_Alza = 0;
            if (sombra) sombra.SetActive(false);
            animador.Play(k_Sentado, 0, Random.value);
        }

        /// <summary>Suelta la risa. Sentado, además se ríe con todo el cuerpo.</summary>
        public void Reir()
        {
            CrearRisa();
            if (m_Risa.isPlaying) return;
            m_Risa.pitch = Random.Range(0.94f, 1.02f);
            m_Risa.Play();
            if (m_Sentado) animador.CrossFadeInFixedTime(k_Reir, 0.12f);
        }

        /// <summary>El jugador lo tiene a la vista: dentro del ángulo indicado y sin paredes por medio.</summary>
        public bool LoVe(Transform camara, float angulo) => SeVe(camara, transform.position, angulo, paredes, m_Sentado);

        /// <summary>Se vería a Mylo (cabeza o cuerpo) si estuviera de pie en ese punto.</summary>
        public static bool SeVe(Transform camara, Vector3 pies, float angulo, LayerMask paredes, bool enSillon = false)
        {
            Vector3 ojo = camara.position, dir = pies + Vector3.up * 0.7f - ojo;
            if (dir.sqrMagnitude > 1f && Vector3.Angle(camara.forward, dir) > angulo) return false;
            // La colisión del sillón lo envuelve: ahí se deja un margen para que no cuente como pared
            float margen = enSillon ? 0.75f : 0.1f;
            return Libre(ojo, pies + Vector3.up * 0.95f, paredes, margen) || Libre(ojo, pies + Vector3.up * 0.45f, paredes, margen);
        }

        static bool Libre(Vector3 a, Vector3 b, LayerMask paredes, float margen)
        {
            Vector3 d = b - a;
            float largo = d.magnitude;
            if (largo <= margen + 0.05f) return true;
            return !Physics.Raycast(a, d / largo, largo - margen, paredes, QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            if (!m_Sentado || !cabeza) return;
            var cam = Camera.main;
            float giro = 0, alza = 0;
            if (cam)
            {
                Vector3 l = transform.InverseTransformPoint(cam.transform.position) - transform.InverseTransformPoint(cabeza.position);
                giro = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, -giroCabeza, giroCabeza);
                alza = Mathf.Clamp(-Mathf.Atan2(l.y, new Vector2(l.x, l.z).magnitude) * Mathf.Rad2Deg, -30f, 20f);
            }
            float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
            m_Giro = Mathf.Lerp(m_Giro, giro, k);
            m_Alza = Mathf.Lerp(m_Alza, alza, k);
            Quaternion mira = transform.rotation * Quaternion.Euler(m_Alza, m_Giro, 0) * Quaternion.Inverse(transform.rotation);
            cabeza.rotation = mira * cabeza.rotation;
        }
    }
}
