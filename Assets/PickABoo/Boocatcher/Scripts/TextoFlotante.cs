using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Texto que salta, sube y se desvanece mirando al jugador ("¡PERFECTO!", "x3"...).
    /// Usa tiempo real, así que también se anima durante el congelado y la cámara lenta.
    /// </summary>
    public class TextoFlotante : MonoBehaviour
    {
        /// <summary>Fuente de todos los textos del Boocatcher (la pone el Boocatcher).</summary>
        public static TMP_FontAsset Fuente;

        TextMeshPro m_Texto;
        Vector3 m_Inicio;
        float m_T, m_Duracion, m_Subida;
        Transform m_Camara;

        public static TextMeshPro CrearTexto(string nombre, Transform padre, float tamano, Color color)
        {
            var go = new GameObject(nombre);
            if (padre) go.transform.SetParent(padre, false);
            var t = go.AddComponent<TextMeshPro>();
            if (Fuente) t.font = Fuente;
            t.fontSize = tamano;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(3f, 1f);
            t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0.25f;
            t.outlineColor = new Color32(20, 10, 40, 255);
            // halo oscuro detrás de las letras: se lee sobre el fantasma blanco o sobre cualquier fondo
            var m = t.fontMaterial;
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.03f, 0.01f, 0.08f, 0.85f));
            m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.9f);
            m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.6f);
            // siempre por encima: ni el techo, ni las paredes, ni el propio fantasma lo tapan
            m.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = 4000;
            return t;
        }

        /// <summary>Altura máxima a la que puede ir un texto encima de 'punto' sin meterse en el techo (infinito si no hay techo).</summary>
        public static float Techo(Vector3 punto, float margen = 0.12f)
        {
            if (Physics.Raycast(punto, Vector3.up, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y - margen;
            return float.PositiveInfinity;
        }

        public static void Lanzar(Vector3 posicion, string texto, Color color, float tamano = 3f, float duracion = 0.9f, float subida = 0.3f)
        {
            // que el texto (con lo que sube) no acabe dentro del techo: tamaño 1 ≈ 10 cm de alto
            float tope = Techo(posicion) - tamano * 0.06f - subida;
            if (posicion.y > tope) posicion.y = tope;
            var t = CrearTexto("Texto_" + texto, null, tamano, color);
            t.text = texto;
            t.transform.position = posicion;
            var f = t.gameObject.AddComponent<TextoFlotante>();
            f.m_Texto = t;
            f.m_Inicio = posicion;
            f.m_Duracion = duracion;
            f.m_Subida = subida;
            f.Orientar();
        }

        void Awake()
        {
            if (Camera.main) m_Camara = Camera.main.transform;
        }

        void Update()
        {
            m_T += Time.unscaledDeltaTime;
            float k = m_T / m_Duracion;
            if (k >= 1f) { Destroy(gameObject); return; }
            // salto: crece de golpe, se pasa un poco y se asienta
            float escala = k < 0.15f ? Mathf.Lerp(0.2f, 1.3f, k / 0.15f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((k - 0.15f) / 0.15f));
            transform.localScale = Vector3.one * escala;
            transform.position = m_Inicio + Vector3.up * m_Subida * (1f - (1f - k) * (1f - k));
            m_Texto.alpha = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
            Orientar();
        }

        void Orientar()
        {
            if (m_Camara == null && Camera.main) m_Camara = Camera.main.transform;
            if (m_Camara == null) return;
            Vector3 d = transform.position - m_Camara.position;
            if (d.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(d);
        }
    }
}
