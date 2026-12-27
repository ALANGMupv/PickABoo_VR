using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PickABoo.Jugador;
using PickABoo.Sonido;
using PickABoo.Transiciones;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Pausa = PickABoo.MenuPausa.MenuPausa;

namespace PickABoo.Sotano
{
    /// <summary>
    /// Puerta de la casa que lleva al sótano del jefe final.
    /// Está cerrada hasta que sus tres huecos tienen el orbe de cada jefe (<see cref="ColocarOrbe"/>): con el tercero
    /// se llama a <see cref="Desbloquear"/>. Al usarla, la vista funde a negro, se carga la escena del sótano
    /// encima de la casa y el jugador aparece abajo.
    /// Mientras no exista la cinemática, <see cref="accesoDePrueba"/> deja pasar aunque falten orbes.
    /// Tiene que ser un objeto raíz de MainDemo: la casa se oculta mientras se está abajo.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class PuertaSotano : MonoBehaviour
    {
        /// <summary>Jefes que sueltan un orbe, en el orden de los huecos (de izquierda a derecha).</summary>
        public enum Jefe { Boobert, Booboo, Boozy }

        [System.Serializable]
        public class HuecoOrbe
        {
            public Jefe jefe;
            [Tooltip("Centro del orbe ya encajado")]
            public Transform ancla;
            [Tooltip("Fondo esmaltado del hueco: se enciende al colocar el orbe")]
            public Renderer fondo;
            [Tooltip("Resplandor sobre la madera; solo se dibuja con el orbe puesto")]
            public Renderer halo;
            public Material materialOrbe;
            [ColorUsage(false, true)] public Color brilloVacio, brilloLleno, brilloHalo;

            [System.NonSerialized] public Transform orbe;
            [System.NonSerialized] public float encendido;
        }

        [Header("Acceso")]
        [Tooltip("Cerrada hasta que estén los tres orbes. Se quita con Desbloquear()")]
        public bool bloqueada = true;
        [Tooltip("SOLO PRUEBAS: deja bajar aunque falten orbes y volver desde el cartel de la escalera")]
        public bool accesoDePrueba = true;
        [Tooltip("SOLO EDITOR: al dar a Play en MainDemo se aparece directamente en el sótano")]
        public bool empezarEnSotano;

        [Header("Orbes de los jefes")]
        public HuecoOrbe[] huecos;
        [Tooltip("Orbe sin color: cada hueco le pone su material")]
        public GameObject prefabOrbe;
        [Tooltip("Lo que tarda en encajar y encenderse")]
        public float duracionEncaje = 0.6f;

        [Header("Viaje")]
        public string escenaSotano = "Sotano";
        [Tooltip("Dónde aparece el jugador al volver a la casa")]
        public Transform vueltaACasa;
        [Tooltip("Objetos de la casa que no hace falta dibujar mientras se está abajo")]
        public GameObject[] ocultarAbajo;
        public float duracionFundido = 0.8f;

        [Header("Aspecto")]
        public Renderer[] puertas;
        [Tooltip("Material de brillo encantado (shader PickABoo/Encantado)")]
        public Material materialAura;
        [ColorUsage(true, true)] public Color colorAura = new Color(1.4f, 1.1f, 0.6f);
        [Range(0, 1)] public float brilloReposo = 0.35f;
        public CanvasGroup cartel;
        public TMP_Text textoCartel;
        public string textoAbierta = "Bajar al sótano";
        public string textoCerrada = "Faltan orbes.\nBoogie no abre a cualquiera...";

        public static PuertaSotano Instancia { get; private set; }

        /// <summary>El jugador está en el sótano.</summary>
        public bool Abajo { get; private set; }

        XRSimpleInteractable m_Interactuable;
        readonly List<Material> m_Auras = new List<Material>();
        float m_Brillo;
        bool m_Viajando;
        float m_AlturaRescateCasa;

        static readonly int k_Emision = Shader.PropertyToID("_EmissionColor");
        static readonly int k_Color = Shader.PropertyToID("_Color");
        MaterialPropertyBlock m_Bloque;

        bool PuedePasar => !bloqueada || accesoDePrueba;

        void Awake()
        {
            Instancia = this;
            m_Interactuable = GetComponent<XRSimpleInteractable>();
            m_Interactuable.hoverEntered.AddListener(a => Menu.ObjetoEncantado.Vibrar(a.interactorObject, 0.25f, 0.06f));
            m_Interactuable.selectEntered.AddListener(_ => Usar());

            if (materialAura != null)
                foreach (var p in puertas)
                {
                    var mf = p.GetComponent<MeshFilter>();
                    if (mf == null) continue;
                    var capa = new GameObject("Aura_" + p.name);
                    capa.transform.SetParent(p.transform, false);
                    capa.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var r = capa.AddComponent<MeshRenderer>();
                    var m = new Material(materialAura);
                    m.SetColor("_Color", colorAura);
                    r.sharedMaterial = m;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    m_Auras.Add(m);
                }
            if (cartel) cartel.alpha = 0;
            foreach (var h in huecos) PintarHueco(h);
        }

        void Start()
        {
#if UNITY_EDITOR
            if (empezarEnSotano && !SceneManager.GetSceneByName("Menu").isLoaded) Bajar();
#endif
        }

        void OnDestroy()
        {
            if (Instancia == this) Instancia = null;
            if (m_Viajando) Pausa.Bloqueado = false;
            foreach (var m in m_Auras) if (m) Destroy(m);
        }

        void Update()
        {
            AnimarOrbes();
            bool apuntada = m_Interactuable.isHovered && !m_Viajando;
            // el gatillo también sirve (además del agarre) mientras se apunta a la puerta
            if (apuntada)
                foreach (var i in m_Interactuable.interactorsHovering)
                    if (i is XRBaseInputInteractor e && e.activateInput.ReadWasPerformedThisFrame()) { Usar(); break; }

            float objetivo = m_Viajando ? 1.6f : apuntada ? 1f : PuedePasar ? brilloReposo : 0f;
            m_Brillo = Mathf.MoveTowards(m_Brillo, objetivo, Time.deltaTime * 2.5f);
            foreach (var m in m_Auras) { m.SetFloat("_Realce", m_Brillo); m.SetFloat("_Visibilidad", Mathf.Clamp01(m_Brillo * 1.5f)); }

            if (cartel)
            {
                if (textoCartel && apuntada) textoCartel.text = PuedePasar ? textoAbierta : textoCerrada;
                cartel.alpha = Mathf.MoveTowards(cartel.alpha, apuntada ? 1 : 0, Time.deltaTime * 4f);
            }
        }

        /// <summary>Cuántos orbes hay puestos.</summary>
        public int OrbesColocados => huecos.Count(h => h.orbe);

        public bool TieneOrbe(Jefe jefe) => huecos.Any(h => h.jefe == jefe && h.orbe);

        /// <summary>
        /// Encaja el orbe de un jefe en su hueco y lo enciende. Con el último, abre la puerta.
        /// Devuelve false si ese orbe ya estaba puesto.
        /// </summary>
        public bool ColocarOrbe(Jefe jefe)
        {
            var h = huecos.FirstOrDefault(x => x.jefe == jefe);
            if (h == null || h.orbe) return false;
            h.orbe = Instantiate(prefabOrbe, h.ancla).transform;
            h.orbe.name = "Orbe_" + jefe;
            h.orbe.GetComponent<Renderer>().sharedMaterial = h.materialOrbe;
            h.encendido = 0;
            PintarHueco(h);
            if (OrbesColocados == huecos.Length) Desbloquear();
            return true;
        }

        /// <summary>SOLO PRUEBAS: vacía los huecos y vuelve a cerrar la puerta.</summary>
        public void QuitarOrbes()
        {
            foreach (var h in huecos)
            {
                if (h.orbe) Destroy(h.orbe.gameObject);
                h.orbe = null;
                h.encendido = 0;
                PintarHueco(h);
            }
            bloqueada = true;
        }

        void AnimarOrbes()
        {
            foreach (var h in huecos)
            {
                if (!h.orbe || h.encendido >= 1) continue;
                h.encendido = Mathf.MoveTowards(h.encendido, 1, Time.deltaTime / Mathf.Max(0.01f, duracionEncaje));
                PintarHueco(h);
            }
        }

        void PintarHueco(HuecoOrbe h)
        {
            float k = Mathf.SmoothStep(0, 1, h.encendido);
            // el orbe entra desde fuera (la cara de la puerta mira hacia -X) mientras crece
            if (h.orbe)
            {
                h.orbe.localPosition = Vector3.left * (0.12f * (1 - k));
                h.orbe.localScale = Vector3.one * Mathf.Lerp(0.3f, 1, k);
            }
            m_Bloque ??= new MaterialPropertyBlock();
            m_Bloque.Clear();
            m_Bloque.SetColor(k_Emision, Color.Lerp(h.brilloVacio, h.brilloLleno, k));
            h.fondo.SetPropertyBlock(m_Bloque);

            h.halo.enabled = k > 0;
            m_Bloque.Clear();
            m_Bloque.SetColor(k_Color, h.brilloHalo * k);
            h.halo.SetPropertyBlock(m_Bloque);
        }

        /// <summary>Deja usar la puerta. Lo llama el tercer orbe; la futura cinemática también puede.</summary>
        public void Desbloquear() => bloqueada = false;

        void Usar()
        {
            if (m_Viajando || Abajo) return;
            if (PuedePasar) Bajar();
            else AudioDemo.Efecto("sonidoPestillo", transform.position, 0.4f, 0.8f);
        }

        /// <summary>Lleva al jugador al sótano. La futura cinemática puede llamarlo directamente.</summary>
        public void Bajar()
        {
            if (m_Viajando || Abajo || CargadorEscenas.Cargando) return;
            StartCoroutine(Viajar(true));
        }

        /// <summary>Devuelve al jugador delante de la puerta y descarga el sótano.</summary>
        public void VolverACasa()
        {
            if (m_Viajando || !Abajo || CargadorEscenas.Cargando) return;
            StartCoroutine(Viajar(false));
        }

        IEnumerator Viajar(bool bajar)
        {
            var limites = FindFirstObjectByType<LimitesJugador>();
            if (!limites) { Debug.LogError("PuertaSotano: no hay jugador (LimitesJugador) en la escena."); yield break; }

            m_Viajando = true;
            Pausa.Bloqueado = true;
            var proveedores = limites.GetComponentsInChildren<LocomotionProvider>().Where(p => p.enabled).ToList();
            foreach (var p in proveedores) p.enabled = false;

            if (bajar) AudioDemo.Efecto("sonidoPestillo", transform.position, 0.6f);
            // LimitesJugador también usa el fundido: se para para que no lo aclare a mitad del viaje
            limites.enabled = false;
            var f = Fundido.Instancia;
            if (f) yield return f.A(Color.black, duracionFundido);

            bool hecho = !bajar;
            if (bajar)
            {
                if (!SceneManager.GetSceneByName(escenaSotano).isLoaded)
                    yield return SceneManager.LoadSceneAsync(escenaSotano, LoadSceneMode.Additive);
                var sala = FindFirstObjectByType<SalaSotano>();
                if (sala)
                {
                    Ocultar(true);
                    m_AlturaRescateCasa = limites.alturaRescate;
                    limites.Trasladar(sala.llegadaJugador.position, sala.llegadaJugador.eulerAngles.y, sala.alturaRescate);
                    hecho = Abajo = true;
                }
                else Debug.LogError($"PuertaSotano: no se ha podido cargar la escena {escenaSotano}. ¿Está en Build Settings?");
            }
            else
            {
                Ocultar(false);
                limites.Trasladar(vueltaACasa.position, vueltaACasa.eulerAngles.y, m_AlturaRescateCasa);
                Abajo = false;
                yield return SceneManager.UnloadSceneAsync(escenaSotano);
            }
            if (hecho) LightProbes.TetrahedralizeAsync();

            // un momento en negro para que se asienten la carga y la física
            yield return new WaitForSeconds(0.3f);
            limites.enabled = true;
            foreach (var p in proveedores) if (p) p.enabled = true;
            Pausa.Bloqueado = false;
            f = Fundido.Instancia;
            if (f) yield return f.Aparecer(duracionFundido);
            m_Viajando = false;
        }

        void Ocultar(bool ocultar)
        {
            foreach (var o in ocultarAbajo) if (o) o.SetActive(!ocultar);
        }
    }
}
