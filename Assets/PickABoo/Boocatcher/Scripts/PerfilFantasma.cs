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
        [Tooltip("0 = solo multiplica el color del modelo (tinte suave); 1 = lo pinta del todo de 'color' (provisional hasta tener su modelo)")]
        [Range(0, 1)] public float fuerzaColor = 0f;
        [Tooltip("Brillo propio del color (que se vea rosa aunque la sala esté oscura)")]
        [Range(0, 1)] public float brilloColor = 0f;
        [Tooltip("Color de la capa de glow (HDR). Alfa 0 = el blanco de siempre")]
        [ColorUsage(true, true)] public Color colorGlow = new Color(0f, 0f, 0f, 0f);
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
        [Tooltip("Copias: cuántas copias saca en la fase 2 (vasos) y en la fase 3 (carrusel)")]
        public int[] copiasPorDivision = { 2, 3 };
        [Tooltip("Copias: grados por segundo que gira el carrusel (fase 3)")]
        public float velocidadCarrusel = 30f;
        [Tooltip("Copias: cada cuántos segundos se abren un momento las flores en el carrusel (pista)")]
        public float parpadeoFlores = 1.5f;
        [Tooltip("Copias: intercambios al barajarse los vasos (fase 2)")]
        public int cambiosVasos = 5;
        [Tooltip("Copias: segundos de cada intercambio de los vasos (más bajo = más difícil seguirla)")]
        public float duracionCambio = 0.5f;

        [Header("Pelea de jefe")]
        [Tooltip("Fase 2 por debajo del primero, fase 3 por debajo del segundo (resistencia 0-1)")]
        public float[] umbralesFase = { 0.7f, 0.4f };
        [Tooltip("Tirones (ganados o perdidos) seguidos antes de que se suelte para hacer su truco")]
        public int tironesPorRonda = 2;
        [Tooltip("Segundos entre ataques en cada fase (1, 2 y 3)")]
        public float[] cadaCuantoAtaca = { 4f, 3.5f, 3f };
        [Tooltip("Velocidad de sus proyectiles (m/s)")]
        public float velocidadProyectil = 1.6f;
        [Tooltip("Segundos que tarda en cargar cada ataque (se agacha, brilla y el corazón crece): tu tiempo para reaccionar")]
        public float cargaAtaque = 3.5f;
        [Tooltip("Solo ataca si está dentro de este ángulo de hacia donde miras (nada por la espalda)")]
        public float anguloVisionAtaque = 55f;

        [Header("Bromas (Boobert)")]
        [Tooltip("Segundos que asoma por un portal en cada fase (la ventana para engancharlo)")]
        public float[] asomaSegundos = { 1.6f, 1.3f, 1.0f };
        [Tooltip("Segundos desde que se cuela detrás de ti hasta el ¡BOO! en cada fase")]
        public float[] avisoSusto = { 2.2f, 2f, 1.6f };
        [Tooltip("Margen tras el ¡BOO! para apuntarle y asustarlo tú a él")]
        public float ventanaContraSusto = 0.5f;
        [Tooltip("Segundos que queda asustado (enganchable) tras el contra-susto")]
        public float asustadoSegundos = 5f;

        [Header("Embestida (Boozy)")]
        [Tooltip("Segundos que carga la embestida (vibra, chispas y el rayo marca por dónde va a pasar)")]
        public float cargaEmbestida = 2.5f;
        [Tooltip("Velocidad de la embestida en cada fase (m/s)")]
        public float[] velocidadEmbestida = { 5f, 6f, 7f };
        [Tooltip("Embestidas seguidas en cada fase (la última fase hace pinball y luego una)")]
        public int[] embestidasPorFase = { 1, 2, 1 };
        [Tooltip("Segundos mareado tras estamparse (tu momento)")]
        public float aturdidoTrasChoque = 6f;
        [Tooltip("Segundos sin anillos (vulnerable) antes de que se le regeneren si no lo enganchas")]
        public float ventanaDebil = 4.5f;
        [Tooltip("Segundos de carga de la embestida en la fase 3 (más rápida)")]
        public float cargaEmbestidaFase3 = 2f;
        [Tooltip("Bolas eléctricas que hay que aspirar para cargar el Boocatcher")]
        public int cargasParaDescarga = 3;
        [Tooltip("Resistencia (0-1) que pierde con la descarga (lo enganchas con el arma cargada)")]
        public float danoDescarga = 0.22f;
        [Tooltip("Resistencia (0-1) que pierde si lo atrapas en pleno vuelo")]
        public float danoAlVuelo = 0.1f;
        [Tooltip("Resistencia (0-1) que pierde si aspiras uno de sus ataques")]
        [Range(0, 1)] public float danoAtaqueAbsorbido = 0.05f;
        [Tooltip("Resistencia (0-1) que recupera si su ataque te da")]
        [Range(0, 1)] public float curaAlGolpear = 0.03f;
        [Tooltip("Radio del círculo alrededor del jugador por el que se mueve (m)")]
        public float radioPelea = 1.9f;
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
