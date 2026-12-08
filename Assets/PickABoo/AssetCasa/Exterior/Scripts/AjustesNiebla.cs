using UnityEngine;

namespace PickABoo.Exterior
{
    /// <summary>
    /// Ajustes de la niebla del exterior. Los pasa como variables globales a los shaders del exterior
    /// (ExteriorNiebla, SueloExterior y NieblaParticula), así árboles, suelo y partículas usan la misma niebla.
    /// Solo la ven esos materiales: el interior de la casa sigue sin niebla.
    /// Va en el objeto Exterior. Funciona también en el editor para poder ajustarla sin dar a Play.
    /// </summary>
    [ExecuteAlways]
    public class AjustesNiebla : MonoBehaviour
    {
        [Tooltip("Color de la niebla. Conviene que coincida con la parte baja del horizonte")]
        public Color color = new Color(0.11f, 0.13f, 0.17f, 1f);
        [Tooltip("Cuánto se espesa con la distancia")]
        [Range(0f, 0.3f)] public float densidad = 0.05f;
        [Tooltip("Distancia desde la cámara a la que empieza (m)")]
        public float inicio = 2f;
        [Tooltip("Altura del suelo exterior (m)")]
        public float alturaSuelo = -0.8f;
        [Tooltip("Cuánto tarda en aclararse al subir (m)")]
        public float caidaConAltura = 2.5f;
        [Tooltip("Niebla extra a ras de suelo")]
        [Range(0f, 5f)] public float extraSuelo = 2f;

        static readonly int k_Color = Shader.PropertyToID("_PB_ColorNiebla");
        static readonly int k_Params = Shader.PropertyToID("_PB_NieblaParams");
        static readonly int k_Params2 = Shader.PropertyToID("_PB_NieblaParams2");

        void OnEnable() => Aplicar();
        void OnValidate() => Aplicar();

        public void Aplicar()
        {
            // SetGlobalColor no convierte a lineal: sin esto la niebla sale mucho más clara de lo elegido
            Shader.SetGlobalColor(k_Color, QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color);
            Shader.SetGlobalVector(k_Params, new Vector4(densidad, inicio, alturaSuelo, caidaConAltura));
            Shader.SetGlobalVector(k_Params2, new Vector4(extraSuelo, 0, 0, 0));
        }
    }
}
