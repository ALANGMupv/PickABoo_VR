using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Pelea de jefe de Booboo, como el juego de los vasos:
    /// al bajarle la vida suelta la cuerda y se divide; las flores se cierran en capullo y los fantasmas
    /// se barajan volando en arco (sin poder engancharlos). Al parar hay que enganchar a la real (flor rosa).
    /// Enganchar una copia: pelea un momento, se revela (flor azul), explota en humo, la real recupera vida
    /// y las que quedan se vuelven a barajar. La 2.ª división es más rápida y las flores no se abren al parar.
    /// La añade <see cref="FantasmaCapturable"/> a Booboo (perfil con truco Copias).
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public class PeleaBooboo : MonoBehaviour
    {
        enum Paso { Nada, Dividiendo, Barajando, Cazando }

        static readonly Color k_FlorReal = new Color(1f, 0.3f, 0.55f);
        static readonly Color k_FlorFalsa = new Color(0.45f, 0.8f, 1f);
        const float k_Separacion = 0.95f;   // entre huecos (m)
        static Material s_MatHumo;

        FantasmaCapturable m_Real;
        readonly List<FantasmaCapturable> m_Grupo = new List<FantasmaCapturable>();   // [0] = la real
        readonly List<Vector3> m_Huecos = new List<Vector3>();
        readonly Dictionary<FantasmaCapturable, int> m_HuecoDe = new Dictionary<FantasmaCapturable, int>();
        Paso m_Paso;
        int m_Nivel;
        float m_T;
        // barajado
        int m_CambiosRestantes;
        FantasmaCapturable m_A, m_B;
        Vector3 m_DesdeA, m_DesdeB;
        float m_TCambio, m_DurCambio;
        bool m_AbrirAlParar;

        public static Color ColorFlorReal => k_FlorReal;
        public static Color ColorFlorFalsa => k_FlorFalsa;
        public bool EnCurso => m_Paso != Paso.Nada;

        void Awake() => m_Real = GetComponent<FantasmaCapturable>();

        void OnDestroy()
        {
            foreach (var g in m_Grupo) if (g != null && g != m_Real) g.Desvanecer();
            m_Grupo.Clear();
        }

        // ---------------------------------------------------------------- dividirse

        /// <summary>Lo llama la real al soltar la cuerda. nivel 0 = primera división.</summary>
        public void Dividir(int nivel)
        {
            var perfil = m_Real.perfil;
            m_Nivel = nivel;
            int copias = Valor(perfil.copiasPorDivision, nivel, 2);
            m_CambiosRestantes = Valor(perfil.cambiosPorDivision, nivel, 5);
            m_DurCambio = Valor(perfil.duracionCambio, nivel, 0.45f);
            m_AbrirAlParar = Valor(perfil.floresAbiertasAlParar, nivel, nivel == 0);

            foreach (var g in m_Grupo) if (g != null && g != m_Real) g.Desvanecer();
            m_Grupo.Clear();
            m_HuecoDe.Clear();
            m_Grupo.Add(m_Real);

            CalcularHuecos(copias + 1);
            // la real a un hueco al azar; las copias salen de ella y vuelan a los suyos
            var orden = new List<int>();
            for (int i = 0; i < m_Huecos.Count; i++) orden.Insert(Random.Range(0, orden.Count + 1), i);
            m_HuecoDe[m_Real] = orden[0];
            m_Real.Intocable = true;
            if (m_Real.Flor) m_Real.Flor.Abrir(false);
            m_Real.MoverA(m_Huecos[orden[0]], false);

            var prefab = m_Real.prefabCopias;
            if (prefab == null) Debug.LogWarning("[Booboo] Sin prefabCopias: no puede sacar copias");
            for (int i = 1; i < orden.Count && prefab != null; i++)
            {
                var go = Instantiate(prefab, m_Real.transform.position, Quaternion.identity);
                go.name = m_Real.name + "_Copia";
                var c = go.GetComponent<FantasmaCapturable>();
                c.perfil = perfil;
                c.prefabCopias = null;
                c.PrepararCopia(this, m_Huecos[orden[i]], m_Real.Resistencia01);
                c.Intocable = true;
                m_HuecoDe[c] = orden[i];
                m_Grupo.Add(c);
            }
            m_Paso = Paso.Dividiendo;
            m_T = 0f;
        }

        void CalcularHuecos(int n)
        {
            m_Huecos.Clear();
            var cam = Camera.main ? Camera.main.transform : null;
            Vector3 centro = m_Real.Ancla;
            if (cam == null)
            {
                for (int i = 0; i < n; i++) m_Huecos.Add(centro + Vector3.right * (i - (n - 1) * 0.5f) * k_Separacion);
                return;
            }
            // arco alrededor del jugador, a la distancia a la que estaba (todos a la vista)
            Vector3 ojo = cam.position;
            Vector3 d = centro - ojo; d.y = 0f;
            float radio = Mathf.Clamp(d.magnitude, 1.7f, 2.6f);
            Vector3 frente = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
            float paso = 2f * Mathf.Asin(Mathf.Clamp(k_Separacion * 0.5f / radio, 0f, 1f)) * Mathf.Rad2Deg;
            for (int i = 0; i < n; i++)
            {
                float ang = (i - (n - 1) * 0.5f) * paso;
                Vector3 p = ojo + Quaternion.AngleAxis(ang, Vector3.up) * frente * radio;
                p.y = centro.y;
                m_Huecos.Add(Limitar(p));
            }
        }

        Vector3 Limitar(Vector3 p)
        {
            if (FantasmaCapturable.LimitesZona is Bounds b)
            {
                p = b.ClosestPoint(p);
                float medio = m_Real.perfil ? m_Real.perfil.altura * 0.5f : 0.35f;
                float bajo = b.min.y + medio, alto = Mathf.Max(bajo, b.max.y - medio - 0.35f);
                p.y = Mathf.Clamp(p.y, bajo, alto);
            }
            return p;
        }

        // ---------------------------------------------------------------- ciclo

        void Update()
        {
            if (m_Paso == Paso.Nada) return;
            m_Grupo.RemoveAll(g => g == null);
            if (m_Real == null || m_Real.EstadoActual == FantasmaCapturable.Estado.Capturado || m_Real.EstadoActual == FantasmaCapturable.Estado.Escapado)
            { Terminar(); return; }
            foreach (var g in m_Grupo) g.NoAburrirse();
            float dt = Time.deltaTime;
            m_T += dt;

            switch (m_Paso)
            {
                case Paso.Dividiendo:
                    if (m_T > 0.9f) EmpezarBarajado();
                    break;

                case Paso.Barajando:
                    Barajar(dt);
                    break;

                case Paso.Cazando:
                    if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) Encontrada();
                    break;
            }
        }

        void EmpezarBarajado()
        {
            m_Paso = Paso.Barajando;
            m_A = m_B = null;
            foreach (var g in m_Grupo)
            {
                g.Intocable = true;
                if (g.Flor) g.Flor.Abrir(false);
            }
            if (m_Grupo.Count < 2) m_CambiosRestantes = 0;
        }

        void Barajar(float dt)
        {
            if (m_A == null)
            {
                if (m_CambiosRestantes <= 0) { EmpezarCaza(); return; }
                // dos al azar intercambian sus huecos
                int i = Random.Range(0, m_Grupo.Count), j = Random.Range(0, m_Grupo.Count - 1);
                if (j >= i) j++;
                m_A = m_Grupo[i]; m_B = m_Grupo[j];
                m_DesdeA = m_Huecos[m_HuecoDe[m_A]];
                m_DesdeB = m_Huecos[m_HuecoDe[m_B]];
                m_TCambio = 0f;
                m_CambiosRestantes--;
                if (m_Real.Voz) m_Real.Voz.Risa();
            }
            if (m_A == null || m_B == null) { m_A = m_B = null; return; }

            m_TCambio += dt;
            float k = Mathf.Clamp01(m_TCambio / m_DurCambio);
            float e = Mathf.SmoothStep(0f, 1f, k);
            // giran el uno alrededor del otro: uno pasa por delante y el otro por detrás
            Vector3 medio = (m_DesdeA + m_DesdeB) * 0.5f;
            Quaternion giro = Quaternion.AngleAxis(180f * e, Vector3.up);
            float salto = Mathf.Sin(k * Mathf.PI) * 0.12f;
            m_A.MoverA(medio + giro * (m_DesdeA - medio) + Vector3.up * salto, true);
            m_B.MoverA(medio + giro * (m_DesdeB - medio) - Vector3.up * salto * 0.5f, true);

            if (k >= 1f)
            {
                int ha = m_HuecoDe[m_A];
                m_HuecoDe[m_A] = m_HuecoDe[m_B];
                m_HuecoDe[m_B] = ha;
                m_A.MoverA(m_Huecos[m_HuecoDe[m_A]], true);
                m_B.MoverA(m_Huecos[m_HuecoDe[m_B]], true);
                m_A = m_B = null;
            }
        }

        void EmpezarCaza()
        {
            m_Paso = Paso.Cazando;
            foreach (var g in m_Grupo)
            {
                g.Intocable = false;
                g.MoverA(m_Huecos[m_HuecoDe[g]], false);
                if (m_AbrirAlParar && g.Flor) g.Flor.Abrir(true);
            }
        }

        /// <summary>Has enganchado a la real: las copias se van en humo y sigue la pelea.</summary>
        void Encontrada()
        {
            if (m_Real.Flor) m_Real.Flor.Abrir(true);
            m_Real.Captor?.Encontrado(m_Real);
            foreach (var g in m_Grupo)
                if (g != null && g != m_Real) { Humo(g.transform.position, 0.6f); g.Desvanecer(); }
            Terminar();
        }

        /// <summary>Una copia enganchada se ha revelado: humo, la real recupera y se vuelven a barajar.</summary>
        public void CopiaRevelada(FantasmaCapturable copia)
        {
            var cam = Camera.main ? Camera.main.transform : null;
            Vector3 donde = cam ? Vector3.Lerp(copia.transform.position, cam.position, 0.35f) : copia.transform.position;
            Humo(donde, 1f);
            m_Real.CastigoCopia();
            m_Grupo.Remove(copia);
            m_HuecoDe.Remove(copia);
            if (m_Paso == Paso.Nada) return;
            if (m_Grupo.Count >= 2)
            {
                m_CambiosRestantes = 2 + m_Nivel;
                m_Paso = Paso.Barajando;
                m_T = 0f;
                EmpezarBarajado();
            }
            else
            {
                // solo queda la real
                if (m_Real.Flor) m_Real.Flor.Abrir(true);
                m_Real.Intocable = false;
            }
        }

        void Terminar()
        {
            m_Paso = Paso.Nada;
            m_A = m_B = null;
            if (m_Real != null) m_Real.Intocable = false;
            foreach (var g in m_Grupo) if (g != null && g != m_Real) g.Desvanecer();
            m_Grupo.Clear();
            m_HuecoDe.Clear();
        }

        // ---------------------------------------------------------------- humo

        /// <summary>Nube de humo rosa que tapa la vista un momento.</summary>
        public static void Humo(Vector3 posicion, float tamano)
        {
            var go = new GameObject("HumoBooboo");
            go.transform.position = posicion;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.useUnscaledTime = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f * tamano, 0.9f * tamano);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f * tamano, 0.65f * tamano);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(1f, 0.72f, 0.88f, 1f);
            main.gravityModifier = -0.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(26 * tamano)) });
            var forma = ps.shape;
            forma.shapeType = ParticleSystemShapeType.Sphere;
            forma.radius = 0.2f * tamano;
            var vel = ps.limitVelocityOverLifetime;
            vel.enabled = true;
            vel.dampen = 0.15f;
            vel.limit = 0.05f;
            var tam = ps.sizeOverLifetime;
            tam.enabled = true;
            tam.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.7f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.1f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = MaterialHumo();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }

        static Material MaterialHumo()
        {
            if (s_MatHumo != null) return s_MatHumo;
            // bolita suave: textura radial generada por código
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Humo" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            s_MatHumo = new Material(Shader.Find("Sprites/Default")) { name = "HumoBooboo", mainTexture = tex };
            return s_MatHumo;
        }

        static T Valor<T>(T[] lista, int i, T porDefecto)
            => lista != null && lista.Length > 0 ? lista[Mathf.Clamp(i, 0, lista.Length - 1)] : porDefecto;
    }
}
