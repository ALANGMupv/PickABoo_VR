using UnityEngine;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Icono de destino del teletransporte: si cae sobre una alfombra, sube lo justo para no quedar enterrado.
    /// XRIT coloca la raíz; aquí solo se mueve la parte visible.
    /// </summary>
    public class IconoDestino : MonoBehaviour
    {
        [Tooltip("Partes visibles del icono")]
        public Transform[] visuales;
        [Tooltip("Media anchura del icono: también sube si solo un borde toca la alfombra")]
        public float radio = 0.35f;
        public float separacion = 0.01f;

        void OnEnable() => Application.onBeforeRender += Colocar;
        void OnDisable() => Application.onBeforeRender -= Colocar;

        [BeforeRenderOrder(200)] // después de que XRIT coloque el icono
        void Colocar()
        {
            Vector3 p = transform.position;
            float subida = AlfombrasCasa.Altura(p, radio, out float altura) ? Mathf.Max(0f, altura - p.y + separacion) : 0f;
            foreach (var v in visuales) v.position = p + Vector3.up * subida;
        }
    }
}
