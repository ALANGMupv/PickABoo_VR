using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Animación procedural de squash &amp; stretch del fantasma, como en una animación 2D/cartoon:
    /// aparece con un "pop", respira en reposo, se agacha para coger carrerilla, sale estirado al tirar,
    /// se aplasta como gelatina cuando le ganas un tirón, se tambalea mareado, se desinfla agotado
    /// y se inclina hacia atrás al moverse (el cuerpo va por detrás del movimiento).
    ///
    /// Mete un pivote ("Squash") entre <see cref="FantasmaCapturable.orientacion"/> y el modelo, así que
    /// funciona con cualquier modelo sin huesos ni blendshapes. Lo añade solo <see cref="FantasmaCapturable"/>.
    /// </summary>
    [RequireComponent(typeof(FantasmaCapturable))]
    public class AnimacionFantasma : MonoBehaviour
    {
        [Header("Gelatina")]
        [Tooltip("Rapidez del rebote (más alto = gelatina más dura)")]
        public float frecuencia = 16f;
        [Tooltip("Lo que tarda en dejar de rebotar (más bajo = rebota más veces)")]
        [Range(0.05f, 1f)] public float amortiguacion = 0.16f;
        [Tooltip("Multiplica todo el squash & stretch (0 = sin animación)")]
        [Range(0f, 2f)] public float intensidad = 1f;

        [Header("Inclinación al moverse")]
        [Tooltip("Grados por m/s de velocidad")]
        public float inclinacionPorVelocidad = 9f;
        public float inclinacionMaxima = 28f;

        FantasmaCapturable m_F;
        Transform m_Pivote;
        float m_S, m_VelS;            // estiramiento vertical: >0 alto y fino, <0 bajo y ancho
        float m_Aparecer, m_VelAparecer;
        Vector3 m_PosAnterior, m_Vel;
        Vector3 m_Inclinacion, m_VelInclinacion;   // eje*ángulo, con muelle
        bool m_TirandoAntes, m_AvisandoAntes, m_EnojadoAntes;
        float m_CargaAntes;
        // pose del beso: balanceo, echarse atrás, subir, vibrar y latigazo al escupir
        Quaternion m_RotCarga = Quaternion.identity;
        float m_SubeCarga, m_PesoCarga, m_TLatigazo = 99f, m_CargaMax;
        Vector3 m_HaciaTi = Vector3.forward;

        // ---------------------------------------------------------------- API (la llama el fantasma)

        /// <summary>Pone la forma de golpe (para que el congelado la muestre). Negativo = aplastado.</summary>
        public void Golpe(float forma)
        {
            m_S = forma * intensidad;
            m_VelS = 0f;
        }

        /// <summary>Vuelve a salir con el "pop" de aparición.</summary>
        public void Reaparecer() { m_Aparecer = 0f; m_VelAparecer = 0f; }

        /// <summary>Empujón a la gelatina. Positivo = sale estirado.</summary>
        public void Impulso(float velocidad) => m_VelS += velocidad * intensidad;

        // ---------------------------------------------------------------- ciclo

        void Start()
        {
            m_F = GetComponent<FantasmaCapturable>();
            Transform padre = m_F.orientacion != null ? m_F.orientacion : transform;
            m_Pivote = new GameObject("Squash").transform;
            m_Pivote.SetParent(padre, false);
            for (int i = padre.childCount - 1; i >= 0; i--)
            {
                var hijo = padre.GetChild(i);
                if (hijo != m_Pivote) hijo.SetParent(m_Pivote, true);
            }
            m_PosAnterior = transform.position;
            m_Aparecer = 0f;   // sale con un pop
            Aplicar();
        }

        void LateUpdate()
        {
            if (m_Pivote == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // congelado: se queda en la pose del golpe
            float t = Time.time;

            // eventos que se leen solos del estado
            if (m_F.Tirando && !m_TirandoAntes) Impulso(5.5f);   // suelta la carrerilla: sale estirado
            if (m_F.Avisando && !m_AvisandoAntes) Impulso(2f);   // "¡eh!": se estira al darse cuenta
            m_TirandoAntes = m_F.Tirando;
            m_AvisandoAntes = m_F.Avisando;
            if (m_F.Enojado && !m_EnojadoAntes) Impulso(4f);   // se hincha de rabia
            m_EnojadoAntes = m_F.Enojado;
            float carga = m_F.CargandoAtaque;
            if (carga <= 0f && m_CargaAntes > 0.85f) { Impulso(7f); m_TLatigazo = 0f; }   // ¡escupe! sale estirado
            m_CargaAntes = carga;
            PoseCarga(carga, dt, t);

            // forma objetivo según lo que está haciendo
            float objetivo = 0.035f * Mathf.Sin(t * 2.4f);   // respira
            var estado = m_F.EstadoActual;
            if (estado == FantasmaCapturable.Estado.Escapado) objetivo = 0.5f;
            else if (estado == FantasmaCapturable.Estado.Capturado) objetivo = 0.25f;
            else if (carga > 0f) objetivo = Mathf.Lerp(0.12f, -0.3f, carga) + 0.04f * carga * Mathf.Sin(t * 35f);   // coge aire, se agacha
            else if (m_F.Enojado) objetivo = 0.18f + 0.05f * Mathf.Sin(t * 28f);   // inflado, temblando de rabia
            else if (m_F.Avisando)
            {
                // primero se yergue, luego se agacha (anticipación) para salir disparado
                float c = m_F.Carrerilla;
                objetivo = Mathf.Lerp(0.12f, -0.32f, c) + 0.03f * Mathf.Sin(t * 30f) * c;
            }
            else if (m_F.Tirando) objetivo = 0.12f + 0.045f * Mathf.Sin(t * 22f);   // esfuerzo, vibrando
            else if (m_F.Mareado) objetivo = 0.13f * Mathf.Sin(t * 6.5f);            // gelatina mareada
            else if (m_F.EnRemate) objetivo = -0.1f + 0.06f * Mathf.Sin(t * 3f);     // desinflado, respira pesado
            else if (estado == FantasmaCapturable.Estado.Atrapado)
                objetivo += 0.06f * m_F.Tension01 * Mathf.Sin(t * 17f);            // forcejea

            // muelle de la gelatina
            float w = frecuencia;
            m_VelS += ((objetivo * intensidad - m_S) * w * w - m_VelS * 2f * amortiguacion * w) * dt;
            m_S = Mathf.Clamp(m_S + m_VelS * dt, -0.6f, 1.2f);

            // pop al aparecer (se pasa un poco y vuelve)
            const float wa = 13f, za = 0.32f;
            m_VelAparecer += ((1f - m_Aparecer) * wa * wa - m_VelAparecer * 2f * za * wa) * dt;
            m_Aparecer += m_VelAparecer * dt;

            // inclinación: el cuerpo se queda atrás respecto a hacia dónde se mueve
            Vector3 vel = (transform.position - m_PosAnterior) / dt;
            m_PosAnterior = transform.position;
            m_Vel = Vector3.Lerp(m_Vel, vel, 1f - Mathf.Exp(-12f * dt));
            Vector3 eje = Vector3.Cross(m_Vel, Vector3.up);
            float angulo = Mathf.Min(inclinacionMaxima, m_Vel.magnitude * inclinacionPorVelocidad) * intensidad;
            Vector3 objetivoInc = eje.sqrMagnitude > 0.000001f ? eje.normalized * angulo : Vector3.zero;
            const float wi = 10f, zi = 0.35f;
            m_VelInclinacion += ((objetivoInc - m_Inclinacion) * wi * wi - m_VelInclinacion * 2f * zi * wi) * dt;
            m_Inclinacion += m_VelInclinacion * dt;

            Aplicar();
        }

        void Aplicar()
        {
            float alto = Mathf.Max(0.35f, 1f + m_S);
            float ancho = 1f / Mathf.Sqrt(alto);   // conserva el volumen
            m_Pivote.localScale = new Vector3(ancho, alto, ancho) * Mathf.Max(0f, m_Aparecer);

            var padre = m_Pivote.parent;
            float a = m_Inclinacion.magnitude;
            Quaternion inc = a > 0.01f ? Quaternion.AngleAxis(a, m_Inclinacion / a) : Quaternion.identity;
            m_Pivote.rotation = m_RotCarga * inc * padre.rotation;
            m_Pivote.localPosition = padre.InverseTransformVector(Vector3.up * m_SubeCarga);
        }

        /// <summary>
        /// Carga del beso: 0-40 % se balancea de lado a lado poniendo morritos; 40-80 % se echa hacia atrás,
        /// sube y se hincha cogiendo aire; 80-100 % vibra, a punto de reventar; al escupir, latigazo hacia ti.
        /// </summary>
        void PoseCarga(float carga, float dt, float t)
        {
            var cam = Camera.main ? Camera.main.transform : null;
            if (cam != null)
            {
                Vector3 h = cam.position - transform.position; h.y = 0f;
                if (h.sqrMagnitude > 0.0001f) m_HaciaTi = h.normalized;
            }
            Vector3 lado = Vector3.Cross(Vector3.up, m_HaciaTi);   // girar en + sobre este eje = inclinarse hacia ti

            m_PesoCarga = Mathf.MoveTowards(m_PesoCarga, carga > 0f ? 1f : 0f, dt * (carga > 0f ? 4f : 3f));
            if (carga > 0f) m_CargaMax = carga; else if (m_PesoCarga <= 0f) m_CargaMax = 0f;
            float k = carga > 0f ? carga : m_CargaMax;

            float balanceo = 0f, atras = 0f, vibra = 0f, sube = 0f;
            if (k < 0.4f) balanceo = 14f * (k / 0.4f) * Mathf.Sin(t * 9f);
            else
            {
                float c = Mathf.Clamp01((k - 0.4f) / 0.4f);
                float e = c * c * (3f - 2f * c);
                balanceo = 14f * (1f - e) * Mathf.Sin(t * 9f);
                atras = 18f * e;
                sube = 0.08f * e;
                if (k > 0.8f) vibra = 4.5f * (k - 0.8f) / 0.2f;
            }
            atras *= m_PesoCarga; balanceo *= m_PesoCarga; sube *= m_PesoCarga;

            // latigazo hacia delante al escupir (oscila y se calma)
            m_TLatigazo += dt;
            float latigazo = m_TLatigazo < 1.2f ? 26f * Mathf.Exp(-5f * m_TLatigazo) * Mathf.Cos(13f * m_TLatigazo) : 0f;

            Quaternion q = Quaternion.AngleAxis(latigazo - atras, lado) * Quaternion.AngleAxis(balanceo, m_HaciaTi);
            if (vibra > 0f) q = Quaternion.Euler(Random.Range(-vibra, vibra), Random.Range(-vibra, vibra), Random.Range(-vibra, vibra)) * q;
            m_RotCarga = q;
            m_SubeCarga = sube;
        }
    }
}
