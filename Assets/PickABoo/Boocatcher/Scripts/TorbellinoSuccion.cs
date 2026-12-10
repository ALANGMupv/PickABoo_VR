using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Lo que se ve al aspirar con el Boocatcher (sustituye al cono azul):
    /// anillos de luz en espiral que viajan desde el fondo del alcance HACIA la boquilla, girando y encogiéndose
    /// con el cono (más rápidos y brillantes cuanto más aprietas el gatillo), y una mira de "fijado" de 4 arcos
    /// que se cierra y late sobre lo que vas a aspirar: un fantasma (cian) o un corazón (rosa).
    /// Lo crea y lo maneja <see cref="Boocatcher"/>; no tiene volumen físico, solo enseña la zona de succión.
    /// </summary>
    public class TorbellinoSuccion : MonoBehaviour
    {
        const int k_Anillos = 6;
        const int k_Puntos = 36;
        const int k_PuntosArco = 9;

        Transform m_Boquilla;
        Material m_Mat;
        Color m_Color;

        LineRenderer[] m_Anillos;
        Gradient[] m_Grad;
        readonly GradientColorKey[] m_ColorKeys = new GradientColorKey[2];
        readonly GradientAlphaKey[] m_AlphaKeys = new GradientAlphaKey[7];
        readonly Vector3[] m_Pts = new Vector3[k_Puntos];
        float m_Fase, m_Giro;

        // mira de fijado
        readonly LineRenderer[] m_Mira = new LineRenderer[4];
        readonly Vector3[] m_PtsArco = new Vector3[k_PuntosArco];
        bool m_MiraQuiere;
        Vector3 m_MiraPos;
        float m_MiraRadio = 0.2f, m_MiraVis, m_MiraGiro;
        Color m_MiraColor = Color.cyan;

        public static TorbellinoSuccion Crear(Transform boquilla, Material material, Color color)
        {
            var go = new GameObject("TorbellinoSuccion");
            var t = go.AddComponent<TorbellinoSuccion>();
            t.m_Boquilla = boquilla;
            t.m_Mat = material;
            t.m_Color = color;
            t.Construir();
            return t;
        }

        LineRenderer Linea(string nombre, int puntos)
        {
            var go = new GameObject(nombre);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = puntos;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 2;
            lr.textureMode = LineTextureMode.Stretch;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = m_Mat;
            lr.enabled = false;
            return lr;
        }

        void Construir()
        {
            m_Anillos = new LineRenderer[k_Anillos];
            m_Grad = new Gradient[k_Anillos];
            for (int i = 0; i < k_Anillos; i++)
            {
                m_Anillos[i] = Linea("Anillo" + i, k_Puntos);
                m_Grad[i] = new Gradient();
            }
            for (int i = 0; i < m_Mira.Length; i++)
            {
                m_Mira[i] = Linea("Mira" + i, k_PuntosArco);
                m_Mira[i].widthMultiplier = 0.018f;
            }
        }

        /// <summary>Dibuja el torbellino. vis = cuánto se ve (0-1), motor = gatillo (0-1).</summary>
        public void Pintar(float vis, float motor, float alcance, float anguloCono)
        {
            bool on = vis > 0.01f && m_Boquilla != null && alcance > 0.2f;
            for (int i = 0; i < k_Anillos; i++) m_Anillos[i].enabled = on;
            if (!on) return;

            float dt = Time.deltaTime;
            float vel = 0.6f + 2.4f * motor;                    // m/s hacia la boquilla
            m_Fase += vel * dt / alcance;
            m_Giro += (120f + 420f * motor) * dt * Mathf.Deg2Rad;
            Vector3 o = m_Boquilla.position;
            Quaternion q = m_Boquilla.rotation;
            float tan = Mathf.Tan(anguloCono * Mathf.Deg2Rad);

            for (int i = 0; i < k_Anillos; i++)
            {
                // u: 1 = fondo del alcance, 0 = boquilla. Van entrando uno detrás de otro
                float u = Mathf.Repeat((float)i / k_Anillos - m_Fase, 1f);
                float d = Mathf.Lerp(0.12f, alcance, u);
                float radio = Mathf.Max(0.015f, d * tan);
                float giro = m_Giro * (1f + 0.6f * (1f - u)) + i * 0.7f;   // giran más deprisa al acercarse
                for (int j = 0; j < k_Puntos; j++)
                {
                    float s = j / (float)(k_Puntos - 1);
                    float th = giro + s * Mathf.PI * 2f;
                    float r = radio * (1f - 0.3f * s);                        // espiral hacia dentro
                    float z = d - 0.18f * s * (d / alcance);                  // y hacia la boquilla
                    m_Pts[j] = o + q * new Vector3(Mathf.Cos(th) * r, Mathf.Sin(th) * r, z);
                }
                m_Anillos[i].SetPositions(m_Pts);

                float a = vis * Mathf.SmoothStep(0f, 1f, u / 0.18f) * Mathf.SmoothStep(0f, 1f, (1f - u) / 0.25f) * (0.35f + 0.55f * motor);
                // 3 brazos brillantes por anillo
                m_AlphaKeys[0] = new GradientAlphaKey(0f, 0f);
                m_AlphaKeys[1] = new GradientAlphaKey(a, 0.12f);
                m_AlphaKeys[2] = new GradientAlphaKey(0f, 0.33f);
                m_AlphaKeys[3] = new GradientAlphaKey(a, 0.45f);
                m_AlphaKeys[4] = new GradientAlphaKey(0f, 0.66f);
                m_AlphaKeys[5] = new GradientAlphaKey(a, 0.78f);
                m_AlphaKeys[6] = new GradientAlphaKey(0f, 1f);
                m_ColorKeys[0] = new GradientColorKey(m_Color, 0f);
                m_ColorKeys[1] = new GradientColorKey(Color.Lerp(m_Color, Color.white, 0.6f), 1f);
                m_Grad[i].SetKeys(m_ColorKeys, m_AlphaKeys);
                m_Anillos[i].colorGradient = m_Grad[i];
                m_Anillos[i].widthMultiplier = 0.006f + 0.014f * u + 0.006f * motor;
            }
        }

        /// <summary>Mira de fijado sobre lo que vas a aspirar (se dibuja sola en LateUpdate).</summary>
        public void Mira(bool mostrar, Vector3 pos, float radio, Color color)
        {
            m_MiraQuiere = mostrar;
            if (!mostrar) return;
            // al cambiar de objetivo, vuelve a cerrarse
            if ((pos - m_MiraPos).sqrMagnitude > 0.25f) m_MiraVis = Mathf.Min(m_MiraVis, 0.2f);
            m_MiraPos = pos;
            m_MiraRadio = radio;
            m_MiraColor = color;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            m_MiraVis = Mathf.MoveTowards(m_MiraVis, m_MiraQuiere ? 1f : 0f, dt * (m_MiraQuiere ? 5f : 8f));
            bool on = m_MiraVis > 0.01f;
            var cam = Camera.main ? Camera.main.transform : null;
            for (int i = 0; i < m_Mira.Length; i++) m_Mira[i].enabled = on && cam != null;
            if (!on || cam == null) return;

            m_MiraGiro += dt * 70f * Mathf.Deg2Rad;
            float t = Time.time;
            // se cierra al fijar y luego late
            float r = m_MiraRadio * (1f + 0.7f * (1f - m_MiraVis) * (1f - m_MiraVis)) * (1f + 0.07f * Mathf.Sin(t * 9f));
            Vector3 derecha = cam.right, arriba = cam.up;
            Vector3 centro = m_MiraPos + (cam.position - m_MiraPos).normalized * 0.05f;
            Color c = m_MiraColor;
            c.a *= m_MiraVis * (0.75f + 0.25f * Mathf.Sin(t * 9f));
            for (int k = 0; k < m_Mira.Length; k++)
            {
                float desde = m_MiraGiro + k * Mathf.PI * 0.5f - 0.45f;
                for (int j = 0; j < k_PuntosArco; j++)
                {
                    float th = desde + 0.9f * j / (k_PuntosArco - 1);
                    m_PtsArco[j] = centro + (derecha * Mathf.Cos(th) + arriba * Mathf.Sin(th)) * r;
                }
                m_Mira[k].SetPositions(m_PtsArco);
                m_Mira[k].startColor = c;
                m_Mira[k].endColor = c;
                m_Mira[k].widthMultiplier = 0.012f + 0.01f * m_MiraVis;
            }
        }
    }
}
