using System.Collections;
using PickABoo.Jugador;
using PickABoo.Sonido;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PickABoo.Menu
{
    /// <summary>
    /// Libro de instrucciones: se abre al cogerlo, pasa páginas con el gatillo o con las flechas,
    /// y se cierra al soltarlo (ObjetoEncantado lo devuelve a la mesa).
    /// Las páginas usan el asset Book-Page Curl (Book + AutoFlip), el mismo del juego AR.
    /// </summary>
    [RequireComponent(typeof(ObjetoEncantado))]
    public class LibroInstrucciones : MonoBehaviour
    {
        public Transform bisagraTapa;          // pivote de la tapa delantera (en el lomo)
        public float anguloAbierto = -178f;
        public CanvasGroup paginas;            // Canvas con el Book
        public AutoFlip pasaPaginas;
        public Button botonAnterior, botonSiguiente;
        [Tooltip("Colisión de la mitad que aparece al abrir el libro (para que la mano no la atraviese)")]
        public Collider colisionAbierto;
        public float duracionApertura = 0.45f;

        XRGrabInteractable m_Agarre;
        Coroutine m_Anim;
        float m_Abierto;   // 0 cerrado, 1 abierto
        ObjetoEncantado m_Encantado;
        int m_Pendiente;   // hoja pedida mientras otra se movía: 1 siguiente, -1 anterior

        void Awake()
        {
            m_Agarre = GetComponent<XRGrabInteractable>();
            m_Agarre.selectEntered.AddListener(_ => Animar(true));
            m_Agarre.selectExited.AddListener(a => Animar(false, ObjetoEncantado.ManoPerdida(a) ? ManoMando.EsperaMano : 0f));
            m_Agarre.activated.AddListener(_ => Siguiente());
            botonSiguiente.onClick.AddListener(Siguiente);
            botonAnterior.onClick.AddListener(Anterior);
            pasaPaginas.ControledBook.OnFlipStarted += SonarPagina;
            Aplicar(0f);
        }

        void OnDestroy()
        {
            if (pasaPaginas && Libro)
                Libro.OnFlipStarted -= SonarPagina;
        }

        void SonarPagina() => StartCoroutine(ReproducirPagina());

        IEnumerator ReproducirPagina()
        {
            yield return new WaitForSeconds(0.12f);
            if (m_Agarre.isSelected)
                AudioDemo.Efecto("sonidoPaginasLibro", transform.position, 0.48f, 1.12f, seguir: transform);
        }
        Book Libro => pasaPaginas.ControledBook ? pasaPaginas.ControledBook : pasaPaginas.GetComponent<Book>();

        // una sola hoja a la vez: ni gatillo ni flechas mientras otra se arrastra o cae
        bool PuedePasar => m_Abierto >= 0.99f && !Libro.Ocupado;

        public void Siguiente()
        {
            m_Pendiente = PuedePasar ? 0 : 1;
            if (!PuedePasar) return;
            if (Libro.currentPage >= Libro.TotalPageCount) return;
            pasaPaginas.FlipRightPage();
        }

        public void Anterior()
        {
            m_Pendiente = PuedePasar ? 0 : -1;
            if (!PuedePasar) return;
            pasaPaginas.FlipLeftPage();
        }

        void Update()
        {
            if (m_Pendiente == 0 || !PuedePasar) return;
            if (m_Pendiente > 0) Siguiente(); else Anterior();
        }

        /// <summary>
        /// Pellizco de la mano libre: tocando una página o apuntándola, la derecha avanza y la izquierda retrocede.
        /// Las flechas quedan fuera de las páginas y funcionan como botones normales.
        /// </summary>
        public bool PasarDonde(Vector3 pinza, Ray rayo)
        {
            if (!m_Agarre.isSelected || m_Abierto < 0.5f) return false;
            var panel = (RectTransform)Libro.transform;
            Vector3 p = panel.InverseTransformPoint(pinza);
            const float cerca = 0.1f;
            float margen = 0.03f / panel.lossyScale.x; // metros por fuera del borde que aún cuentan
            var r = panel.rect;
            if (Mathf.Abs(p.z) * panel.lossyScale.z > cerca ||
                p.x < r.xMin - margen || p.x > r.xMax + margen || p.y < r.yMin || p.y > r.yMax + margen)
            {
                if (!new Plane(panel.forward, panel.position).Raycast(rayo, out float d)) return false;
                p = panel.InverseTransformPoint(rayo.GetPoint(d));
                if (!r.Contains(p)) return false;
            }
            if (p.x > r.center.x) Siguiente(); else Anterior();
            return true;
        }

        // Si se suelta (o se cambia de mano) con una hoja a medio pasar, se deja el libro en su página
        // antes de que las páginas se oculten; si no, la hoja se quedaría doblada al volver a abrirlo.
        void Asentar()
        {
            if (!paginas.gameObject.activeInHierarchy) return;
            if (!Libro.Ocupado) return;
            pasaPaginas.Cancelar();
            Libro.Asentar();
        }

        void Animar(bool abrir, float espera = 0f)
        {
            m_Pendiente = 0;
            if (m_Anim != null) StopCoroutine(m_Anim);
            if (espera > 0f) { m_Anim = StartCoroutine(CerrarLuego(espera)); return; }
            if (abrir && m_Abierto >= 1f) return; // la mano ha reaparecido: sigue abierto
            Asentar();
            AudioDemo.Efecto("sonidoPaginasLibro", transform.position, 0.46f, abrir ? 0.95f : 0.82f, seguir: transform);
            m_Anim = StartCoroutine(Abrir(abrir ? 1f : 0f));
        }

        IEnumerator CerrarLuego(float espera)
        {
            yield return new WaitForSeconds(espera);
            Animar(false);
        }

        IEnumerator Abrir(float destino)
        {
            float inicio = m_Abierto;
            float d = duracionApertura * Mathf.Abs(destino - inicio);
            for (float t = 0; t < d; t += Time.deltaTime) { Aplicar(Mathf.Lerp(inicio, destino, Mathf.SmoothStep(0, 1, t / d))); yield return null; }
            Aplicar(destino);
        }

        void Aplicar(float k)
        {
            m_Abierto = k;
            bisagraTapa.localRotation = Quaternion.Euler(0, 0, anguloAbierto * k);
            // las páginas aparecen cuando la tapa ya ha pasado la vertical
            float a = Mathf.InverseLerp(0.45f, 0.9f, k);
            paginas.alpha = a;
            paginas.interactable = paginas.blocksRaycasts = a > 0.95f;
            if (a <= 0.001f && pasaPaginas) Asentar();
            paginas.gameObject.SetActive(a > 0.001f);
            if (colisionAbierto) colisionAbierto.enabled = k > 0.5f;
            // el brillo encantado se dibujaría por encima de las páginas: solo con el libro cerrado
            if (m_Encantado == null) m_Encantado = GetComponent<ObjetoEncantado>();
            if (m_Encantado) m_Encantado.MostrarAura(k < 0.05f);
        }
    }
}

