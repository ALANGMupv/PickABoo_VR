using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace PickABoo.UI
{
    /// <summary>
    /// Hace que un canvas world-space se pinte por encima de todo: sus gráficos ignoran la profundidad
    /// (ZTest Always) y se dibujan los últimos (cola Overlay). Así el menú se ve aunque haya una pared
    /// o una ventana entre el jugador y él.
    /// Los shaders de UI y de TextMeshPro ya leen <c>unity_GUIZTestMode</c>, así que basta con copiar sus materiales.
    /// </summary>
    [DisallowMultipleComponent]
    public class RenderizarEncima : MonoBehaviour
    {
        static readonly int k_ZTest = Shader.PropertyToID("unity_GUIZTestMode");

        [Tooltip("Cola de render de los materiales del menú (4000 = Overlay, después de todo lo transparente)")]
        public int colaRender = 4000;
        [Tooltip("Orden del canvas respecto a otros canvas world-space")]
        public int ordenCanvas = 100;

        // original → copia, para que los gráficos que compartían material lo sigan compartiendo
        readonly Dictionary<Material, Material> m_Copias = new Dictionary<Material, Material>();

        void Awake()
        {
            var canvas = GetComponentInParent<Canvas>(true);
            if (!canvas) canvas = GetComponentInChildren<Canvas>(true);
            if (canvas)
            {
                if (!canvas.isRootCanvas) canvas.overrideSorting = true;
                canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, ordenCanvas);
            }
            Aplicar();
        }

        /// <summary>Aplica el material "por encima" a todos los gráficos hijos (también a los inactivos).</summary>
        public void Aplicar()
        {
            foreach (var g in GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_Text texto)
                {
                    var copia = Copia(texto.fontSharedMaterial);
                    if (copia) texto.fontSharedMaterial = copia;
                }
                else if (g is TMP_SubMeshUI)
                {
                    // las submallas de fuentes de reserva las regenera TMP; se dejan como están
                }
                else
                {
                    var copia = Copia(g.material);
                    if (copia) g.material = copia;
                }
            }
        }

        Material Copia(Material original)
        {
            if (original == null) return null;
            if (m_Copias.ContainsValue(original)) return original; // ya es una de nuestras copias
            if (m_Copias.TryGetValue(original, out var copia)) return copia;

            copia = new Material(original) { name = original.name + " (Encima)", renderQueue = colaRender };
            copia.SetInt(k_ZTest, (int)CompareFunction.Always);
            m_Copias.Add(original, copia);
            return copia;
        }

        void OnDestroy()
        {
            foreach (var copia in m_Copias.Values) if (copia) Destroy(copia);
            m_Copias.Clear();
        }
    }
}
