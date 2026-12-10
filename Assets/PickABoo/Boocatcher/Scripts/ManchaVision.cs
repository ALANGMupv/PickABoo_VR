using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Salpicón de ectoplasma en la vista cuando un ataque del jefe te da: tapa parte de lo que ves,
    /// gotea hacia abajo y se desvanece en ~2 s. Va pegado a la cámara (tiempo real).
    /// </summary>
    public class ManchaVision : MonoBehaviour
    {
        const float k_Duracion = 2.2f;
        static ManchaVision s_Instancia;
        static Texture2D[] s_Texturas;

        MeshRenderer m_Render;
        MaterialPropertyBlock m_Mpb;
        Color m_Color;
        Vector3 m_Inicio;
        float m_T = 99f;

        /// <summary>Te ha dado un ataque: salpica la vista con este color.</summary>
        public static void Salpicar(Color color)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (s_Instancia == null) s_Instancia = Crear(cam.transform);
            s_Instancia.Empezar(color);
        }

        static ManchaVision Crear(Transform camara)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyImmediate(q.GetComponent<Collider>());
            q.name = "ManchaVision";
            q.transform.SetParent(camara, false);
            var m = q.AddComponent<ManchaVision>();
            m.m_Render = q.GetComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default")) { name = "ManchaVision", renderQueue = 4001 };
            m.m_Render.sharedMaterial = mat;
            m.m_Render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m.m_Render.receiveShadows = false;
            m.m_Render.enabled = false;
            m.m_Mpb = new MaterialPropertyBlock();
            return m;
        }

        void Empezar(Color color)
        {
            if (s_Texturas == null) s_Texturas = new[] { Textura(1), Textura(2), Textura(3) };
            m_Color = color;
            m_T = 0f;
            // un poco descentrado cada vez
            m_Inicio = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(-0.03f, 0.04f), 0.3f);
            transform.localPosition = m_Inicio;
            transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f));
            transform.localScale = Vector3.one * 0.42f;
            m_Render.sharedMaterial.mainTexture = s_Texturas[Random.Range(0, s_Texturas.Length)];
            m_Render.enabled = true;
        }

        void LateUpdate()
        {
            if (!m_Render.enabled) return;
            m_T += Time.unscaledDeltaTime;
            float k = m_T / k_Duracion;
            if (k >= 1f) { m_Render.enabled = false; return; }
            // golpe: entra grande y se asienta; luego gotea hacia abajo y se desvanece
            float entrar = Mathf.Clamp01(m_T / 0.08f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.55f, 0.42f, entrar) * (1f + 0.15f * k);
            transform.localPosition = m_Inicio + Vector3.down * 0.06f * k * k;
            float alfa = k < 0.45f ? 0.9f : Mathf.Lerp(0.9f, 0f, (k - 0.45f) / 0.55f);
            m_Mpb.SetColor("_Color", new Color(m_Color.r, m_Color.g, m_Color.b, alfa * entrar));
            m_Render.SetPropertyBlock(m_Mpb);
        }

        /// <summary>Manchas redondas con gotas que caen, generadas por código.</summary>
        static Texture2D Textura(int semilla)
        {
            const int n = 128;
            var rnd = new System.Random(semilla * 7919);
            float R() => (float)rnd.NextDouble();
            var px = new float[n * n];
            // manchón central + salpicaduras + chorretones
            void Bola(float cx, float cy, float r)
            {
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n - cx, dy = (y + 0.5f) / n - cy;
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                        if (d < 1f) px[y * n + x] = Mathf.Max(px[y * n + x], Mathf.Clamp01((1f - d) * 3f));
                    }
            }
            Bola(0.5f, 0.55f, 0.22f + R() * 0.06f);
            for (int i = 0; i < 9; i++)
            {
                float a = R() * Mathf.PI * 2f, d = 0.2f + R() * 0.25f;
                Bola(0.5f + Mathf.Cos(a) * d, 0.55f + Mathf.Sin(a) * d, 0.03f + R() * 0.05f);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = 0.35f + R() * 0.3f, largo = 0.15f + R() * 0.25f;
                for (float t = 0; t < 1f; t += 0.05f) Bola(x, 0.45f - t * largo, 0.025f * (1f - t * 0.5f));
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Mancha" + semilla };
            var c = new Color32[n * n];
            for (int i = 0; i < c.Length; i++)
            {
                float a = px[i];
                byte brillo = (byte)(200 + 55 * a);   // el borde un poco más oscuro
                c[i] = new Color32(brillo, brillo, brillo, (byte)(a * 255));
            }
            tex.SetPixels32(c);
            tex.Apply();
            return tex;
        }
    }
}
