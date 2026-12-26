using UnityEngine;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Agarre personalizado de un objeto (el "customAgarre" del PDF "05-objetos parte1" del profesor):
    /// dentro del objeto hay una copia de cada mano, ya colocada y con los dedos posados sobre él, oculta.
    /// Al cogerlo, <see cref="ManoMando"/> esconde la mano del jugador y muestra la copia; al soltarlo, al revés.
    /// Para retocar un agarre: activa la copia en la jerarquía, mueve la mano o gira sus dedos y vuelve a ocultarla.
    /// </summary>
    public class AgarreMano : MonoBehaviour
    {
        [Tooltip("Copia de la mano derecha, hija del objeto, colocada como lo sujeta")]
        public GameObject manoDerecha;
        [Tooltip("Copia de la mano izquierda, hija del objeto, colocada como lo sujeta")]
        public GameObject manoIzquierda;
        [Tooltip("La mano lleva el objeto. Desmárcalo si el objeto se mueve solo al cogerlo (la cámara del tráiler)")]
        public bool sigueALaMano = true;

        void Awake() => Ocultar();

        public GameObject Mano(bool derecha) => derecha ? manoDerecha : manoIzquierda;

        public void Mostrar(bool derecha)
        {
            if (manoDerecha) manoDerecha.SetActive(derecha);
            if (manoIzquierda) manoIzquierda.SetActive(!derecha);
        }

        public void Ocultar()
        {
            if (manoDerecha) manoDerecha.SetActive(false);
            if (manoIzquierda) manoIzquierda.SetActive(false);
        }
    }
}
