using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Cómo de difícil es capturar a un tipo de fantasma (súbdito, Boobert, Booboo, Boozy, Boogie).
    /// Se ajusta desde el Inspector sin tocar código; cada fantasma de la escena apunta a uno.
    /// </summary>
    [CreateAssetMenu(menuName = "PickABoo/Perfil de fantasma", fileName = "PerfilFantasma")]
    public class PerfilFantasma : ScriptableObject
    {
        public string nombre = "Súbdito";
        [Tooltip("Color con el que se tiñe el modelo (blanco = sin teñir)")]
        public Color color = Color.white;
        [Tooltip("Altura del fantasma en metros")]
        public float altura = 0.7f;

        [Header("Resistencia")]
        [Tooltip("Segundos de succión, con el gatillo a fondo y bien centrado, para vencerlo")]
        public float resistencia = 2.5f;
        [Tooltip("Parte de la resistencia (0-1) que recupera cada segundo que no lo aspiras")]
        public float recuperacionPorSegundo = 0.15f;

        [Header("Huida")]
        [Tooltip("Segundos fuera del cono, después de empezar a aspirarlo, hasta que se escapa")]
        public float tiempoParaEscapar = 1.5f;
        [Tooltip("Segundos expuesto sin que lo ataquen hasta que se aburre y se esconde")]
        public float tiempoAburrido = 15f;

        [Header("Cómo se mueve")]
        [Tooltip("Cuánto se acerca a la boquilla mientras lo aspiras (0 = nada, 1 = hasta la boquilla)")]
        [Range(0, 1)] public float arrastreMaximo = 0.55f;
        [Tooltip("Cuánto se sacude mientras lo aspiras (metros)")]
        public float sacudida = 0.025f;
    }
}
