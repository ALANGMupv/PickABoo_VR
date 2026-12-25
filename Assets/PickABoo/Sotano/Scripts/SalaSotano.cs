using UnityEngine;

namespace PickABoo.Sotano
{
    /// <summary>
    /// Datos de la sala del sótano que necesita <see cref="PuertaSotano"/> para traer al jugador.
    /// Va en la raíz de la escena Sotano.
    /// </summary>
    public class SalaSotano : MonoBehaviour
    {
        [Tooltip("Dónde aparece el jugador y hacia dónde mira")]
        public Transform llegadaJugador;
        [Tooltip("Centro de la sala, para colocar al jefe final")]
        public Transform centroBoss;
        [Tooltip("Por debajo de esta altura se rescata al jugador (el suelo está en y = -10)")]
        public float alturaRescate = -12f;
    }
}
