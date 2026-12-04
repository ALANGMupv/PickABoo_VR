using System.Collections;
using PickABoo.Jugador;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Captura
{
    /// <summary>
    /// La aspiradora caza-fantasmas. Se coge con cualquier mano; el gatillo de esa mano (analógico) aspira
    /// lo que haya dentro del cono que sale de la boquilla. Baja la resistencia del fantasma más centrado,
    /// muestra su resistencia en la barra y hace vibrar el mando. Al soltarla vuelve a su sitio.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Boocatcher : MonoBehaviour
    {
        [Header("Succión")]
        [Tooltip("Punta de la boquilla; su eje Z es la dirección en la que aspira")]
        public Transform boquilla;
        [Tooltip("Distancia máxima a la que aspira (m)")]
        public float alcance = 3.5f;
        [Tooltip("Medio ángulo del cono (grados)")]
        [Range(5, 45)] public float anguloCono = 18f;
        [Tooltip("Por debajo de este valor el gatillo no aspira")]
        [Range(0, 0.5f)] public float zonaMuerta = 0.08f;
        [Tooltip("Capas que tapan la succión (paredes, muebles)")]
        public LayerMask obstaculos = 1;

        [Header("Aspecto")]
        public Transform cono;                  // malla del cono: punta en el origen, base en z=1 con radio 1
        public Renderer conoRenderer;
        [ColorUsage(true, true)] public Color colorCono = new Color(0.75f, 0.95f, 1f, 0.22f);
        public Transform barraRelleno;          // se escala en X con la resistencia del fantasma
        public float anchoBarra = 0.066f;
        public Transform deposito;              // da un salto al capturar
        public Renderer depositoRenderer;
        [ColorUsage(true, true)] public Color colorCaptura = new Color(1f, 0.74f, 0.35f, 1f);

        [Header("Vibración")]
        [Range(0, 1)] public float vibracionVacio = 0.06f;     // aspirando sin nada dentro
        [Range(0, 1)] public float vibracionAspirando = 0.25f; // con un fantasma, sube según pierde resistencia
        [Range(0, 1)] public float vibracionCaptura = 1f;

        [Header("Al soltarla")]
        public bool volverAlSoltar = true;
        public float duracionVuelta = 0.6f;

        public int Capturados { get; private set; }

        XRGrabInteractable m_Agarre;
        IXRSelectInteractor m_Mano;
        InputAction m_Gatillo;
        Vector3 m_PosReposo;
        Quaternion m_RotReposo;
        float m_Visibilidad;     // del cono, suavizada
        float m_Barra = 1f;
        MaterialPropertyBlock m_Mpb;
        Vector3 m_EscalaDeposito;
        Color m_ColorDeposito;
        Coroutine m_Vuelta, m_Salto;

        void Awake()
        {
            m_Agarre = GetComponent<XRGrabInteractable>();
            m_Agarre.selectEntered.AddListener(AlCoger);
            m_Agarre.selectExited.AddListener(AlSoltar);
            m_PosReposo = transform.position;
            m_RotReposo = transform.rotation;
            m_Mpb = new MaterialPropertyBlock();
            if (deposito) m_EscalaDeposito = deposito.localScale;
            if (depositoRenderer && depositoRenderer.sharedMaterial && depositoRenderer.sharedMaterial.HasProperty("_BaseColor"))
                m_ColorDeposito = depositoRenderer.sharedMaterial.GetColor("_BaseColor");
            AjustarCono();
            PintarCono(0f);
            PintarBarra(1f);
        }

        void OnDestroy() => SoltarGatillo();

        void AlCoger(SelectEnterEventArgs a)
        {
            m_Mano = a.interactorObject;
            if (m_Vuelta != null) { StopCoroutine(m_Vuelta); m_Vuelta = null; }
            // qué mano la coge: la del ManoMando del mando, o por el nombre si no lo hay
            var t = m_Mano.transform;
            var mano = t.GetComponentInParent<ManoMando>();
            bool derecha = mano != null ? mano.derecha : !t.name.ToLowerInvariant().Contains("left");
            SoltarGatillo();
            m_Gatillo = new InputAction("GatilloBoocatcher", InputActionType.Value,
                "<XRController>{" + (derecha ? "RightHand" : "LeftHand") + "}/{Trigger}");
            m_Gatillo.Enable();
            VibracionMando.Pulso(m_Mano, 0.35f, 0.06f);
        }

        void AlSoltar(SelectExitEventArgs a)
        {
            if (a.interactorObject != m_Mano) return;
            m_Mano = null;
            SoltarGatillo();
            if (volverAlSoltar) m_Vuelta = StartCoroutine(Volver());
        }

        void SoltarGatillo()
        {
            if (m_Gatillo == null) return;
            m_Gatillo.Disable();
            m_Gatillo.Dispose();
            m_Gatillo = null;
        }

        void Update()
        {
            float gatillo = m_Gatillo != null ? m_Gatillo.ReadValue<float>() : 0f;
            float fuerza = gatillo < zonaMuerta ? 0f : Mathf.InverseLerp(zonaMuerta, 1f, gatillo);

            FantasmaCapturable objetivo = null;
            float centrado = 0f;
            if (fuerza > 0f && boquilla != null) objetivo = Buscar(out centrado);

            if (objetivo != null)
            {
                objetivo.Succionar(this, boquilla, fuerza * Mathf.Lerp(0.35f, 1f, centrado));
                m_Barra = objetivo.Resistencia01;
                VibracionMando.Continuo(m_Mano, fuerza * vibracionAspirando + (1f - objetivo.Resistencia01) * 0.35f);
            }
            else
            {
                m_Barra = Mathf.MoveTowards(m_Barra, 1f, Time.deltaTime * 2f);
                if (fuerza > 0f) VibracionMando.Continuo(m_Mano, fuerza * vibracionVacio);
            }

            m_Visibilidad = Mathf.Lerp(m_Visibilidad, fuerza, 1f - Mathf.Exp(-12f * Time.deltaTime));
            PintarCono(m_Visibilidad * (objetivo != null ? 1.4f : 1f));
            PintarBarra(m_Barra);
        }

        /// <summary>El fantasma más centrado dentro del cono y sin nada en medio.</summary>
        FantasmaCapturable Buscar(out float centradoMejor)
        {
            FantasmaCapturable mejor = null;
            float puntuacionMejor = float.MinValue;
            centradoMejor = 0f;
            Vector3 origen = boquilla.position;
            Vector3 eje = boquilla.forward;
            foreach (var f in FantasmaCapturable.Activos)
            {
                if (f == null || f.EstadoActual == FantasmaCapturable.Estado.Capturado || f.EstadoActual == FantasmaCapturable.Estado.Escapado) continue;
                Vector3 d = f.transform.position - origen;
                float dist = d.magnitude;
                if (dist > alcance || dist < 0.01f) continue;
                float angulo = Vector3.Angle(eje, d);
                // el fantasma tiene tamaño: se le da algo de margen al ángulo cuando está cerca
                float margen = Mathf.Rad2Deg * Mathf.Atan2(f.transform.lossyScale.y * 0.25f, dist);
                if (angulo > anguloCono + margen) continue;
                if (Tapado(origen, d / dist, dist - 0.2f)) continue;
                float centrado = 1f - Mathf.Clamp01(angulo / (anguloCono + margen));
                float puntuacion = centrado - dist / alcance * 0.3f;
                if (puntuacion > puntuacionMejor) { puntuacionMejor = puntuacion; mejor = f; centradoMejor = centrado; }
            }
            return mejor;
        }

        readonly RaycastHit[] m_Golpes = new RaycastHit[8];

        // Algo fijo (pared, mueble) entre la boquilla y el fantasma. No cuentan el jugador ni los objetos que se cogen.
        bool Tapado(Vector3 origen, Vector3 dir, float dist)
        {
            if (dist <= 0f) return false;
            int n = Physics.RaycastNonAlloc(origen, dir, m_Golpes, dist, obstaculos, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = m_Golpes[i].collider;
                if (c == null || c is CharacterController || c.attachedRigidbody != null) continue;
                return true;
            }
            return false;
        }

        void AjustarCono()
        {
            if (cono == null) return;
            float r = Mathf.Tan(anguloCono * Mathf.Deg2Rad) * alcance;
            cono.localScale = new Vector3(r, r, alcance);
        }

        void OnValidate() => AjustarCono();

        void PintarCono(float v)
        {
            if (conoRenderer == null) return;
            conoRenderer.enabled = v > 0.01f;
            if (!conoRenderer.enabled) return;
            var c = colorCono;
            c.a *= Mathf.Clamp01(v) * (0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
            conoRenderer.GetPropertyBlock(m_Mpb);
            m_Mpb.SetColor("_BaseColor", c);
            conoRenderer.SetPropertyBlock(m_Mpb);
        }

        void PintarBarra(float valor)
        {
            if (barraRelleno == null) return;
            valor = Mathf.Clamp01(valor);
            var s = barraRelleno.localScale; s.x = Mathf.Max(0.0001f, anchoBarra * valor); barraRelleno.localScale = s;
            var p = barraRelleno.localPosition; p.x = -anchoBarra * (1f - valor) * 0.5f; barraRelleno.localPosition = p;
        }

        // ---------- avisos del fantasma ----------

        public void FantasmaCapturado(FantasmaCapturable f)
        {
            Capturados++;
            VibracionMando.Pulso(m_Mano, vibracionCaptura, 0.15f);
            if (m_Salto != null) StopCoroutine(m_Salto);
            m_Salto = StartCoroutine(SaltoDeposito());
            Debug.Log($"[Boocatcher] ¡Capturado {(f.perfil ? f.perfil.nombre : f.name)}! Total: {Capturados}");
        }

        public void FantasmaEscapado(FantasmaCapturable f)
        {
            VibracionMando.Pulso(m_Mano, 0.2f, 0.05f);
            Debug.Log($"[Boocatcher] Se escapó {(f.perfil ? f.perfil.nombre : f.name)}");
        }

        IEnumerator SaltoDeposito()
        {
            yield return new WaitForSeconds(0.28f);   // cuando el fantasma termina de entrar
            VibracionMando.Pulso(m_Mano, 0.4f, 0.05f);
            const float dur = 0.35f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                float salto = Mathf.Sin(k * Mathf.PI) * (1f - k) * 0.35f;
                if (deposito) deposito.localScale = m_EscalaDeposito * (1f + salto);
                if (depositoRenderer)
                {
                    depositoRenderer.GetPropertyBlock(m_Mpb);
                    m_Mpb.SetColor("_BaseColor", Color.Lerp(colorCaptura, m_ColorDeposito, k));
                    depositoRenderer.SetPropertyBlock(m_Mpb);
                }
                yield return null;
            }
            if (deposito) deposito.localScale = m_EscalaDeposito;
            if (depositoRenderer) depositoRenderer.SetPropertyBlock(null);
            m_Salto = null;
        }

        IEnumerator Volver()
        {
            yield return new WaitForSeconds(0.4f);
            Vector3 p0 = transform.position; Quaternion r0 = transform.rotation;
            for (float t = 0; t < duracionVuelta; t += Time.deltaTime)
            {
                if (m_Agarre.isSelected) yield break;
                float k = Mathf.SmoothStep(0, 1, t / duracionVuelta);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, m_PosReposo, k), Quaternion.Slerp(r0, m_RotReposo, k));
                yield return null;
            }
            transform.SetPositionAndRotation(m_PosReposo, m_RotReposo);
            m_Vuelta = null;
        }

        void OnDrawGizmosSelected()
        {
            if (boquilla == null) return;
            Gizmos.color = new Color(0.5f, 0.9f, 1f, 0.6f);
            float r = Mathf.Tan(anguloCono * Mathf.Deg2Rad) * alcance;
            Vector3 fin = boquilla.position + boquilla.forward * alcance;
            Gizmos.DrawLine(boquilla.position, fin + boquilla.up * r);
            Gizmos.DrawLine(boquilla.position, fin - boquilla.up * r);
            Gizmos.DrawLine(boquilla.position, fin + boquilla.right * r);
            Gizmos.DrawLine(boquilla.position, fin - boquilla.right * r);
        }
    }
}
