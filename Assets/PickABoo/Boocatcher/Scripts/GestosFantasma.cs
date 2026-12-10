using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Expresiones faciales procedurales: mueve, gira y deforma los ojos, las cejas y la boca del modelo
    /// (piezas separadas) según lo que pasa en la pelea, con muelles para que cambien con rebote.
    /// Además parpadea, mira al jugador y echa vistazos.
    ///
    /// Las piezas se buscan por nombre (los del modelo provisional vienen por defecto). Con los modelos
    /// definitivos se cambian los nombres en el inspector, o se usan blendshapes/texturas con <see cref="CarasFantasma"/>.
    /// Lo añade solo <see cref="FantasmaCapturable"/>.
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public class GestosFantasma : MonoBehaviour
    {
        [Header("Piezas de la cara (nombres en el modelo)")]
        public string[] ojos = { "polySurface12", "polySurface13" };
        public string[] cejas = { "polySurface9", "polySurface10" };
        public string[] boca = { "polySurface14" };

        [Header("Ajuste")]
        [Tooltip("Exagera más o menos todas las caras (0 = cara fija)")]
        [Range(0f, 2f)] public float intensidad = 1f;
        [Tooltip("Rapidez del cambio de cara")]
        public float rapidez = 22f;
        [Tooltip("Más bajo = rebota más al cambiar de cara")]
        [Range(0.1f, 1f)] public float amortiguacion = 0.45f;
        [Tooltip("Segundos entre parpadeos (mín, máx)")]
        public Vector2 cadaCuantoParpadea = new Vector2(2.2f, 5f);

        [Header("Arreglos del modelo")]
        [Tooltip("Rellena las cuencas hundidas del cuerpo donde van ojos/boca y saca las piezas a la superficie: " +
                 "así al agrandar/achicar los ojos no se ve el hueco ni los tapa el cuerpo. Necesita Read/Write en el modelo")]
        public bool rellenarCuencas = true;
        [Tooltip("Dibuja ojos, cejas y boca por encima del glow (si no, el destello los tiñe)")]
        public bool caraEncimaDelGlow = true;

        // ---------------------------------------------------------------- caras

        // 0 ojoAlto, 1 ojoAncho, 2 cejaAngulo (+ = enfadado), 3 cejaAltura (en altos de ojo), 4 cejaAsimetria (sube una),
        // 5 bocaAncho, 6 bocaAlto, 7 guiño, 8 temblor
        const int N = 9;
        static readonly float[] k_Tranquilo = { 1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, 0f };
        static readonly float[] k_Forcejeo  = { 0.85f, 1f, 10f, -0.03f, 0f, 1.1f, 0.85f, 0f, 0.3f };
        static readonly float[] k_Asustado  = { 1.15f, 1.12f, -16f, 0.08f, 0f, 0.85f, 1.4f, 0f, 0.5f };
        static readonly float[] k_Sorpresa  = { 1.3f, 1.2f, -10f, 0.14f, 0f, 0.8f, 1.9f, 0f, 0f };
        static readonly float[] k_Malicioso = { 0.5f, 1f, 22f, -0.05f, 0f, 1.3f, 0.8f, 0f, 0f };
        static readonly float[] k_Esfuerzo  = { 0.28f, 1f, 28f, -0.08f, 0f, 1.35f, 0.55f, 0f, 1f };
        static readonly float[] k_Dolor     = { 0.08f, 1f, -20f, 0.06f, 0f, 0.75f, 0.5f, 0f, 0.6f };
        static readonly float[] k_Burla     = { 0.75f, 1f, 0f, 0f, 0.12f, 1.5f, 1.1f, 0f, 0f };
        static readonly float[] k_Mareado   = { 1f, 1f, 0f, 0f, 0f, 0.9f, 1.2f, 0f, 0f };
        static readonly float[] k_Agotado   = { 0.45f, 1f, -18f, -0.02f, 0f, 0.85f, 1.5f, 0f, 0f };
        static readonly float[] k_Panico    = { 1.5f, 1.3f, -24f, 0.16f, 0f, 0.7f, 2.3f, 0f, 0.8f };
        static readonly float[] k_Enojado   = { 0.45f, 1.05f, 34f, -0.1f, 0f, 1.4f, 0.5f, 0f, 0.9f };
        static readonly float[] k_Guino     = { 1f, 1f, 0f, 0f, 0.1f, 1.4f, 1f, 1f, 0f };
        // multiplican (1 = neutro) o suman (0 = neutro), para aplicar la intensidad
        static readonly bool[] k_Multiplica = { true, true, false, false, false, true, true, false, false };

        class Pieza
        {
            public Transform pivote;
            public Vector3 posBase, arriba, derecha, delante;   // 1 alto de ojo, en el espacio del padre
            public Quaternion rotBase;
            public float lado;                          // -1 / +1 según el lado de la cara
        }

        FantasmaCapturable m_F;
        Pieza[] m_Ojos, m_Cejas, m_Boca;
        Transform m_Referencia;
        Vector3 m_DelanteRef, m_ArribaRef;              // ejes de la cara en el espacio de la referencia
        readonly float[] m_Val = (float[])k_Tranquilo.Clone();
        readonly float[] m_Vel = new float[N];
        float[] m_Transitoria;
        float m_TTransitoria;
        float m_ProxParpadeo, m_TParpadeo = 1f;
        Vector2 m_Mirada, m_MiradaObjetivo;
        float m_ProxVistazo, m_TVistazo;
        FantasmaCapturable.Estado m_EstadoAntes;
        Camera m_Camara;
        bool m_Listo;

        // ---------------------------------------------------------------- API

        /// <summary>Le has ganado un tirón: cierra los ojos de dolor (se ve ya en el congelado).</summary>
        public void Dolor(bool fuerte) => Transitoria(k_Dolor, fuerte ? 0.6f : 0.45f, true);

        /// <summary>Te ha ganado un tirón: se burla.</summary>
        public void Burla() => Transitoria(k_Burla, 0.9f, false);

        void Transitoria(float[] cara, float duracion, bool deGolpe)
        {
            m_Transitoria = cara;
            m_TTransitoria = duracion;
            if (deGolpe)
                for (int i = 0; i < N; i++) { m_Val[i] = Objetivo(cara, i); m_Vel[i] = 0f; }
        }

        // ---------------------------------------------------------------- preparación

        // En Awake: el fantasma la añade antes de que el pop de aparición lo deje a escala 0.
        void Awake()
        {
            m_F = GetComponent<FantasmaCapturable>();
            m_EstadoAntes = m_F.EstadoActual;
            var ro = Buscar(ojos);
            var rc = Buscar(cejas);
            var rb = Buscar(boca);
            if (ro.Length == 0 && rc.Length == 0 && rb.Length == 0)
            {
                Debug.LogWarning($"[Gestos] {name}: no encuentro ojos/cejas/boca con esos nombres; sin expresiones.");
                enabled = false;
                return;
            }

            // centro de la cara y del cuerpo para saber hacia dónde mira la cara
            Vector3 cara = Vector3.zero; int n = 0;
            foreach (var r in ro) { cara += r.bounds.center; n++; }
            foreach (var r in rb) { cara += r.bounds.center; n++; }
            if (n == 0) foreach (var r in rc) { cara += r.bounds.center; n++; }
            cara /= n;
            Renderer cuerpo = null;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Glow_") || EsPieza(r, ro) || EsPieza(r, rc) || EsPieza(r, rb)) continue;
                if (cuerpo == null || r.bounds.size.sqrMagnitude > cuerpo.bounds.size.sqrMagnitude) cuerpo = r;
            }
            Vector3 arriba = transform.up;
            Vector3 delante = cuerpo != null ? Vector3.ProjectOnPlane(cara - cuerpo.bounds.center, arriba) : transform.forward;
            if (delante.sqrMagnitude < 1e-6f) delante = transform.forward;
            delante.Normalize();

            if (rellenarCuencas && cuerpo != null) RellenarCuencas(cuerpo, ro, rc, rb);
            if (caraEncimaDelGlow)
                foreach (var lista in new[] { ro, rc, rb })
                    foreach (var r in lista)
                        foreach (var m in r.materials) m.renderQueue = 3020;   // después del glow (Transparent+10)

            float unidad = 0f;
            foreach (var r in ro) unidad += r.bounds.size.y;
            unidad = ro.Length > 0 ? unidad / ro.Length : 0.05f;

            m_Ojos = Preparar(ro, arriba, delante, cara, unidad);
            m_Cejas = Preparar(rc, arriba, delante, cara, unidad);
            m_Boca = Preparar(rb, arriba, delante, cara, unidad);

            m_Referencia = (ro.Length > 0 ? ro[0] : rc.Length > 0 ? rc[0] : rb[0]).transform.parent.parent;
            m_DelanteRef = m_Referencia.InverseTransformDirection(delante);
            m_ArribaRef = m_Referencia.InverseTransformDirection(arriba);
            ProgramarParpadeo();
            m_ProxVistazo = Random.Range(1f, 2.5f);
            m_Listo = true;
        }

        Renderer[] Buscar(string[] nombres)
        {
            var lista = new System.Collections.Generic.List<Renderer>();
            if (nombres == null) return lista.ToArray();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var nom in nombres)
                    if (!string.IsNullOrEmpty(nom) && r.name == nom) { lista.Add(r); break; }
            return lista.ToArray();
        }

        static readonly string[] k_OjosDef = { "polySurface12", "polySurface13" };
        static readonly string[] k_CejasDef = { "polySurface9", "polySurface10" };
        static readonly string[] k_BocaDef = { "polySurface14" };

        /// <summary>El renderer es un ojo, una ceja o la boca (no se tiñe). g puede ser null: usa los nombres por defecto.</summary>
        public static bool EsParteDeLaCara(Renderer r, GestosFantasma g)
        {
            if (r == null) return false;
            return Contiene(g != null ? g.ojos : k_OjosDef, r.name) || Contiene(g != null ? g.cejas : k_CejasDef, r.name)
                || Contiene(g != null ? g.boca : k_BocaDef, r.name);
        }

        static bool Contiene(string[] nombres, string nombre)
        {
            if (nombres == null) return false;
            foreach (var n in nombres) if (n == nombre) return true;
            return false;
        }

        static bool EsPieza(Renderer r, Renderer[] lista)
        {
            foreach (var x in lista) if (x == r) return true;
            return false;
        }

        // ---------------------------------------------------------------- cuencas

        Mesh m_MallaRellena;

        void OnDestroy()
        {
            if (m_MallaRellena) Destroy(m_MallaRellena);
        }

        /// <summary>
        /// El modelo tiene huecos esculpidos donde van ojos y boca. Se rellenan (copia de la malla, el FBX no se toca)
        /// llevando esos vértices al radio que tiene el cuerpo a esa altura, y se sacan las piezas justo a la superficie.
        /// </summary>
        void RellenarCuencas(Renderer cuerpo, params Renderer[][] grupos)
        {
            var mf = cuerpo.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var original = mf.sharedMesh;
            if (!original.isReadable)
            {
                Debug.LogWarning($"[Gestos] La malla '{original.name}' no tiene Read/Write activado: no puedo rellenar las cuencas de los ojos.");
                return;
            }
            Transform tc = cuerpo.transform;
            Vector3[] v = original.vertices;
            Bounds b = original.bounds;
            Vector3 c = b.center;
            Vector3 up = tc.InverseTransformDirection(transform.up).normalized;
            float alto = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z))));
            float h0 = Vector3.Dot(b.min - c, up), h1 = Vector3.Dot(b.max - c, up);
            if (h0 > h1) { float x = h0; h0 = h1; h1 = x; }

            // zonas de la cara (centro y radio en el espacio del cuerpo)
            var zonas = new System.Collections.Generic.List<(Vector3 c, float r)>();
            foreach (var g in grupos)
                foreach (var r in g)
                {
                    Vector3 zc = tc.InverseTransformPoint(r.bounds.center);
                    float zr = tc.InverseTransformVector(r.bounds.extents).magnitude * 1.5f;
                    zonas.Add((zc, zr));
                }

            void Radial(Vector3 p, out float h, out Vector3 dir, out float rad)
            {
                Vector3 d = p - c;
                h = Vector3.Dot(d, up);
                Vector3 rv = d - up * h;
                rad = rv.magnitude;
                dir = rad > 1e-6f ? rv / rad : Vector3.zero;
            }

            float Peso(Vector3 p)
            {
                float w = 0f;
                foreach (var z in zonas)
                {
                    float dist = Vector3.Distance(p, z.c);
                    w = Mathf.Max(w, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(z.r * 0.6f, z.r, dist)));
                }
                return w;
            }

            // perfil del cuerpo: radio máximo a cada altura, sin contar la cara
            const int bins = 64;
            var perfil = new float[bins];
            for (int i = 0; i < v.Length; i++)
            {
                if (Peso(v[i]) > 0f) continue;
                Radial(v[i], out float h, out _, out float rad);
                int k = Mathf.Clamp((int)((h - h0) / (h1 - h0) * bins), 0, bins - 1);
                perfil[k] = Mathf.Max(perfil[k], rad);
            }
            for (int k = 0; k < bins; k++)   // huecos del perfil: el vecino más cercano
                if (perfil[k] <= 0f)
                    for (int d = 1; d < bins; d++)
                    {
                        if (k - d >= 0 && perfil[k - d] > 0f) { perfil[k] = perfil[k - d]; break; }
                        if (k + d < bins && perfil[k + d] > 0f) { perfil[k] = perfil[k + d]; break; }
                    }
            float Perfil(float h)
            {
                float f = Mathf.Clamp((h - h0) / (h1 - h0) * bins - 0.5f, 0f, bins - 1);
                int a = Mathf.FloorToInt(f), bb = Mathf.Min(bins - 1, a + 1);
                return Mathf.Lerp(perfil[a], perfil[bb], f - a);
            }

            // rellenar
            var pesos = new float[v.Length];
            bool cambio = false;
            for (int i = 0; i < v.Length; i++)
            {
                float w = Peso(v[i]);
                pesos[i] = w;
                if (w <= 0f) continue;
                Radial(v[i], out float h, out Vector3 dir, out float rad);
                float nuevo = Mathf.Max(rad, Mathf.Lerp(rad, Perfil(h), w));
                if (nuevo > rad + 1e-6f) { v[i] = c + up * h + dir * nuevo; cambio = true; }
            }
            if (!cambio) return;

            m_MallaRellena = Instantiate(original);
            m_MallaRellena.name = original.name + "_SinCuencas";
            var normales = original.normals;
            m_MallaRellena.vertices = v;
            m_MallaRellena.RecalculateNormals();
            var nuevas = m_MallaRellena.normals;
            for (int i = 0; i < v.Length; i++) if (pesos[i] <= 0f) nuevas[i] = normales[i];   // fuera de la cara, las de siempre
            m_MallaRellena.normals = nuevas;
            m_MallaRellena.RecalculateBounds();
            // el cuerpo y sus capas de glow usan la malla rellena
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh == original) f.sharedMesh = m_MallaRellena;

            // sacar cada pieza lo justo para que quede sobre la superficie
            float margen = alto * 0.003f;
            foreach (var g in grupos)
                foreach (var r in g)
                {
                    var pmf = r.GetComponent<MeshFilter>();
                    if (pmf == null || pmf.sharedMesh == null || !pmf.sharedMesh.isReadable) continue;
                    float falta = 0f;
                    foreach (var pv in pmf.sharedMesh.vertices)
                    {
                        Vector3 p = tc.InverseTransformPoint(r.transform.TransformPoint(pv));
                        Radial(p, out float h, out _, out float rad);
                        falta = Mathf.Max(falta, Perfil(h) + margen - rad);
                    }
                    if (falta <= 0f) continue;
                    Radial(tc.InverseTransformPoint(r.bounds.center), out _, out Vector3 dirC, out _);
                    r.transform.position += tc.TransformVector(dirC * falta);
                }
        }

        static Pieza[] Preparar(Renderer[] rs, Vector3 arriba, Vector3 delante, Vector3 centroCara, float unidad)
        {
            var piezas = new Pieza[rs.Length];
            Vector3 derecha = Vector3.Cross(arriba, delante);
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                Vector3 centro = r.bounds.center;
                // pivote en el centro de la pieza y orientado con la cara: x = lado, y = arriba, z = hacia fuera
                var piv = new GameObject("Gesto_" + r.name).transform;
                piv.SetParent(r.transform.parent, false);
                piv.position = centro;
                piv.rotation = Quaternion.LookRotation(delante, arriba);
                r.transform.SetParent(piv, true);
                var padre = piv.parent;
                piezas[i] = new Pieza
                {
                    pivote = piv,
                    posBase = piv.localPosition,
                    rotBase = piv.localRotation,
                    arriba = padre.InverseTransformVector(arriba * unidad),
                    derecha = padre.InverseTransformVector(derecha * unidad),
                    delante = padre.InverseTransformVector(delante * unidad),
                    lado = Mathf.Sign(Vector3.Dot(centro - centroCara, derecha)),
                };
            }
            return piezas;
        }

        void ProgramarParpadeo() => m_ProxParpadeo = Random.Range(cadaCuantoParpadea.x, cadaCuantoParpadea.y);

        // ---------------------------------------------------------------- cada frame

        float Objetivo(float[] cara, int i) =>
            k_Multiplica[i] ? 1f + (cara[i] - 1f) * intensidad : cara[i] * intensidad;

        float[] CaraSegunEstado()
        {
            var e = m_F.EstadoActual;
            if (e == FantasmaCapturable.Estado.Escapado) return k_Guino;
            if (e == FantasmaCapturable.Estado.Capturado) return k_Panico;
            if (e == FantasmaCapturable.Estado.Libre) return k_Tranquilo;
            if (m_F.Enojado) return k_Enojado;
            if (m_F.CargandoAtaque > 0f) return m_F.CargandoAtaque > 0.8f ? k_Sorpresa : k_Malicioso;   // va a escupir
            if (m_F.Mareado || m_F.Aturdido) return k_Mareado;
            if (m_F.Tirando) return k_Esfuerzo;
            if (m_F.Avisando) return k_Malicioso;
            if (m_F.EnRemate) return k_Agotado;
            return m_F.Resistencia01 < 0.6f ? k_Asustado : k_Forcejeo;
        }

        void LateUpdate()
        {
            if (!m_Listo) return;
            float dt = Time.unscaledDeltaTime;   // la cara sigue viva en el congelado y la cámara lenta
            float t = Time.unscaledTime;

            // le acabas de enganchar: sorpresa
            var estado = m_F.EstadoActual;
            if (m_EstadoAntes == FantasmaCapturable.Estado.Libre && estado == FantasmaCapturable.Estado.Atrapado)
                Transitoria(k_Sorpresa, 0.6f, false);
            m_EstadoAntes = estado;

            float[] cara = CaraSegunEstado();
            if (m_TTransitoria > 0f && estado != FantasmaCapturable.Estado.Capturado && estado != FantasmaCapturable.Estado.Escapado)
            {
                m_TTransitoria -= dt;
                cara = m_Transitoria;
            }

            for (int i = 0; i < N; i++)
            {
                float w = rapidez;
                m_Vel[i] += ((Objetivo(cara, i) - m_Val[i]) * w * w - m_Vel[i] * 2f * amortiguacion * w) * dt;
                m_Val[i] += m_Vel[i] * dt;
            }

            // parpadeo (no cuando ya tiene los ojos casi cerrados)
            m_ProxParpadeo -= dt;
            if (m_ProxParpadeo <= 0f) { m_TParpadeo = 0f; ProgramarParpadeo(); }
            m_TParpadeo += dt;
            float parpadeo = m_TParpadeo < 0.14f ? 1f - 0.92f * Mathf.Sin(Mathf.PI * m_TParpadeo / 0.14f) : 1f;

            Mirada(dt, t);

            float ojoAlto = Mathf.Max(0.05f, m_Val[0]), ojoAncho = Mathf.Max(0.3f, m_Val[1]);
            bool mareado = cara == k_Mareado;
            foreach (var p in m_Ojos)
            {
                float alto = ojoAlto * parpadeo;
                if (m_Val[7] > 0f && p.lado > 0f) alto *= Mathf.Clamp01(1f - m_Val[7] * 0.95f);   // guiño
                if (mareado) alto *= 1f + 0.35f * Mathf.Sin(t * 7f + p.lado * 1.6f);               // ojos desiguales
                p.pivote.localScale = new Vector3(ojoAncho, ojoAncho * alto, 1f);
                // un pelín hacia fuera cuando crece o mira de lado, para que el cuerpo curvo no tape el borde
                float fuera = 0.1f * Mathf.Max(0f, ojoAncho - 1f) + 0.03f * m_Mirada.magnitude;
                p.pivote.localPosition = p.posBase + p.derecha * (m_Mirada.x * 0.12f) + p.arriba * (m_Mirada.y * 0.08f) + p.delante * fuera;
            }

            float temblor = m_Val[8];
            foreach (var p in m_Cejas)
            {
                float ang = m_Val[2] + (mareado ? 14f * Mathf.Sin(t * 6f + p.lado) : 0f) + temblor * 3f * Mathf.Sin(t * 47f);
                float alt = m_Val[3] + (p.lado > 0f ? m_Val[4] : -m_Val[4] * 0.4f);
                p.pivote.localRotation = p.rotBase * Quaternion.Euler(0f, 0f, ang * p.lado);
                p.pivote.localPosition = p.posBase + p.arriba * alt;
            }

            float bocaAlto = Mathf.Max(0.2f, m_Val[6]);
            if (cara == k_Agotado) bocaAlto *= 1f + 0.3f * Mathf.Sin(t * 9f);   // jadeando
            foreach (var p in m_Boca)
            {
                p.pivote.localScale = new Vector3(Mathf.Max(0.3f, m_Val[5]), bocaAlto, 1f);
                p.pivote.localPosition = p.posBase + p.arriba * (temblor * 0.03f * Mathf.Sin(t * 41f))
                                                   + p.derecha * (temblor * 0.02f * Mathf.Sin(t * 37f));
            }
        }

        /// <summary>Te mira; en calma echa vistazos; enganchado mira de reojo a la aspiradora; mareado le dan vueltas los ojos.</summary>
        void Mirada(float dt, float t)
        {
            if (m_Camara == null) m_Camara = Camera.main;
            Vector3 delante = m_Referencia.TransformDirection(m_DelanteRef).normalized;
            Vector3 arriba = m_Referencia.TransformDirection(m_ArribaRef).normalized;
            Vector3 derecha = Vector3.Cross(arriba, delante);

            Vector2 Hacia(Vector3 punto)
            {
                Vector3 d = (punto - transform.position).normalized;
                return new Vector2(Mathf.Clamp(Vector3.Dot(d, derecha) * 2f, -1f, 1f), Mathf.Clamp(Vector3.Dot(d, arriba) * 2f, -1f, 1f));
            }

            Vector2 objetivo = m_Camara ? Hacia(m_Camara.transform.position) : Vector2.zero;
            var estado = m_F.EstadoActual;
            // Boobert en un amago: mira de reojo hacia donde suena su voz falsa (la pista para no picar)
            if (m_F.Avisando && m_F.PosicionEco is Vector3 eco) objetivo = Hacia(eco);
            if (m_F.Mareado)
                objetivo = new Vector2(Mathf.Cos(t * 9f), Mathf.Sin(t * 9f)) * 0.9f;
            else if (estado == FantasmaCapturable.Estado.Libre || (estado == FantasmaCapturable.Estado.Atrapado && !m_F.Tirando && !m_F.Avisando && !m_F.Enojado))
            {
                m_ProxVistazo -= dt;
                if (m_ProxVistazo <= 0f)
                {
                    m_TVistazo = Random.Range(0.35f, 0.7f);
                    m_ProxVistazo = Random.Range(1.2f, 3f);
                    // enganchado: mira de reojo a la aspiradora; libre: a cualquier lado
                    m_MiradaObjetivo = estado == FantasmaCapturable.Estado.Atrapado && m_F.Boquilla
                        ? Hacia(m_F.Boquilla.position)
                        : new Vector2(Random.Range(-0.9f, 0.9f), Random.Range(-0.5f, 0.6f));
                }
                if (m_TVistazo > 0f) { m_TVistazo -= dt; objetivo = m_MiradaObjetivo; }
            }
            // los ojos saltan rápido (como los de verdad)
            m_Mirada = Vector2.Lerp(m_Mirada, objetivo, 1f - Mathf.Exp(-25f * dt));
        }
    }
}
