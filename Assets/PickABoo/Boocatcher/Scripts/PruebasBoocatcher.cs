using UnityEngine;
using UnityEngine.InputSystem;

namespace PickABoo.Captura
{
    /// <summary>
    /// Solo para la escena de pruebas: saca fantasmas delante del jugador para practicar la captura.
    /// Teclado del PC: R = fantasma nuevo, 1-5 = elegir tipo (súbdito, Boobert, Booboo, Boozy, Boogie).
    /// Después de capturar uno (o de que se escape) sale otro solo.
    /// </summary>
    public class PruebasBoocatcher : MonoBehaviour
    {
        public GameObject prefabFantasma;
        public PerfilFantasma[] perfiles;
        [Tooltip("Distancia al jugador a la que aparece (m)")]
        public Vector2 distancia = new Vector2(1.8f, 2.8f);
        [Tooltip("Centro de la zona libre de la sala donde pueden estar los fantasmas")]
        public Vector3 centroSala = Vector3.zero;
        [Tooltip("Ancho (x) y fondo (z) de esa zona: no salen fuera (ni se meten en paredes o muebles grandes)")]
        public Vector2 tamanoSala = new Vector2(6.6f, 6.6f);
        public float esperaEntreFantasmas = 2f;
        [Tooltip("Zona de las peleas de jefe: toda la sala (pueden ponerse a tu lado o detrás)")]
        public Vector3 centroSalaJefe = Vector3.zero;
        public Vector2 tamanoSalaJefe = new Vector2(4.3f, 8.3f);

        int m_Perfil;
        FantasmaCapturable m_Actual;
        float m_Espera = 1f;
        PanelAjustes m_Panel;

        /// <summary>Perfil del tipo de fantasma elegido (el que ajusta el panel).</summary>
        public PerfilFantasma PerfilActual => perfiles != null && perfiles.Length > 0 ? perfiles[Mathf.Clamp(m_Perfil, 0, perfiles.Length - 1)] : null;

        void Awake()
        {
            m_Panel = GetComponent<PanelAjustes>();
            if (!m_Panel) m_Panel = gameObject.AddComponent<PanelAjustes>();
            // los fantasmas no salen de la sala al dar tirones (alto: de 0,5 a 2,3 m)
            // en altura: de 0,5 a 2,15 m (techo de la sala a 2,3)
            FantasmaCapturable.LimitesZona = new Bounds(new Vector3(centroSala.x, 1.325f, centroSala.z), new Vector3(tamanoSala.x, 1.65f, tamanoSala.y));
            FantasmaCapturable.LimitesJefe = new Bounds(new Vector3(centroSalaJefe.x, 1.325f, centroSalaJefe.z), new Vector3(tamanoSalaJefe.x, 1.65f, tamanoSalaJefe.y));
        }

        void OnDestroy() { FantasmaCapturable.LimitesZona = null; FantasmaCapturable.LimitesJefe = null; }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) Sacar();
                Key[] teclas = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };
                for (int i = 0; i < teclas.Length && i < perfiles.Length; i++)
                    if (kb[teclas[i]].wasPressedThisFrame) { m_Perfil = i; Sacar(); }
            }

            // los jefes no salen solos: solo con su tecla (o R)
            bool esJefe = PerfilActual != null && PerfilActual.truco != TrucoJefe.Ninguno;
            if (m_Actual == null && m_Espera >= 0f && !esJefe)
            {
                m_Espera -= Time.deltaTime;
                if (m_Espera < 0f) Sacar();
            }
        }

        void Registrar(FantasmaCapturable f, bool capturado)
        {
            int tirones = f.TironesGanados + f.TironesPerdidos;
            string res = (capturado ? "CAPTURADO" : f.CuerdaRota ? "SE ESCAPÓ (cuerda rota)" : "SE ESCAPÓ (lo soltaste)") +
                         $" — {(f.perfil ? f.perfil.nombre : f.name)}\n" +
                         $"tiempo {f.TiempoEnganchado:0.0} s · tirones {f.TironesGanados}/{tirones} ganados · " +
                         $"perfectos {f.Perfectos} · combo máx x{f.ComboMaximo} · tensión máx {f.TensionMaxima:P0}";
            if (m_Panel) res = "[" + m_Panel.ConfigActual + "] " + res;
            Debug.Log("[Pruebas] " + res.Replace("\n", " | "));
            if (m_Panel) m_Panel.Registrar(res);
        }

        void Sacar()
        {
            if (m_Actual != null) Destroy(m_Actual.gameObject);
            var cam = Camera.main ? Camera.main.transform : transform;
            Vector3 frente = cam.forward; frente.y = 0f;
            if (frente.sqrMagnitude < 0.01f) frente = Vector3.forward;
            frente.Normalize();
            Vector3 lado = Vector3.Cross(Vector3.up, frente);
            Vector3 pos = cam.position + frente * Random.Range(distancia.x, distancia.y) + lado * Random.Range(-0.8f, 0.8f);
            pos.x = Mathf.Clamp(pos.x, centroSala.x - tamanoSala.x * 0.5f, centroSala.x + tamanoSala.x * 0.5f);
            pos.z = Mathf.Clamp(pos.z, centroSala.z - tamanoSala.y * 0.5f, centroSala.z + tamanoSala.y * 0.5f);
            pos.y = Mathf.Max(0.6f, cam.position.y + Random.Range(-0.35f, 0.15f));
            var perfilSale = PerfilActual;
            float medio = perfilSale ? perfilSale.altura * 0.5f : 0.35f;
            pos.y = Mathf.Clamp(pos.y, 0.5f + medio, Mathf.Max(0.5f + medio, 2.15f - medio - 0.35f));   // que no salga pegado al techo

            var go = Instantiate(prefabFantasma, pos, Quaternion.identity);
            m_Actual = go.GetComponent<FantasmaCapturable>();
            if (perfiles.Length > 0) m_Actual.perfil = perfiles[Mathf.Clamp(m_Perfil, 0, perfiles.Length - 1)];
            m_Actual.prefabCopias = prefabFantasma;   // Booboo saca sus copias con el mismo prefab
            go.name = "Fantasma_" + (m_Actual.perfil ? m_Actual.perfil.nombre : "prueba");
            m_Actual.AlCapturar += f => { m_Espera = esperaEntreFantasmas; Registrar(f, true); };
            m_Actual.AlEscapar += f => { m_Espera = esperaEntreFantasmas; Registrar(f, false); };
            m_Espera = -1f;
            Debug.Log($"[Pruebas] Sale {go.name}");
        }
    }
}
