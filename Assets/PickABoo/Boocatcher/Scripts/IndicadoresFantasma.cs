using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Señales PROVISIONALES encima del fantasma mientras no tengamos caras de verdad:
    /// "!" cuando va a tirar y "¡TIRA!" mientras tira (por encima del fantasma y hacia el jugador, para que se lea), estrellas cuando está mareado,
    /// gotas de sudor y halo dorado cuando está agotado (remate). Lo añade solo <see cref="FantasmaCapturable"/>.
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public class IndicadoresFantasma : MonoBehaviour
    {
        /// <summary>Material para estrellas, gotas y halo (lo pone el Boocatcher).</summary>
        public static Material MaterialBrillo;

        static Material s_Neutro;
        /// <summary>
        /// El mismo material de brillo pero sin su tinte verde: el color lo pone el vértice (estelas, rayos, chispas).
        /// </summary>
        public static Material MaterialBrilloNeutro
        {
            get
            {
                if (s_Neutro != null) return s_Neutro;
                if (MaterialBrillo == null) return null;
                s_Neutro = new Material(MaterialBrillo) { name = "BrilloNeutro" };
                if (s_Neutro.HasProperty("_BaseColor")) s_Neutro.SetColor("_BaseColor", Color.white);
                if (s_Neutro.HasProperty("_Color")) s_Neutro.SetColor("_Color", Color.white);
                if (s_Neutro.HasProperty("_TintColor")) s_Neutro.SetColor("_TintColor", Color.white);
                return s_Neutro;
            }
        }

        static readonly Color k_Amarillo = new Color(1f, 0.85f, 0.2f);
        static readonly Color k_Naranja = new Color(1f, 0.45f, 0.15f);

        FantasmaCapturable m_F;
        Transform m_Raiz, m_Camara;
        TextMeshPro m_Exclamacion, m_Jala, m_Ayuda;
        float m_TEsperandoBrazo;
        Transform[] m_Estrellas, m_Gotas;
        LineRenderer m_Halo;
        bool m_AvisandoAntes;
        float m_TAviso;

        void Start()
        {
            m_F = GetComponent<FantasmaCapturable>();
            if (Camera.main) m_Camara = Camera.main.transform;
            m_Raiz = new GameObject("Indicadores_" + name).transform;

            m_Exclamacion = TextoFlotante.CrearTexto("Exclamacion", m_Raiz, 4f, k_Amarillo);
            m_Exclamacion.text = "!";
            m_Jala = TextoFlotante.CrearTexto("Tira", m_Raiz, 1.6f, Color.white);
            m_Jala.text = "¡TIRA!";
            m_Ayuda = TextoFlotante.CrearTexto("Ayuda", m_Raiz, 1.3f, Color.white);

            m_Estrellas = new Transform[3];
            for (int i = 0; i < 3; i++) m_Estrellas[i] = Bolita("Estrella", 0.045f, k_Amarillo * 2f);
            m_Gotas = new Transform[2];
            for (int i = 0; i < 2; i++) m_Gotas[i] = Bolita("Gota", 0.035f, new Color(0.5f, 0.8f, 1f) * 1.5f);

            if (MaterialBrillo)
            {
                m_Halo = new GameObject("Halo").AddComponent<LineRenderer>();
                m_Halo.transform.SetParent(m_Raiz, false);
                m_Halo.useWorldSpace = false;
                m_Halo.loop = true;
                m_Halo.positionCount = 32;
                for (int i = 0; i < 32; i++)
                {
                    float a = i / 32f * Mathf.PI * 2f;
                    m_Halo.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                }
                m_Halo.sharedMaterial = MaterialBrillo;
                m_Halo.widthMultiplier = 0.025f;
                m_Halo.startColor = m_Halo.endColor = new Color(1f, 0.8f, 0.25f, 1f);
                m_Halo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Ocultar();
        }

        Transform Bolita(string nombre, float tamano, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = nombre;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(m_Raiz, false);
            go.transform.localScale = Vector3.one * tamano;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (MaterialBrillo)
            {
                r.sharedMaterial = MaterialBrillo;
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_BaseColor", color);
                r.SetPropertyBlock(mpb);
            }
            return go.transform;
        }

        void Ocultar()
        {
            if (m_Exclamacion) m_Exclamacion.gameObject.SetActive(false);
            if (m_Jala) m_Jala.gameObject.SetActive(false);
            if (m_Ayuda) m_Ayuda.gameObject.SetActive(false);
            if (m_Estrellas != null) foreach (var e in m_Estrellas) e.gameObject.SetActive(false);
            if (m_Gotas != null) foreach (var g in m_Gotas) g.gameObject.SetActive(false);
            if (m_Halo) m_Halo.enabled = false;
        }

        void LateUpdate()
        {
            if (m_F == null || m_Raiz == null) return;
            if (m_F.EstadoActual == FantasmaCapturable.Estado.Capturado || m_F.EstadoActual == FantasmaCapturable.Estado.Escapado)
            {
                Ocultar();
                return;
            }
            float alto = m_F.perfil ? m_F.perfil.altura : 0.7f;
            Vector3 cabeza = m_F.transform.position + Vector3.up * alto * 0.55f;
            m_Raiz.position = cabeza;
            if (m_Camara == null && Camera.main) m_Camara = Camera.main.transform;
            Quaternion mirar = Quaternion.identity;
            if (m_Camara)
            {
                Vector3 d = cabeza - m_Camara.position;
                if (d.sqrMagnitude > 0.0001f) mirar = Quaternion.LookRotation(d);
            }
            float t = Time.time;
            // los textos van por encima de la cabeza y un poco hacia el jugador: no tapan ni se mezclan con el fantasma
            Vector3 haciaJugador = m_Camara ? (m_Camara.position - cabeza) : Vector3.zero;
            haciaJugador = haciaJugador.sqrMagnitude > 0.0001f ? haciaJugador.normalized * 0.3f : Vector3.zero;
            Vector3 baseTextos = cabeza + haciaJugador + Vector3.up * 0.12f;
            // bajo el techo: si no caben encima de la cabeza, bajan y se adelantan hacia el jugador (delante de la cara)
            float tope = TextoFlotante.Techo(cabeza) - 0.5f;   // lo que ocupan "!" + "¡TIRA!" por encima de la base
            if (baseTextos.y > tope)
            {
                float bajar = baseTextos.y - tope;
                baseTextos.y = tope;
                if (haciaJugador.sqrMagnitude > 0f) baseTextos += haciaJugador.normalized * Mathf.Min(0.25f, bajar);
            }

            // "!" mientras avisa y tira (naranja al tirar, se apaga según le vas ganando)
            bool aviso = m_F.Avisando, tirando = m_F.Tirando;
            if (aviso && !m_AvisandoAntes) m_TAviso = 0f;
            m_AvisandoAntes = aviso;
            m_TAviso += Time.deltaTime;
            bool verExcl = aviso || (tirando && m_F.ProgresoContra < 0.95f);
            m_Exclamacion.gameObject.SetActive(verExcl);
            if (verExcl)
            {
                // encima del "¡TIRA!" cuando están los dos
                m_Exclamacion.transform.position = baseTextos + Vector3.up * (tirando ? 0.34f : 0.18f);
                m_Exclamacion.transform.rotation = mirar;
                float salto = aviso ? 1f + 0.5f * Mathf.Exp(-m_TAviso * 10f) : 1f + 0.12f * Mathf.Sin(t * 30f);
                m_Exclamacion.transform.localScale = Vector3.one * salto;
                m_Exclamacion.text = m_F.TironEpico ? "!!" : "!";
                if (m_F.TironEpico) m_Exclamacion.transform.localScale *= 1.4f;
                m_Exclamacion.color = m_F.TironDeRemate ? new Color(1f, 0.8f, 0.25f) : m_F.TironEpico ? new Color(1f, 0.4f, 0.85f) : aviso ? k_Amarillo : k_Naranja;
                m_Exclamacion.alpha = tirando ? 1f - m_F.ProgresoContra * 0.7f : 1f;
            }

            // "¡TIRA!" mientras tira (más grande y rosa en los épicos, dorado en el remate)
            bool verJala = tirando && m_F.ProgresoContra < 1f;
            m_Jala.gameObject.SetActive(verJala);
            if (verJala)
            {
                bool fuerte = m_F.TironDeRemate || m_F.TironEpico;
                m_Jala.text = fuerte ? "¡TIRA FUERTE!" : "¡TIRA!";
                m_Jala.color = m_F.TironDeRemate ? new Color(1f, 0.85f, 0.35f) : m_F.TironEpico ? new Color(1f, 0.6f, 0.92f) : Color.white;
                m_Jala.transform.position = baseTextos;
                m_Jala.transform.rotation = mirar;
                m_Jala.transform.localScale = Vector3.one * (fuerte ? 1.2f : 1f) * (1f + 0.15f * Mathf.Abs(Mathf.Sin(t * 12f)));
            }

            // ayudas para entender el gesto
            m_TEsperandoBrazo = m_F.EsperandoBrazo ? m_TEsperandoBrazo + Time.deltaTime : 0f;
            float ahora = Time.unscaledTime;
            string ayuda = null; Color colorAyuda = Color.white; Vector3 posAyuda = baseTextos;
            if (tirando && ahora - m_F.TiempoTiroMal < 0.9f)
            {
                ayuda = "¡HACIA TI!"; colorAyuda = new Color(0.55f, 1f, 0.95f);
                posAyuda = baseTextos - Vector3.up * 0.16f;                               // debajo del "¡TIRA!"
            }
            else if (aviso && ahora - m_F.TiempoTiroAntes < 0.9f)
            {
                ayuda = "¡ESPERA!"; colorAyuda = new Color(1f, 0.75f, 0.3f);              // donde saldrá el "¡TIRA!"
            }
            else if (m_F.Enojado || m_TEsperandoBrazo > 0.35f
                     || (m_F.EstadoActual == FantasmaCapturable.Estado.Atrapado && m_F.SinSuccion > 0.25f))
            {
                ayuda = "¡APUNTA!";
                colorAyuda = m_F.Enojado ? new Color(1f, 0.45f, 0.3f) : new Color(0.7f, 0.95f, 1f);
                // se mueve hacia el fantasma (lejos de ti): el gesto que tienes que hacer
                Vector3 alFantasma = haciaJugador.sqrMagnitude > 0f ? -haciaJugador.normalized : Vector3.zero;
                posAyuda = baseTextos + alFantasma * (0.08f * Mathf.Repeat(t * 1.5f, 1f));
            }
            m_Ayuda.gameObject.SetActive(ayuda != null);
            if (ayuda != null)
            {
                m_Ayuda.text = ayuda;
                m_Ayuda.color = colorAyuda;
                m_Ayuda.transform.position = posAyuda;
                m_Ayuda.transform.rotation = mirar;
                m_Ayuda.transform.localScale = m_F.Enojado && ayuda == "¡APUNTA!"
                    ? Vector3.one * (1.35f + 0.15f * Mathf.Sin(t * 14f))   // berrinche: grande y latiendo
                    : Vector3.one * (1f + 0.08f * Mathf.Sin(t * 10f));
            }

            // estrellas girando cuando está mareado
            bool mareado = m_F.Mareado || m_F.Aturdido;
            for (int i = 0; i < m_Estrellas.Length; i++)
            {
                m_Estrellas[i].gameObject.SetActive(mareado);
                if (!mareado) continue;
                float a = t * 6f + i * Mathf.PI * 2f / m_Estrellas.Length;
                m_Estrellas[i].localPosition = new Vector3(Mathf.Cos(a) * alto * 0.3f, 0.03f + 0.02f * Mathf.Sin(a * 2f), Mathf.Sin(a) * alto * 0.3f);
            }

            // agotado: gotas de sudor que caen y halo dorado
            bool agotado = m_F.EnRemate && !mareado;
            for (int i = 0; i < m_Gotas.Length; i++)
            {
                m_Gotas[i].gameObject.SetActive(agotado);
                if (!agotado) continue;
                float ciclo = Mathf.Repeat(t * 1.6f + i * 0.5f, 1f);
                float lado = i == 0 ? -1f : 1f;
                Vector3 local = new Vector3(lado * alto * 0.32f, -ciclo * alto * 0.3f, 0f);
                m_Gotas[i].position = cabeza + mirar * local;
            }
            if (m_Halo)
            {
                m_Halo.enabled = m_F.EnRemate || m_F.TironDeRemate;
                if (m_Halo.enabled)
                {
                    m_Halo.transform.localPosition = new Vector3(0f, 0.05f + 0.015f * Mathf.Sin(t * 5f), 0f);
                    m_Halo.transform.localScale = Vector3.one * alto * (0.28f + 0.03f * Mathf.Sin(t * 8f));
                    m_Halo.transform.localRotation = Quaternion.Euler(0f, t * 90f, 0f);
                }
            }
        }

        void OnDestroy()
        {
            if (m_Raiz) Destroy(m_Raiz.gameObject);
        }
    }
}
