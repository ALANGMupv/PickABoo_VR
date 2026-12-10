using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Efectos de luz del Boocatcher: brillo y luz en la boquilla que crecen con el motor, anillo de destello
    /// al capturar, y bolitas de colores girando dentro del depósito (una por fantasma atrapado).
    /// Lo crea y lo maneja el <see cref="Boocatcher"/>; no hace falta ponerlo a mano.
    /// </summary>
    public class BrilloBoocatcher : MonoBehaviour
    {
        public Transform boquilla;
        public Transform deposito;
        public Material materialBase;            // aditivo (Chispas_Ectoplasma)
        public Color colorBrillo = new Color(0.55f, 1f, 0.9f, 1f);
        public bool usarLuz = true;
        public int maxBolitas = 10;

        Transform m_Glow, m_Camara;
        Renderer m_GlowRenderer;
        Light m_Luz;
        LineRenderer m_Anillo;
        Material m_MatGlow, m_MatLinea, m_MatBolita;
        MaterialPropertyBlock m_Mpb;
        float m_Motor, m_Destello, m_TAnillo = -1f, m_AnilloGrande;
        Color m_ColorDestello;

        class Bolita { public Transform t; public float angulo, velocidad, radio, altura, fase, aparecer; }
        readonly List<Bolita> m_Bolitas = new List<Bolita>();

        const int k_PuntosAnillo = 40;

        public void Iniciar()
        {
            m_Mpb = new MaterialPropertyBlock();
            if (Camera.main) m_Camara = Camera.main.transform;
            if (materialBase == null || boquilla == null) return;

            m_MatGlow = new Material(materialBase) { name = "BrilloBoquilla" };
            m_MatGlow.SetTexture("_BaseMap", TexturaRadial());
            m_MatLinea = new Material(materialBase) { name = "LineaSuave" };
            m_MatLinea.SetTexture("_BaseMap", TexturaLinea());
            m_MatBolita = new Material(materialBase) { name = "BolitaDeposito" };
            m_MatBolita.SetTexture("_BaseMap", TexturaRadial());

            // brillo de la boquilla: un plano que siempre mira al jugador
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
            g.name = "BrilloBoquilla";
            Destroy(g.GetComponent<Collider>());
            m_Glow = g.transform;
            m_Glow.SetParent(boquilla, false);
            m_GlowRenderer = g.GetComponent<Renderer>();
            m_GlowRenderer.sharedMaterial = m_MatGlow;
            m_GlowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_GlowRenderer.receiveShadows = false;

            if (usarLuz)
            {
                m_Luz = new GameObject("LuzBoquilla").AddComponent<Light>();
                m_Luz.transform.SetParent(boquilla, false);
                m_Luz.transform.localPosition = new Vector3(0f, 0f, 0.05f);
                m_Luz.type = LightType.Point;
                m_Luz.range = 1.4f;
                m_Luz.shadows = LightShadows.None;
                m_Luz.color = colorBrillo;
                m_Luz.intensity = 0f;
            }

            // anillo que se expande al capturar
            m_Anillo = new GameObject("AnilloDestello").AddComponent<LineRenderer>();
            m_Anillo.transform.SetParent(boquilla, false);
            m_Anillo.useWorldSpace = false;
            m_Anillo.loop = true;
            m_Anillo.positionCount = k_PuntosAnillo;
            m_Anillo.sharedMaterial = m_MatLinea;
            m_Anillo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Anillo.enabled = false;
        }

        /// <summary>Cada frame: potencia del motor (0-1).</summary>
        public void Actualizar(float motor) => m_Motor = motor;

        /// <summary>Fogonazo de luz en la boquilla; grande = captura (con anillo).</summary>
        public void Destello(Color color, float fuerza, bool anillo)
        {
            m_ColorDestello = color;
            m_Destello = Mathf.Max(m_Destello, fuerza);
            if (anillo) { m_TAnillo = 0f; m_AnilloGrande = fuerza; }
        }

        // cargas de rayo (Boozy): bolitas que orbitan la boquilla chisporroteando
        readonly List<Transform> m_Cargas = new List<Transform>();
        Color m_ColorCargas = Color.yellow;

        /// <summary>Muestra 'n' cargas de rayo alrededor de la boquilla (0 = ninguna).</summary>
        public void FijarCargas(int n, Color color)
        {
            m_ColorCargas = color;
            while (m_Cargas.Count > n) { var t = m_Cargas[m_Cargas.Count - 1]; m_Cargas.RemoveAt(m_Cargas.Count - 1); if (t) Destroy(t.gameObject); }
            while (m_Cargas.Count < n && boquilla != null && m_MatBolita != null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "CargaRayo";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(boquilla, false);
                var r = go.GetComponent<Renderer>();
                r.sharedMaterial = m_MatBolita;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Cargas.Add(go.transform);
            }
        }

        void ActualizarCargas(float t)
        {
            if (m_Cargas.Count == 0) return;
            float lleno = m_Cargas.Count >= 3 ? 1f : 0f;
            for (int i = 0; i < m_Cargas.Count; i++)
            {
                var c = m_Cargas[i];
                if (c == null) continue;
                float a = t * (4f + 3f * lleno) + i * Mathf.PI * 2f / 3f;
                c.localPosition = new Vector3(Mathf.Cos(a) * 0.06f, Mathf.Sin(a) * 0.06f, 0.02f + 0.01f * Mathf.Sin(t * 9f + i));
                float chisporrotea = Random.value < 0.15f ? 1.5f : 1f;
                c.localScale = Vector3.one * 0.028f * chisporrotea * (1f + 0.3f * lleno * Mathf.Sin(t * 20f));
                var r = c.GetComponent<Renderer>();
                m_Mpb.Clear();
                m_Mpb.SetColor("_BaseColor", m_ColorCargas * (1.4f + lleno));
                r.SetPropertyBlock(m_Mpb);
            }
        }

        /// <summary>Añade una bolita del color del fantasma al depósito.</summary>
        public void AgregarBolita(Color color)
        {
            if (deposito == null || m_MatBolita == null) return;
            if (m_Bolitas.Count >= maxBolitas) { Destroy(m_Bolitas[0].t.gameObject); m_Bolitas.RemoveAt(0); }
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Bolita";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(deposito, false);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m_MatBolita;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (color.r > 0.95f && color.g > 0.95f && color.b > 0.95f) color = colorBrillo;   // los blancos, color ectoplasma
            m_Mpb.Clear();
            m_Mpb.SetColor("_BaseColor", color * 1.1f);
            r.SetPropertyBlock(m_Mpb);
            m_Bolitas.Add(new Bolita
            {
                t = go.transform,
                angulo = Random.value * 360f,
                velocidad = Random.Range(90f, 200f) * (Random.value < 0.5f ? -1f : 1f),
                radio = Random.Range(0.12f, 0.28f),
                altura = Random.Range(-0.15f, 0.15f),
                fase = Random.value * 10f,
                aparecer = 0f
            });
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float t = Time.time;
            ActualizarCargas(Time.unscaledTime);
            m_Destello = Mathf.MoveTowards(m_Destello, 0f, dt * 3f);

            // brillo y luz de la boquilla
            if (m_Glow != null)
            {
                float intensidad = m_Motor * 0.6f * (0.8f + 0.2f * Mathf.PerlinNoise(t * 12f, 0.7f)) + m_Destello * 0.7f;
                m_GlowRenderer.enabled = intensidad > 0.02f;
                if (m_GlowRenderer.enabled)
                {
                    if (m_Camara == null && Camera.main) m_Camara = Camera.main.transform;
                    if (m_Camara) m_Glow.rotation = Quaternion.LookRotation(m_Glow.position - m_Camara.position);
                    float tam = 0.04f + 0.07f * m_Motor + 0.1f * m_Destello;
                    m_Glow.localScale = Vector3.one * tam / Mathf.Max(0.0001f, boquilla.lossyScale.x);
                    Color c = Color.Lerp(colorBrillo, m_ColorDestello, Mathf.Clamp01(m_Destello * 2f)) * Mathf.Min(1.2f, intensidad);
                    c.a = 1f;
                    m_GlowRenderer.GetPropertyBlock(m_Mpb);
                    m_Mpb.SetColor("_BaseColor", c);
                    m_GlowRenderer.SetPropertyBlock(m_Mpb);
                }
                if (m_Luz)
                {
                    m_Luz.intensity = m_Motor * 0.4f + m_Destello * 1.5f;
                    m_Luz.color = Color.Lerp(colorBrillo, m_ColorDestello, Mathf.Clamp01(m_Destello * 2f));
                }
            }

            // anillo
            if (m_Anillo != null && m_TAnillo >= 0f)
            {
                m_TAnillo += dt;
                const float dur = 0.45f;
                float k = m_TAnillo / dur;
                if (k >= 1f) { m_Anillo.enabled = false; m_TAnillo = -1f; }
                else
                {
                    m_Anillo.enabled = true;
                    float escala = Mathf.Max(0.0001f, boquilla.lossyScale.x);
                    float radio = (0.04f + 0.32f * m_AnilloGrande * (1f - (1f - k) * (1f - k))) / escala;
                    for (int i = 0; i < k_PuntosAnillo; i++)
                    {
                        float a = i / (float)k_PuntosAnillo * Mathf.PI * 2f;
                        m_Anillo.SetPosition(i, new Vector3(Mathf.Cos(a) * radio, Mathf.Sin(a) * radio, 0.02f / escala));
                    }
                    m_Anillo.widthMultiplier = 0.02f * (1f - k);
                    Color c = m_ColorDestello * 1.1f; c.a = 0.8f * (1f - k);
                    m_Anillo.startColor = m_Anillo.endColor = c;
                }
            }

            // bolitas del depósito
            for (int i = 0; i < m_Bolitas.Count; i++)
            {
                var b = m_Bolitas[i];
                b.angulo += b.velocidad * dt;
                b.aparecer = Mathf.Min(1f, b.aparecer + dt * 3f);
                float a = b.angulo * Mathf.Deg2Rad;
                float pop = b.aparecer < 1f ? Mathf.Sin(b.aparecer * Mathf.PI) * 0.6f + b.aparecer : 1f;
                b.t.localPosition = new Vector3(Mathf.Cos(a) * b.radio, b.altura + Mathf.Sin(t * 2f + b.fase) * 0.06f, Mathf.Sin(a) * b.radio);
                b.t.localScale = Vector3.one * 0.16f * pop * (1f + 0.1f * Mathf.Sin(t * 6f + b.fase));
            }
        }

        // ---------------------------------------------------------------- texturas generadas

        /// <summary>Punto de luz suave (centro brillante, bordes a 0).</summary>
        public static Texture2D TexturaRadial()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Radial" };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float v = Mathf.Clamp01(1f - d);
                    v = v * v * (0.6f + 0.4f * v * v);   // núcleo fuerte y halo suave
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, v));
                }
            tex.Apply();
            return tex;
        }

        /// <summary>Línea suave: uniforme a lo largo, se difumina hacia los bordes.</summary>
        public static Texture2D TexturaLinea()
        {
            const int w = 4, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Linea" };
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h * 2f - 1f;
                float a = Mathf.Exp(-v * v * 5f);
                for (int x = 0; x < w; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        /// <summary>Energía: vetas que se repiten a lo largo (se hace fluir moviendo la textura) y bordes suaves.</summary>
        public static Texture2D TexturaEnergia()
        {
            const int w = 256, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, name = "Energia" };
            const float dosPi = Mathf.PI * 2f;
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                // frecuencias enteras para que repita sin cortes
                float vetas = 0.5f + 0.25f * Mathf.Sin(dosPi * 3f * u) + 0.15f * Mathf.Sin(dosPi * 7f * u + 1.3f) + 0.1f * Mathf.Sin(dosPi * 13f * u + 0.4f);
                float pulso = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(dosPi * 5f * u), 6f);   // nudos brillantes que viajan
                for (int y = 0; y < h; y++)
                {
                    float v = (y + 0.5f) / h * 2f - 1f;
                    // el centro de la línea serpentea un poco para que no parezca un tubo
                    float centro = 0.18f * Mathf.Sin(dosPi * 4f * u + 2f);
                    float borde = Mathf.Exp(-(v - centro) * (v - centro) * 4f);
                    float a = Mathf.Clamp01(borde * (0.35f + 0.65f * vetas) + borde * pulso * 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        void OnDestroy()
        {
            if (m_MatGlow) Destroy(m_MatGlow);
            if (m_MatLinea) Destroy(m_MatLinea);
            if (m_MatBolita) Destroy(m_MatBolita);
        }
    }
}
