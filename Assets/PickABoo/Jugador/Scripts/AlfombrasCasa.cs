using UnityEngine;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Alfombras de la escena. No tienen colisión (el rayo del teletransporte choca con el suelo de debajo), así que
    /// <see cref="IconoDestino"/> pregunta aquí si hay una encima y a qué altura llega.
    /// Si se añade una alfombra a la casa, hay que meterla en la lista y usar "Medir alfombras" en el menú del componente.
    /// </summary>
    public class AlfombrasCasa : MonoBehaviour
    {
        public MeshRenderer[] alfombras;
        [Tooltip("Caja local de cada alfombra. Se guarda porque el static batching cambia la malla al jugar")]
        public Bounds[] cajas = new Bounds[0];

        static AlfombrasCasa s_Instancia;

        void OnEnable() => s_Instancia = this;
        void OnDisable() { if (s_Instancia == this) s_Instancia = null; }

        [ContextMenu("Medir alfombras")]
        public void Medir()
        {
            cajas = new Bounds[alfombras.Length];
            for (int i = 0; i < alfombras.Length; i++)
                if (alfombras[i]) cajas[i] = alfombras[i].GetComponent<MeshFilter>().sharedMesh.bounds;
        }

        /// <summary>Altura (mundo) de la alfombra más alta a menos de "margen" metros del punto; false si no hay.</summary>
        public static bool Altura(Vector3 punto, float margen, out float altura)
        {
            altura = float.MinValue;
            if (!s_Instancia) return false;
            var cajas = s_Instancia.cajas;
            for (int i = 0; i < cajas.Length; i++)
            {
                var a = s_Instancia.alfombras[i];
                if (!a || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                var mundo = a.bounds;
                if (mundo.max.y < punto.y || mundo.min.y > punto.y + 0.3f) continue; // otra planta
                var t = a.transform;
                Vector3 p = t.InverseTransformPoint(punto), e = t.lossyScale;
                var caja = cajas[i];
                float mx = caja.extents.x + margen / Mathf.Abs(e.x), mz = caja.extents.z + margen / Mathf.Abs(e.z);
                if (Mathf.Abs(p.x - caja.center.x) > mx || Mathf.Abs(p.z - caja.center.z) > mz) continue;
                altura = Mathf.Max(altura, mundo.max.y);
            }
            return altura > float.MinValue;
        }
    }
}
