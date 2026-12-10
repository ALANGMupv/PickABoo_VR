using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Booboo, "la ilusionista". Tres fases según la resistencia:
    /// 1) ¿Dónde estoy?: tras unos tirones se suelta, se teletransporta a tu alrededor (su risa suena donde
    ///    va a salir) y te lanza besos que puedes esquivar o aspirar.
    /// 2) El carrusel: se divide y giran a tu alrededor sin parar con las flores en capullo; de vez en cuando
    ///    se abren un instante (la real es rosa). Las copias te lanzan besos. Enganchar una copia = humo en la cara.
    /// 3) El ataque de las copias: las copias te embisten por turnos. Si aspiras una embestida, la real se marea.
    /// La añade <see cref="FantasmaCapturable"/> a Booboo (perfil con truco Copias).
    /// </summary>
    public class PeleaBooboo : PeleaJefe
    {
        enum Paso { Entrada, Libre, Enganchada, Carrusel, Formando, Barajando, Cazando }
        enum Embestida { Nada, Carga, Vuelo }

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
        int m_FaseRonda = 1, m_FaseDivision = 2;
        float m_TPaso, m_TSalto, m_TAtaque, m_TFlores, m_TAturdido;
        float m_Angulo, m_Sentido = 1f;
        // barajado
        int m_CambiosRestantes;
        Miembro m_A, m_B;
        Vector3 m_DesdeA, m_DesdeB;
        float m_TCambio, m_DurCambio;
        bool m_RebarajarPendiente, m_BesoCastigo;
        // embestida de una copia (fase 3)
        Embestida m_Emb;
        FantasmaCapturable m_Embiste;
        Vector3 m_EmbDir;
        float m_TEmb;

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
            { QuitarCopias(true); enabled = false; return; }

            m_Grupo.RemoveAll(m => m.f == null || m.f.EstadoActual == FantasmaCapturable.Estado.Escapado);
            foreach (var m in m_Grupo) m.f.NoAburrirse();
            m_Real.NoAburrirse();
            float dt = Time.deltaTime;
            int fase = Fase;

            // mareada tras aspirarle una embestida
            if (m_TAturdido > 0f) { m_TAturdido -= dt; m_Real.Aturdido = m_TAturdido > 0f; }

            // agotada: se acabaron los trucos, a rematarla
            if (m_Real.EnRemate)
            {
                if (HayCopias) QuitarCopias(true);
                return;
            }

            ActualizarEmbestida(dt);

            // en plena división: si engancha a la real (en el carrusel o al cazar), la ha encontrado
            bool dividida = m_Paso == Paso.Carrusel || m_Paso == Paso.Formando || m_Paso == Paso.Barajando || m_Paso == Paso.Cazando;
            if (dividida && m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) { Encontrada(); return; }
            if (dividida && !HayCopias) { Reunir(); return; }

            switch (m_Paso)
            {
                case Paso.Libre:
                    if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) { m_Paso = Paso.Enganchada; m_FaseRonda = fase; break; }
                    // suelta: se teletransporta a tu alrededor y te tira un beso
                    m_TSalto -= dt;
                    if (m_TSalto <= 0f && !m_Saltando && !m_Real.Aturdido)
                    {
                        m_TSalto = Valor(Perfil.cadaCuantoAtaca, 0, 4f) + Random.Range(0f, 1f);
                        StartCoroutine(Teletransporte(DestinoSalto(), true));
                    }
                    break;

                case Paso.Enganchada:
                    if (m_Real.EstadoActual != FantasmaCapturable.Estado.Atrapado) { m_Paso = Paso.Libre; m_TSalto = 1.5f; break; }
                    // tras unos tirones (o al cambiar de fase) se suelta y hace su truco
                    if (m_Real.EnCalma && !m_Saltando && (m_Real.TironesDesdeEnganche >= Perfil.tironesPorRonda || fase != m_FaseRonda))
                        Romper(fase);
                    break;

                case Paso.Carrusel:
                    MoverCarrusel(dt);
                    AtacarConUnaCopia(dt);
                    m_TPaso -= dt;
                    if (m_TPaso <= 0f && m_Emb == Embestida.Nada && ProyectilFantasma.EnVuelo == 0) Formar();
                    break;

                case Paso.Formando:
                    // vuelan a la fila; la real enseña su flor un momento ("fíjate en mí") y se cierran
                    m_TPaso += dt;
                    if (m_Real.Flor) m_Real.Flor.Abrir(m_TPaso > 0.9f && m_TPaso < 1.9f);
                    if (m_TPaso >= 2.1f) EmpezarBarajado(Valor(Perfil.cambiosPorDivision, m_FaseDivision - 2, 5));
                    break;

                case Paso.Barajando:
                    Barajar(dt);
                    break;

                case Paso.Cazando:
                    // te toca elegir; en la fase 3 las copias te embisten mientras tanto
                    if (m_RebarajarPendiente && !m_BesoCastigo && m_Emb == Embestida.Nada && ProyectilFantasma.EnVuelo == 0)
                    {
                        m_RebarajarPendiente = false;
                        EmpezarBarajado(2 + (m_FaseDivision - 2));
                        break;
                    }
                    if (m_BesoCastigo)
                    {
                        var c = CopiaAlAzar();
                        if (c == null || Atacar(c.transform, true)) m_BesoCastigo = false;
                    }
                    else if (m_FaseDivision >= 3 && !m_RebarajarPendiente)
                    {
                        m_TAtaque -= dt;
                        if (m_TAtaque <= 0f && m_Emb == Embestida.Nada && ProyectilFantasma.EnVuelo == 0)
                        {
                            var c = CopiaAlAzar();
                            if (c != null) EmpezarEmbestida(c);
                            m_TAtaque = Valor(Perfil.cadaCuantoAtaca, 2, 3f) * Random.Range(0.85f, 1.2f);
                        }
                    }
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

        FantasmaCapturable CopiaAlAzar()
        {
            var copias = new List<FantasmaCapturable>();
            foreach (var m in m_Grupo)
                if (m.f != m_Real && m.f != m_Embiste && m.f.EstadoActual == FantasmaCapturable.Estado.Libre) copias.Add(m.f);
            return copias.Count > 0 ? copias[Random.Range(0, copias.Count)] : null;
        }

        /// <summary>Has enganchado a la real en plena división: campanita y las copias se van en humo.</summary>
        void Encontrada()
        {
            if (m_Real.Flor) m_Real.Flor.Abrir(true);
            m_Real.Captor?.Encontrado(m_Real);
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

        // ---------------------------------------------------------------- 1) carrusel

        void Dividir(int fase)
        {
            QuitarCopias(true);
            m_FaseDivision = fase;
            int copias = Valor(Perfil.copiasPorDivision, fase - 2, 2);
            int total = copias + 1;
            m_Angulo = Random.Range(0f, 360f);
            m_Sentido = Random.value < 0.5f ? -1f : 1f;
            m_TFlores = 0f;
            m_TAtaque = 1.5f;
            m_TPaso = Perfil.duracionCarrusel;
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
                }
                m_Grupo.Add(new Miembro { f = f, angulo = i * 360f / total, faseRadio = Random.value * 6f, faseAltura = Random.value * 6f });
            }
            if (m_Real.Flor) m_Real.Flor.Abrir(false);
            m_Paso = Paso.Carrusel;
        }

        void MoverCarrusel(float dt)
        {
            float vel = Valor(Perfil.velocidadCarrusel, m_FaseDivision - 2, 30f);
            m_Angulo += vel * m_Sentido * dt;
            float t = Time.time;
            Vector3 norte = Vector3.forward;   // ángulos absolutos: el carrusel no gira contigo
            foreach (var m in m_Grupo)
            {
                var f = m.f;
                if (f == m_Embiste || f.EstadoActual == FantasmaCapturable.Estado.Atrapado) continue;
                if (f == m_Real && m_Real.Aturdido) continue;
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

        /// <summary>Carrusel: de vez en cuando UNA copia te tira un beso (nunca varios a la vez).</summary>
        void AtacarConUnaCopia(float dt)
        {
            m_TAtaque -= dt;
            if (m_TAtaque > 0f) return;
            var c = CopiaAlAzar();
            if (c != null && Atacar(c.transform, true))
                m_TAtaque = Valor(Perfil.cadaCuantoAtaca, m_FaseDivision - 1, 3f) * Random.Range(0.85f, 1.2f);
        }

        // ---------------------------------------------------------------- 2) los vasos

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
            m_DurCambio = Valor(Perfil.duracionCambio, m_FaseDivision - 2, 0.45f);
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
            }
            if (m_A.f == null || m_B.f == null) { m_A = m_B = null; return; }

            m_TCambio += dt;
            float k = Mathf.Clamp01(m_TCambio / m_DurCambio);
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
                m_A.f.MoverA(m_Huecos[m_A.hueco], true);
                m_B.f.MoverA(m_Huecos[m_B.hueco], true);
                m_A = m_B = null;
            }
        }

        // ---------------------------------------------------------------- 3) la caza

        void EmpezarCaza()
        {
            m_Paso = Paso.Cazando;
            m_TAtaque = 1.2f;
            foreach (var m in m_Grupo)
            {
                m.f.Intocable = false;
                m.f.MoverA(m_Huecos[m.hueco], false);
            }
        }

        // ---------------------------------------------------------------- embestidas (fase 3)

        void EmpezarEmbestida(FantasmaCapturable copia)
        {
            m_Emb = Embestida.Carga;
            m_Embiste = copia;
            m_TEmb = 0f;
            copia.Intocable = true;
            copia.Brillar(k_Rosa * 1.5f, 1.3f, 0.7f);
            if (copia.Voz) copia.Voz.Carga();
        }

        void ActualizarEmbestida(float dt)
        {
            if (m_Emb == Embestida.Nada) return;
            var c = m_Embiste;
            var cam = Camara;
            if (c == null || cam == null || c.EstadoActual == FantasmaCapturable.Estado.Escapado) { TerminarEmbestida(); return; }
            m_TEmb += dt;

            if (m_Emb == Embestida.Carga)
            {
                // se echa hacia atrás temblando, cogiendo carrerilla
                Vector3 haciaTi = (cam.position - c.transform.position).normalized;
                c.MoverA(c.Ancla - haciaTi * 0.5f * dt + Random.insideUnitSphere * 0.01f, false);
                if (m_TEmb >= 0.6f)
                {
                    m_Emb = Embestida.Vuelo;
                    m_TEmb = 0f;
                    m_EmbDir = (cam.position - c.transform.position).normalized;
                }
                return;
            }

            // vuela hacia tu cabeza
            Vector3 p = c.transform.position + m_EmbDir * 4.5f * dt;
            c.MoverA(p, true);
            var arma = Boocatcher.Activo;
            if (arma != null && arma.EnCono(p, 0.25f))
            {
                // ¡aspirada en pleno ataque! la real se marea
                Humo(p, 0.6f);
                arma.AtaqueAbsorbido(p);
                c.Desvanecer();
                m_Real.Danar(Perfil.danoAtaqueAbsorbido * 2f);
                m_TAturdido = 3f;
                m_Real.Aturdido = true;
                TerminarEmbestida();
                return;
            }
            if (Vector3.Distance(p, cam.position) < 0.45f)
            {
                Humo(p, 0.8f);
                c.Desvanecer();
                TeHanDado(k_Rosa);
                TerminarEmbestida();
                return;
            }
            // pasó de largo: vuelve al carrusel
            if (Vector3.Dot(m_EmbDir, cam.position - p) < -0.3f || m_TEmb > 2f) TerminarEmbestida();
        }

        void TerminarEmbestida()
        {
            if (m_Embiste != null)
            {
                m_Embiste.Intocable = false;
                // si falló, vuelve a su sitio de la fila
                if (m_Paso == Paso.Cazando && m_Embiste.EstadoActual == FantasmaCapturable.Estado.Libre)
                    foreach (var m in m_Grupo)
                        if (m.f == m_Embiste && m.hueco < m_Huecos.Count) m.f.MoverA(m_Huecos[m.hueco], false);
            }
            m_Embiste = null;
            m_Emb = Embestida.Nada;
        }

        // ---------------------------------------------------------------- copias

        /// <summary>Una copia enganchada se ha descubierto: humo en la cara y la real recupera.</summary>
        public void CopiaRevelada(FantasmaCapturable copia)
        {
            var cam = Camara;
            Vector3 donde = cam ? Vector3.Lerp(copia.transform.position, cam.position, 0.35f) : copia.transform.position;
            Humo(donde, 1f);
            if (m_Real != null) m_Real.CastigoCopia();
            m_Grupo.RemoveAll(m => m.f == copia);
            // cazando: te tiran un beso de castigo y se vuelven a barajar
            if (m_Paso == Paso.Cazando && HayCopias)
            {
                m_BesoCastigo = true;
                m_RebarajarPendiente = true;
            }
        }

        void QuitarCopias(bool conHumo)
        {
            foreach (var m in m_Grupo)
            {
                if (m.f == null || m.f == m_Real) continue;
                if (conHumo) Humo(m.f.transform.position, 0.6f);
                m.f.Desvanecer();
            }
            m_Grupo.RemoveAll(m => m.f != m_Real);
            m_Grupo.Clear();
            TerminarEmbestida();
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
