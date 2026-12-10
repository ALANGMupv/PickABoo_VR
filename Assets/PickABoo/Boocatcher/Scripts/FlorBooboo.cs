using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Flor de la cabeza de Booboo (PROVISIONAL, hecha con esferas hasta que el modelo traiga la suya).
    /// Cerrada es un capullo verde y todas son iguales; abierta muestra su color: rosa la real, azul las copias.
    /// Se abre y se cierra con un muelle (tiempo real).
    /// </summary>
    public class FlorBooboo : MonoBehaviour
    {
        static readonly Color k_Capullo = new Color(0.35f, 0.75f, 0.3f);
        static readonly Color k_Centro = new Color(1f, 0.85f, 0.25f);
        const int k_Petalos = 5;
        static Material s_Mat;

        public Color colorAbierta = Color.white;

        Transform[] m_Pivotes;
        Renderer[] m_Petalos;
        Renderer m_Centro;
        MaterialPropertyBlock m_Mpb;
        float m_Abierta, m_Vel, m_Objetivo;

        public bool Abierta => m_Objetivo > 0.5f;

        public static FlorBooboo Crear(Transform padre, Vector3 posicionMundo, float radio, Color color, bool abierta)
        {
            var go = new GameObject("Flor");
            go.transform.position = posicionMundo;
            go.transform.SetParent(padre, true);
            go.transform.localRotation = Quaternion.Euler(-15f, 0f, 12f);
            var f = go.AddComponent<FlorBooboo>();
            f.colorAbierta = color;
            f.Construir(radio);
            f.m_Objetivo = f.m_Abierta = abierta ? 1f : 0f;
            f.Aplicar();
            return f;
        }

        /// <summary>Abre (muestra su color) o cierra en capullo.</summary>
        public void Abrir(bool abrir)
        {
            float nuevo = abrir ? 1f : 0f;
            if (nuevo != m_Objetivo) m_Vel += abrir ? 6f : -3f;   // se abre de golpe, con rebote
            m_Objetivo = nuevo;
        }

        void Construir(float r)
        {
            m_Mpb = new MaterialPropertyBlock();
            m_Pivotes = new Transform[k_Petalos];
            m_Petalos = new Renderer[k_Petalos];
            for (int i = 0; i < k_Petalos; i++)
            {
                var pivote = new GameObject("Petalo").transform;
                pivote.SetParent(transform, false);
                m_Pivotes[i] = pivote;
                m_Petalos[i] = Esfera(pivote, new Vector3(0f, 0f, r * 0.9f), new Vector3(r * 1.1f, r * 0.35f, r * 1.3f));
            }
            m_Centro = Esfera(transform, Vector3.up * r * 0.15f, new Vector3(r * 0.8f, r * 0.55f, r * 0.8f));
        }

        static Renderer Esfera(Transform padre, Vector3 pos, Vector3 escalaMundo)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(padre, false);
            go.transform.localPosition = pos;
            var p = padre.lossyScale;
            go.transform.localScale = new Vector3(escalaMundo.x / p.x, escalaMundo.y / p.y, escalaMundo.z / p.z);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static Material Material()
        {
            if (s_Mat != null) return s_Mat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            s_Mat = new Material(sh) { name = "FlorBooboo" };
            return s_Mat;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            const float w = 16f, z = 0.35f;
            m_Vel += ((m_Objetivo - m_Abierta) * w * w - m_Vel * 2f * z * w) * dt;
            m_Abierta += m_Vel * dt;
            Aplicar();
        }

        void Aplicar()
        {
            float a = m_Abierta;
            float pliegue = Mathf.LerpUnclamped(72f, -8f, a);   // cerrada: pétalos hacia arriba (capullo)
            for (int i = 0; i < k_Petalos; i++)
                m_Pivotes[i].localRotation = Quaternion.Euler(-pliegue, i * 360f / k_Petalos, 0f);
            Color c = Color.Lerp(k_Capullo, colorAbierta, Mathf.Clamp01(a));
            Pintar(m_Petalos, c);
            Color centro = Color.Lerp(k_Capullo * 0.8f, k_Centro, Mathf.Clamp01(a));
            Pintar(m_Centro, centro);
        }

        void Pintar(Renderer[] rs, Color c) { foreach (var r in rs) Pintar(r, c); }

        void Pintar(Renderer r, Color c)
        {
            if (r == null) return;
            r.GetPropertyBlock(m_Mpb);
            m_Mpb.SetColor("_BaseColor", c);
            m_Mpb.SetColor("_Color", c);
            r.SetPropertyBlock(m_Mpb);
        }
    }
}
