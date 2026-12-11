using System.Collections;
using TMPro;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Boozy, "el rayo". El corazón de la pelea es su ESCUDO DE 3 ANILLOS eléctricos: mientras le quede alguno no se
    /// le puede enganchar (aspirarle da calambre). Cada fase es una forma distinta de rompérselos:
    ///  1) TORERO: embestida telegrafiada (diana bajo tus pies). La esquivas → se estampa y revientan los anillos.
    ///     O lo atrapas en pleno vuelo (cámara lenta).
    ///  2) PARARRAYOS: te lanza bolas eléctricas; cada una que aspiras le arranca un anillo que vuela a tu arma.
    ///     Sin anillos huye; si lo enganchas con el arma cargada: DESCARGA.
    ///  3) TORMENTA: las dos cosas mezcladas y más rápido, y al final el remate.
    /// Sin anillos tienes una ventana corta; si no lo enganchas se regeneran (y te roba la carga).
    /// El daño nunca baja del umbral de la fase: al llegar, ESTALLIDO → se suelta y empieza la fase siguiente.
    /// La añade <see cref="FantasmaCapturable"/> a Boozy (perfil con truco Zigzag).
    /// </summary>
    public class PeleaBoozy : PeleaJefe
    {
        enum Paso { Entrada, Intro, Libre, Enganchado, Colocandose, Cargando, Volando, Estampado, Flotando }

        static readonly Color k_Amarillo = new Color(1f, 0.9f, 0.25f);
        static readonly Color k_Rayo = new Color(1f, 0.95f, 0.45f);
        static readonly Color k_Peligro = new Color(1f, 0.35f, 0.1f);
        const int k_PuntosRayo = 16;
        const int k_PuntosDiana = 40;
        const int k_MaxAnillos = 3;
        const int k_PuntosEscudo = 28;
        protected override Color ColorJefe => k_Amarillo;
        protected override SonidoJefe.Estilo EstiloMusica => SonidoJefe.Estilo.Electro;

        Paso m_Paso = Paso.Entrada;
        int m_FaseActiva = 1, m_FaseRonda = 1, m_Pitidos, m_Bolas;
        float m_T, m_TSalto, m_TLibre, m_TAturdido, m_TChispas, m_TPulso, m_DurCarga, m_TAtaque, m_TQuiebro;
        float m_AngFlota;
        Vector3 m_Origen, m_Destino, m_Dir, m_CentroDiana, m_FrenteFlota = Vector3.forward;
        bool m_HaDado, m_Rozado, m_EstabaAtrapado;
        float m_SueloY;

        // escudo
        int m_Anillos = k_MaxAnillos;
        readonly float[] m_VisAnillo = new float[k_MaxAnillos];
        readonly LineRenderer[] m_Escudo = new LineRenderer[k_MaxAnillos];
        readonly Vector3[] m_PtsEscudo = new Vector3[k_PuntosEscudo];
        float m_TVentana, m_TDentadoEscudo;
        bool m_Regenerando;
        LineRenderer m_Rebote;
        readonly Vector3[] m_PtsRebote = new Vector3[10];
        float m_TChispazo, m_TEstrellas, m_Rociar = 1f, m_TReponer;
        readonly ProyectilFantasma[] m_Orbita = new ProyectilFantasma[k_MaxAnillos];
        ProyectilFantasma m_BolaEnVuelo;
        const float k_RadioFlota = 3.3f;

        LineRenderer m_Rayo, m_Diana, m_CruzA, m_CruzB;
        readonly Vector3[] m_PtsRayo = new Vector3[k_PuntosRayo];
        readonly Vector3[] m_PtsDiana = new Vector3[k_PuntosDiana];
        float m_TDentado;
        ParticleSystem m_Chispas;
        TrailRenderer m_Estela;
        readonly RaycastHit[] m_Golpes = new RaycastHit[8];

        int CargasNecesarias => Mathf.Max(1, Perfil.cargasParaDescarga);

        protected override bool AtaqueEntrada() => true;

        protected override void OnDestroy()
        {
            foreach (var lr in new[] { m_Rayo, m_Diana, m_CruzA, m_CruzB }) if (lr) Destroy(lr.gameObject);
            foreach (var lr in m_Escudo) if (lr) Destroy(lr.gameObject);
            if (m_Rebote) Destroy(m_Rebote.gameObject);
            if (m_Pista) Destroy(m_Pista.gameObject);
            QuitarOrbita();
            if (m_Chispas) Destroy(m_Chispas.gameObject);
            if (Boocatcher.Activo) Boocatcher.Activo.GastarRayoSinEfecto();
            base.OnDestroy();
        }

        // ================================================================ entrada: cae un rayo

        protected override IEnumerator Entrada()
        {
            yield return null;
            CrearEfectos();
            AmbienteJefe.Guardar();
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            AmbienteJefe.Fijar(0.12f, tinte, 0.3f);
            if (Musica) Musica.Trueno();
            yield return new WaitForSeconds(1.1f);

            Vector3 frente = FrenteHorizontal();
            Vector3 donde = PosAlrededor(0f, 2.2f, 0.05f, frente);
            Vector3 impacto = new Vector3(donde.x, Suelo(donde), donde.z);
            StartCoroutine(RayoDelCielo(impacto));
            AmbienteJefe.Fijar(2.2f, Color.white, 0f);
            if (Musica) Musica.Choque();
            yield return new WaitForSeconds(0.07f);
            AmbienteJefe.Fijar(0.1f, tinte, 0.3f);
            yield return new WaitForSeconds(0.06f);
            AmbienteJefe.Fijar(1.6f, Color.white, 0f);
            yield return new WaitForSeconds(0.05f);
            AmbienteJefe.Fijar(0.45f, tinte, 0.35f);

            m_Real.MoverA(donde, true);
            m_Real.Oculto = false;
            m_Real.Pop();
            Chispas(impacto + Vector3.up * 0.1f, 60);
            Chispas(donde, 30);
            m_Real.Brillar(Color.white * 1.8f, 1.6f, 0.5f);
            if (m_Real.Voz) m_Real.Voz.Risa();
            yield return new WaitForSeconds(0.6f);

            // dos vueltas rapidísimas a tu alrededor
            Estela(true);
            const float vuelta = 1.5f;
            int silbidos = 0;
            for (float t = 0f; t < vuelta; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / vuelta);
                m_Real.MoverA(PosAlrededor(720f * k, 1.7f, 0.1f * Mathf.Sin(k * Mathf.PI * 4f), frente), false);
                if (k > silbidos * 0.25f && silbidos < 4) { silbidos++; if (m_Real.Voz) m_Real.Voz.Silbido(); }
                yield return null;
            }
            Estela(false);
            m_EntradaHecha = true;
            EntradaTerminada();
        }

        IEnumerator RayoDelCielo(Vector3 impacto)
        {
            var lr = Linea("RayoDelCielo", 14);
            var pts = new Vector3[14];
            for (float t = 0f; t < 0.45f; t += Time.deltaTime)
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    float s = i / (float)(pts.Length - 1);
                    Vector3 p = Vector3.Lerp(impacto + Vector3.up * 3.2f, impacto, s);
                    if (i > 0 && i < pts.Length - 1) p += new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * 0.18f;
                    pts[i] = p;
                }
                lr.SetPositions(pts);
                float a = Random.value < 0.3f ? 0.3f : 1f;
                lr.startColor = new Color(2f, 2f, 1.6f, a);
                lr.endColor = new Color(k_Rayo.r * 2f, k_Rayo.g * 2f, k_Rayo.b * 2f, a);
                lr.widthMultiplier = Mathf.Lerp(0.09f, 0.02f, t / 0.45f);
                lr.enabled = true;
                yield return null;
            }
            Destroy(lr.gameObject);
        }

        protected override void EntradaTerminada() => IrALibre(0.4f);

        // ================================================================ ciclo

        void Update()
        {
            if (!m_EntradaHecha || m_Real == null) return;
            var estado = m_Real.EstadoActual;
            if (estado == FantasmaCapturable.Estado.Capturado || estado == FantasmaCapturable.Estado.Escapado)
            {
                if (Musica)
                {
                    if (estado == FantasmaCapturable.Estado.Capturado) Musica.Acierto();
                    Musica.modo = SonidoJefe.Modo.Silencio;
                }
                Limpiar();
                QuitarOrbita();
                if (m_Pista) m_Pista.gameObject.SetActive(false);
                OcultarInmune();
                enabled = false;
                return;
            }

            float dt = Time.deltaTime;
            int fase = m_FaseActiva;
            if (m_TAturdido > 0f) { m_TAturdido -= dt; m_Real.Aturdido = m_TAturdido > 0f; }
            m_TQuiebro -= dt;
            m_Real.NoAburrirse();
            ActualizarMusica();

            // tope de la fase: al llegar, estallido y fase siguiente (no se puede saltar ninguna)
            m_Real.SueloResistencia = UmbralFase(m_FaseActiva);
            if (m_Paso != Paso.Intro && m_FaseActiva < 3 && m_Real.Resistencia01 <= m_Real.SueloResistencia + 0.001f)
            {
                Estallido();
                return;
            }

            bool atrapado = estado == FantasmaCapturable.Estado.Atrapado;
            if (m_TAturdido > 0f && !atrapado) Estrellitas(dt);
            if (atrapado && !m_EstabaAtrapado && m_Paso != Paso.Volando) AlEngancharse();
            m_EstabaAtrapado = atrapado;

            // ventana sin anillos: si no lo enganchas a tiempo, se regeneran
            if (m_Anillos == 0 && !atrapado && m_Paso != Paso.Volando && !m_Real.EnRemate && m_TAturdido <= 0f)
            {
                m_TVentana += dt;
                if (m_TVentana > Perfil.ventanaDebil) Regenerar(true, false);
            }

            if (m_Real.EnRemate)
            {
                if (m_Paso != Paso.Libre && m_Paso != Paso.Enganchado) { Limpiar(); m_Paso = Paso.Libre; }
                if (m_Paso == Paso.Libre && atrapado) m_Paso = Paso.Enganchado;
                if (m_Paso == Paso.Enganchado && !atrapado) m_Paso = Paso.Libre;
                return;
            }

            switch (m_Paso)
            {
                case Paso.Libre:
                    if (atrapado) { m_Paso = Paso.Enganchado; m_FaseRonda = fase; Estela(false); break; }
                    Saltar(dt);
                    m_TLibre += dt;
                    if (m_TLibre > 4f && m_Anillos > 0) Colocarse(1f);
                    break;

                case Paso.Flotando:
                    if (atrapado) { m_Paso = Paso.Enganchado; m_FaseRonda = fase; Estela(false); break; }
                    Flotar(dt, fase);
                    break;

                case Paso.Enganchado:
                    if (!atrapado) { IrALibre(0.8f); Regenerar(false, false); break; }
                    // tras unos tirones se suelta (aunque esté mareado) y recupera los anillos
                    if (m_Real.EnCalma && m_Real.TironesDesdeEnganche >= Perfil.tironesPorRonda)
                    {
                        Soltarse();
                        if (fase <= 1) Colocarse(1f);
                        else IrALibre(0.5f);
                    }
                    break;

                case Paso.Colocandose:
                    m_T += dt;
                    m_Real.MoverA(m_Origen, false);
                    if (m_T > 0.9f || (m_Real.transform.position - m_Real.Ancla).sqrMagnitude < 0.02f) EmpezarCarga();
                    break;

                case Paso.Cargando:
                    Cargar(dt);
                    break;

                case Paso.Volando:
                    Volar(dt, fase);
                    break;

                case Paso.Estampado:
                    if (atrapado) { m_Paso = Paso.Enganchado; m_FaseRonda = fase; break; }
                    if (m_TAturdido <= 0f) IrALibre(0.3f);
                    break;
            }
        }

        void LateUpdate()
        {
            if (m_Real == null || !enabled) return;
            if (!m_EntradaHecha) { ComprobarInmune(null); return; }
            ActualizarEscudo(Time.deltaTime);
            ActualizarOrbita(Time.deltaTime);
            ActualizarPista(Time.deltaTime);
        }

        /// <summary>Suelto: en la fase 1 salta por la sala; desde la 2 flota delante (pararrayos).</summary>
        void IrALibre(float espera)
        {
            m_Paso = m_FaseActiva >= 2 ? Paso.Flotando : Paso.Libre;
            m_TSalto = espera;
            m_TLibre = 0f;
            m_TAtaque = Mathf.Max(m_TAtaque, 1.2f);
            m_FrenteFlota = FrenteHorizontal();
            m_AngFlota = 0f;
            Estela(false);
            OcultarAvisos();
        }

        void Soltarse()
        {
            m_Real.SoltarCuerda();
            m_TAturdido = 0f;
            m_Real.Aturdido = false;
            Regenerar(false, false);
        }

        // ================================================================ estallido: fase siguiente

        void Estallido()
        {
            Limpiar();
            if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) m_Real.SoltarCuerda();
            m_FaseActiva++;
            if (m_FaseActiva == 2) m_TPistaIntro = 5f;
            m_Real.SueloResistencia = UmbralFase(m_FaseActiva);
            m_TAturdido = 0f;
            m_Real.Aturdido = false;
            m_Anillos = k_MaxAnillos;
            m_Regenerando = false;
            m_TVentana = 0f;
            m_Bolas = 0;
            if (Boocatcher.Activo) Boocatcher.Activo.GastarRayoSinEfecto();
            m_Real.Brillar(Color.white * 2f, 2f, 0.6f);
            if (m_Real.Voz) m_Real.Voz.Risa();
            if (Musica) { Musica.Choque(); Musica.Trueno(); }
            Chispas(m_Real.transform.position, 70);
            StartCoroutine(Fogonazo(1.6f));
            m_Paso = Paso.Intro;
            StartCoroutine(IntroFase(m_FaseActiva));
        }

        IEnumerator IntroFase(int fase)
        {
            // vuela delante de ti
            Estela(true);
            Vector3 frente = FrenteHorizontal();
            m_Real.MoverA(PosAlrededor(0f, k_RadioFlota, 0.15f, frente), false);
            yield return new WaitForSeconds(0.9f);
            Estela(false);
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            if (fase == 3)
            {
                // tormenta: más oscuro
                AmbienteJefe.Fijar(0.3f, tinte, 0.4f);
                yield return new WaitForSeconds(0.6f);
            }
            else if (fase == 2)
            {
                // enseña la regla: una bola lenta y fácil de aspirar
                for (float t = 0f; t < 3f && !ALaVista(m_Real.transform.position); t += Time.deltaTime) yield return null;
                yield return null;
                if (LanzarBola(2.4f)) m_Bolas++;
            }
            m_TAtaque = 3f;
            m_FrenteFlota = FrenteHorizontal();
            m_AngFlota = 0f;
            m_Paso = Paso.Flotando;
        }

        // ================================================================ escudo de anillos

        bool Vulnerable =>
            m_Anillos == 0 || m_Paso == Paso.Volando || m_Paso == Paso.Enganchado || m_Real.EnRemate
            || m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado;

        void ActualizarEscudo(float dt)
        {
            bool vulnerable = Vulnerable && m_Paso != Paso.Intro;
            m_Real.Intocable = !vulnerable;
            var arma = Boocatcher.Activo;

            // con escudo, tu rayo verde sale pero rebota en los anillos (salvo que estés aspirando una bola o una chispa)
            bool rebota = !vulnerable && arma != null && arma.EnCono(m_Real.transform.position, 0.2f) && !HayAtaqueEnCono(arma);
            PintarRebote(rebota ? arma : null, dt);

            bool volando = m_Paso == Paso.Volando;
            for (int i = 0; i < k_MaxAnillos; i++)
            {
                float objetivo = i < m_Anillos && !volando && !m_Real.EnRemate ? 1f : 0f;
                m_VisAnillo[i] = Mathf.MoveTowards(m_VisAnillo[i], objetivo, dt * (objetivo > 0f ? 5f : 8f));
            }
            bool rojo = m_Anillos == 0 && arma != null && arma.RayoLleno(CargasNecesarias) && arma.EnCono(m_Real.transform.position, 0.3f, 15f);
            PintarEscudo(rojo);
        }

        /// <summary>Tu rayo verde choca contra el escudo: chispas en el impacto, vibración suave y chisporroteo.</summary>
        void PintarRebote(Boocatcher arma, float dt)
        {
            if (m_Rebote == null) return;
            if (arma == null) { m_Rebote.enabled = false; return; }
            Vector3 a = arma.PosicionBoquilla;
            Vector3 c = m_Real.transform.position;
            float radio = Mathf.Max(0.25f, m_Real.transform.lossyScale.y * 0.6f);
            Vector3 golpe = c + (a - c).normalized * radio;
            for (int i = 0; i < m_PtsRebote.Length; i++)
            {
                float s = i / (float)(m_PtsRebote.Length - 1);
                m_PtsRebote[i] = Vector3.Lerp(a, golpe, s) + (i > 0 && i < m_PtsRebote.Length - 1 ? Random.insideUnitSphere * 0.03f * s : Vector3.zero);
            }
            m_Rebote.SetPositions(m_PtsRebote);
            float al = Random.value < 0.2f ? 0.4f : 0.9f;
            m_Rebote.startColor = new Color(0.5f, 1.6f, 0.7f, al);
            m_Rebote.endColor = new Color(0.8f, 2f, 0.9f, al);
            m_Rebote.widthMultiplier = 0.02f;
            m_Rebote.enabled = true;
            if (Random.value < 0.5f) Chispas(golpe, 2);
            arma.Temblor(0.25f);
            m_TChispazo -= dt;
            if (m_TChispazo <= 0f)
            {
                m_TChispazo = 0.3f;
                if (m_Real.Voz) m_Real.Voz.Pitido(0.03f);
                m_Real.Brillar(k_Amarillo * 1.4f, 1.2f, 0.15f);
            }
        }

        /// <summary>Estrellitas eléctricas girando sobre la cabeza mientras está mareado.</summary>
        void Estrellitas(float dt)
        {
            m_TEstrellas -= dt;
            if (m_TEstrellas > 0f || m_Chispas == null) return;
            m_TEstrellas = 0.05f;
            Vector3 cabeza = m_Real.transform.position + Vector3.up * Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f);
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false, startLifetime = 0.35f };
            for (int i = 0; i < 3; i++)
            {
                float a = Time.time * 5f + i * Mathf.PI * 2f / 3f;
                ep.position = cabeza + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.18f;
                ep.velocity = Vector3.up * 0.35f;
                m_Chispas.Emit(ep, 1);
            }
        }

        // ================================================================ pistas: qué hacer ahora

        TextMeshPro m_Pista;
        int m_Atrapadas;
        float m_TPistaIntro;

        /// <summary>
        /// Texto amarillo que dice qué hacer en las fases de orbes: "¡ATRAPA SUS ORBES!" al empezar, "¡ATRÁPALO!" sobre
        /// el orbe (las primeras veces), "¡ATRAPA LOS ORBES!" si le apuntas a él con escudo y "¡ENGÁNCHALO!" sin anillos.
        /// </summary>
        void ActualizarPista(float dt)
        {
            if (m_TPistaIntro > 0f) m_TPistaIntro -= dt;
            // con el escudo puesto, si le apuntas: ¡INMUNE! y qué hay que hacer
            bool rebota = m_Rebote != null && m_Rebote.enabled;
            ComprobarInmune(m_FaseActiva >= 2 ? "¡ATRAPA LOS ORBES!" : "¡ESQUIVA SU EMBESTIDA!",
                            !rebota && m_Paso != Paso.Intro && m_Paso != Paso.Entrada);
            if (rebota) { if (m_Pista) m_Pista.gameObject.SetActive(false); return; }
            var cam = Camara;
            string texto = null;
            Vector3 donde = Vector3.zero;
            bool libre = m_Real.EstadoActual == FantasmaCapturable.Estado.Libre;
            Vector3 sobreEl = m_Real.transform.position + Vector3.up * (Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f) + 0.4f);
            if (cam != null && m_FaseActiva >= 2 && libre && !m_Real.EnRemate)
            {
                if (m_BolaEnVuelo != null && m_Atrapadas < 2)
                {
                    texto = "¡ATRÁPALO!";
                    donde = m_BolaEnVuelo.transform.position + Vector3.up * 0.18f;
                }
                else if (m_Anillos == 0) { texto = "¡ENGÁNCHALO!"; donde = sobreEl; }
                else if (m_TPistaIntro > 0f || m_Paso == Paso.Intro) { texto = "¡ATRAPA SUS ORBES!"; donde = sobreEl; }
            }
            if (texto == null) { if (m_Pista) m_Pista.gameObject.SetActive(false); return; }
            if (m_Pista == null) m_Pista = TextoFlotante.CrearTexto("PistaBoozy", null, 1.3f, k_Amarillo);
            m_Pista.gameObject.SetActive(true);
            m_Pista.text = texto;
            m_Pista.color = texto == "¡ENGÁNCHALO!" ? new Color(0.5f, 1f, 0.6f) : k_Amarillo;
            m_Pista.transform.position = donde;
            m_Pista.transform.rotation = Quaternion.LookRotation(donde - cam.position, Vector3.up);
            float dist = Vector3.Distance(donde, cam.position);
            m_Pista.transform.localScale = Vector3.one * Mathf.Clamp(dist * 0.45f, 0.5f, 1.6f) * (1f + 0.08f * Mathf.Sin(Time.time * 10f));
        }

        // ================================================================ bolas en órbita (fases 2 y 3)

        /// <summary>Una bola girando sobre él por cada anillo; la que lanza (o acaba de fallar) no cuenta.</summary>
        void ActualizarOrbita(float dt)
        {
            if (m_TReponer > 0f) m_TReponer -= dt;
            int fuera = (m_BolaEnVuelo != null ? 1 : 0) + (m_TReponer > 0f ? 1 : 0);
            int quiere = m_FaseActiva >= 2 && !m_Real.EnRemate && m_Paso != Paso.Volando ? Mathf.Max(0, m_Anillos - fuera) : 0;
            int hay = 0;
            for (int i = 0; i < m_Orbita.Length; i++) if (m_Orbita[i] != null) hay++;
            Vector3 centro = ProyectilFantasma.DentroDeSala(m_Real.transform.position + Vector3.up * (Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f) + 0.1f));
            for (int i = 0; i < m_Orbita.Length; i++)
            {
                if (m_Orbita[i] == null && hay < quiere)
                {
                    m_Orbita[i] = ProyectilFantasma.Orbitar(this, centro, k_Amarillo);
                    hay++;
                }
                else if (m_Orbita[i] != null && hay > quiere)
                {
                    Chispas(m_Orbita[i].transform.position, 10);
                    Destroy(m_Orbita[i].gameObject);
                    m_Orbita[i] = null;
                    hay--;
                }
            }
            for (int i = 0; i < m_Orbita.Length; i++)
            {
                if (m_Orbita[i] == null) continue;
                float a = Time.time * 2.2f + i * Mathf.PI * 2f / 3f;
                m_Orbita[i].Colocar(ProyectilFantasma.DentroDeSala(centro + new Vector3(Mathf.Cos(a), 0.05f * Mathf.Sin(a * 2f), Mathf.Sin(a)) * 0.28f, 0.1f));
            }
        }

        void QuitarOrbita()
        {
            for (int i = 0; i < m_Orbita.Length; i++)
                if (m_Orbita[i] != null) { Destroy(m_Orbita[i].gameObject); m_Orbita[i] = null; }
        }

        /// <summary>
        /// Lanza una de sus bolas: parpadea y pita sobre él y sale en curva por un lado hacia tu cabeza.
        /// Solo se puede aspirar en el aire y lejos de él: hay que girarse hacia ella.
        /// </summary>
        bool LanzarBola(float duracion)
        {
            if (Camara == null || m_BolaEnVuelo != null || ProyectilFantasma.EnVuelo > 0 || !ALaVista(m_Real.transform.position)) return false;
            for (int i = 0; i < m_Orbita.Length; i++)
            {
                if (m_Orbita[i] == null) continue;
                m_BolaEnVuelo = m_Orbita[i];
                m_Orbita[i] = null;
                StartCoroutine(AvisoYLanza(m_BolaEnVuelo, duracion));
                return true;
            }
            return false;
        }

        IEnumerator AvisoYLanza(ProyectilFantasma bola, float duracion)
        {
            if (m_Real.Voz) { m_Real.Voz.Pitido(0.6f); m_Real.Voz.Risa(); }
            const float aviso = 0.7f;
            for (float t = 0f; t < aviso; t += Time.deltaTime)
            {
                if (bola == null) yield break;
                bool cancela = m_Real.EstadoActual != FantasmaCapturable.Estado.Libre || m_TAturdido > 0f || m_Anillos == 0;
                if (cancela) { Destroy(bola.gameObject); m_BolaEnVuelo = null; yield break; }
                float k = t / aviso;
                Vector3 arriba = ProyectilFantasma.DentroDeSala(m_Real.transform.position + Vector3.up * (Mathf.Max(0.2f, m_Real.transform.lossyScale.y * 0.55f) + 0.1f + 0.12f * k));
                bola.Colocar(arriba + Random.insideUnitSphere * 0.01f * k);
                bola.Avisar(k);
                m_Real.CargandoAtaque = Mathf.Max(0.01f, k * 0.6f);
                yield return null;
            }
            m_Real.CargandoAtaque = 0f;
            if (bola == null) yield break;
            var cam = Camara;
            Vector3 haciaTi = cam ? cam.position - m_Real.transform.position : m_Real.transform.forward;
            haciaTi.y = 0f;
            Vector3 lado = Vector3.Cross(Vector3.up, haciaTi.normalized);
            m_Rociar = -m_Rociar;
            bola.LanzarCurva(lado * m_Rociar, duracion);
            if (m_Real.Voz) m_Real.Voz.Silbido();
            Chispas(bola.transform.position, 10);
        }

        public override void AtaqueFallado()
        {
            m_TReponer = 1f;   // la bola vuelve a su órbita en un momento
        }

        static bool HayAtaqueEnCono(Boocatcher arma)
        {
            foreach (var p in ProyectilFantasma.Activos)
                if (p != null && p.Absorbible && arma.EnCono(p.transform.position, 0.15f)) return true;
            return false;
        }

        /// <summary>Le quita 'n' anillos. haciaArma: el anillo vuela hasta tu boquilla y te carga de rayos.</summary>
        void RomperAnillos(int n, bool haciaArma)
        {
            var arma = Boocatcher.Activo;
            for (int i = 0; i < n && m_Anillos > 0; i++)
            {
                m_Anillos--;
                Chispas(m_Real.transform.position, 14);
                if (haciaArma && arma != null) StartCoroutine(AnilloVuela(arma));
            }
            if (m_Anillos == 0)
            {
                // ¡sin escudo!
                m_TVentana = 0f;
                m_Regenerando = false;
                Chispas(m_Real.transform.position, 30);
                if (Musica) Musica.Rebote();
                m_Real.Brillar(Color.white * 1.6f, 1.4f, 0.3f);
            }
        }

        IEnumerator AnilloVuela(Boocatcher arma)
        {
            var lr = Linea("AnilloRobado", k_PuntosEscudo);
            lr.loop = true;
            Vector3 desde = m_Real.transform.position;
            var pts = new Vector3[k_PuntosEscudo];
            const float dur = 0.35f;
            for (float t = 0f; t < dur && arma != null; t += Time.deltaTime)
            {
                float k = t / dur;
                Vector3 c = Vector3.Lerp(desde, arma.PosicionBoquilla, k * k);
                float r = Mathf.Lerp(0.3f, 0.05f, k);
                var cam = Camara;
                Vector3 der = cam ? cam.right : Vector3.right, arr = cam ? cam.up : Vector3.up;
                for (int i = 0; i < pts.Length; i++)
                {
                    float a = i * Mathf.PI * 2f / pts.Length;
                    pts[i] = c + (der * Mathf.Cos(a) + arr * Mathf.Sin(a)) * r * Random.Range(0.85f, 1.15f);
                }
                lr.SetPositions(pts);
                lr.startColor = lr.endColor = k_Rayo * 2f;
                lr.widthMultiplier = 0.02f;
                lr.enabled = true;
                yield return null;
            }
            Destroy(lr.gameObject);
            if (arma != null) arma.CargarRayo(CargasNecesarias);
        }

        /// <summary>Vuelve a ponerse los anillos. robaCarga: si tardaste, se lleva de vuelta tu carga de rayos.</summary>
        void Regenerar(bool robaCarga, bool deGolpe)
        {
            if (m_Anillos >= k_MaxAnillos || m_Regenerando) return;
            if (robaCarga && Boocatcher.Activo && Boocatcher.Activo.CargaRayo > 0)
            {
                Chispas(Boocatcher.Activo.PosicionBoquilla, 15);
                Boocatcher.Activo.GastarRayoSinEfecto();
            }
            m_TVentana = 0f;
            if (deGolpe) { m_Anillos = k_MaxAnillos; return; }
            StartCoroutine(RegenerarPocoAPoco());
        }

        IEnumerator RegenerarPocoAPoco()
        {
            m_Regenerando = true;
            if (m_Real.Voz) m_Real.Voz.Risa();
            while (m_Regenerando && m_Anillos < k_MaxAnillos && m_Real != null)
            {
                m_Anillos++;
                Chispas(m_Real.transform.position, 10);
                if (m_Real.Voz) m_Real.Voz.Pitido(0.07f);
                yield return new WaitForSeconds(0.35f);
            }
            m_Regenerando = false;
        }

        void PintarEscudo(bool rojo)
        {
            float t = Time.time;
            Vector3 c = m_Real.transform.position;
            float radioBase = Mathf.Max(0.25f, m_Real.transform.lossyScale.y * 0.6f);
            m_TDentadoEscudo -= Time.deltaTime;
            bool redentar = m_TDentadoEscudo <= 0f;
            if (redentar) m_TDentadoEscudo = 0.04f;
            for (int e = 0; e < k_MaxAnillos; e++)
            {
                var lr = m_Escudo[e];
                if (lr == null) continue;
                float vis = m_VisAnillo[e];
                lr.enabled = vis > 0.01f || (rojo && e == 0);
                if (!lr.enabled) continue;
                if (rojo && e == 0) vis = 1f;   // con el arma cargada: un anillo rojo que parpadea = ¡ahora!
                float radio = radioBase * Mathf.Lerp(0.3f, 1f, vis) * (rojo ? 1.15f : 1f);
                // tres planos (0°, 60°, 120°) inclinados que giran: un átomo eléctrico
                Quaternion q = Quaternion.AngleAxis(t * (80f + 25f * e) * (e % 2 == 0 ? 1f : -1f) + e * 60f, Vector3.up)
                               * Quaternion.AngleAxis(40f, Vector3.right);
                for (int i = 0; i < k_PuntosEscudo; i++)
                {
                    float a = i * Mathf.PI * 2f / k_PuntosEscudo;
                    float r = radio * (redentar ? Random.Range(0.9f, 1.1f) : 1f);
                    m_PtsEscudo[i] = c + q * new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                }
                lr.SetPositions(m_PtsEscudo);
                Color col = rojo ? (Mathf.Sin(t * 30f) > 0f ? k_Peligro * 2f : k_Amarillo) : k_Rayo * 1.7f;
                col.a = vis * (Random.value < 0.15f ? 0.35f : 0.9f);
                lr.startColor = lr.endColor = col;
                lr.widthMultiplier = 0.018f + 0.008f * Mathf.Sin(t * 25f + e);
            }
        }

        // ================================================================ descarga

        void AlEngancharse()
        {
            var arma = m_Real.Captor != null ? m_Real.Captor : Boocatcher.Activo;
            if (arma == null || !arma.RayoLleno(CargasNecesarias)) return;
            // le devuelves su propia electricidad
            arma.GastarRayo();
            m_Real.Danar(Perfil.danoDescarga);
            m_TAturdido = 3f;
            m_Real.Aturdido = true;
            m_Real.Brillar(Color.white * 2f, 2f, 0.6f);
            if (m_Real.Voz) m_Real.Voz.Quejido();
            if (Musica) { Musica.Choque(); Musica.Acierto(); }
            Chispas(m_Real.transform.position, 60);
            StartCoroutine(Fogonazo(1.4f));
            StartCoroutine(RayoPorLaCuerda(arma));
        }

        IEnumerator RayoPorLaCuerda(Boocatcher arma)
        {
            var lr = Linea("Descarga", 12);
            var pts = new Vector3[12];
            for (float t = 0f; t < 0.5f && m_Real != null && arma != null; t += Time.unscaledDeltaTime)
            {
                Vector3 a = arma.PosicionBoquilla, b = m_Real.transform.position;
                for (int i = 0; i < pts.Length; i++)
                {
                    float s = i / (float)(pts.Length - 1);
                    pts[i] = Vector3.Lerp(a, b, s) + (i > 0 && i < pts.Length - 1 ? Random.insideUnitSphere * 0.07f : Vector3.zero);
                }
                lr.SetPositions(pts);
                float al = Random.value < 0.3f ? 0.3f : 1f;
                lr.startColor = lr.endColor = new Color(k_Rayo.r * 2f, k_Rayo.g * 2f, k_Rayo.b * 2f, al);
                lr.widthMultiplier = 0.035f;
                lr.enabled = true;
                yield return null;
            }
            Destroy(lr.gameObject);
        }

        // ================================================================ fase 1 suelto: saltos

        void Saltar(float dt)
        {
            m_TSalto -= dt;
            Estela((m_Real.transform.position - m_Real.Ancla).sqrMagnitude > 0.04f);
            if (m_TSalto > 0f) return;
            m_TSalto = Random.Range(0.8f, 1.4f);
            m_Real.MoverA(PosAlrededor(Random.Range(-110f, 110f), Random.Range(1.5f, 2.6f), Random.Range(-0.15f, 0.3f)), false);
            if (m_Real.Voz) m_Real.Voz.Silbido();
            Chispas(m_Real.transform.position, 6);
        }

        // ================================================================ pararrayos (fases 2 y 3)

        void Flotar(float dt, int fase)
        {
            var arma = Boocatcher.Activo;
            bool cargandoBola = m_Real.CargandoAtaque > 0f;
            bool sinEscudo = m_Anillos == 0;
            m_FrenteFlota = Vector3.Slerp(m_FrenteFlota, FrenteHorizontal(), 1f - Mathf.Exp(-0.6f * dt));

            // sin escudo y con el arma cargada: te tiene miedo, esquiva de un quiebro
            if (sinEscudo && arma != null && m_TQuiebro <= 0f && !m_Real.Aturdido
                && arma.RayoLleno(CargasNecesarias) && arma.EnCono(m_Real.transform.position, 0.15f, 10f))
            {
                m_TQuiebro = 1.1f;
                float lado = Mathf.Abs(m_AngFlota) > 35f ? -Mathf.Sign(m_AngFlota) : (Random.value < 0.5f ? -1f : 1f);
                m_AngFlota = Mathf.Clamp(m_AngFlota + lado * 28f, -60f, 60f);
                if (m_Real.Voz) m_Real.Voz.Silbido();
                Chispas(m_Real.transform.position, 8);
                Estela(true);
            }
            else if (m_TQuiebro < 0.7f) Estela(false);

            if (!cargandoBola)
            {
                float t = Time.time;
                // sin escudo se mueve más (huye de lado a lado)
                float vaiven = sinEscudo ? 22f * Mathf.Sin(t * 2.2f) : 10f * Mathf.Sin(t * 0.8f);
                var destino = PosAlrededor(m_AngFlota + vaiven, k_RadioFlota, 0.15f + 0.12f * Mathf.Sin(t * 1.3f), m_FrenteFlota);
                m_Real.MoverA(destino, false);
            }

            // sin escudo no ataca: es tu momento
            if (sinEscudo) return;
            m_TAtaque -= dt;
            if (m_TAtaque <= 0f && ProyectilFantasma.EnVuelo == 0 && !m_Real.Aturdido)
            {
                if (fase >= 3 && m_Bolas >= 2)
                {
                    m_Bolas = 0;
                    Colocarse(Perfil.cargaEmbestidaFase3 / Mathf.Max(0.1f, Perfil.cargaEmbestida));
                    return;
                }
                if (LanzarBola(fase >= 3 ? 1.6f : 2f))
                {
                    m_Bolas++;
                    m_TAtaque = Valor(Perfil.cadaCuantoAtaca, fase - 1, 3f) * Random.Range(0.9f, 1.15f);
                }
            }
        }

        /// <summary>Aspiraste una bola (o una chispa suelta): le arrancas un anillo que vuela a tu arma.</summary>
        public override void AtaqueAbsorbido(FantasmaCapturable origen, bool enCarga)
        {
            m_Atrapadas++;
            if (m_Anillos > 0) RomperAnillos(1, true);
            else if (Boocatcher.Activo) Boocatcher.Activo.CargarRayo(CargasNecesarias);
        }

        public override void TeHanDado(Color color)
        {
            base.TeHanDado(color);
            m_TReponer = 1f;
            if (Musica) Musica.Chispazo();
            var cam = Camara;
            if (cam) Chispas(cam.position + cam.forward * 0.4f, 25);
        }

        // ================================================================ torero: embestida

        void Colocarse(float factorCarga)
        {
            m_Paso = Paso.Colocandose;
            m_T = 0f;
            m_DurCarga = Mathf.Max(0.8f, Perfil.cargaEmbestida * factorCarga);
            m_Origen = PosAlrededor(Random.Range(-35f, 35f), Random.Range(2.5f, 3f), Random.Range(0f, 0.2f));
            m_Real.MoverA(m_Origen, false);
            m_Origen = m_Real.Ancla;
            Estela(true);
            if (m_Real.Voz) m_Real.Voz.Silbido();
        }

        void EmpezarCarga()
        {
            m_Paso = Paso.Cargando;
            m_T = 0f;
            m_Pitidos = 0;
            m_TPulso = 0f;
            Estela(false);
            if (m_Real.Voz) { m_Real.Voz.Zumbido(m_DurCarga); m_Real.Voz.Grunido(); }
            var cam = Camara;
            if (cam) { m_CentroDiana = cam.position; m_SueloY = Suelo(cam.position); }
        }

        void Cargar(float dt)
        {
            var cam = Camara;
            if (cam == null) return;
            m_T += dt;
            float k = Mathf.Clamp01(m_T / m_DurCarga);
            bool fijo = k >= 0.85f;
            m_Real.CargandoAtaque = Mathf.Max(0.01f, k);
            if (!fijo)
            {
                m_Destino = cam.position + Vector3.down * 0.12f;
                m_CentroDiana = cam.position;
                m_SueloY = Mathf.Lerp(m_SueloY, Suelo(cam.position), 0.2f);
            }
            m_Real.MoverA(m_Origen + Random.insideUnitSphere * 0.012f * k, false);

            m_TPulso -= dt;
            if (m_TPulso <= 0f)
            {
                m_TPulso = Mathf.Lerp(0.4f, 0.07f, k);
                m_Real.Brillar(k_Amarillo * 1.6f, Mathf.Lerp(0.5f, 1.5f, k), m_TPulso * 0.9f);
            }
            m_TChispas -= dt;
            if (m_TChispas <= 0f) { m_TChispas = Mathf.Lerp(0.2f, 0.04f, k); Chispas(m_Real.transform.position, 2 + (int)(k * 4f)); }

            float[] marcas = { 0.6f, 0.75f, 0.9f };
            if (m_Pitidos < marcas.Length && k >= marcas[m_Pitidos])
            {
                m_Pitidos++;
                if (m_Real.Voz) m_Real.Voz.Pitido(0.09f);
            }

            PintarRayo(k);
            PintarDiana(k, fijo);
            if (Boocatcher.Activo) Boocatcher.Activo.Temblor(0.08f + 0.45f * k);   // el mando avisa: viene a por ti
            if (k >= 1f) Lanzar();
        }

        void Lanzar()
        {
            m_Real.CargandoAtaque = 0f;
            m_Dir = (m_Destino - m_Real.Ancla).normalized;
            m_Paso = Paso.Volando;   // en pleno vuelo caen los anillos: ¡se le puede atrapar!
            m_T = 0f;
            m_HaDado = false;
            m_Rozado = false;
            if (m_Rayo) m_Rayo.enabled = false;
            Estela(true);
            if (Musica) Musica.Rebote();
            if (m_Real.Voz) m_Real.Voz.Chillido(true);
            Chispas(m_Real.transform.position, 14);
        }

        void Volar(float dt, int fase)
        {
            if (m_Real.EstadoActual == FantasmaCapturable.Estado.Atrapado) { AtrapadoAlVuelo(); return; }
            var cam = Camara;
            m_T += dt;
            float vel = Valor(Perfil.velocidadEmbestida, fase - 1, 6f);
            Vector3 p = m_Real.Ancla;
            Vector3 paso = m_Dir * vel * dt;
            PintarDiana(1f, true);

            if (cam != null)
            {
                float d = Vector3.Distance(p, cam.position);
                if (!m_HaDado && d < 0.45f)
                {
                    m_HaDado = true;
                    Chispas(p, 20);
                    TeHanDado(k_Amarillo);
                }
                else if (!m_Rozado && !m_HaDado && d < 1.1f && Vector3.Dot(m_Dir, cam.position - p) < 0.2f)
                {
                    m_Rozado = true;   // pasó rozando: fiuuu junto a tu oreja
                    if (m_Real.Voz) m_Real.Voz.Silbido();
                    OcultarAvisos();
                }
            }

            if (Choca(p, paso, out Vector3 punto) || m_T > 3f)
            {
                OcultarAvisos();
                if (m_HaDado) { m_Real.MoverA(punto - m_Dir * 0.3f, true); IrALibre(0.6f); return; }
                Estampar(punto);
                return;
            }
            m_Real.MoverA(p + paso, true);
        }

        bool Choca(Vector3 p, Vector3 paso, out Vector3 punto)
        {
            punto = p + paso;
            float dist = paso.magnitude;
            if (dist < 1e-5f) return false;
            var cam = Camara;
            int n = Physics.SphereCastNonAlloc(p, 0.12f, paso / dist, m_Golpes, dist + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            float mejor = float.MaxValue;
            bool hay = false;
            for (int i = 0; i < n; i++)
            {
                var h = m_Golpes[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider is CharacterController || h.collider.attachedRigidbody != null) continue;
                if (h.distance <= 0f) continue;
                if (cam != null && Vector3.Distance(h.point, cam.position) < 0.7f) continue;
                if (h.distance < mejor) { mejor = h.distance; punto = h.point; hay = true; }
            }
            if (hay) return true;
            // límite de la sala: MoverA lo recorta; si no llega a donde iba, ha chocado
            Vector3 antes = m_Real.Ancla;
            m_Real.MoverA(p + paso, false);
            Vector3 recortado = m_Real.Ancla;
            m_Real.MoverA(antes, false);
            if ((recortado - (p + paso)).sqrMagnitude > 0.0004f) { punto = recortado; return true; }
            return false;
        }

        /// <summary>Se estampa: ¡crash!, revientan los anillos y queda mareado: tu momento.</summary>
        void Estampar(Vector3 punto)
        {
            m_Paso = Paso.Estampado;
            Estela(false);
            m_Real.MoverA(punto - m_Dir * 0.3f, true);
            RomperAnillos(k_MaxAnillos, false);
            m_TAturdido = Perfil.aturdidoTrasChoque;   // mareado un buen rato (con estrellitas); luego cuenta la ventana
            m_Real.Aturdido = true;
            m_Real.Brillar(Color.white * 1.5f, 1.6f, 0.35f);
            if (m_Real.Voz) m_Real.Voz.Quejido();
            if (Musica) Musica.Choque();
            PeleaBooboo.Humo(punto, 0.8f, new Color(1f, 0.95f, 0.7f, 1f));
            Chispas(punto, 35);
            StartCoroutine(Fogonazo(1.1f));
            // fase 3: suelta chispas que puedes aspirar para cargarte
            if (m_FaseActiva >= 3)
            {
                var cam = Camara;
                Vector3 haciaTi = cam ? (cam.position - punto).normalized : -m_Dir;
                for (int i = 0; i < 2; i++)
                {
                    Vector3 lado = Vector3.Cross(Vector3.up, haciaTi) * (i == 0 ? -0.35f : 0.35f);
                    ProyectilFantasma.Flotar(this, punto + haciaTi * 0.6f + lado + Vector3.up * 0.1f, k_Amarillo, 4.5f);
                }
            }
        }

        void AtrapadoAlVuelo()
        {
            Limpiar();
            m_Paso = Paso.Enganchado;
            m_FaseRonda = m_FaseActiva;
            m_Anillos = 0;
            m_Regenerando = false;
            m_Real.MoverA(m_Real.transform.position, true);   // frena en seco
            m_Real.Danar(Perfil.danoAlVuelo);
            m_TAturdido = 2.5f;
            m_Real.Aturdido = true;
            m_Real.Brillar(Color.white * 2f, 2f, 0.5f);
            var arma = m_Real.Captor != null ? m_Real.Captor : Boocatcher.Activo;
            if (arma) arma.AlVuelo();
            if (Musica) Musica.Acierto();
            if (m_Real.Voz) m_Real.Voz.Quejido();
            Chispas(m_Real.transform.position, 45);
            StartCoroutine(Fogonazo(0.8f));
        }

        // ================================================================ música

        void ActualizarMusica()
        {
            if (!Musica) return;
            if (m_Real.EnRemate) { Musica.modo = SonidoJefe.Modo.Silencio; return; }
            float extra = m_FaseActiva >= 3 ? 0.12f : 0f;
            switch (m_Paso)
            {
                case Paso.Cargando:
                case Paso.Colocandose:
                case Paso.Intro:
                    Musica.modo = SonidoJefe.Modo.Suspense; Musica.intensidad = 0.9f; Musica.tempo = 1f + extra; break;
                case Paso.Volando:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 1f; Musica.tempo = 1.05f + extra; break;
                case Paso.Estampado:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = 0.45f; Musica.tempo = 0.9f; break;
                default:
                    Musica.modo = SonidoJefe.Modo.Vals; Musica.intensidad = m_FaseActiva >= 2 ? 0.85f : 0.6f; Musica.tempo = 1f + extra; break;
            }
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
            var mat = IndicadoresFantasma.MaterialBrilloNeutro;
            m_Rayo = Linea("RayoBoozy", k_PuntosRayo);
            m_Diana = Linea("DianaBoozy", k_PuntosDiana);
            m_Diana.loop = true;
            m_Diana.alignment = LineAlignment.TransformZ;
            m_Diana.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // tumbada en el suelo
            m_CruzA = Linea("DianaCruzA", 2);
            m_CruzB = Linea("DianaCruzB", 2);
            m_CruzA.alignment = m_CruzB.alignment = LineAlignment.TransformZ;
            m_CruzA.transform.rotation = m_CruzB.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            for (int e = 0; e < k_MaxAnillos; e++)
            {
                m_Escudo[e] = Linea("EscudoBoozy" + e, k_PuntosEscudo);
                m_Escudo[e].loop = true;
                m_VisAnillo[e] = 0f;
            }
            m_Rebote = Linea("ReboteEscudo", m_PtsRebote.Length);
            m_Rebote.sharedMaterial = IndicadoresFantasma.MaterialBrillo;   // el verde de tu rayo

            var gc = new GameObject("ChispasBoozy");
            m_Chispas = gc.AddComponent<ParticleSystem>();
            m_Chispas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = m_Chispas.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.04f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.5f, 1.5f, 1f, 1f), new Color(1.5f, 1.2f, 0.3f, 1f));
            main.gravityModifier = 0.8f;
            main.maxParticles = 400;
            var em = m_Chispas.emission;
            em.enabled = false;
            var forma = m_Chispas.shape;
            forma.enabled = false;
            var r = gc.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Chispas.Play();

            m_Estela = m_Real.gameObject.GetComponent<TrailRenderer>();
            if (m_Estela == null) m_Estela = m_Real.gameObject.AddComponent<TrailRenderer>();
            m_Estela.time = 0.28f;
            m_Estela.minVertexDistance = 0.02f;
            m_Estela.widthCurve = AnimationCurve.Linear(0f, m_Real.transform.lossyScale.y * 0.4f, 1f, 0f);
            m_Estela.sharedMaterial = mat;
            m_Estela.startColor = new Color(k_Amarillo.r * 1.4f, k_Amarillo.g * 1.4f, k_Amarillo.b * 1.4f, 0.75f);
            m_Estela.endColor = new Color(k_Amarillo.r, k_Amarillo.g, k_Amarillo.b, 0f);
            m_Estela.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Estela.emitting = false;
        }

        void Estela(bool on)
        {
            if (m_Estela) m_Estela.emitting = on && m_Estela.sharedMaterial != null;
        }

        void Chispas(Vector3 donde, int cuantas)
        {
            if (m_Chispas == null) return;
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < cuantas; i++)
            {
                ep.position = donde + Random.insideUnitSphere * 0.15f;
                ep.velocity = Random.insideUnitSphere.normalized * Random.Range(1f, 3.5f) + Vector3.up * 0.8f;
                m_Chispas.Emit(ep, 1);
            }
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
                if (desde.y - h.point.y < 0.8f) continue;   // algo a la altura del cuerpo (mesa, tus manos)
                if (h.distance < mejor) { mejor = h.distance; y = h.point.y; }
            }
            return y;
        }

        /// <summary>Diana en el suelo bajo tus pies: se cierra con la carga; fija y roja = ¡sal de ahí!</summary>
        void PintarDiana(float k, bool fijo)
        {
            if (m_Diana == null) return;
            float t = Time.time;
            Vector3 c = new Vector3(m_CentroDiana.x, m_SueloY + 0.02f, m_CentroDiana.z);
            float radio = Mathf.Lerp(0.9f, 0.45f, k) * (1f + 0.06f * Mathf.Sin(t * Mathf.Lerp(6f, 18f, k)));
            for (int i = 0; i < k_PuntosDiana; i++)
            {
                float a = i * Mathf.PI * 2f / k_PuntosDiana;
                m_PtsDiana[i] = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radio;
            }
            m_Diana.SetPositions(m_PtsDiana);
            m_CruzA.SetPosition(0, c + Vector3.left * radio * 0.6f); m_CruzA.SetPosition(1, c + Vector3.right * radio * 0.6f);
            m_CruzB.SetPosition(0, c + Vector3.back * radio * 0.6f); m_CruzB.SetPosition(1, c + Vector3.forward * radio * 0.6f);
            Color col = fijo ? (Mathf.Sin(t * 40f) > 0f ? k_Peligro * 2f : k_Peligro) : k_Amarillo * 1.6f;
            col.a = fijo ? 1f : 0.45f + 0.5f * k;
            foreach (var lr in new[] { m_Diana, m_CruzA, m_CruzB })
            {
                lr.startColor = lr.endColor = col;
                lr.widthMultiplier = fijo ? 0.05f : Mathf.Lerp(0.02f, 0.04f, k);
                lr.enabled = true;
            }
        }

        void PintarRayo(float k)
        {
            if (m_Rayo == null) return;
            Vector3 desde = m_Real.transform.position;
            Vector3 d = m_Destino - desde;
            float largo = d.magnitude;
            if (largo < 0.5f) { m_Rayo.enabled = false; return; }
            Vector3 dir = d / largo;
            Vector3 hacia = desde + dir * Mathf.Max(0.3f, largo - 0.4f);

            m_TDentado -= Time.deltaTime;
            bool fijo = k >= 0.85f;
            if (m_TDentado <= 0f || fijo)
            {
                m_TDentado = 0.05f;
                Vector3 lado = Vector3.Cross(dir, Vector3.up);
                if (lado.sqrMagnitude < 0.001f) lado = Vector3.right;
                lado.Normalize();
                Vector3 arriba = Vector3.Cross(lado, dir);
                float amp = fijo ? 0.015f : 0.07f * (1f - 0.5f * k);
                for (int i = 0; i < k_PuntosRayo; i++)
                {
                    float s = i / (float)(k_PuntosRayo - 1);
                    Vector3 p = Vector3.Lerp(desde, hacia, s);
                    if (i > 0 && i < k_PuntosRayo - 1) p += (lado * Random.Range(-1f, 1f) + arriba * Random.Range(-1f, 1f)) * amp;
                    m_PtsRayo[i] = p;
                }
                m_Rayo.SetPositions(m_PtsRayo);
            }
            float a = fijo ? (Mathf.Sin(Time.time * 50f) > 0f ? 1f : 0.55f) : (Random.value < 0.25f ? 0.15f : 0.35f + 0.5f * k);
            Color c = fijo ? k_Peligro * 1.8f : k_Rayo * 1.6f;
            m_Rayo.startColor = new Color(c.r, c.g, c.b, a);
            m_Rayo.endColor = new Color(c.r, c.g, c.b, a * 0.6f);
            m_Rayo.widthMultiplier = Mathf.Lerp(0.012f, fijo ? 0.05f : 0.035f, k);
            m_Rayo.enabled = true;
        }

        void OcultarAvisos()
        {
            foreach (var lr in new[] { m_Rayo, m_Diana, m_CruzA, m_CruzB }) if (lr) lr.enabled = false;
        }

        IEnumerator Fogonazo(float fuerza)
        {
            Color tinte = Color.Lerp(Color.white, ColorJefe, 0.6f);
            float baseLuz = m_FaseActiva >= 3 ? 0.3f : 0.45f;
            AmbienteJefe.Fijar(baseLuz + fuerza, tinte, 0.35f);
            yield return new WaitForSeconds(0.06f);
            AmbienteJefe.Fijar(0.12f, tinte, 0.35f);
            yield return new WaitForSeconds(0.05f);
            AmbienteJefe.Fijar(baseLuz, tinte, 0.35f);
        }

        void Limpiar()
        {
            OcultarAvisos();
            Estela(false);
            if (m_Real != null)
            {
                m_Real.CargandoAtaque = 0f;
                if (m_Paso == Paso.Cargando && m_Real.Voz) m_Real.Voz.CortarZumbido();
            }
        }
    }
}
