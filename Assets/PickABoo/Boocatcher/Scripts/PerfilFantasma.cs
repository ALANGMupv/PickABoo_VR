using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Cómo pelea un tipo de fantasma (súbdito, Boobert, Booboo, Boozy, Boogie).
    /// Se ajusta desde el Inspector sin tocar código; cada fantasma de la escena apunta a uno.
    /// </summary>
    public enum TrucoJefe { Ninguno, Amagos, Copias, Zigzag }

    [CreateAssetMenu(menuName = "PickABoo/Perfil de fantasma", fileName = "PerfilFantasma")]
    public class PerfilFantasma : ScriptableObject
    {
        public string nombre = "Súbdito";
        [Tooltip("Color con el que se tiñe el modelo (blanco = sin teñir)")]
        public Color color = Color.white;
        [Tooltip("Altura del fantasma en metros")]
        public float altura = 0.7f;

        [Header("Resistencia")]
        [Tooltip("Segundos de succión, con el gatillo a fondo y sin ganar ningún tirón, para vencerlo. " +
                 "Alto a propósito: la captura se gana sobre todo ganando tirones")]
        public float resistencia = 8f;
        [Tooltip("Parte de la resistencia (0-1) que recupera cada segundo que no lo aspiras")]
        public float recuperacionPorSegundo = 0.1f;

        [Header("Huida")]
        [Tooltip("Segundos sin aspirarlo, una vez enganchado, hasta que se suelta y se escapa")]
        public float tiempoParaEscapar = 1.5f;
        [Tooltip("Segundos expuesto sin que lo ataquen hasta que se aburre y se esconde")]
        public float tiempoAburrido = 15f;

        [Header("Cómo se mueve")]
        [Tooltip("Cuánto se acerca a la boquilla al ir perdiendo (0 = nada, 1 = hasta la boquilla)")]
        [Range(0, 1)] public float arrastreMaximo = 0.45f;
        [Tooltip("Cuánto se sacude mientras lo aspiras (metros)")]
        public float sacudida = 0.03f;
        [Tooltip("Hueco mínimo entre la boquilla y el BORDE del fantasma mientras pelea (m); se le suma la mitad de su altura")]
        public float distanciaMinima = 1.0f;

        [Header("Tirones")]
        [Tooltip("Segundos entre tirones (mínimo y máximo)")]
        public Vector2 pausaEntreTirones = new Vector2(1.8f, 2.6f);
        [Tooltip("Aviso antes de tirar: se hincha y tiembla (s). Más corto = más difícil de leer")]
        public float avisoTiron = 0.45f;
        [Tooltip("Cuánto dura cada tirón (s): es el tiempo que tienes para ganarlo")]
        public float duracionTiron = 1.1f;
        [Tooltip("Distancia que recorre en un tirón si no haces nada (m)")]
        public float distanciaTiron = 1.1f;
        [Tooltip("0 = tira siempre hacia el mismo lado; 1 = cualquier dirección")]
        [Range(0, 1)] public float aleatoriedad = 0f;
        [Tooltip("Cambia de dirección a mitad del tirón (Boozy)")]
        public bool cambiosBruscos = false;
        [Tooltip("Cuánto inclina la aspiradora hacia donde tira (grados)")]
        public float fuerzaSobreArma = 12f;

        [Header("Ganar o perder el tirón")]
        [Tooltip("Metros que tienes que jalar el Boocatcher hacia ti durante el tirón para ganarlo")]
        public float distanciaParaGanar = 0.12f;
        [Tooltip("Si lo ganas en menos de estos segundos desde que empieza a tirar: ¡PERFECTO! (más daño y sube el combo)")]
        public float ventanaPerfecto = 0.35f;
        [Tooltip("Tensión (0-1) que sube en un tirón si no haces nada. A 1 la cuerda se rompe")]
        [Range(0, 1)] public float tensionPorTiron = 0.5f;
        [Tooltip("Resistencia (0-1) que pierde al ganarle un tirón")]
        [Range(0, 1)] public float danoAlGanar = 0.3f;
        [Tooltip("Resistencia (0-1) que recupera si pierdes el tirón")]
        [Range(0, 1)] public float recuperaAlPerder = 0.08f;

        [Header("Tirones épicos")]
        [Tooltip("Cada cuántos tirones viene uno épico (más largo, hay que jalar mucho más y quita mucha más vida). 0 = nunca")]
        public int cadaCuantosEpico = 0;
        [Tooltip("Cuánto más hay que jalar en un tirón épico")]
        public float multiplicadorEpico = 2.2f;

        [Header("Remate")]
        [Tooltip("Por debajo de esta resistencia (0-1) queda agotado: el siguiente tirón ganado lo captura")]
        [Range(0, 1)] public float umbralRemate = 0.25f;
        [Tooltip("El tirón del remate pide jalar esta vez más")]
        public float multiplicadorRemate = 1.5f;

        [Header("Truco de jefe")]
        [Tooltip("Amagos = Boobert (avisa y no tira, su voz suena en otro sitio); Copias = Booboo (se divide, la real lleva la flor rosa); Zigzag = Boozy (se mueve en zigzag y cambia de lado a mitad del tirón)")]
        public TrucoJefe truco = TrucoJefe.Ninguno;
        [Tooltip("Amagos: probabilidad (0-1) de que un aviso sea falso")]
        [Range(0, 1)] public float probabilidadAmago = 0.35f;
        [Tooltip("Amagos: resistencia (0-1) que recupera si tiras en un amago")]
        [Range(0, 1)] public float castigoAmago = 0.06f;
        [Tooltip("Copias: se divide al bajar su resistencia de estos valores (una vez cada uno)")]
        public float[] umbralesCopias = { 0.7f, 0.45f };
        [Tooltip("Copias: cuántas copias saca en cada división")]
        public int[] copiasPorDivision = { 2, 3 };
        [Tooltip("Copias: cuántos intercambios hace al barajarse en cada división")]
        public int[] cambiosPorDivision = { 5, 8 };
        [Tooltip("Copias: segundos que tarda cada intercambio (más bajo = más difícil seguirla)")]
        public float[] duracionCambio = { 0.5f, 0.35f };
        [Tooltip("Copias: si las flores se abren al parar de barajarse (no = hay que haberla seguido con la vista)")]
        public bool[] floresAbiertasAlParar = { true, false };
        [Tooltip("Copias: resistencia (0-1) que recupera si atrapas una copia")]
        [Range(0, 1)] public float castigoCopia = 0.08f;
        [Tooltip("Zigzag: cuánto se mueve de lado a lado en calma (m)")]
        public float amplitudZigzag = 0.45f;
        [Tooltip("Zigzag: cambios de lado por segundo")]
        public float frecuenciaZigzag = 1.6f;
        [Tooltip("Zigzag: cuántas veces cambia de lado a mitad de cada tirón")]
        [Range(0, 3)] public int quiebrosPorTiron = 2;
    }
}
