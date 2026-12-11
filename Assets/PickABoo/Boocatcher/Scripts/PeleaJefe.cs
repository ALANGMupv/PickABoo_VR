using System.Collections;
using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Base de las peleas de jefe: entrada con luces y risas, fases por resistencia, moverse alrededor
    /// del jugador (360°), teletransportes y ataques que se pueden esquivar o aspirar.
    /// La pelea de tirones sigue siendo la del <see cref="FantasmaCapturable"/>; el jefe actúa entre medias.
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public abstract class PeleaJefe : MonoBehaviour
    {
        protected FantasmaCapturable m_Real;
        protected bool m_Saltando;
        protected bool m_EntradaHecha;

        public FantasmaCapturable Real => m_Real;
        protected PerfilFantasma Perfil => m_Real.perfil;
        /// <summary>Color de sus ataques, de la mancha y del tinte de las luces.</summary>
        protected abstract Color ColorJefe { get; }

        /// <summary>1, 2 o 3 según la resistencia que le queda.</summary>
        public int Fase
        {
            get
            {
                var u = Perfil != null ? Perfil.umbralesFase : null;
                float r = m_Real.Resistencia01;
                if (u != null && u.Length > 1 && r <= u[1]) return 3;
                if (u != null && u.Length > 0 && r <= u[0]) return 2;
                return 1;
            }
        }

        protected virtual void Awake()
        {
            m_Real = GetComponent<FantasmaCapturable>();
            // escondida hasta la entrada
            m_Real.Oculto = true;
            m_Real.Intocable = true;
            m_Real.UsarLimitesJefe = true;
        }

        /// <summary>Música y golpes de sonido de la pelea (se crea al empezar).</summary>
        protected SonidoJefe Musica { get; private set; }

        /// <summary>Estilo de su música.</summary>
        protected virtual SonidoJefe.Estilo EstiloMusica => SonidoJefe.Estilo.Feria;

        protected virtual void Start()
        {
            Musica = SonidoJefe.Crear("MusicaJefe_" + name);
            Musica.estilo = EstiloMusica;
            StartCoroutine(Entrada());
        }

        protected virtual void OnDestroy()
        {
            AmbienteJefe.Restaurar();
            if (m_Inmune) Destroy(m_Inmune.gameObject);
            // deja terminar la fanfarria antes de quitarla
            if (Musica) { Musica.modo = SonidoJefe.Modo.Silencio; Destroy(Musica.gameObject, 3f); }
        }

        // ---------------------------------------------------------------- entrada

        protected virtual IEnumerator Entrada()
        {
            yield return null;   // que el fantasma termine de montarse
            AmbienteJefe.Guardar();
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            // parpadeo fuerte de las luces
            for (float t = 0f; t < 1.2f; t += 0.06f)
            {
                AmbienteJefe.Fijar(Random.value < 0.45f ? 0.08f : Random.Range(0.6f, 1.3f), tinte, 0.3f);
                yield return new WaitForSeconds(0.06f);
            }
            AmbienteJefe.Fijar(0.45f, tinte, 0.35f);

            // risas rodeándote
            var cam = Camara;
            if (cam != null)
            {
                float a0 = Random.Range(0f, 360f);
                for (int i = 0; i < 3; i++)
                {
                    RisaEn(PosAlrededor(a0 + i * 120f, 2f, 0.2f));
                    yield return new WaitForSeconds(0.35f);
                }
            }
            yield return new WaitForSeconds(0.3f);

            // aparece a tu lado o detrás y te rodea hasta ponerse delante
            Vector3 frente = FrenteHorizontal();
            float lado = Random.value < 0.5f ? -1f : 1f;
            float desde = 150f * lado;
            m_Real.MoverA(PosAlrededor(desde, Perfil.radioPelea, 0f, frente), true);
            m_Real.Oculto = false;
            m_Real.Pop();
            PeleaBooboo.Humo(m_Real.transform.position, 1f);
            if (m_Real.Voz) m_Real.Voz.Risa();
            const float vuelta = 1.8f;
            bool atacado = false;
            for (float t = 0f; t < vuelta; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / vuelta);
                m_Real.MoverA(PosAlrededor(Mathf.Lerp(desde, 0f, k), Perfil.radioPelea, 0.1f * Mathf.Sin(k * Mathf.PI), frente), false);
                if (!atacado && k > 0.55f) atacado = AtaqueEntrada();
                yield return null;
            }
            m_Real.Intocable = false;
            m_EntradaHecha = true;
            EntradaTerminada();
        }

        /// <summary>Ataque a mitad de la vuelta de entrada (devuelve si ya está hecho).</summary>
        protected virtual bool AtaqueEntrada() => Atacar(m_Real.transform, true);

        /// <summary>Resistencia a la que termina la fase 'fase' (0 en la última).</summary>
        protected float UmbralFase(int fase)
        {
            var u = Perfil != null ? Perfil.umbralesFase : null;
            return u != null && fase >= 1 && fase <= u.Length ? u[fase - 1] : 0f;
        }

        /// <summary>Valor de una lista por fase (el último si se pasa; el por defecto si está vacía).</summary>
        protected static T Valor<T>(T[] lista, int i, T porDefecto)
            => lista != null && lista.Length > 0 ? lista[Mathf.Clamp(i, 0, lista.Length - 1)] : porDefecto;

        /// <summary>Lo que hace al acabar la entrada.</summary>
        protected virtual void EntradaTerminada() { }

        // ---------------------------------------------------------------- utilidades

        protected static Transform Camara => Camera.main ? Camera.main.transform : null;

        protected static Vector3 FrenteHorizontal()
        {
            var cam = Camara;
            Vector3 f = cam ? cam.forward : Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
        }

        /// <summary>Punto alrededor del jugador: ángulo en grados respecto a hacia dónde mira (0 = delante).</summary>
        public Vector3 PosAlrededor(float angulo, float radio, float alturaRelativa) => PosAlrededor(angulo, radio, alturaRelativa, FrenteHorizontal());

        public Vector3 PosAlrededor(float angulo, float radio, float alturaRelativa, Vector3 frente)
        {
            var cam = Camara;
            Vector3 centro = cam ? cam.position : transform.position;
            Vector3 p = centro + Quaternion.AngleAxis(angulo, Vector3.up) * frente * radio;
            p.y = centro.y - 0.15f + alturaRelativa;
            return p;
        }

        /// <summary>Puf de humo, se esconde, se oye reírse en el sitio nuevo y reaparece allí.</summary>
        protected IEnumerator Teletransporte(Vector3 destino, bool atacarAlLlegar)
        {
            m_Saltando = true;
            m_Real.Intocable = true;
            PeleaBooboo.Humo(m_Real.transform.position, 0.7f);
            m_Real.Oculto = true;
            yield return new WaitForSeconds(0.25f);
            m_Real.MoverA(destino, true);
            if (m_Real.Voz) m_Real.Voz.Risa();   // la pista: suena donde va a salir
            yield return new WaitForSeconds(0.55f);
            m_Real.Oculto = false;
            m_Real.Pop();
            PeleaBooboo.Humo(m_Real.transform.position, 0.6f);
            m_Real.Intocable = false;
            m_Saltando = false;
            if (atacarAlLlegar)
            {
                // el beso espera a que la mires (como mucho 4 s)
                yield return new WaitForSeconds(0.35f);
                for (float t = 0f; t < 4f; t += Time.deltaTime)
                {
                    if (m_Real == null || m_Real.EstadoActual != FantasmaCapturable.Estado.Libre || m_Saltando) break;
                    if (Atacar(m_Real.transform, true)) break;
                    yield return null;
                }
            }
        }

        /// <summary>
        /// Lanza un ataque desde 'desde' (el jefe o una de sus copias). Justo: de uno en uno y solo si lo estás viendo
        /// (nada por la espalda). Devuelve si lo ha lanzado.
        /// </summary>
        public bool Atacar(Transform desde, bool corazon)
        {
            if (desde == null || Perfil == null || ProyectilFantasma.EnVuelo > 0 || !ALaVista(desde.position)) return false;
            ProyectilFantasma.Lanzar(this, desde, ColorJefe, corazon, Perfil.velocidadProyectil);
            return true;
        }

        /// <summary>El punto está dentro del ángulo de visión del jugador.</summary>
        public bool ALaVista(Vector3 punto)
        {
            var cam = Camara;
            if (cam == null) return true;
            return Vector3.Angle(cam.forward, punto - cam.position) <= (Perfil != null ? Perfil.anguloVisionAtaque : 55f);
        }

        /// <summary>Un ataque te ha dado: mancha, golpe en la mano, se suelta la cuerda y el jefe se cura.</summary>
        public virtual void TeHanDado(Color color)
        {
            ManchaVision.Salpicar(color);
            if (Boocatcher.Activo) Boocatcher.Activo.Golpeado();
            if (m_Real == null) return;
            m_Real.SoltarCuerda();
            m_Real.Curar(Perfil.curaAlGolpear);
        }

        /// <summary>Aspiraste uno de sus ataques (enCarga = antes de que lo escupiera): le duele.</summary>
        /// <summary>Un ataque pasó de largo sin darte ni ser aspirado.</summary>
        public virtual void AtaqueFallado() { }

        public virtual void AtaqueAbsorbido(FantasmaCapturable origen, bool enCarga)
        {
            if (m_Real != null) m_Real.Danar(Perfil.danoAtaqueAbsorbido);
        }

        // ---------------------------------------------------------------- aviso de inmune

        TextMeshPro m_Inmune;

        /// <summary>
        /// Si le apuntas con el gatillo mientras es intocable (escudo, entrada, transición...), "¡INMUNE!" sobre él para
        /// que se entienda que ahora no le haces nada. 'pista' = segunda línea con lo que sí hay que hacer.
        /// apagar = no mostrarlo aunque le apuntes (p. ej. cuando apuntarle es justo la respuesta).
        /// </summary>
        protected void ComprobarInmune(string pista, bool apagar = false)
        {
            var arma = Boocatcher.Activo;
            var cam = Camara;
            bool on = !apagar && m_Real != null && cam != null && arma != null && !m_Real.Oculto && m_Real.Intocable
                      && m_Real.EstadoActual == FantasmaCapturable.Estado.Libre
                      && arma.EnCono(m_Real.transform.position, 0.25f, 5f);
            if (!on) { if (m_Inmune) m_Inmune.gameObject.SetActive(false); return; }
            if (m_Inmune == null) m_Inmune = TextoFlotante.CrearTexto("Inmune", null, 1.3f, Color.white);
            float t = Time.time;
            m_Inmune.gameObject.SetActive(true);
            m_Inmune.text = pista != null ? "¡INMUNE!\n<size=60%>" + pista + "</size>" : "¡INMUNE!";
            m_Inmune.color = Mathf.Sin(t * 16f) > 0f ? new Color(1f, 0.35f, 0.3f) : Color.white;
            Vector3 donde = m_Real.transform.position + Vector3.up * (Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f) + 0.4f);
            m_Inmune.transform.position = donde;
            m_Inmune.transform.rotation = Quaternion.LookRotation(donde - cam.position, Vector3.up);
            float dist = Vector3.Distance(donde, cam.position);
            m_Inmune.transform.localScale = Vector3.one * Mathf.Clamp(dist * 0.45f, 0.5f, 1.6f) * (1f + 0.1f * Mathf.Sin(t * 12f));
        }

        protected void OcultarInmune()
        {
            if (m_Inmune) m_Inmune.gameObject.SetActive(false);
        }

        /// <summary>Risita suelta en un punto (eco temporal).</summary>
        protected void RisaEn(Vector3 punto)
        {
            var go = new GameObject("RisaJefe");
            go.transform.position = punto;
            var voz = go.AddComponent<SonidoFantasma>();
            if (m_Real.Voz) { voz.tono = m_Real.Voz.tono; voz.volumen = m_Real.Voz.volumen * 1.5f; }
            voz.Risa();
            Destroy(go, 2f);
        }
    }
}
