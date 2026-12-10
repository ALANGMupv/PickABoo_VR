using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Booboo, "la ilusionista". Tres fases según la resistencia:
    /// 1) ¿Dónde estoy?: tras unos tirones se suelta, se teletransporta a tu alrededor (su risa suena donde
    ///    va a salir) y, cuando la miras, carga un beso que puedes esquivar o aspirar.
    /// 2) Los vasos (70 %): se divide en fila delante de ti, la real enseña su flor y se barajan. Al pararse eliges;
    ///    mientras tanto alguno carga un beso (si es copia, aspírala o su beso y revienta; si es la real, engánchala).
    /// 3) El carrusel (40 %): se divide en 4 y giran a tu alrededor sin parar con las flores en capullo que se
    ///    abren un instante de vez en cuando. Las copias que estás viendo cargan besos. Hay que moverse.
    /// Enganchar una copia = humo en la cara y la real recupera algo. Los ataques son de uno en uno y solo a la vista.
    /// La añade <see cref="FantasmaCapturable"/> a Booboo (perfil con truco Copias).
    /// </summary>
    public class PeleaBooboo : PeleaJefe
    {
        enum Paso { Entrada, Libre, Enganchada, Formando, Barajando, Cazando, Carrusel }

        static readonly Color k_FlorReal = new Color(1f, 0.3f, 0.55f);
        static readonly Color k_FlorFalsa = new Color(0.45f, 0.8f, 1f);
        static readonly Color k_Rosa = new Color(1f, 0.45f, 0.75f);
        const float k_Separacion = 0.95f;   // entre huecos de la fila de los vasos (m)
        static Material s_MatHumo;

        public static Color ColorFlorReal => k_FlorReal;
        public static Color ColorFlorFalsa => k_FlorFalsa;
        protected override Color ColorJefe => k_Rosa;

        // grupo: la real y sus copias, cada una con su carril en el carrusel y su hueco en la fila
        class Miembro { public FantasmaCapturable f; public float angulo, faseRadio, faseAltura; public int hueco; }
        readonly List<Miembro> m_Grupo = new List<Miembro>();
        readonly List<Vector3> m_Huecos = new List<Vector3>();

        Paso m_Paso = Paso.Entrada;
        int m_FaseRonda = 1;
        float m_TPaso, m_TSalto, m_TAtaque, m_TFlores, m_TCastigo;
        float m_Angulo, m_Sentido = 1f;
        bool m_FormarPendiente;
        // barajado
        int m_CambiosRestantes;
        Miembro m_A, m_B;
        Vector3 m_DesdeA, m_DesdeB;
        float m_TCambio;
        bool m_RebarajarPendiente, m_BesoCastigo, m_Revelada;
        int m_CambiosTotales, m_CambiosHechos;

        protected override void OnDestroy()
        {
            QuitarCopias(false);
            base.OnDestroy();
        }

        protected override void EntradaTerminada()
        {
            m_Paso = Paso.Libre;
            m_TSalto = 3f;   // primero se deja enganchar delante de ti
        }

        // ---------------------------------------------------------------- ciclo

        void Update()
        {
            if (!m_EntradaHecha || m_Real == null) return;
            if (m_Real.EstadoActual == FantasmaCapturable.Estado.Capturado || m_Real.EstadoActual == FantasmaCapturable.Estado.Escapado)
            {
                if (Musica)
                {
                    if (m_Real.EstadoActual == FantasmaCapturable.Estado.Capturado) Musica.Acierto();
                    Musica.modo = SonidoJefe.Modo.Silencio;
                }
                QuitarCopias(true); enabled = false; return;
            }
            ActualizarMusica();

            m_Grupo.RemoveAll(m => m.f == null || m.f.EstadoActual == FantasmaCapturable.Estado.Escapado);
            foreach (var m in m_Grupo) m.f.NoAburrirse();
            m_Real.NoAburrirse();
            float dt = Time.deltaTime;
            int fase = Fase;

            // agotada: se acabaron los trucos, a rematarla
            if (m_Real.EnRemate)
            {
                if (HayCopias) QuitarCopias(true);
                return;
            }

            // dividida: si engancha a la real, la ha encontrado; si ya no quedan copias, vuelve a ir por libre
            bool dividida = m_Paso == Paso.Formando || m_Paso == Paso.Barajando || m_Paso == Paso.Cazando || m_Paso == Paso.Carrusel;
            if (dividida && m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) { Encontrada(); return; }
            if (dividida && !HayCopias && !m_FormarPendiente) { Reunir(); return; }

            switch (m_Paso)
            {
                case Paso.Libre:
                    if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) { m_Paso = Paso.Enganchada; m_FaseRonda = fase; break; }
                    // suelta: se teletransporta a tu alrededor y, cuando la miras, te tira un beso
                    m_TSalto -= dt;
                    if (m_TSalto <= 0f && !m_Saltando && ProyectilFantasma.EnVuelo == 0)
                    {
                        m_TSalto = Valor(Perfil.cadaCuantoAtaca, 0, 4f) + Random.Range(0f, 1f);
                        StartCoroutine(Teletransporte(DestinoSalto(), true));
                    }
                    break;

                case Paso.Enganchada:
                    if (m_Real.EstadoActual != FantasmaCapturable.Estado.Atrapado) { m_Paso = Paso.Libre; m_TSalto = 1.5f; break; }
                    // tras unos tirones (o al cambiar de fase) se suelta y hace el truco de su fase
                    if (m_Real.EnCalma && !m_Saltando && (m_Real.TironesDesdeEnganche >= Perfil.tironesPorRonda || fase != m_FaseRonda))
                        Romper(fase);
                    break;

                case Paso.Formando:
                    // las copias ya existen: a la fila. La real enseña su flor un momento ("fíjate en mí") y se cierran
                    if (m_FormarPendiente) { m_FormarPendiente = false; Formar(); break; }
                    m_TPaso += dt;
                    if (m_Real.Flor) m_Real.Flor.Abrir(m_TPaso > 0.9f && m_TPaso < 1.9f);
                    if (!m_Revelada && m_TPaso > 0.9f)
                    {
                        // "¡fíjate en mí!": ta-dá, saltito y risita
                        m_Revelada = true;
                        if (Musica) Musica.Revelar();
                        m_Real.Pop();
                        m_Real.Brillar(k_FlorReal * 1.4f, 1f, 0.6f);
                        if (m_Real.Voz) m_Real.Voz.Risa();
                    }
                    if (m_TPaso >= 2.1f) EmpezarBarajado(Mathf.Max(1, Perfil.cambiosVasos));
                    break;

                case Paso.Barajando:
                    Barajar(dt);
                    break;

                case Paso.Cazando:
                    Cazar(dt);
                    break;

                case Paso.Carrusel:
                    MoverCarrusel(dt);
                    AtacarConUnaCopia(dt, false);
                    break;
            }
        }

        bool HayCopias
        {
            get
            {
                foreach (var m in m_Grupo) if (m.f != m_Real) return true;
                return false;
            }
        }

        /// <summary>Has enganchado a la real en plena división: campanita y las copias se van en humo.</summary>
        void Encontrada()
        {
            if (m_Real.Flor) m_Real.Flor.Abrir(true);
            m_Real.Captor?.Encontrado(m_Real);
            if (Musica) Musica.Acierto();
            QuitarCopias(true);
            m_Real.Intocable = false;
            m_Paso = Paso.Enganchada;
            m_FaseRonda = Fase;
        }

        /// <summary>Ya no quedan copias: vuelve a ir por libre.</summary>
        void Reunir()
        {
            QuitarCopias(false);
            m_Real.Intocable = false;
            m_Paso = m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado ? Paso.Enganchada : Paso.Libre;
            m_TSalto = 1.5f;
        }

        /// <summary>Se suelta de la cuerda y hace el truco de su fase.</summary>
        void Romper(int fase)
        {
            m_FaseRonda = fase;
            m_Real.SoltarCuerda();
            if (fase <= 1)
            {
                m_Paso = Paso.Libre;
                m_TSalto = Valor(Perfil.cadaCuantoAtaca, 0, 4f);
                StartCoroutine(Teletransporte(DestinoSalto(), true));
            }
            else Dividir(fase);
        }

        Vector3 DestinoSalto()
        {
            // a un lado o detrás: hay que girarse para encontrarla
            float lado = Random.value < 0.5f ? -1f : 1f;
            return PosAlrededor(lado * Random.Range(60f, 160f), Perfil.radioPelea + Random.Range(-0.2f, 0.4f), Random.Range(-0.1f, 0.25f));
        }

        // ---------------------------------------------------------------- dividirse

        void Dividir(int fase)
        {
            QuitarCopias(true);
            if (Musica) Musica.Division();
            int copias = Valor(Perfil.copiasPorDivision, fase - 2, 2);
            int total = copias + 1;
            m_Angulo = Random.Range(0f, 360f);
            m_Sentido = Random.value < 0.5f ? -1f : 1f;
            m_TFlores = 0f;
            m_TAtaque = 2f;
            m_Grupo.Clear();

            int real = Random.Range(0, total);
            var prefab = m_Real.prefabCopias;
            if (prefab == null) Debug.LogWarning("[Booboo] Sin prefabCopias: no puede sacar copias");
            for (int i = 0; i < total; i++)
            {
                FantasmaCapturable f;
                if (i == real) f = m_Real;
                else
                {
                    if (prefab == null) continue;
                    var go = Instantiate(prefab, m_Real.transform.position, Quaternion.identity);
                    go.name = m_Real.name + "_Copia";
                    f = go.GetComponent<FantasmaCapturable>();
                    f.perfil = Perfil;
                    f.prefabCopias = null;
                    f.PrepararCopia(this, m_Real.transform.position, m_Real.Resistencia01);
                    f.UsarLimitesJefe = true;
                    var voz = go.GetComponent<SonidoFantasma>();
                    if (voz) voz.Puf();
                }
                m_Grupo.Add(new Miembro { f = f, angulo = i * 360f / total, faseRadio = Random.value * 6f, faseAltura = Random.value * 6f });
            }
            if (m_Real.Flor) m_Real.Flor.Abrir(false);
            if (fase == 2)
            {
                // los vasos: a la fila en cuanto las copias estén montadas (el frame siguiente)
                m_Paso = Paso.Formando;
                m_FormarPendiente = true;
                m_Revelada = false;
                m_TPaso = 0f;
            }
            else m_Paso = Paso.Carrusel;
        }

        // ---------------------------------------------------------------- fase 2: los vasos

        /// <summary>Se ponen en fila delante de ti; la real enseña su flor y luego se barajan.</summary>
        void Formar()
        {
            CalcularHuecos(m_Grupo.Count);
            var orden = new List<int>();
            for (int i = 0; i < m_Huecos.Count; i++) orden.Insert(Random.Range(0, orden.Count + 1), i);
            for (int i = 0; i < m_Grupo.Count; i++)
            {
                var m = m_Grupo[i];
                m.hueco = orden[i];
                m.f.Intocable = true;
                if (m.f.Flor) m.f.Flor.Abrir(false);
                m.f.MoverA(m_Huecos[m.hueco], false);
            }
            m_TPaso = 0f;
            m_Paso = Paso.Formando;
        }

        void CalcularHuecos(int n)
        {
            m_Huecos.Clear();
            var cam = Camara;
            Vector3 ojo = cam ? cam.position : transform.position;
            Vector3 frente = FrenteHorizontal();
            float radio = Mathf.Max(1.7f, Perfil.radioPelea);
            float paso = 2f * Mathf.Asin(Mathf.Clamp(k_Separacion * 0.5f / radio, 0f, 1f)) * Mathf.Rad2Deg;
            for (int i = 0; i < n; i++)
            {
                float ang = (i - (n - 1) * 0.5f) * paso;
                Vector3 p = ojo + Quaternion.AngleAxis(ang, Vector3.up) * frente * radio;
                p.y = ojo.y - 0.15f;
                m_Huecos.Add(p);
            }
        }

        void EmpezarBarajado(int cambios)
        {
            m_Paso = Paso.Barajando;
            m_CambiosRestantes = m_Grupo.Count >= 2 ? cambios : 0;
            m_CambiosTotales = Mathf.Max(1, m_CambiosRestantes);
            m_CambiosHechos = 0;
            m_A = m_B = null;
            foreach (var m in m_Grupo)
            {
                m.f.Intocable = true;
                if (m.f.Flor) m.f.Flor.Abrir(false);
            }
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
                m_DesdeA = m_Huecos[m_A.hueco];
                m_DesdeB = m_Huecos[m_B.hueco];
                m_TCambio = 0f;
                m_CambiosRestantes--;
                m_CambiosHechos++;
                // fiuuu desde los dos que se cruzan, estela rosa y, de vez en cuando, risita de otro lado
                if (m_A.f.Voz) m_A.f.Voz.Silbido();
                if (m_B.f.Voz) m_B.f.Voz.Silbido();
                Estela(m_A.f, true);
                Estela(m_B.f, true);
                if (m_CambiosHechos % 3 == 0)
                {
                    var otro = m_Grupo[Random.Range(0, m_Grupo.Count)].f;
                    if (otro && otro.Voz) otro.Voz.Risa();
                }
            }
            if (m_A.f == null || m_B.f == null) { m_A = m_B = null; return; }

            m_TCambio += dt;
            float k = Mathf.Clamp01(m_TCambio / Mathf.Max(0.1f, Perfil.duracionCambio));
            float e = Mathf.SmoothStep(0f, 1f, k);
            // giran el uno alrededor del otro: uno pasa por delante y el otro por detrás
            Vector3 medio = (m_DesdeA + m_DesdeB) * 0.5f;
            Quaternion giro = Quaternion.AngleAxis(180f * e, Vector3.up);
            float salto = Mathf.Sin(k * Mathf.PI) * 0.12f;
            m_A.f.MoverA(medio + giro * (m_DesdeA - medio) + Vector3.up * salto, true);
            m_B.f.MoverA(medio + giro * (m_DesdeB - medio) - Vector3.up * salto * 0.5f, true);

            if (k >= 1f)
            {
                int h = m_A.hueco; m_A.hueco = m_B.hueco; m_B.hueco = h;
                Estela(m_A.f, false);
                Estela(m_B.f, false);
                m_A.f.MoverA(m_Huecos[m_A.hueco], true);
                m_B.f.MoverA(m_Huecos[m_B.hueco], true);
                m_A = m_B = null;
            }
        }

        void EmpezarCaza()
        {
            m_Paso = Paso.Cazando;
            m_TAtaque = 2f;
            foreach (var m in m_Grupo)
            {
                Estela(m.f, false);
                m.f.Intocable = false;
                m.f.MoverA(m_Huecos[m.hueco], false);
            }
        }

        /// <summary>Te toca elegir. De vez en cuando uno de la fila (copia o real) carga un beso.</summary>
        void Cazar(float dt)
        {
            // tras equivocarte: un beso de castigo y se vuelven a barajar
            if (m_BesoCastigo)
            {
                m_TCastigo -= dt;
                var c = MiembroAlAzar(true);
                if (c == null || m_TCastigo <= 0f || Atacar(c.transform, true)) m_BesoCastigo = false;
                return;
            }
            if (m_RebarajarPendiente)
            {
                if (ProyectilFantasma.EnVuelo == 0) { m_RebarajarPendiente = false; EmpezarBarajado(2); }
                return;
            }
            AtacarConUnaCopia(dt, true);
        }

        // ---------------------------------------------------------------- fase 3: el carrusel

        void MoverCarrusel(float dt)
        {
            m_Angulo += Perfil.velocidadCarrusel * m_Sentido * dt;
            float t = Time.time;
            Vector3 norte = Vector3.forward;   // ángulos absolutos: el carrusel no gira contigo
            foreach (var m in m_Grupo)
            {
                var f = m.f;
                if (f.EstadoActual == FantasmaCapturable.Estado.Atrapado || f.CargandoAtaque > 0f) continue;   // quieta mientras carga
                // cada uno cambia de carril (más cerca/lejos, arriba/abajo): se cruzan entre ellos
                float radio = Perfil.radioPelea + 0.35f * Mathf.Sin(t * 0.9f + m.faseRadio);
                float altura = 0.18f * Mathf.Sin(t * 1.3f + m.faseAltura);
                f.MoverA(PosAlrededor(m_Angulo + m.angulo, radio, altura, norte), false);
            }
            // flores en capullo; cada pocos segundos se abren un instante (pista de cuál es la real)
            m_TFlores += dt;
            float ciclo = Mathf.Max(0.8f, Perfil.parpadeoFlores);
            bool abrir = Mathf.Repeat(m_TFlores, ciclo) > ciclo - 0.45f;
            foreach (var m in m_Grupo)
                if (m.f.Flor && m.f.EstadoActual != FantasmaCapturable.Estado.Atrapado) m.f.Flor.Abrir(abrir);
        }

        /// <summary>De uno en uno: un fantasma que estés viendo carga un beso (incluirReal: también la real).</summary>
        void AtacarConUnaCopia(float dt, bool incluirReal)
        {
            m_TAtaque -= dt;
            if (m_TAtaque > 0f || ProyectilFantasma.EnVuelo > 0) return;
            var c = MiembroAlAzar(incluirReal);
            if (c != null && Atacar(c.transform, true))
                m_TAtaque = Valor(Perfil.cadaCuantoAtaca, Fase - 1, 3f) * Random.Range(0.85f, 1.2f);
        }

        /// <summary>Uno del grupo, suelto y a la vista.</summary>
        FantasmaCapturable MiembroAlAzar(bool incluirReal)
        {
            var lista = new List<FantasmaCapturable>();
            foreach (var m in m_Grupo)
            {
                if (!incluirReal && m.f == m_Real) continue;
                if (m.f.EstadoActual == FantasmaCapturable.Estado.Libre && ALaVista(m.f.transform.position)) lista.Add(m.f);
            }
            return lista.Count > 0 ? lista[Random.Range(0, lista.Count)] : null;
        }

        // ---------------------------------------------------------------- copias

        /// <summary>
        /// Una copia enganchada se ha descubierto. castigo = la enganchaste sin más (humo, la real recupera y, en los
        /// vasos, beso de castigo y rebarajado); sin castigo = la pillaste cargando un beso (premio).
        /// </summary>
        public void CopiaRevelada(FantasmaCapturable copia, bool castigo)
        {
            var cam = Camara;
            Vector3 donde = cam && castigo ? Vector3.Lerp(copia.transform.position, cam.position, 0.35f) : copia.transform.position;
            Humo(donde, castigo ? 1f : 0.6f);
            m_Grupo.RemoveAll(m => m.f == copia);
            if (!castigo) return;
            if (Musica) Musica.Fallo();
            if (m_Real != null) m_Real.CastigoCopia();
            if (m_Paso == Paso.Cazando && HayCopias)
            {
                m_BesoCastigo = true;
                m_TCastigo = 3f;
                m_RebarajarPendiente = true;
            }
        }

        /// <summary>Aspiraste un beso: si se lo quitaste a una copia mientras lo cargaba, la copia revienta.</summary>
        public override void AtaqueAbsorbido(FantasmaCapturable origen, bool enCarga)
        {
            base.AtaqueAbsorbido(origen, enCarga);
            if (enCarga && origen != null && origen.EsCopia && origen.EstadoActual == FantasmaCapturable.Estado.Libre)
            {
                Humo(origen.transform.position, 0.6f);
                m_Grupo.RemoveAll(m => m.f == origen);
                origen.Desvanecer();
            }
        }

        /// <summary>Música según el momento: vals flojito, protagonista y acelerando en los vasos, suspense al elegir.</summary>
        void ActualizarMusica()
        {
            if (!Musica) return;
            if (!m_EntradaHecha || m_Real.EnRemate) { Musica.modo = SonidoJefe.Modo.Silencio; return; }
            switch (m_Paso)
            {
                case Paso.Formando:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 0.9f; Musica.tempo = 1f; break;
                case Paso.Barajando:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 1f;
                    Musica.tempo = 1f + 0.35f * m_CambiosHechos / Mathf.Max(1, m_CambiosTotales); break;
                case Paso.Cazando:
                    Musica.modo = SonidoJefe.Modo.Suspense; Musica.intensidad = 0.85f; Musica.tempo = 1f; break;
                case Paso.Carrusel:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 0.55f; Musica.tempo = 1.15f; break;
                default:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 0.32f; Musica.tempo = 1f; break;
            }
        }

        /// <summary>Estela rosa corta mientras se cruzan en los vasos.</summary>
        static void Estela(FantasmaCapturable f, bool on)
        {
            if (f == null) return;
            var tr = f.GetComponent<TrailRenderer>();
            if (tr == null)
            {
                if (!on) return;
                tr = f.gameObject.AddComponent<TrailRenderer>();
                tr.time = 0.3f;
                tr.minVertexDistance = 0.02f;
                tr.widthCurve = AnimationCurve.Linear(0f, f.transform.lossyScale.y * 0.35f, 1f, 0f);
                tr.sharedMaterial = IndicadoresFantasma.MaterialBrillo;
                tr.startColor = new Color(k_Rosa.r, k_Rosa.g, k_Rosa.b, 0.55f);
                tr.endColor = new Color(k_Rosa.r, k_Rosa.g, k_Rosa.b, 0f);
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tr.Clear();
            }
            tr.emitting = on && tr.sharedMaterial != null;
        }

        void QuitarCopias(bool conHumo)
        {
            if (m_Real != null) Estela(m_Real, false);
            foreach (var m in m_Grupo)
            {
                if (m.f == null || m.f == m_Real) continue;
                if (conHumo) Humo(m.f.transform.position, 0.6f);
                m.f.Desvanecer();
            }
            m_Grupo.Clear();
            m_A = m_B = null;
            m_BesoCastigo = m_RebarajarPendiente = m_FormarPendiente = false;
            if (m_Real != null && m_Real.Flor) m_Real.Flor.Abrir(true);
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
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(4, Mathf.RoundToInt(26 * tamano))) });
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
