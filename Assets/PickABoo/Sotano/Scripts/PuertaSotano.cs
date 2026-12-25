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
    /// Está tapiada con dos tablas hasta que se llama a <see cref="Desbloquear"/>. Al usarla, la vista funde a negro,
    /// se carga la escena del sótano encima de la casa y el jugador aparece abajo.
    /// Mientras no exista la cinemática, <see cref="accesoDePrueba"/> deja pasar aunque esté tapiada.
    /// Tiene que ser un objeto raíz de MainDemo: la casa se oculta mientras se está abajo.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class PuertaSotano : MonoBehaviour
    {
        [Header("Acceso")]
        [Tooltip("Tapiada con las tablas. Se quita con Desbloquear() al llegar al jefe final")]
        public bool bloqueada = true;
        [Tooltip("SOLO PRUEBAS: deja bajar aunque esté tapiada y volver desde el cartel de la escalera")]
        public bool accesoDePrueba = true;
        [Tooltip("SOLO EDITOR: al dar a Play en MainDemo se aparece directamente en el sótano")]
        public bool empezarEnSotano;

        [Header("Viaje")]
        public string escenaSotano = "Sotano";
        [Tooltip("Dónde aparece el jugador al volver a la casa")]
        public Transform vueltaACasa;
        [Tooltip("Objetos de la casa que no hace falta dibujar mientras se está abajo")]
        public GameObject[] ocultarAbajo;
        public float duracionFundido = 0.8f;

        [Header("Aspecto")]
        public GameObject[] tablas;
        public Renderer[] puertas;
        [Tooltip("Material de brillo encantado (shader PickABoo/Encantado)")]
        public Material materialAura;
        [ColorUsage(true, true)] public Color colorAura = new Color(1.4f, 1.1f, 0.6f);
        [Range(0, 1)] public float brilloReposo = 0.35f;
        public CanvasGroup cartel;
        public TMP_Text textoCartel;
        public string textoAbierta = "Bajar al sótano";
        public string textoCerrada = "Tapiada. Por algo será...";

        public static PuertaSotano Instancia { get; private set; }

        /// <summary>El jugador está en el sótano.</summary>
        public bool Abajo { get; private set; }

        XRSimpleInteractable m_Interactuable;
        readonly List<Material> m_Auras = new List<Material>();
        float m_Brillo;
        bool m_Viajando;
        float m_AlturaRescateCasa;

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
            ActualizarTablas();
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

        void ActualizarTablas()
        {
            foreach (var t in tablas) if (t) t.SetActive(bloqueada);
        }

        /// <summary>Quita las tablas y deja usar la puerta. Para cuando se llegue al jefe final.</summary>
        public void Desbloquear()
        {
            bloqueada = false;
            ActualizarTablas();
        }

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
