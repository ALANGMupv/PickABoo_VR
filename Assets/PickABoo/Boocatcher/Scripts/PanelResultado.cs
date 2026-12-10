using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Tarjeta que aparece delante del jugador al terminar una captura: título, estrellas (0-3),
    /// tiempo, tirones, perfectos y combo, y un consejo si se escapó o faltan estrellas.
    /// Va un poco por debajo de la mirada para no tapar al siguiente fantasma y se va sola.
    /// Usa tiempo real (funciona durante la cámara lenta). La lanza <see cref="FantasmaCapturable"/>.
    /// </summary>
    public class PanelResultado : MonoBehaviour
    {
        const float k_Duracion = 4.5f;
        static PanelResultado s_Actual;
        static Material s_Mat;
        static Mesh s_Estrella;

        Transform[] m_Estrellas;
        bool[] m_Llenas;
        Boocatcher m_Captor;
        float m_T;
        int m_Sonadas;

        // ---------------------------------------------------------------- API

        public static void Mostrar(FantasmaCapturable f, bool capturado, Boocatcher captor)
        {
            var cam = Camera.main ? Camera.main.transform : null;
            if (f == null || cam == null) return;
            if (s_Actual != null) Destroy(s_Actual.gameObject);

            Vector3 frente = cam.forward; frente.y = 0f;
            if (frente.sqrMagnitude < 0.01f) frente = Vector3.forward;
            frente.Normalize();
            var go = new GameObject("PanelResultado");
            go.transform.position = cam.position + frente * 1.1f + Vector3.up * -0.32f;
            go.transform.rotation = Quaternion.LookRotation(frente);
            go.transform.localScale = Vector3.zero;
            s_Actual = go.AddComponent<PanelResultado>();
            s_Actual.Construir(f, capturado, captor);
        }

        /// <summary>0 si se escapó; 3 = sin perder tirones y al menos la mitad perfectos.</summary>
        public static int Estrellas(FantasmaCapturable f, bool capturado)
        {
            if (!capturado) return 0;
            int ganados = f.TironesGanados, perdidos = f.TironesPerdidos;
            if (perdidos == 0 && f.Perfectos * 2 >= ganados) return 3;
            if (perdidos <= 1) return 2;
            return 1;
        }

        // ---------------------------------------------------------------- construcción

        void Construir(FantasmaCapturable f, bool capturado, Boocatcher captor)
        {
            m_Captor = captor;
            int estrellas = Estrellas(f, capturado);
            string nombre = f.perfil ? f.perfil.nombre : "Fantasma";
            Color colorNombre = f.perfil ? Color.Lerp(f.perfil.color, Color.white, 0.2f) : Color.white;

            // fondo
            Fondo(new Vector3(0f, 0f, 0.01f), new Vector2(1.0f, 0.5f), new Color(0.05f, 0.02f, 0.1f, 0.82f));
            Fondo(new Vector3(0f, 0.235f, 0.009f), new Vector2(1.0f, 0.03f), capturado ? new Color(1f, 0.8f, 0.3f, 0.9f) : new Color(1f, 0.35f, 0.3f, 0.9f));

            Texto(capturado ? "¡ATRAPADO!" : "SE ESCAPÓ", new Vector3(0f, 0.17f, 0f), 1.5f,
                  capturado ? new Color(1f, 0.82f, 0.3f) : new Color(1f, 0.45f, 0.4f));
            Texto(nombre, new Vector3(0f, 0.105f, 0f), 0.8f, colorNombre);

            // estrellas
            m_Estrellas = new Transform[3];
            m_Llenas = new bool[3];
            for (int i = 0; i < 3; i++)
            {
                m_Llenas[i] = i < estrellas;
                m_Estrellas[i] = Estrella(new Vector3((i - 1) * 0.12f, 0.025f, -0.002f),
                    m_Llenas[i] ? new Color(1f, 0.82f, 0.2f, 1f) : new Color(0.3f, 0.26f, 0.38f, 1f));
                m_Estrellas[i].localScale = Vector3.zero;
            }

            int total = f.TironesGanados + f.TironesPerdidos;
            Texto($"Tiempo {f.TiempoEnganchado:0.0} s    Tirones {f.TironesGanados}/{total}\n" +
                  $"Perfectos {f.Perfectos}    Combo máx x{Mathf.Max(1, f.ComboMaximo)}",
                  new Vector3(0f, -0.085f, 0f), 0.5f, new Color(0.9f, 0.9f, 1f));

            string consejo = Consejo(f, capturado, estrellas);
            if (consejo != null) Texto(consejo, new Vector3(0f, -0.185f, 0f), 0.38f, new Color(0.6f, 0.95f, 1f));
        }

        static string Consejo(FantasmaCapturable f, bool capturado, int estrellas)
        {
            if (!capturado)
                return f.CuerdaRota ? "Consejo: cuando diga ¡TIRA!, jala el arma hacia ti"
                                    : "Consejo: no dejes de apuntarle";
            if (estrellas >= 3) return "¡Captura perfecta!";
            if (f.TironesPerdidos > 1) return "Para más estrellas: no pierdas ningún tirón";
            return "Para más estrellas: jala nada más salga ¡TIRA!";
        }

        void Fondo(Vector3 pos, Vector2 tam, Color color)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyImmediate(q.GetComponent<Collider>());
            q.name = "Fondo";
            q.transform.SetParent(transform, false);
            q.transform.localPosition = pos;
            q.transform.localScale = new Vector3(tam.x, tam.y, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_Color", color);
            r.SetPropertyBlock(mpb);
        }

        Transform Estrella(Vector3 pos, Color color)
        {
            var go = new GameObject("Estrella");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = MallaEstrella();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_Color", color);
            r.SetPropertyBlock(mpb);
            return go.transform;
        }

        void Texto(string texto, Vector3 pos, float tamano, Color color)
        {
            TextMeshPro t = TextoFlotante.CrearTexto("Texto", transform, tamano, color);
            t.text = texto;
            t.transform.localPosition = pos;
            t.transform.localRotation = Quaternion.identity;
        }

        static Material Material()
        {
            if (s_Mat != null) return s_Mat;
            s_Mat = new Material(Shader.Find("Sprites/Default")) { name = "PanelResultado" };
            s_Mat.renderQueue = 3990;   // justo antes que los textos (4000)
            return s_Mat;
        }

        /// <summary>Estrella de 5 puntas plana, mirando a -Z (hacia el jugador). Radio 5 cm.</summary>
        static Mesh MallaEstrella()
        {
            if (s_Estrella != null) return s_Estrella;
            var v = new Vector3[11];
            v[0] = Vector3.zero;
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? 0.05f : 0.021f;
                v[i + 1] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            }
            var tris = new int[30];
            for (int i = 0; i < 10; i++)
            {
                tris[i * 3] = 0;
                tris[i * 3 + 1] = 1 + (i + 1) % 10;
                tris[i * 3 + 2] = 1 + i;
            }
            s_Estrella = new Mesh { name = "Estrella", vertices = v, triangles = tris };
            s_Estrella.RecalculateNormals();
            s_Estrella.RecalculateBounds();
            return s_Estrella;
        }

        // ---------------------------------------------------------------- animación

        void Update()
        {
            m_T += Time.unscaledDeltaTime;
            // entra con salto y se va encogiéndose
            float escala = m_T < 0.25f ? Rebote(m_T / 0.25f)
                         : m_T > k_Duracion - 0.25f ? Mathf.Clamp01((k_Duracion - m_T) / 0.25f) : 1f;
            transform.localScale = Vector3.one * escala;

            // estrellas una a una, con campanita las ganadas
            for (int i = 0; i < m_Estrellas.Length; i++)
            {
                float ti = m_T - (0.45f + i * 0.28f);
                if (ti < 0f) continue;
                float e = Rebote(Mathf.Clamp01(ti / 0.22f)) * (m_Llenas[i] ? 1.2f : 0.9f);
                m_Estrellas[i].localScale = Vector3.one * e;
                if (m_Llenas[i]) m_Estrellas[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 3f + i) * 6f);
                if (i >= m_Sonadas)
                {
                    m_Sonadas = i + 1;
                    if (m_Llenas[i] && m_Captor != null) m_Captor.SonarEstrella(i);
                }
            }

            if (m_T >= k_Duracion) Destroy(gameObject);
        }

        /// <summary>0→1 pasándose un poco (salto de dibujo animado).</summary>
        static float Rebote(float k)
        {
            k = Mathf.Clamp01(k);
            return 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
        }

        void OnDestroy()
        {
            if (s_Actual == this) s_Actual = null;
        }
    }
}
