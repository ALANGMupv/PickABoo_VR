using UnityEngine;

namespace PickABoo.Notas
{
    /// <summary>
    /// Nota de periódico que cuenta cómo murió un fantasma. Cogerla, el brillo y la vuelta a su sitio
    /// ya los hacen XRGrabInteractable, AgarreMano y ObjetoEncantado; aquí solo se evita que
    /// empuje al jugador al acercársela a la cara para leer.
    /// </summary>
    public class NotaPeriodico : MonoBehaviour
    {
        void Start()
        {
            var cuerpo = FindFirstObjectByType<CharacterController>();
            if (!cuerpo) return;
            foreach (var c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, cuerpo);
        }
    }
}
