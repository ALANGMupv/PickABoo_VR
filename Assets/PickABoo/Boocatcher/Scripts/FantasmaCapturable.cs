using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Un fantasma que se puede aspirar con el <see cref="Boocatcher"/>.
    /// Flota mirando al jugador; mientras lo aspiran pierde resistencia, se acerca a la boquilla, se estira hacia ella
    /// y se sacude. Si sale del cono demasiado tiempo se escapa; si llega a 0 entra en la boquilla.
    /// Jerarquía: raíz (centro del fantasma) → estirador → orientacion → modelo.
    /// </summary>
    public class FantasmaCapturable : MonoBehaviour
    {
        public enum Estado { Libre, Atrapado, Capturado, Escapado }

        /// <summary>Fantasmas que se pueden aspirar ahora mismo.</summary>
        public static readonly List<FantasmaCapturable> Activos = new List<FantasmaCapturable>();

        public PerfilFantasma perfil;
        [Tooltip("Se gira hacia la boquilla y se escala en Z para estirar el fantasma")]
        public Transform estirador;
        [Tooltip("Mantiene el modelo mirando al jugador dentro del estirador")]
        public Transform orientacion;
        [Tooltip("Altura del modelo dentro del prefab (para escalarlo a la del perfil)")]
        public float alturaModelo = 0.7f;
        [Tooltip("Giro extra si el modelo no mira hacia su +Z")]
        public float giroModelo = 0f;

        public Estado EstadoActual { get; private set; } = Estado.Libre;
        /// <summary>Resistencia que le queda (1 = entera, 0 = vencido).</summary>
        public float Resistencia01 { get; private set; } = 1f;

        public event Action<FantasmaCapturable> AlCapturar;
        public event Action<FantasmaCapturable> AlEscapar;

        Vector3 m_Ancla;
        float m_Fase, m_FueraCono, m_SinAtacar, m_Arrastre, m_Estiramiento;
        float m_SuccionFrame;           // fuerza que le aplica el Boocatcher este frame (0 si nadie)
        Transform m_Boquilla;
        Boocatcher m_Captor;
        Transform m_Camara;
        float m_EscalaBase = 1f;

        void OnEnable() => Activos.Add(this);
        void OnDisable() => Activos.Remove(this);

        void Start()
        {
            m_Ancla = transform.position;
            m_Fase = UnityEngine.Random.value * 10f;
            if (Camera.main) m_Camara = Camera.main.transform;
            if (perfil != null)
            {
                m_EscalaBase = perfil.altura / Mathf.Max(0.01f, alturaModelo);
                transform.localScale = Vector3.one * m_EscalaBase;
                Tintar(perfil.color);
            }
        }

        void Tintar(Color c)
        {
            if (c == Color.white) return;
            var mpb = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    var m = r.sharedMaterials[i];
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    r.GetPropertyBlock(mpb, i);
                    mpb.SetColor("_BaseColor", m.GetColor("_BaseColor") * c);
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        /// <summary>El Boocatcher lo llama cada frame que el fantasma está dentro de su cono.</summary>
        public void Succionar(Boocatcher captor, Transform boquilla, float fuerza)
        {
            if (EstadoActual == Estado.Capturado || EstadoActual == Estado.Escapado) return;
            m_Captor = captor;
            m_Boquilla = boquilla;
            m_SuccionFrame = Mathf.Max(m_SuccionFrame, fuerza);
        }

        void Update()
        {
            if (EstadoActual == Estado.Capturado || EstadoActual == Estado.Escapado) return;
            float dt = Time.deltaTime;
            float s = m_SuccionFrame;
            m_SuccionFrame = 0f;

            if (s > 0f)
            {
                EstadoActual = Estado.Atrapado;
                m_FueraCono = 0f;
                m_SinAtacar = 0f;
                Resistencia01 -= s * dt / Mathf.Max(0.1f, perfil ? perfil.resistencia : 2.5f);
                if (Resistencia01 <= 0f)
                {
                    Resistencia01 = 0f;
                    StartCoroutine(Absorber());
                    return;
                }
            }
            else
            {
                if (EstadoActual == Estado.Atrapado)
                {
                    m_FueraCono += dt;
                    if (m_FueraCono > (perfil ? perfil.tiempoParaEscapar : 1.5f)) { StartCoroutine(Escapar()); return; }
                }
                else
                {
                    m_SinAtacar += dt;
                    if (m_SinAtacar > (perfil ? perfil.tiempoAburrido : 15f)) { StartCoroutine(Escapar()); return; }
                }
                Resistencia01 = Mathf.Min(1f, Resistencia01 + (perfil ? perfil.recuperacionPorSegundo : 0.15f) * dt);
            }

            Mover(s, dt);
        }

        void Mover(float succion, float dt)
        {
            float t = Time.time + m_Fase;
            // flotar en reposo
            Vector3 reposo = m_Ancla + new Vector3(Mathf.Sin(t * 0.7f) * 0.04f, Mathf.Sin(t * 1.6f) * 0.05f, Mathf.Cos(t * 0.9f) * 0.03f);

            // cuanto menos resistencia, más se acerca a la boquilla y más se estira
            float vencido = 1f - Resistencia01;
            float arrastreMax = perfil ? perfil.arrastreMaximo : 0.55f;
            float objetivoArrastre = succion > 0f ? Mathf.Lerp(0.08f, arrastreMax, vencido) : 0f;
            float objetivoEstirar = succion > 0f ? Mathf.Lerp(0.15f, 0.6f, vencido) * Mathf.Lerp(0.6f, 1f, succion) : 0f;
            float k = 1f - Mathf.Exp(-6f * dt);
            m_Arrastre = Mathf.Lerp(m_Arrastre, objetivoArrastre, k);
            m_Estiramiento = Mathf.Lerp(m_Estiramiento, objetivoEstirar, k);

            Vector3 pos = reposo;
            if (m_Boquilla != null) pos = Vector3.Lerp(reposo, m_Boquilla.position, m_Arrastre);
            if (succion > 0f)
            {
                float sac = (perfil ? perfil.sacudida : 0.025f) * Mathf.Lerp(0.4f, 1f, vencido);
                pos += new Vector3(Mathf.PerlinNoise(t * 9f, 0f) - 0.5f, Mathf.PerlinNoise(0f, t * 9f) - 0.5f, Mathf.PerlinNoise(t * 9f, t * 9f) - 0.5f) * 2f * sac;
            }
            transform.position = pos;
            Orientar();
        }

        void Orientar()
        {
            // mira al jugador (solo en horizontal)
            Quaternion mirar = transform.rotation;
            if (m_Camara != null)
            {
                Vector3 h = m_Camara.position - transform.position; h.y = 0f;
                if (h.sqrMagnitude > 0.0001f) mirar = Quaternion.LookRotation(h) * Quaternion.Euler(0f, giroModelo, 0f);
            }

            // estirar hacia la boquilla
            if (estirador != null)
            {
                Vector3 haciaBoquilla = m_Boquilla != null ? m_Boquilla.position - transform.position : Vector3.forward;
                if (haciaBoquilla.sqrMagnitude > 0.0001f) estirador.rotation = Quaternion.LookRotation(haciaBoquilla);
                float e = m_Estiramiento;
                float ancho = 1f / Mathf.Sqrt(1f + e);   // conserva más o menos el volumen
                estirador.localScale = new Vector3(ancho, ancho, 1f + e);
            }
            if (orientacion != null) orientacion.rotation = mirar;
        }

        IEnumerator Absorber()
        {
            EstadoActual = Estado.Capturado;
            Activos.Remove(this);
            m_Captor?.FantasmaCapturado(this);
            Vector3 p0 = transform.position;
            float e0 = m_Estiramiento;
            const float dur = 0.28f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                float k2 = k * k;
                Vector3 destino = m_Boquilla != null ? m_Boquilla.position : p0;
                transform.position = Vector3.Lerp(p0, destino, k2);
                transform.localScale = Vector3.one * m_EscalaBase * Mathf.Lerp(1f, 0.05f, k2);
                m_Estiramiento = Mathf.Lerp(e0, 2.5f, k);
                Orientar();
                yield return null;
            }
            AlCapturar?.Invoke(this);
            Destroy(gameObject);
        }

        IEnumerator Escapar()
        {
            EstadoActual = Estado.Escapado;
            Activos.Remove(this);
            m_Captor?.FantasmaEscapado(this);
            Vector3 p0 = transform.position;
            Vector3 lejos = p0 + Vector3.up * 0.6f + (m_Camara ? (p0 - m_Camara.position).normalized * 0.8f : Vector3.forward);
            const float dur = 0.5f;
            m_Boquilla = null;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / dur);
                transform.position = Vector3.Lerp(p0, lejos, k);
                transform.localScale = Vector3.one * m_EscalaBase * Mathf.Lerp(1f, 0.01f, k * k);
                m_Estiramiento = Mathf.Lerp(m_Estiramiento, 0f, k);
                Orientar();
                yield return null;
            }
            AlEscapar?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
