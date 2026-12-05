using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Cambia la cara del fantasma según cómo va la pelea (chulo, esforzándose, asustado, mareado, agotado).
    /// Preparado para cuando el equipo tenga las caras: o una textura por expresión (se pone en el material
    /// de la cara) o un blendshape por expresión. Si no se asigna nada, no hace nada.
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public class CarasFantasma : MonoBehaviour
    {
        [System.Serializable]
        public struct Cara
        {
            public FantasmaCapturable.Expresion expresion;
            [Tooltip("Textura de la cara para esta expresión (opcional)")]
            public Texture textura;
            [Tooltip("Índice del blendshape para esta expresión (-1 = ninguno)")]
            public int blendshape;
        }

        [Header("Con texturas")]
        [Tooltip("Renderer que lleva el material de la cara")]
        public Renderer rendererCara;
        [Tooltip("Índice del material de la cara dentro del renderer")]
        public int indiceMaterial;
        public string propiedadTextura = "_BaseMap";

        [Header("Con blendshapes")]
        public SkinnedMeshRenderer mallaCara;
        [Tooltip("Velocidad de transición entre caras")]
        public float velocidad = 12f;

        public Cara[] caras;

        FantasmaCapturable m_F;
        MaterialPropertyBlock m_Mpb;
        int m_Activo = -1;

        void Awake()
        {
            m_F = GetComponent<FantasmaCapturable>();
            m_Mpb = new MaterialPropertyBlock();
            m_F.AlCambiarExpresion += Cambiar;
        }

        void OnDestroy()
        {
            if (m_F != null) m_F.AlCambiarExpresion -= Cambiar;
        }

        void Start() => Cambiar(m_F, m_F.ExpresionActual);

        void Cambiar(FantasmaCapturable f, FantasmaCapturable.Expresion e)
        {
            if (caras == null) return;
            for (int i = 0; i < caras.Length; i++)
            {
                if (caras[i].expresion != e) continue;
                m_Activo = caras[i].blendshape;
                if (rendererCara && caras[i].textura)
                {
                    rendererCara.GetPropertyBlock(m_Mpb, indiceMaterial);
                    m_Mpb.SetTexture(propiedadTextura, caras[i].textura);
                    rendererCara.SetPropertyBlock(m_Mpb, indiceMaterial);
                }
                return;
            }
        }

        void Update()
        {
            if (mallaCara == null || caras == null) return;
            float k = 1f - Mathf.Exp(-velocidad * Time.deltaTime);
            foreach (var c in caras)
            {
                if (c.blendshape < 0 || c.blendshape >= mallaCara.sharedMesh.blendShapeCount) continue;
                float actual = mallaCara.GetBlendShapeWeight(c.blendshape);
                mallaCara.SetBlendShapeWeight(c.blendshape, Mathf.Lerp(actual, c.blendshape == m_Activo ? 100f : 0f, k));
            }
        }
    }
}
