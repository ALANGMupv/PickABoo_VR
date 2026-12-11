using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Boobert, el bromista: te gasta bromas desde todas partes (hay que girarse 360°).
    ///  1) TOPO DE PORTALES: abre portales azules a tu alrededor; uno destella y se ríe, y él asoma medio cuerpo un
    ///     momento: engánchalo mientras asoma. Si no, pedorreta y asoma por otro.
    ///  2) SUSTO AL REVÉS: se cuela detrás de ti (sombra en el suelo y risitas que se acercan) y te grita ¡BOO!.
    ///     Si le apuntas a tiempo, el asustado es él: queda temblando y se le engancha. Si no, te asusta él.
    ///  3) FIESTA DE BROMAS: todo mezclado y más rápido, sustos dobles y tartas de ectoplasma.
    /// Fuera de esas ventanas está dentro de los portales (oculto e intocable). El daño nunca baja del umbral de la
    /// fase: al llegar, estallido de confeti y fase siguiente. La añade <see cref="FantasmaCapturable"/> (truco Amagos).
    /// </summary>
    public class PeleaBoobert : PeleaJefe
    {
        static readonly Color k_Azul = new Color(0.45f, 0.75f, 1f);
        static readonly Color[] k_ColoresConfeti =
        {
            new Color(0.4f, 0.75f, 1.6f), new Color(1.5f, 1.5f, 1.5f), new Color(1.6f, 1.35f, 0.3f),
            new Color(1.5f, 0.55f, 1.1f), new Color(0.5f, 1.5f, 0.8f),
        };
        protected override Color ColorJefe => k_Azul;
        protected override SonidoJefe.Estilo EstiloMusica => SonidoJefe.Estilo.Travieso;
        protected override bool AtaqueEntrada() => true;

        enum Paso { Entrada, Escondido, Aviso, Asomando, SustoAviso, SustoBoo, Asustado, Enganchado, Estallido }

        Paso m_Paso = Paso.Entrada;
        int m_FaseActiva = 1;
        float m_TAturdido, m_TEstrellas;
        bool m_EstabaAtrapado;
        Coroutine m_Director;
        bool m_SustoLogrado;
        ParticleSystem m_Confeti;
        LineRenderer m_Sombra;
        readonly Vector3[] m_PtsSombra = new Vector3[24];
        readonly RaycastHit[] m_Golpes = new RaycastHit[8];

        // ================================================================ portales

        class Portal
        {
            public MeshRenderer disco;
            public Vector3 c, n;
            public float radio = 0.3f, abierto, objetivo, brillo, tAbre, tChispas;
            public bool Vivo => disco != null;
        }

        readonly List<Portal> m_Portales = new List<Portal>();
        static Material s_MatPortal;
        static MaterialPropertyBlock s_Mpb;
        static readonly int k_IdAbierto = Shader.PropertyToID("_Abierto");
        static readonly int k_IdBrillo = Shader.PropertyToID("_Brillo");
        static readonly int k_IdGiro = Shader.PropertyToID("_Giro");
        static readonly int k_IdBaseColor = Shader.PropertyToID("_BaseColor");

        static Material MaterialPortal
        {
            get
            {
                if (s_MatPortal != null) return s_MatPortal;
                var sh = Resources.Load<Shader>("PortalVortice");
                if (sh == null) sh = Shader.Find("PickABoo/PortalVortice");
                if (sh != null) s_MatPortal = new Material(sh) { name = "PortalVortice" };
                else
                {
                    // sin el shader: disco azul plano para no romper nada
                    s_MatPortal = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "PortalPlano" };
                    s_MatPortal.SetColor(k_IdBaseColor, new Color(0.3f, 0.6f, 1f));
                }
                return s_MatPortal;
            }
        }

        Portal AbrirPortal(Vector3 centro, float radio)
        {
            var p = new Portal { c = centro, radio = radio, objetivo = 1f };
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "PortalBoobert";
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            p.disco = go.GetComponent<MeshRenderer>();
            p.disco.sharedMaterial = MaterialPortal;
            p.disco.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.disco.receiveShadows = false;
            go.transform.position = centro;
            go.transform.localScale = Vector3.zero;
            m_Portales.Add(p);
            Confeti(centro, 10);
            if (m_Real.Voz) m_Real.Voz.Puf();   // ¡fwoom!
            return p;
        }

        void CerrarPortal(Portal p)
        {
            if (p != null) p.objetivo = 0f;
        }

        void ActualizarPortales(float dt)
        {
            var cam = Camara;
            if (s_Mpb == null) s_Mpb = new MaterialPropertyBlock();
            for (int i = m_Portales.Count - 1; i >= 0; i--)
            {
                var p = m_Portales[i];
                if (!p.Vivo) { m_Portales.RemoveAt(i); continue; }
                p.tAbre += dt;
                if (p.objetivo > 0f)
                {
                    // se abre con rebote: 0 → 1,15 → 1
                    float k = Mathf.Clamp01(p.tAbre / 0.45f);
                    float rebote = k < 0.6f ? Mathf.Lerp(0f, 1.15f, Mathf.SmoothStep(0f, 1f, k / 0.6f)) : Mathf.Lerp(1.15f, 1f, (k - 0.6f) / 0.4f);
                    p.abierto = Mathf.Max(p.abierto, rebote);
                    if (k >= 1f) p.abierto = 1f;
                }
                else p.abierto = Mathf.MoveTowards(p.abierto, 0f, dt * 4f);
                p.brillo = Mathf.MoveTowards(p.brillo, 0f, dt * 1.5f);
                if (p.abierto <= 0f && p.objetivo <= 0f)
                {
                    Destroy(p.disco.gameObject);
                    m_Portales.RemoveAt(i);
                    continue;
                }
                // mira siempre hacia ti
                Vector3 n = cam ? cam.position - p.c : Vector3.forward;
                n.y = 0f;
                p.n = n.sqrMagnitude > 0.001f ? n.normalized : Vector3.forward;
                var tr = p.disco.transform;
                tr.position = p.c;
                tr.rotation = Quaternion.LookRotation(-p.n, Vector3.up);
                tr.localScale = Vector3.one * p.radio * 2.3f * (1f + 0.1f * p.brillo);
                s_Mpb.Clear();
                s_Mpb.SetFloat(k_IdAbierto, p.abierto);
                s_Mpb.SetFloat(k_IdBrillo, p.brillo * 1.5f);
                s_Mpb.SetFloat(k_IdGiro, 2.5f * (1f + p.brillo));
                p.disco.SetPropertyBlock(s_Mpb);

                // chispitas azules que salen del borde
                p.tChispas -= dt;
                if (p.tChispas <= 0f && p.abierto > 0.5f && m_Confeti != null)
                {
                    p.tChispas = 0.06f / (1f + p.brillo);
                    Vector3 der = Vector3.Cross(Vector3.up, p.n).normalized;
                    float a = Random.value * Mathf.PI * 2f;
                    Vector3 radial = der * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    var ep = new ParticleSystem.EmitParams
                    {
                        applyShapeToPosition = false,
                        position = p.c + radial * p.radio * 0.95f,
                        velocity = radial * Random.Range(0.2f, 0.6f) + p.n * 0.1f,
                        startColor = Random.value < 0.3f ? new Color(1.5f, 1.6f, 2f) : new Color(0.4f, 0.9f, 2f),
                        startSize = Random.Range(0.012f, 0.025f),
                        startLifetime = Random.Range(0.3f, 0.6f),
                    };
                    m_Confeti.Emit(ep, 1);
                }
            }
        }

        void CerrarTodos()
        {
            foreach (var p in m_Portales) CerrarPortal(p);
        }

        /// <summary>Punto válido para él (dentro de la sala y fuera de los muebles) cerca de 'p'.</summary>
        Vector3 Valido(Vector3 p)
        {
            m_Real.MoverA(p, false);
            return m_Real.Ancla;
        }

        /// <summary>Abre 'cuantos' portales repartidos a tu alrededor (alguno a tu espalda).</summary>
        void RepartirPortales(int cuantos, bool primeroDelante)
        {
            CerrarTodos();
            float a0 = primeroDelante ? 0f : Random.Range(-60f, 60f);
            for (int i = 0; i < cuantos; i++)
            {
                float ang = a0 + i * 360f / cuantos + (i == 0 && primeroDelante ? 0f : Random.Range(-20f, 20f));
                Vector3 pos = Valido(PosAlrededor(ang, Random.Range(2f, 2.5f), Random.Range(-0.1f, 0.4f)));
                AbrirPortal(pos, 0.32f);
            }
        }

        static readonly List<Portal> s_Candidatos = new List<Portal>();

        /// <summary>Un portal abierto al azar (distinto de 'evitar'); si se pide, mejor uno que estés viendo.</summary>
        Portal PortalAbierto(Portal evitar, bool preferirALaVista)
        {
            s_Candidatos.Clear();
            foreach (var p in m_Portales)
                if (p.Vivo && p.objetivo > 0f && p != evitar && (!preferirALaVista || ALaVista(p.c))) s_Candidatos.Add(p);
            if (s_Candidatos.Count == 0 && preferirALaVista) return PortalAbierto(evitar, false);
            if (s_Candidatos.Count == 0 && evitar != null && evitar.Vivo && evitar.objetivo > 0f) return evitar;
            return s_Candidatos.Count > 0 ? s_Candidatos[Random.Range(0, s_Candidatos.Count)] : null;
        }

        // ================================================================ ciclo

        protected override void OnDestroy()
        {
            foreach (var p in m_Portales) if (p.disco) Destroy(p.disco.gameObject);
            if (m_Confeti) Destroy(m_Confeti.gameObject);
            if (m_Sombra) Destroy(m_Sombra.gameObject);
            if (m_Texto) Destroy(m_Texto.gameObject);
            if (m_Flecha) Destroy(m_Flecha.gameObject);
            base.OnDestroy();
        }

        void Update()
        {
            if (m_Real == null) return;
            float dt = Time.deltaTime;
            ActualizarPortales(dt);
            // le apuntas mientras es intocable (entrada, asomadas que acaban, estallido): ¡INMUNE!
            // (en el susto no: ahí apuntarle es justo lo que hay que hacer)
            ComprobarInmune(m_EntradaHecha ? "¡ESPERA A QUE ASOME!" : null, m_Paso == Paso.SustoBoo || m_Paso == Paso.SustoAviso || m_Paso == Paso.Asustado);
            if (!m_EntradaHecha) return;

            var estado = m_Real.EstadoActual;
            if (estado == FantasmaCapturable.Estado.Capturado || estado == FantasmaCapturable.Estado.Escapado)
            {
                if (Musica)
                {
                    if (estado == FantasmaCapturable.Estado.Capturado) { Musica.Acierto(); Musica.Confeti(); }
                    Musica.modo = SonidoJefe.Modo.Silencio;
                }
                if (estado == FantasmaCapturable.Estado.Capturado) Confeti(m_Real.transform.position, 90);
                StopAllCoroutines();
                CerrarTodos();
                OcultarInmune();
                if (m_Sombra) m_Sombra.enabled = false;
            OcultarAvisos();
                enabled = false;
                return;
            }

            m_Real.NoAburrirse();
            if (m_TAturdido > 0f) { m_TAturdido -= dt; m_Real.Aturdido = m_TAturdido > 0f; Estrellitas(dt); }
            ActualizarMusica();

            // tope de la fase: al llegar, estallido de confeti y fase siguiente
            m_Real.SueloResistencia = UmbralFase(m_FaseActiva);
            if (m_Paso != Paso.Estallido && m_FaseActiva < 3 && m_Real.Resistencia01 <= m_Real.SueloResistencia + 0.001f)
            {
                StopAllCoroutines();
                m_Director = StartCoroutine(Estallido());
                return;
            }

            bool atrapado = estado == FantasmaCapturable.Estado.Atrapado;
            if (atrapado && !m_EstabaAtrapado && m_Paso != Paso.Estallido)
            {
                // ¡enganchado! (asomando, asustado o en el remate): la broma se corta y toca tirar
                StopAllCoroutines();
                m_Director = StartCoroutine(Enganchado());
            }
            m_EstabaAtrapado = atrapado;
        }

        void ActualizarMusica()
        {
            if (!Musica) return;
            if (m_Real.EnRemate) { Musica.modo = SonidoJefe.Modo.Silencio; return; }
            if (m_Paso == Paso.SustoAviso) { Musica.modo = SonidoJefe.Modo.Suspense; Musica.intensidad = 0.8f; Musica.tempo = 1f; return; }
            Musica.modo = SonidoJefe.Modo.Vals;
            Musica.intensidad = m_FaseActiva >= 3 ? 0.9f : m_FaseActiva == 2 ? 0.75f : 0.6f;
            Musica.tempo = m_FaseActiva >= 3 ? 1.12f : 1f;
        }

        void Esconderse()
        {
            m_Real.Intocable = true;
            m_Real.Oculto = true;
            m_Real.Aturdido = false;
            m_TAturdido = 0f;
            m_Real.CargandoAtaque = 0f;
        }

        // ================================================================ entrada: los 3 portales delante

        /// <summary>
        /// Apagón; se abren 3 portales delante de ti y Boobert sale de uno, se mete y sale del siguiente, y del
        /// tercero (enseña que sale de los portales). Se cierran a la vez y empieza la búsqueda alrededor.
        /// </summary>
        protected override IEnumerator Entrada()
        {
            yield return null;
            CrearEfectos();
            AmbienteJefe.Guardar();
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            AmbienteJefe.Fijar(0.12f, tinte, 0.35f);
            if (Musica) { Musica.modo = SonidoJefe.Modo.Suspense; Musica.intensidad = 0.6f; }
            yield return new WaitForSeconds(0.8f);

            Vector3 frente = FrenteHorizontal();
            float[] angulos = { -35f, 0f, 35f };
            var portales = new Portal[3];
            for (int i = 0; i < 3; i++)
            {
                portales[i] = AbrirPortal(Valido(PosAlrededor(angulos[i], 2.2f, 0.15f, frente)), 0.36f);
                yield return new WaitForSeconds(0.35f);
            }
            AmbienteJefe.Fijar(0.4f, tinte, 0.35f);
            yield return new WaitForSeconds(0.4f);

            // sale de uno, luego del otro, luego del otro (en orden aleatorio)
            int[] orden = { 0, 1, 2 };
            for (int i = 2; i > 0; i--) { int k = Random.Range(0, i + 1); (orden[i], orden[k]) = (orden[k], orden[i]); }
            for (int n = 0; n < 3; n++)
            {
                var pt = portales[orden[n]];
                pt.brillo = 1f;
                m_Real.MoverA(pt.c, true);
                yield return new WaitForSeconds(0.35f);
                m_Real.Oculto = false;
                m_Real.Pop();
                m_Real.MoverA(Valido(pt.c + pt.n * 0.45f), false);
                Confeti(pt.c, n == 0 ? 50 : 25);
                if (n == 0)
                {
                    if (m_Real.Voz) m_Real.Voz.Chillido(true);
                    if (Musica) Musica.Boo();
                    m_Real.Brillar(Color.white * 1.8f, 1.6f, 0.4f);
                }
                else if (n == 1) { if (Musica) Musica.Pedorreta(); if (m_Real.Voz) m_Real.Voz.Risa(); }
                else if (m_Real.Voz) m_Real.Voz.Risa();
                // se balancea burlón un momento y se mete
                float quieto = n == 2 ? 1.3f : 0.9f;
                Vector3 fuera = m_Real.Ancla;
                Vector3 der = Vector3.Cross(Vector3.up, pt.n).normalized;
                for (float t = 0f; t < quieto; t += Time.deltaTime)
                {
                    m_Real.MoverA(fuera + der * 0.08f * Mathf.Sin(t * 8f), false);
                    yield return null;
                }
                m_Real.MoverA(pt.c, false);
                yield return new WaitForSeconds(0.22f);
                Confeti(pt.c, 8);
                m_Real.Oculto = true;
                yield return new WaitForSeconds(0.25f);
            }

            // se cierran todos a la vez y empieza la música
            foreach (var pt in portales) { pt.brillo = 1f; CerrarPortal(pt); Confeti(pt.c, 15); }
            if (Musica) Musica.Confeti();
            if (m_Real.Voz) m_Real.Voz.Risa();
            AmbienteJefe.Fijar(0.5f, tinte, 0.35f);
            Esconderse();
            yield return new WaitForSeconds(0.6f);
            m_EntradaHecha = true;
            m_Director = StartCoroutine(Bromas(true));
        }

        // ================================================================ el director de bromas

        IEnumerator Bromas(bool primeraVez)
        {
            m_Paso = Paso.Escondido;
            Esconderse();
            yield return new WaitForSeconds(primeraVez ? 0.4f : 0.7f);
            int ronda = 0;
            while (true)
            {
                int fase = m_FaseActiva;
                if (fase == 1)
                {
                    if (ronda % 4 == 0) RepartirPortales(3, primeraVez && ronda == 0);
                    yield return Asomar(ronda == 0 && primeraVez, false);
                }
                else if (fase == 2)
                {
                    // primero el susto (portal a tu espalda) y entre susto y susto una asomada
                    if (ronda % 2 == 1)
                    {
                        if (ronda % 4 == 1) RepartirPortales(3, false);
                        yield return Asomar(false, false);
                    }
                    else
                    {
                        CerrarTodos();
                        yield return Susto(Valor(Perfil.avisoSusto, 1, 2f) + (ronda == 0 ? 0.6f : 0f), 0f);
                    }
                }
                else
                {
                    // fiesta: asomadas rápidas con tartas y sustos dobles
                    if (ronda % 3 == 0) RepartirPortales(4, false);
                    int tipo = ronda % 3;
                    if (tipo == 0) yield return Asomar(false, Random.value < 0.6f);
                    else if (tipo == 1) yield return Asomar(false, false);
                    else
                    {
                        float aviso = Valor(Perfil.avisoSusto, 2, 1.6f);
                        float lado = Random.value < 0.5f ? -1f : 1f;
                        m_SustoLogrado = false;
                        yield return Susto(aviso, 140f * lado);
                        if (!m_SustoLogrado) yield return Susto(aviso * 0.8f, -140f * lado);   // ¡y otro por el otro lado!
                    }
                }
                ronda++;
                yield return new WaitForSeconds(fase >= 3 ? 0.35f : 0.6f);
            }
        }

        // ---------------------------------------------------------------- topo de portales

        Portal m_UltimoPortal;

        /// <summary>Destella un portal, se ríe desde ahí y asoma medio cuerpo; con tarta, además te la lanza.</summary>
        IEnumerator Asomar(bool delante, bool conTarta)
        {
            var portal = delante ? PortalAbierto(null, true) : PortalAbierto(m_UltimoPortal, false);
            if (portal == null) { RepartirPortales(3, false); yield return new WaitForSeconds(0.4f); portal = PortalAbierto(null, true); }
            if (portal == null) yield break;
            m_UltimoPortal = portal;

            // aviso: destella y se oye la risa desde ahí (más largo si está a tu espalda)
            m_Paso = Paso.Aviso;
            m_Real.MoverA(portal.c, true);
            if (m_Real.Voz) m_Real.Voz.Risa();
            float aviso = ALaVista(portal.c) ? 0.7f : 1.3f;
            for (float t = 0f; t < aviso; t += Time.deltaTime) { portal.brillo = 1f; yield return null; }

            // ¡asoma!
            m_Paso = Paso.Asomando;
            m_Real.Oculto = false;
            m_Real.Pop();
            Vector3 fuera = Valido(portal.c + portal.n * 0.35f);
            m_Real.MoverA(fuera, false);
            m_Real.Intocable = false;
            Confeti(portal.c, 10);
            if (m_Real.Voz) m_Real.Voz.Risa();
            float dur = Valor(Perfil.asomaSegundos, m_FaseActiva - 1, 1.5f);
            bool tarta = false;
            float maxT = conTarta ? dur + 4.5f : dur;
            Vector3 der = Vector3.Cross(Vector3.up, portal.n).normalized;
            for (float t = 0f; t < maxT; t += Time.deltaTime)
            {
                // se balancea burlón
                m_Real.MoverA(fuera + der * 0.07f * Mathf.Sin(t * 7f) + Vector3.up * 0.03f * Mathf.Sin(t * 13f), false);
                if (conTarta && !tarta && t > 0.3f) tarta = Atacar(m_Real.transform, false);
                if (tarta && t > 1f && m_Real.CargandoAtaque <= 0f) break;   // ya la lanzó (o se la aspiraste)
                if (!tarta && t > dur) break;
                yield return null;
            }

            // no lo pillaste: pedorreta y adentro
            if (Musica) Musica.Pedorreta();
            if (m_Real.Voz) m_Real.Voz.Risa();
            m_Real.Intocable = true;
            m_Real.MoverA(portal.c, false);
            yield return new WaitForSeconds(0.18f);
            Confeti(portal.c, 8);
            Esconderse();
            m_Paso = Paso.Escondido;
        }

        // ---------------------------------------------------------------- susto al revés

        Portal m_PortalSusto;

        /// <summary>
        /// Susto al revés, como duelo legible:
        ///  1) se abre su portal a tu espalda (fwoom) y una flecha azul con "¡DETRÁS!" te dice hacia dónde girarte;
        ///  2) al verlo sale del portal y SE INFLA para gritar ("¡APUNTA!"): si le apuntas antes de que termine,
        ///     el asustado es él; si no, ¡BOO! en tu cara.
        /// 'angulo' respecto a donde miras (0 = justo detrás, con algo de azar).
        /// </summary>
        IEnumerator Susto(float carga, float angulo)
        {
            var cam = Camara;
            if (cam == null) yield break;
            m_Paso = Paso.SustoAviso;
            Esconderse();
            Vector3 frente = FrenteHorizontal();
            float ang = angulo != 0f ? angulo : 180f + Random.Range(-35f, 35f);
            Vector3 dir = Quaternion.AngleAxis(ang, Vector3.up) * frente;
            Vector3 cabeza = new Vector3(cam.position.x, cam.position.y - 0.05f, cam.position.z);
            Vector3 boca = Valido(cabeza + dir * 2.4f + Vector3.up * 0.1f);
            Vector3 fuera = Valido(cabeza + dir * 1.6f);
            Vector3 cara = Valido(cabeza + dir * 0.7f);

            // 1) aviso: portal a tu espalda + flecha "¡DETRÁS!" hasta que lo veas
            m_PortalSusto = AbrirPortal(boca, 0.4f);
            m_PortalSusto.brillo = 1f;
            m_Real.MoverA(boca, true);
            if (m_Real.Voz) { m_Real.Voz.Puf(); m_Real.Voz.Risa(); }
            if (Musica) Musica.Rebote();
            float tRisa = 0.6f, tLatido = 0f;
            for (float t = 0f; t < 3.5f; t += Time.deltaTime)
            {
                bool visto = ALaVista(boca);
                if (visto && t > 0.4f) break;
                Avisar(boca, "¡DETRÁS!", true);
                m_PortalSusto.brillo = Mathf.Max(m_PortalSusto.brillo, 0.6f);
                tRisa -= Time.deltaTime;
                if (tRisa <= 0f) { tRisa = 0.7f; if (m_Real.Voz) m_Real.Voz.Risa(); }
                tLatido -= Time.deltaTime;
                if (tLatido <= 0f) tLatido = 0.5f;
                if (tLatido > 0.42f && Boocatcher.Activo) Boocatcher.Activo.Temblor(0.3f);
                yield return null;
            }

            // 2) sale y se infla para gritar
            m_Paso = Paso.SustoBoo;
            m_Real.MoverA(boca, true);
            m_Real.Oculto = false;
            m_Real.Pop();
            m_Real.MoverA(fuera, false);
            Confeti(boca, 15);
            if (m_Real.Voz) { m_Real.Voz.Risa(); m_Real.Voz.Zumbido(carga); }
            float tPulso = 0f;
            for (float t = 0f; t < carga; t += Time.deltaTime)
            {
                float k = t / carga;
                m_Real.CargandoAtaque = Mathf.Max(0.01f, k);
                m_Real.MoverA(fuera + Random.insideUnitSphere * 0.015f * k, false);
                Avisar(m_Real.transform.position + Vector3.up * 0.38f, "¡APUNTA!", false);
                tPulso -= Time.deltaTime;
                if (tPulso <= 0f)
                {
                    tPulso = Mathf.Lerp(0.35f, 0.08f, k);
                    m_Real.Brillar(Color.white * 1.4f, Mathf.Lerp(0.5f, 1.5f, k), tPulso * 0.9f);
                }
                var arma = Boocatcher.Activo;
                if (arma != null)
                {
                    arma.Temblor(0.05f + 0.3f * k);
                    if (arma.EnCono(m_Real.transform.position, 0.3f, 10f))
                    {
                        // ¡lo asustaste tú!
                        OcultarAvisos();
                        m_Real.CargandoAtaque = 0f;
                        if (m_Real.Voz) m_Real.Voz.CortarZumbido();
                        yield return ContraSusto();
                        CerrarPortal(m_PortalSusto);
                        yield break;
                    }
                }
                yield return null;
            }
            OcultarAvisos();
            m_Real.CargandoAtaque = 0f;

            // ¡BOO! en tu cara
            m_Real.MoverA(cara, false);
            if (m_Real.Voz) m_Real.Voz.Chillido(true);
            if (Musica) Musica.Boo();
            m_Real.Brillar(Color.white * 2.2f, 2f, 0.35f);
            Confeti(m_Real.transform.position, 30);
            StartCoroutine(Fogonazo(1.3f));
            if (Boocatcher.Activo) Boocatcher.Activo.Temblor(0.6f);
            yield return new WaitForSeconds(0.12f);
            TeHanDado(ColorJefe);
            if (m_Real.Voz) m_Real.Voz.Risa();
            if (Musica) Musica.Pedorreta();
            yield return new WaitForSeconds(0.5f);
            if (m_Real.Voz) m_Real.Voz.Risa();
            m_Real.MoverA(boca, false);
            yield return new WaitForSeconds(0.35f);
            Esconderse();
            CerrarPortal(m_PortalSusto);
            m_Paso = Paso.Escondido;
        }

        // ---------------------------------------------------------------- avisos en tu vista

        TextMeshPro m_Texto;
        LineRenderer m_Flecha;
        static readonly Vector3[] s_PtsFlecha = new Vector3[3];

        /// <summary>
        /// Texto de aviso. enVista: fijo delante de tus ojos con una flecha hacia 'objetivo' (está fuera de tu vista);
        /// si no, flota en 'objetivo' mirándote.
        /// </summary>
        void Avisar(Vector3 objetivo, string texto, bool enVista)
        {
            var cam = Camara;
            if (cam == null) return;
            if (m_Texto == null)
            {
                m_Texto = TextoFlotante.CrearTexto("AvisoBoobert", null, 1.3f, Color.white);
                m_Flecha = Linea("FlechaBoobert", 3);
                var mat = new Material(IndicadoresFantasma.MaterialBrilloNeutro) { renderQueue = 4000 };
                m_Flecha.sharedMaterial = mat;
            }
            float t = Time.time;
            bool parpadeo = Mathf.Sin(t * 14f) > -0.3f;
            m_Texto.gameObject.SetActive(true);
            m_Texto.text = texto;
            m_Texto.color = new Color(0.6f, 0.85f, 1f);
            if (enVista)
            {
                Vector3 haciaEl = objetivo - cam.position;
                float lado = Vector3.Dot(cam.right, haciaEl) >= 0f ? 1f : -1f;
                Vector3 baseF = cam.position + cam.forward * 0.6f + cam.right * lado * 0.2f;
                m_Texto.transform.position = baseF - cam.up * 0.07f - cam.right * lado * 0.04f;
                m_Texto.transform.rotation = Quaternion.LookRotation(m_Texto.transform.position - cam.position, cam.up);
                m_Texto.transform.localScale = Vector3.one * (0.55f + 0.04f * Mathf.Sin(t * 10f));
                // flecha "›" o "‹" que empuja hacia el lado donde está
                float empuje = 0.02f * Mathf.Repeat(t * 2.5f, 1f);
                Vector3 punta = baseF + cam.right * lado * (0.05f + empuje);
                s_PtsFlecha[0] = baseF + cam.right * lado * empuje + cam.up * 0.045f;
                s_PtsFlecha[1] = punta;
                s_PtsFlecha[2] = baseF + cam.right * lado * empuje - cam.up * 0.045f;
                m_Flecha.SetPositions(s_PtsFlecha);
                m_Flecha.startColor = m_Flecha.endColor = new Color(0.7f, 1.3f, 2.2f, parpadeo ? 1f : 0.3f);
                m_Flecha.widthMultiplier = 0.012f;
                m_Flecha.enabled = true;
            }
            else
            {
                m_Texto.transform.position = objetivo;
                m_Texto.transform.rotation = Quaternion.LookRotation(objetivo - cam.position, Vector3.up);
                m_Texto.transform.localScale = Vector3.one * (1f + 0.1f * Mathf.Sin(t * 12f));
                m_Flecha.enabled = false;
            }
        }

        void OcultarAvisos()
        {
            if (m_Texto) m_Texto.gameObject.SetActive(false);
            if (m_Flecha) m_Flecha.enabled = false;
        }

        IEnumerator Fogonazo(float fuerza)
        {
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            float baseLuz = m_FaseActiva >= 3 ? 0.35f : 0.5f;
            AmbienteJefe.Fijar(baseLuz + fuerza, Color.white, 0f);
            yield return new WaitForSeconds(0.06f);
            AmbienteJefe.Fijar(0.1f, tinte, 0.35f);
            yield return new WaitForSeconds(0.05f);
            AmbienteJefe.Fijar(baseLuz, tinte, 0.35f);
        }

        /// <summary>¡Lo asustaste tú!: salta, grita, tiembla y se le puede enganchar un rato.</summary>
        IEnumerator ContraSusto()
        {
            m_Paso = Paso.Asustado;
            m_SustoLogrado = true;
            var cam = Camara;
            if (Musica) Musica.Asustado();
            if (m_Real.Voz) m_Real.Voz.Chillido(true);
            m_Real.Brillar(Color.white * 2f, 2f, 0.6f);
            Confeti(m_Real.transform.position, 50);
            if (Boocatcher.Activo) Boocatcher.Activo.AlVuelo();   // congelado y cámara lenta de premio
            Vector3 atras = cam ? (m_Real.transform.position - cam.position) : Vector3.forward;
            atras.y = 0f;
            m_Real.MoverA(Valido(m_Real.transform.position + atras.normalized * 0.7f + Vector3.up * 0.15f), false);
            m_Real.Intocable = false;
            m_TAturdido = Perfil.asustadoSegundos;
            m_Real.Aturdido = true;
            Vector3 donde = m_Real.Ancla;
            for (float t = 0f; t < Perfil.asustadoSegundos; t += Time.deltaTime)
            {
                m_Real.MoverA(donde + Random.insideUnitSphere * 0.02f, false);   // tiembla de miedo
                yield return null;
            }
            if (Musica) Musica.Pedorreta();
            Confeti(m_Real.transform.position, 12);
            Esconderse();
            m_Paso = Paso.Escondido;
        }

        // ---------------------------------------------------------------- enganchado y estallido

        IEnumerator Enganchado()
        {
            m_Paso = Paso.Enganchado;
            m_Real.Intocable = false;
            m_Real.Oculto = false;
            if (m_Sombra) m_Sombra.enabled = false;
            OcultarAvisos();
            while (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado)
            {
                // tras unos tirones se escapa por un portal (salvo en el remate)
                if (!m_Real.EnRemate && m_Real.EnCalma && m_Real.TironesDesdeEnganche >= Perfil.tironesPorRonda)
                {
                    m_Real.SoltarCuerda();
                    break;
                }
                yield return null;
            }
            // ¡pop! y a otro portal
            CerrarPortal(m_PortalSusto);
            var escape = AbrirPortal(m_Real.transform.position, 0.3f);
            escape.brillo = 1f;
            if (m_Real.Voz) m_Real.Voz.Risa();
            if (Musica) Musica.Pedorreta();
            yield return new WaitForSeconds(0.25f);
            Esconderse();
            CerrarPortal(escape);
            m_Director = StartCoroutine(Bromas(false));
        }

        IEnumerator Estallido()
        {
            m_Paso = Paso.Estallido;
            if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) m_Real.SoltarCuerda();
            if (m_Sombra) m_Sombra.enabled = false;
            OcultarAvisos();
            m_FaseActiva++;
            m_Real.SueloResistencia = UmbralFase(m_FaseActiva);
            m_TAturdido = 0f;
            m_Real.Aturdido = false;
            m_Real.Intocable = true;
            m_Real.Oculto = false;
            CerrarTodos();
            if (Musica) { Musica.Confeti(); Musica.Boo(); }
            if (m_Real.Voz) m_Real.Voz.Risa();
            m_Real.Brillar(Color.white * 2f, 2f, 0.6f);
            Confeti(m_Real.transform.position, 120);
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            AmbienteJefe.Fijar(1.6f, Color.white, 0f);
            yield return new WaitForSeconds(0.08f);
            AmbienteJefe.Fijar(m_FaseActiva >= 3 ? 0.35f : 0.5f, tinte, 0.35f);

            // portal gigante delante: se ríe y se tira dentro
            Vector3 centro = Valido(PosAlrededor(0f, 2.4f, 0.15f));
            var grande = AbrirPortal(centro, 0.65f);
            grande.brillo = 1f;
            m_Real.MoverA(Vector3.Lerp(centro, Camara ? Camara.position : centro, 0.3f), false);
            yield return new WaitForSeconds(1.1f);
            if (m_Real.Voz) m_Real.Voz.Risa();
            if (Musica && m_FaseActiva == 2) Musica.Pedorreta();   // "ahora te voy a asustar yo"
            yield return new WaitForSeconds(m_FaseActiva == 2 ? 0.6f : 0f);
            m_Real.MoverA(centro, false);
            yield return new WaitForSeconds(0.35f);
            Confeti(centro, 30);
            Esconderse();
            CerrarPortal(grande);
            yield return new WaitForSeconds(0.5f);
            m_Director = StartCoroutine(Bromas(false));
        }

        // ================================================================ efectos

        LineRenderer Linea(string nombre, int puntos)
        {
            var lr = new GameObject(nombre).AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = puntos;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = IndicadoresFantasma.MaterialBrilloNeutro;
            lr.enabled = false;
            return lr;
        }

        void CrearEfectos()
        {
            m_Sombra = Linea("SombraBoobert", m_PtsSombra.Length);
            m_Sombra.loop = true;
            m_Sombra.alignment = LineAlignment.TransformZ;
            m_Sombra.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var gc = new GameObject("ConfetiBoobert");
            m_Confeti = gc.AddComponent<ParticleSystem>();
            m_Confeti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = m_Confeti.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.35f;
            main.maxParticles = 600;
            var em = m_Confeti.emission;
            em.enabled = false;
            var forma = m_Confeti.shape;
            forma.enabled = false;
            var rot = m_Confeti.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = gc.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = IndicadoresFantasma.MaterialBrilloNeutro;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Confeti.Play();
        }

        void Confeti(Vector3 donde, int cuantos)
        {
            if (m_Confeti == null) return;
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < cuantos; i++)
            {
                ep.position = donde + Random.insideUnitSphere * 0.12f;
                ep.velocity = Random.insideUnitSphere.normalized * Random.Range(0.8f, 2.8f) + Vector3.up * 1.2f;
                ep.startColor = k_ColoresConfeti[Random.Range(0, k_ColoresConfeti.Length)];
                m_Confeti.Emit(ep, 1);
            }
        }

        /// <summary>Estrellitas girando sobre la cabeza mientras está asustado.</summary>
        void Estrellitas(float dt)
        {
            m_TEstrellas -= dt;
            if (m_TEstrellas > 0f || m_Confeti == null || m_Real.Oculto) return;
            m_TEstrellas = 0.05f;
            Vector3 cabeza = m_Real.transform.position + Vector3.up * Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f);
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false, startLifetime = 0.35f };
            for (int i = 0; i < 3; i++)
            {
                float a = Time.time * 5f + i * Mathf.PI * 2f / 3f;
                ep.position = cabeza + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.18f;
                ep.velocity = Vector3.up * 0.3f;
                ep.startColor = k_ColoresConfeti[2];
                m_Confeti.Emit(ep, 1);
            }
        }

        /// <summary>Sombra azul en el suelo que se acerca (dónde está antes del ¡BOO!).</summary>
        void PintarSombra(Vector3 c, float k)
        {
            if (m_Sombra == null) return;
            float t = Time.time;
            float r = Mathf.Lerp(0.18f, 0.32f, k) * (1f + 0.08f * Mathf.Sin(t * Mathf.Lerp(5f, 16f, k)));
            for (int i = 0; i < m_PtsSombra.Length; i++)
            {
                float a = i * Mathf.PI * 2f / m_PtsSombra.Length;
                m_PtsSombra[i] = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            }
            m_Sombra.SetPositions(m_PtsSombra);
            float b = 1.2f + 1.2f * k;
            m_Sombra.startColor = m_Sombra.endColor = new Color(k_Azul.r * b, k_Azul.g * b, k_Azul.b * b, 0.4f + 0.6f * k);
            m_Sombra.widthMultiplier = Mathf.Lerp(0.03f, 0.06f, k);
            m_Sombra.enabled = true;
        }

        /// <summary>Altura del suelo bajo un punto (ignora al jugador). Si no encuentra, 1,6 m por debajo.</summary>
        float Suelo(Vector3 desde)
        {
            int n = Physics.RaycastNonAlloc(desde + Vector3.up * 0.1f, Vector3.down, m_Golpes, 3.5f, ~0, QueryTriggerInteraction.Ignore);
            float mejor = float.MaxValue, y = desde.y - 1.6f;
            for (int i = 0; i < n; i++)
            {
                var h = m_Golpes[i];
                if (h.collider == null || h.collider is CharacterController || h.collider.attachedRigidbody != null) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (desde.y - h.point.y < 0.8f) continue;
                if (h.distance < mejor) { mejor = h.distance; y = h.point.y; }
            }
            return y;
        }
    }
}
