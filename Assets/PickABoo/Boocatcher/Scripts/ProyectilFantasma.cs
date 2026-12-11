using System.Collections.Generic;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Ataque que lanza un jefe (bola de ectoplasma o beso en forma de corazón).
    /// Carga un momento brillando junto al fantasma y sale hacia tu cabeza.
    /// Puedes esquivarlo moviendo el cuerpo o ASPIRARLO con el Boocatcher (le quita vida al jefe).
    /// Si te da: mancha en la vista, golpe en la mano, se suelta la cuerda y el jefe se cura.
    /// </summary>
    public class ProyectilFantasma : MonoBehaviour
    {
        enum Paso { Carga, Vuelo, Absorbido, Flotando, Orbita }

        const float k_Vida = 4f;
        const float k_RadioGolpe = 0.28f;
        static Material s_Mat;

        PeleaJefe m_Jefe;
        Transform m_Origen;
        FantasmaCapturable m_OrigenF;
        float m_DurCarga = 3.5f, m_TPulso;
        bool m_SegundaCarga, m_AbsorbidoEnCarga;
        Color m_Color;
        float m_Velocidad, m_T;
        Vector3 m_Dir;
        Paso m_Paso;
        Transform m_Forma;
        TrailRenderer m_Estela;
        LineRenderer m_Anillo;              // temporizador alrededor de quien carga: se va cerrando
        const int k_PuntosAnillo = 49;
        static readonly Vector3[] s_PtsAnillo = new Vector3[k_PuntosAnillo];
        bool m_Pitido, m_Fundidos;
        readonly Transform[] m_Mini = new Transform[3];

        /// <summary>Ataques en el aire ahora mismo (los jefes lanzan de uno en uno).</summary>
        public static int EnVuelo { get; private set; }

        /// <summary>Todos los ataques que existen (para la mira del Boocatcher).</summary>
        public static readonly List<ProyectilFantasma> Activos = new List<ProyectilFantasma>();
        /// <summary>Se puede aspirar ahora (cargando o en vuelo; con soloEnVuelo, solo en el aire).</summary>
        public bool Absorbible => m_Paso != Paso.Absorbido && m_Paso != Paso.Orbita && !(soloEnVuelo && m_Paso == Paso.Carga);

        /// <summary>No se puede aspirar mientras el fantasma lo carga (Boozy): hay que interceptarlo en el aire.</summary>
        [System.NonSerialized] public bool soloEnVuelo;
        // bola en curva (Boozy): sale hacia un lado y cierra hacia tu cabeza; solo se aspira lejos del jefe
        bool m_Curva;
        Vector3 m_P0, m_P1, m_Lado;
        float m_DurCurva = 2f;
        const float k_AnguloLejosJefe = 20f;

        bool m_NoCuenta, m_Corazon;      // las chispas flotantes no cuentan como ataque en el aire
        float m_Vida = 4f;

        void OnEnable() { EnVuelo++; Activos.Add(this); }
        void OnDisable()
        {
            if (!m_NoCuenta) EnVuelo--;
            Activos.Remove(this);
            if (m_Anillo) Destroy(m_Anillo.gameObject);
            if (m_OrigenF != null) m_OrigenF.CargandoAtaque = 0f;
        }

        /// <summary>Lanza un ataque desde 'origen' (el fantasma que lo tira; puede ser una copia).</summary>
        public static ProyectilFantasma Lanzar(PeleaJefe jefe, Transform origen, Color color, bool corazon, float velocidad)
        {
            var go = new GameObject(corazon ? "Beso" : "Ectoplasma");
            go.transform.position = origen.position;
            var p = go.AddComponent<ProyectilFantasma>();
            p.m_Jefe = jefe;
            p.m_Origen = origen;
            p.m_Color = color;
            p.m_Velocidad = velocidad;
            p.m_OrigenF = origen.GetComponent<FantasmaCapturable>();
            if (jefe != null && jefe.Real != null && jefe.Real.perfil != null) p.m_DurCarga = Mathf.Max(0.3f, jefe.Real.perfil.cargaAtaque);
            p.m_Corazon = corazon;
            p.Construir(corazon);
            var voz = origen.GetComponent<SonidoFantasma>();
            if (voz) voz.Carga();
            return p;
        }

        Color ColorHumo => Color.Lerp(m_Color, Color.white, 0.55f);

        /// <summary>Bola que gira sobre el jefe (escudo visible de Boozy): no ataca ni se puede aspirar; él la mueve.</summary>
        public static ProyectilFantasma Orbitar(PeleaJefe jefe, Vector3 posicion, Color color)
        {
            var go = new GameObject("BolaOrbita");
            go.transform.position = posicion;
            var p = go.AddComponent<ProyectilFantasma>();
            EnVuelo--;   // no bloquea los ataques
            p.m_NoCuenta = true;
            p.m_Jefe = jefe;
            p.m_Color = color;
            p.Construir(false);
            p.m_Forma.localScale = Vector3.one * 0.5f;
            p.m_Paso = Paso.Orbita;
            if (p.m_Anillo) Destroy(p.m_Anillo.gameObject);
            return p;
        }

        public void Colocar(Vector3 posicion) => transform.position = posicion;

        static readonly RaycastHit[] s_Techo = new RaycastHit[8];

        /// <summary>
        /// Mete un punto dentro de la sala (los orbes no atraviesan el techo ni las paredes): límites de la sala de jefe
        /// si los hay; si no, por debajo del techo que haya sobre la cámara.
        /// </summary>
        public static Vector3 DentroDeSala(Vector3 p, float margen = 0.2f)
        {
            if (FantasmaCapturable.LimitesJefe is Bounds b)
            {
                p.x = Mathf.Clamp(p.x, b.min.x + margen, b.max.x - margen);
                p.z = Mathf.Clamp(p.z, b.min.z + margen, b.max.z - margen);
                p.y = Mathf.Clamp(p.y, b.min.y + margen, b.max.y - 0.25f);
                return p;
            }
            var cam = Camera.main ? Camera.main.transform : null;
            if (cam == null) return p;
            float techo = cam.position.y + 1.2f;
            int n = Physics.RaycastNonAlloc(cam.position, Vector3.up, s_Techo, 3f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = s_Techo[i];
                if (h.collider == null || h.collider is CharacterController || h.collider.attachedRigidbody != null) continue;
                techo = Mathf.Min(techo, h.point.y);
            }
            p.y = Mathf.Min(p.y, techo - 0.25f);
            return p;
        }

        /// <summary>Aviso antes de lanzarla (k 0-1): crece y parpadea.</summary>
        public void Avisar(float k)
        {
            if (m_Forma == null) return;
            float parpadeo = Mathf.Sin(Time.time * Mathf.Lerp(12f, 40f, k)) > 0f ? 1.25f : 0.85f;
            m_Forma.localScale = Vector3.one * Mathf.Lerp(0.5f, 1f, k) * parpadeo;
        }

        /// <summary>La suelta en curva: sale hacia 'lado' y cierra hacia tu cabeza en 'duracion' segundos.</summary>
        public void LanzarCurva(Vector3 lado, float duracion)
        {
            if (m_Paso != Paso.Orbita) return;
            m_NoCuenta = false;
            EnVuelo++;
            soloEnVuelo = true;
            m_Curva = true;
            m_Lado = lado.normalized;
            m_DurCurva = Mathf.Max(0.6f, duracion);
            m_P0 = DentroDeSala(transform.position);
            m_P1 = DentroDeSala(m_P0 + m_Lado * Random.Range(1.5f, 1.8f));   // curva plana, dentro de la sala
            m_Paso = Paso.Vuelo;
            m_T = 0f;
            m_Forma.localScale = Vector3.one;
            if (m_Estela) m_Estela.emitting = true;
        }

        /// <summary>
        /// Chispa suelta que flota quieta unos segundos: no ataca, solo se puede aspirar (Boozy la suelta al estamparse).
        /// </summary>
        public static ProyectilFantasma Flotar(PeleaJefe jefe, Vector3 posicion, Color color, float vida)
        {
            var go = new GameObject("ChispaSuelta");
            go.transform.position = posicion;
            var p = go.AddComponent<ProyectilFantasma>();
            EnVuelo--;   // no bloquea los ataques
            p.m_NoCuenta = true;
            p.m_Jefe = jefe;
            p.m_Color = color;
            p.m_Vida = vida;
            p.Construir(false);
            p.m_Forma.localScale = Vector3.zero;
            p.m_Paso = Paso.Flotando;
            if (p.m_Anillo) Destroy(p.m_Anillo.gameObject);
            return p;
        }

        bool LejosDelJefe(Boocatcher arma)
        {
            if (m_Jefe == null || m_Jefe.Real == null) return true;
            Vector3 b = arma.PosicionBoquilla;
            return Vector3.Angle(transform.position - b, m_Jefe.Real.transform.position - b) > k_AnguloLejosJefe;
        }

        void Construir(bool corazon)
        {
            m_Forma = new GameObject("Forma").transform;
            m_Forma.SetParent(transform, false);
            if (corazon)
            {
                Corazon(m_Forma);
                // corazoncitos que giran alrededor del fantasma mientras carga y se funden en el grande
                for (int i = 0; i < m_Mini.Length; i++)
                {
                    m_Mini[i] = new GameObject("Corazoncito" + i).transform;
                    m_Mini[i].SetParent(transform, false);
                    Corazon(m_Mini[i]);
                    m_Mini[i].localScale = Vector3.zero;
                }
            }
            else Pieza(m_Forma, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.14f, Quaternion.identity);
            m_Forma.localScale = Vector3.zero;

            m_Estela = gameObject.AddComponent<TrailRenderer>();
            m_Estela.time = 0.35f;
            m_Estela.minVertexDistance = 0.02f;
            m_Estela.widthCurve = AnimationCurve.Linear(0f, 0.09f, 1f, 0f);
            m_Estela.sharedMaterial = IndicadoresFantasma.MaterialBrilloNeutro != null ? IndicadoresFantasma.MaterialBrilloNeutro : Material();
            m_Estela.startColor = new Color(m_Color.r, m_Color.g, m_Color.b, 0.8f);
            m_Estela.endColor = new Color(m_Color.r, m_Color.g, m_Color.b, 0f);
            m_Estela.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Estela.emitting = false;

            var go = new GameObject("TemporizadorAtaque");
            m_Anillo = go.AddComponent<LineRenderer>();
            m_Anillo.useWorldSpace = true;
            m_Anillo.alignment = LineAlignment.View;
            m_Anillo.numCapVertices = 2;
            m_Anillo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Anillo.receiveShadows = false;
            m_Anillo.sharedMaterial = m_Estela.sharedMaterial;
            m_Anillo.widthMultiplier = 0.03f;
            m_Anillo.positionCount = 0;
        }

        /// <summary>Tres corazoncitos en órbita alrededor del fantasma que se cierran y se funden en el grande (80 %).</summary>
        void PintarCorazoncitos(float k, Transform cam)
        {
            if (m_Mini[0] == null) return;
            if (k >= 0.8f)
            {
                if (!m_Fundidos)
                {
                    m_Fundidos = true;
                    foreach (var m in m_Mini) if (m) m.gameObject.SetActive(false);
                    if (m_OrigenF) m_OrigenF.Brillar(m_Color * 2f, 1.6f, 0.25f);   // ¡fusión!
                    m_Forma.localScale *= 1.3f;
                }
                return;
            }
            float alto = m_Origen.lossyScale.y;
            float radio = Mathf.Lerp(Mathf.Max(0.3f, alto * 0.6f), 0.1f, Mathf.SmoothStep(0f, 1f, k / 0.8f));
            float giro = m_T * Mathf.Lerp(2.5f, 9f, k / 0.8f);
            float junta = Mathf.Clamp01((k - 0.62f) / 0.18f);          // al final vuelan al corazón grande
            for (int i = 0; i < m_Mini.Length; i++)
            {
                float a = giro + i * Mathf.PI * 2f / m_Mini.Length;
                Vector3 orbita = m_Origen.position + new Vector3(Mathf.Cos(a) * radio, 0.08f * Mathf.Sin(a * 2f) + alto * 0.1f, Mathf.Sin(a) * radio);
                m_Mini[i].position = Vector3.Lerp(orbita, transform.position, junta * junta);
                m_Mini[i].localScale = Vector3.one * Mathf.Min(1f, k / 0.12f) * 0.38f * (1f + 0.2f * Mathf.Sin(m_T * 12f + i));
                m_Mini[i].rotation = Quaternion.LookRotation(m_Mini[i].position - cam.position);
            }
        }

        /// <summary>Anillo alrededor del fantasma que carga: le queda (1-k) de vuelta. Parpadea al final.</summary>
        void PintarAnillo(float k, Transform cam)
        {
            if (m_Anillo == null) return;
            float resto = 1f - k;
            int n = Mathf.Max(2, Mathf.CeilToInt(resto * (k_PuntosAnillo - 1)) + 1);
            float radio = Mathf.Max(0.18f, m_Origen.lossyScale.y * 0.55f);
            Vector3 centro = m_Origen.position + (cam.position - m_Origen.position).normalized * 0.1f;
            Vector3 der = cam.right, arr = cam.up;
            for (int j = 0; j < n; j++)
            {
                // empieza arriba y se va comiendo en sentido horario
                float th = Mathf.PI * 0.5f - (j / (float)(k_PuntosAnillo - 1)) * Mathf.PI * 2f;
                if (j == n - 1) th = Mathf.PI * 0.5f - resto * Mathf.PI * 2f;
                s_PtsAnillo[j] = centro + (der * Mathf.Cos(th) + arr * Mathf.Sin(th)) * radio;
            }
            m_Anillo.positionCount = n;
            m_Anillo.SetPositions(s_PtsAnillo);
            float a = k > 0.8f ? (Mathf.Sin(m_T * 40f) > 0f ? 1f : 0.35f) : 0.55f + 0.35f * k;
            var c = new Color(m_Color.r, m_Color.g, m_Color.b, a);
            m_Anillo.startColor = c;
            m_Anillo.endColor = c;
            m_Anillo.widthMultiplier = Mathf.Lerp(0.02f, 0.04f, k);
        }

        /// <summary>Dos bolas arriba y una punta abajo (de frente se lee como un corazón).</summary>
        void Corazon(Transform padre)
        {
            Pieza(padre, PrimitiveType.Sphere, new Vector3(-0.045f, 0.02f, 0f), Vector3.one * 0.1f, Quaternion.identity);
            Pieza(padre, PrimitiveType.Sphere, new Vector3(0.045f, 0.02f, 0f), Vector3.one * 0.1f, Quaternion.identity);
            Pieza(padre, PrimitiveType.Cube, new Vector3(0f, -0.03f, 0f), new Vector3(0.095f, 0.095f, 0.06f), Quaternion.Euler(0f, 0f, 45f));
        }

        void Pieza(Transform padre, PrimitiveType tipo, Vector3 pos, Vector3 escala, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(tipo);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(padre, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = escala;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", m_Color * 1.3f);
            mpb.SetColor("_Color", m_Color * 1.3f);
            r.SetPropertyBlock(mpb);
        }

        static Material Material()
        {
            if (s_Mat != null) return s_Mat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            s_Mat = new Material(sh) { name = "AtaqueFantasma" };
            return s_Mat;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            m_T += dt;
            var cam = Camera.main ? Camera.main.transform : null;
            if (cam == null) { Destroy(gameObject); return; }
            var arma = Boocatcher.Activo;

            switch (m_Paso)
            {
                case Paso.Carga:
                {
                    // si a quien lo carga lo enganchas o desaparece, se deshace
                    if (m_OrigenF == null || m_OrigenF.EstadoActual != FantasmaCapturable.Estado.Libre || m_OrigenF.Oculto)
                    {
                        PeleaBooboo.Humo(transform.position, 0.3f, ColorHumo);
                        Destroy(gameObject);
                        return;
                    }
                    // tres tiempos: aparece pequeño y late lento (0-40 %), crece y el brillo acelera (40-80 %),
                    // tiembla fuerte con un pitido que sube (80-100 %). El fantasma se agacha cogiendo aire.
                    float k = Mathf.Clamp01(m_T / m_DurCarga);
                    m_OrigenF.CargandoAtaque = Mathf.Max(0.01f, k);
                    Vector3 haciaTi = (cam.position - m_Origen.position).normalized;
                    Vector3 temblor = k > 0.8f ? Random.insideUnitSphere * 0.018f * (k - 0.8f) / 0.2f : Vector3.zero;
                    transform.position = m_Origen.position + haciaTi * 0.32f + Vector3.up * 0.02f + temblor;
                    float tam = k < 0.4f ? Mathf.Lerp(0.15f, 0.35f, k / 0.4f) : k < 0.8f ? Mathf.Lerp(0.35f, 0.85f, (k - 0.4f) / 0.4f) : Mathf.Lerp(0.85f, 1.05f, (k - 0.8f) / 0.2f);
                    float ritmo = k < 0.4f ? 3f : k < 0.8f ? 7f : 15f;
                    float latido = 1f + (0.12f + 0.25f * k) * Mathf.Abs(Mathf.Sin(m_T * ritmo * Mathf.PI));
                    m_Forma.localScale = Vector3.one * tam * latido;
                    m_TPulso -= dt;
                    if (m_TPulso <= 0f)
                    {
                        m_TPulso = k < 0.4f ? 0.5f : k < 0.8f ? Mathf.Lerp(0.35f, 0.18f, (k - 0.4f) / 0.4f) : 0.08f;
                        m_OrigenF.Brillar(m_Color * 1.5f, Mathf.Lerp(0.5f, 1.4f, k), m_TPulso * 0.9f);
                    }
                    var voz = m_Origen.GetComponent<SonidoFantasma>();
                    if (!m_SegundaCarga && k > 0.45f) { m_SegundaCarga = true; if (voz) voz.Carga(); }
                    if (!m_Pitido && k > 0.8f) { m_Pitido = true; if (voz) voz.Pitido(m_DurCarga * 0.2f); }
                    PintarAnillo(k, cam);
                    PintarCorazoncitos(k, cam);
                    // ya se puede aspirar mientras carga (salvo los de Boozy: hay que interceptarlos en el aire)
                    if (!soloEnVuelo && arma != null && arma.EnCono(transform.position, 0.12f))
                    {
                        m_OrigenF.CargandoAtaque = 0f;
                        if (m_Anillo) m_Anillo.positionCount = 0;
                        foreach (var m in m_Mini) if (m) m.gameObject.SetActive(false);
                        m_AbsorbidoEnCarga = true;
                        m_Paso = Paso.Absorbido;
                        m_T = 0f;
                        break;
                    }
                    if (k >= 1f)
                    {
                        m_OrigenF.CargandoAtaque = 0f;   // ¡escupe!
                        if (m_Anillo) m_Anillo.positionCount = 0;
                        if (voz) voz.Escupir();
                        m_Paso = Paso.Vuelo;
                        m_T = 0f;
                        // apunta a la cabeza (un poco más abajo, donde está la cara)
                        Vector3 objetivo = cam.position + Vector3.down * 0.05f;
                        m_Dir = (objetivo - transform.position).normalized;
                        m_Estela.emitting = true;
                    }
                    break;
                }

                case Paso.Vuelo:
                {
                    if (m_Curva)
                    {
                        // curva de Bézier: se abre hacia un lado y entra hacia tu cabeza desde el costado
                        float s = m_T / m_DurCurva;
                        Vector3 cabeza = cam.position + Vector3.down * 0.05f;
                        if (s < 1f)
                        {
                            Vector3 p2 = DentroDeSala(cabeza + m_Lado * 1.2f);
                            float u = 1f - s;
                            Vector3 nueva = u * u * u * m_P0 + 3f * u * u * s * m_P1 + 3f * u * s * s * p2 + s * s * s * cabeza;
                            nueva = DentroDeSala(nueva, 0.1f);
                            m_Dir = (nueva - transform.position).normalized;
                            transform.position = nueva;
                        }
                        else transform.position += m_Dir * 2.5f * dt;   // pasó de largo
                        m_Forma.localScale = Vector3.one * Random.Range(0.85f, 1.2f);
                        // solo se aspira lejos del jefe: hay que girarse hacia la bola
                        if (arma != null && arma.EnCono(transform.position, 0.14f) && LejosDelJefe(arma))
                        {
                            m_Paso = Paso.Absorbido;
                            m_T = 0f;
                            break;
                        }
                        if (Vector3.Distance(transform.position, cam.position) < k_RadioGolpe)
                        {
                            if (m_Jefe != null) m_Jefe.TeHanDado(m_Color);
                            Destroy(gameObject);
                            return;
                        }
                        if (s >= 1.35f)
                        {
                            PeleaBooboo.Humo(transform.position, 0.25f, ColorHumo);
                            if (m_Jefe != null) m_Jefe.AtaqueFallado();
                            Destroy(gameObject);
                            return;
                        }
                        break;
                    }
                    transform.position += m_Dir * m_Velocidad * dt;
                    m_Forma.localScale = Vector3.one * (1f + 0.1f * Mathf.Sin(m_T * 25f)) * (m_Corazon ? 1f : Random.Range(0.8f, 1.2f));
                    // aspirado con el Boocatcher
                    if (arma != null && arma.EnCono(transform.position, 0.12f))
                    {
                        m_Paso = Paso.Absorbido;
                        m_T = 0f;
                        break;
                    }
                    // te da
                    if (Vector3.Distance(transform.position, cam.position) < k_RadioGolpe)
                    {
                        if (m_Jefe != null) m_Jefe.TeHanDado(m_Color);
                        Destroy(gameObject);
                        return;
                    }
                    // pasó de largo o choca con algo
                    if (m_T > k_Vida || (Vector3.Distance(transform.position, cam.position) > 0.6f && Physics.CheckSphere(transform.position, 0.04f, ~0, QueryTriggerInteraction.Ignore)))
                    {
                        PeleaBooboo.Humo(transform.position, 0.25f, ColorHumo);
                        Destroy(gameObject);
                    }
                    break;
                }

                case Paso.Flotando:
                {
                    // flota subiendo y bajando, chisporroteando; se apaga al final
                    float aparece = Mathf.Min(1f, m_T / 0.25f);
                    float apaga = Mathf.Clamp01((m_Vida - m_T) / 0.6f);
                    transform.position += Vector3.up * Mathf.Sin(m_T * 3f) * 0.08f * dt;
                    m_Forma.localScale = Vector3.one * 0.75f * aparece * apaga * Random.Range(0.8f, 1.2f);
                    if (arma != null && arma.EnCono(transform.position, 0.15f))
                    {
                        m_Paso = Paso.Absorbido;
                        m_T = 0f;
                        break;
                    }
                    if (m_T >= m_Vida) Destroy(gameObject);
                    break;
                }

                case Paso.Absorbido:
                {
                    // se lo traga la boquilla
                    Vector3 boca = arma != null ? arma.PosicionBoquilla : transform.position;
                    float k = Mathf.Clamp01(m_T / 0.22f);
                    transform.position = Vector3.Lerp(transform.position, boca, 1f - Mathf.Exp(-18f * dt));
                    m_Forma.localScale = Vector3.one * (1f - k);
                    if (k >= 1f)
                    {
                        if (arma != null) arma.AtaqueAbsorbido(boca);
                        if (m_Jefe != null) m_Jefe.AtaqueAbsorbido(m_OrigenF, m_AbsorbidoEnCarga);
                        Destroy(gameObject);
                    }
                    break;
                }
            }
            if (m_Forma != null && cam != null) m_Forma.rotation = Quaternion.LookRotation(transform.position - cam.position);
        }
    }
}
