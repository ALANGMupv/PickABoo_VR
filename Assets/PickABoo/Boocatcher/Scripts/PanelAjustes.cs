using System;
using System.Collections.Generic;
using System.Text;
using PickABoo.Jugador;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace PickABoo.Captura
{
    /// <summary>
    /// SOLO PARA PRUEBAS: panel flotante sobre la mano izquierda para ajustar la captura sin quitarse las gafas.
    /// Y (o F1 en el teclado) lo abre y cierra. Stick izquierdo (o flechas): arriba/abajo elige, izquierda/derecha cambia.
    /// Mientras está abierto se desactiva el movimiento con el stick.
    /// X (o F2-F7) cambia entre 6 configuraciones completas para comparar sensaciones.
    /// Trabaja sobre COPIAS de los perfiles: nada se guarda en los assets. Cuando una configuración guste, se fija a mano.
    /// </summary>
    public class PanelAjustes : MonoBehaviour
    {
        class Ajuste
        {
            public string nombre;
            public Func<float> leer;
            public Action<float> escribir;
            public float paso, min, max;
            public bool delPerfil;
        }

        PruebasBoocatcher m_Pruebas;
        Boocatcher m_Boocatcher;
        Transform m_ManoIzquierda, m_Camara;
        Transform m_Panel;
        TextMeshPro m_Texto;
        InputAction m_Boton, m_Stick;
        readonly List<Ajuste> m_Ajustes = new List<Ajuste>();
        readonly List<ContinuousMoveProvider> m_Movimiento = new List<ContinuousMoveProvider>();
        int m_Sel;
        bool m_Abierto;
        float m_Repetir;
        Vector2 m_StickAntes;
        string m_Resumen = "(todavía ninguna captura)";
        InputAction m_BotonConfig;
        PerfilFantasma[] m_Originales;
        int m_Config;

        /// <summary>Una forma de jugar: multiplica los valores de cada perfil y fija los del Boocatcher.</summary>
        class Config
        {
            public string nombre, descripcion;
            public float ganar = 1, ventana = 1, aviso = 1, duracion = 1, distancia = 1, tension = 1, dano = 1, pausa = 1, arma = 1;
            public float congelado = 0.09f, camaraLenta = 0.35f, rigidez = 10f, clic = 0.45f;
            public int epico = 0;             // cada cuántos tirones uno épico (0 = nunca)
            public float multEpico = 2.2f;
        }

        // La F ("frenético + épico") ganó y ya está fijada en los perfiles y el prefab.
        // Para comparar variantes nuevas se añaden aquí como multiplicadores sobre lo actual.
        static readonly Config[] k_Configs =
        {
            new Config { nombre = "Actual", descripcion = "Frenético + épico (la F), ya guardada",
                         epico = 3, multEpico = 2.4f, congelado = 0.07f, camaraLenta = 0.5f, rigidez = 9f, clic = 0.55f },
        };

        /// <summary>Nombre de la configuración activa (para el registro).</summary>
        public string ConfigActual => k_Configs[m_Config].nombre;

        PerfilFantasma Perfil => m_Pruebas != null ? m_Pruebas.PerfilActual : null;

        void Awake()
        {
            m_Pruebas = GetComponent<PruebasBoocatcher>();
            m_Boton = new InputAction("PanelBoton", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
            m_Stick = new InputAction("PanelStick", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
            m_BotonConfig = new InputAction("PanelConfig", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}");
            m_Boton.Enable();
            m_Stick.Enable();
            m_BotonConfig.Enable();

            // copias de los perfiles para no tocar los assets
            if (m_Pruebas != null && m_Pruebas.perfiles != null)
            {
                m_Originales = (PerfilFantasma[])m_Pruebas.perfiles.Clone();
                for (int i = 0; i < m_Pruebas.perfiles.Length; i++)
                    if (m_Originales[i]) { m_Pruebas.perfiles[i] = Instantiate(m_Originales[i]); m_Pruebas.perfiles[i].name = m_Originales[i].name; }
            }
        }

        void AplicarConfig(int i, bool avisar)
        {
            m_Config = (i + k_Configs.Length) % k_Configs.Length;
            var c = k_Configs[m_Config];
            if (m_Originales != null)
                for (int k = 0; k < m_Originales.Length; k++)
                {
                    var o = m_Originales[k]; var p = m_Pruebas.perfiles[k];
                    if (!o || !p) continue;
                    p.distanciaParaGanar = o.distanciaParaGanar * c.ganar;
                    p.ventanaPerfecto = o.ventanaPerfecto * c.ventana;
                    p.avisoTiron = o.avisoTiron * c.aviso;
                    p.duracionTiron = o.duracionTiron * c.duracion;
                    p.distanciaTiron = o.distanciaTiron * c.distancia;
                    p.tensionPorTiron = o.tensionPorTiron * c.tension;
                    p.danoAlGanar = o.danoAlGanar * c.dano;
                    p.pausaEntreTirones = o.pausaEntreTirones * c.pausa;
                    p.fuerzaSobreArma = o.fuerzaSobreArma * c.arma;
                    p.cadaCuantosEpico = c.epico;
                    p.multiplicadorEpico = c.multEpico;
                }
            if (m_Boocatcher)
            {
                m_Boocatcher.congelado = c.congelado;
                m_Boocatcher.camaraLenta = c.camaraLenta;
                m_Boocatcher.rigidezAspirando = c.rigidez;
                m_Boocatcher.vibracionClic = c.clic;
            }
            Debug.Log($"[Ajustes] Configuración {c.nombre}: {c.descripcion}");
            if (avisar && m_Camara)
                TextoFlotante.Lanzar(m_Camara.position + m_Camara.forward * 1.2f, c.nombre + "\n<size=50%>" + c.descripcion + "</size>",
                                     new Color(0.6f, 1f, 0.9f), 1f, 2.5f, 0.1f);
        }

        void Start()
        {
            m_Boocatcher = FindAnyObjectByType<Boocatcher>();
            if (Camera.main) m_Camara = Camera.main.transform;
            foreach (var m in FindObjectsByType<ManoMando>(FindObjectsSortMode.None))
                if (!m.derecha) m_ManoIzquierda = m.transform;
            m_Movimiento.AddRange(FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None));

            // del perfil del fantasma actual
            P("Distancia para ganar (m)", p => p.distanciaParaGanar, (p, v) => p.distanciaParaGanar = v, 0.01f, 0.03f, 0.5f);
            P("Ventana PERFECTO (s)", p => p.ventanaPerfecto, (p, v) => p.ventanaPerfecto = v, 0.05f, 0.1f, 1.5f);
            P("Aviso antes del tirón (s)", p => p.avisoTiron, (p, v) => p.avisoTiron = v, 0.05f, 0.1f, 1.5f);
            P("Duración del tirón (s)", p => p.duracionTiron, (p, v) => p.duracionTiron = v, 0.1f, 0.3f, 3f);
            P("Distancia del tirón (m)", p => p.distanciaTiron, (p, v) => p.distanciaTiron = v, 0.1f, 0.2f, 3f);
            P("Tensión por tirón", p => p.tensionPorTiron, (p, v) => p.tensionPorTiron = v, 0.05f, 0.05f, 1f);
            P("Daño al ganar", p => p.danoAlGanar, (p, v) => p.danoAlGanar = v, 0.02f, 0.02f, 1f);
            P("Pausa mín. entre tirones (s)", p => p.pausaEntreTirones.x, (p, v) => p.pausaEntreTirones = new Vector2(v, Mathf.Max(v, p.pausaEntreTirones.y)), 0.1f, 0.3f, 6f);
            P("Pausa máx. entre tirones (s)", p => p.pausaEntreTirones.y, (p, v) => p.pausaEntreTirones = new Vector2(Mathf.Min(v, p.pausaEntreTirones.x), v), 0.1f, 0.3f, 6f);
            P("Inclina el arma (°)", p => p.fuerzaSobreArma, (p, v) => p.fuerzaSobreArma = v, 1f, 0f, 40f);
            // del Boocatcher
            B("Congelado al ganar (s)", b => b.congelado, (b, v) => b.congelado = v, 0.01f, 0f, 0.3f);
            B("Cámara lenta remate (s)", b => b.camaraLenta, (b, v) => b.camaraLenta = v, 0.05f, 0f, 1.5f);
            B("Rigidez aspirando", b => b.rigidezAspirando, (b, v) => b.rigidezAspirando = v, 1f, 2f, 40f);
            B("Vibración por clic", b => b.vibracionClic, (b, v) => b.vibracionClic = v, 0.05f, 0f, 1f);
            B("Vibración del motor", b => b.vibracionMotor, (b, v) => b.vibracionMotor = v, 0.02f, 0f, 1f);

            CrearPanel();
            Mostrar(false);
            AplicarConfig(0, false);
        }

        void P(string n, Func<PerfilFantasma, float> leer, Action<PerfilFantasma, float> escribir, float paso, float min, float max) =>
            m_Ajustes.Add(new Ajuste
            {
                nombre = n, paso = paso, min = min, max = max, delPerfil = true,
                leer = () => Perfil ? leer(Perfil) : 0f,
                escribir = v => { if (Perfil) escribir(Perfil, v); }
            });

        void B(string n, Func<Boocatcher, float> leer, Action<Boocatcher, float> escribir, float paso, float min, float max) =>
            m_Ajustes.Add(new Ajuste
            {
                nombre = n, paso = paso, min = min, max = max,
                leer = () => m_Boocatcher ? leer(m_Boocatcher) : 0f,
                escribir = v => { if (m_Boocatcher) escribir(m_Boocatcher, v); }
            });

        void CrearPanel()
        {
            m_Panel = new GameObject("PanelAjustes").transform;
            var fondo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(fondo.GetComponent<Collider>());
            fondo.name = "Fondo";
            fondo.transform.SetParent(m_Panel, false);
            fondo.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            fondo.transform.localScale = new Vector3(0.42f, 0.46f, 1f);
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh)
            {
                var mat = new Material(sh);
                mat.SetColor("_BaseColor", new Color(0.06f, 0.04f, 0.12f));
                fondo.GetComponent<Renderer>().sharedMaterial = mat;
            }

            m_Texto = TextoFlotante.CrearTexto("Texto", m_Panel, 0.16f, Color.white);
            m_Texto.outlineWidth = 0f;
            m_Texto.fontStyle = FontStyles.Normal;
            m_Texto.alignment = TextAlignmentOptions.TopLeft;
            m_Texto.rectTransform.sizeDelta = new Vector2(0.39f, 0.43f);
            m_Texto.textWrappingMode = TextWrappingModes.Normal;
            m_Texto.richText = true;
        }

        void Mostrar(bool abierto)
        {
            m_Abierto = abierto;
            if (m_Panel) m_Panel.gameObject.SetActive(abierto);
            // el stick izquierdo es del panel mientras está abierto
            foreach (var mp in m_Movimiento) if (mp) mp.enabled = !abierto;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (m_Boton.WasPressedThisFrame() || (kb != null && kb.f1Key.wasPressedThisFrame)) Mostrar(!m_Abierto);
            if (m_BotonConfig.WasPressedThisFrame()) AplicarConfig(m_Config + 1, true);
            if (kb != null)
            {
                Key[] teclas = { Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7 };
                for (int i = 0; i < teclas.Length; i++) if (kb[teclas[i]].wasPressedThisFrame) AplicarConfig(i, true);
            }
            if (!m_Abierto || m_Ajustes.Count == 0) return;

            Vector2 st = m_Stick.ReadValue<Vector2>();
            if (kb != null)
            {
                if (kb.upArrowKey.isPressed) st.y = 1f;
                if (kb.downArrowKey.isPressed) st.y = -1f;
                if (kb.rightArrowKey.isPressed) st.x = 1f;
                if (kb.leftArrowKey.isPressed) st.x = -1f;
            }
            bool fuera = st.magnitude > 0.6f;
            bool fueraAntes = m_StickAntes.magnitude > 0.6f;
            m_Repetir -= Time.unscaledDeltaTime;
            if (fuera && (!fueraAntes || m_Repetir <= 0f))
            {
                m_Repetir = fueraAntes ? 0.12f : 0.4f;
                if (Mathf.Abs(st.y) > Mathf.Abs(st.x))
                    m_Sel = (m_Sel + (st.y > 0 ? -1 : 1) + m_Ajustes.Count) % m_Ajustes.Count;
                else
                {
                    var a = m_Ajustes[m_Sel];
                    float v = Mathf.Clamp(a.leer() + (st.x > 0 ? a.paso : -a.paso), a.min, a.max);
                    a.escribir(Mathf.Round(v / a.paso) * a.paso);
                }
            }
            m_StickAntes = st;
        }

        void LateUpdate()
        {
            if (!m_Abierto || m_Panel == null) return;
            if (m_Camara == null && Camera.main) m_Camara = Camera.main.transform;
            Transform ancla = m_ManoIzquierda != null ? m_ManoIzquierda : m_Camara;
            if (ancla == null) return;
            Vector3 pos = m_ManoIzquierda != null ? ancla.position + Vector3.up * 0.2f : ancla.position + ancla.forward * 0.6f;
            m_Panel.position = pos;
            if (m_Camara)
            {
                Vector3 d = pos - m_Camara.position;
                if (d.sqrMagnitude > 0.0001f) m_Panel.rotation = Quaternion.LookRotation(d);
            }

            var sb = new StringBuilder();
            sb.Append("<b>").Append(k_Configs[m_Config].nombre).Append("</b>  <size=70%>(X cambia)  perfil: ").Append(Perfil ? Perfil.nombre : "-").Append("</size>\n");
            for (int i = 0; i < m_Ajustes.Count; i++)
            {
                var a = m_Ajustes[i];
                if (i == m_Sel) sb.Append("<color=#FFD54A>> ");
                else sb.Append(a.delPerfil ? "<color=#DDDDDD>  " : "<color=#9FE8FF>  ");
                sb.Append(a.nombre).Append(": <b>").Append(a.leer().ToString("0.##")).Append("</b></color>\n");
            }
            sb.Append("\n<size=75%><color=#B0FFB0>Última captura:</color>\n").Append(m_Resumen).Append("</size>");
            m_Texto.text = sb.ToString();
        }

        /// <summary>Resumen de la última captura (lo llama PruebasBoocatcher).</summary>
        public void Registrar(string resumen) => m_Resumen = resumen;

        void OnDisable()
        {
            foreach (var mp in m_Movimiento) if (mp) mp.enabled = true;
            if (m_Boocatcher)
                Debug.Log($"[Ajustes] Valores del Boocatcher para copiar al prefab: congelado={m_Boocatcher.congelado:0.##}, " +
                          $"camaraLenta={m_Boocatcher.camaraLenta:0.##}, rigidezAspirando={m_Boocatcher.rigidezAspirando:0.##}, " +
                          $"vibracionClic={m_Boocatcher.vibracionClic:0.##}, vibracionMotor={m_Boocatcher.vibracionMotor:0.##}");
        }

        void OnDestroy()
        {
            m_Boton?.Dispose();
            m_Stick?.Dispose();
            m_BotonConfig?.Dispose();
            if (m_Panel) Destroy(m_Panel.gameObject);
        }
    }
}
