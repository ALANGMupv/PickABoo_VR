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
        enum Paso { Carga, Vuelo, Absorbido }

        const float k_Carga = 0.6f;
        const float k_Vida = 4f;
        const float k_RadioGolpe = 0.28f;
        static Material s_Mat;

        PeleaJefe m_Jefe;
        Transform m_Origen;
        Color m_Color;
        float m_Velocidad, m_T;
        Vector3 m_Dir;
        Paso m_Paso;
        Transform m_Forma;
        TrailRenderer m_Estela;

        /// <summary>Ataques en el aire ahora mismo (los jefes lanzan de uno en uno).</summary>
        public static int EnVuelo { get; private set; }

        void OnEnable() => EnVuelo++;
        void OnDisable() => EnVuelo--;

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
            p.Construir(corazon);
            var voz = origen.GetComponent<SonidoFantasma>();
            if (voz) voz.Carga();
            return p;
        }

        void Construir(bool corazon)
        {
            m_Forma = new GameObject("Forma").transform;
            m_Forma.SetParent(transform, false);
            if (corazon)
            {
                // dos bolas arriba y una punta abajo (de frente se lee como un corazón)
                Pieza(PrimitiveType.Sphere, new Vector3(-0.045f, 0.02f, 0f), Vector3.one * 0.1f, Quaternion.identity);
                Pieza(PrimitiveType.Sphere, new Vector3(0.045f, 0.02f, 0f), Vector3.one * 0.1f, Quaternion.identity);
                Pieza(PrimitiveType.Cube, new Vector3(0f, -0.03f, 0f), new Vector3(0.095f, 0.095f, 0.06f), Quaternion.Euler(0f, 0f, 45f));
            }
            else Pieza(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.14f, Quaternion.identity);
            m_Forma.localScale = Vector3.zero;

            m_Estela = gameObject.AddComponent<TrailRenderer>();
            m_Estela.time = 0.35f;
            m_Estela.minVertexDistance = 0.02f;
            m_Estela.widthCurve = AnimationCurve.Linear(0f, 0.09f, 1f, 0f);
            m_Estela.sharedMaterial = IndicadoresFantasma.MaterialBrillo != null ? IndicadoresFantasma.MaterialBrillo : Material();
            m_Estela.startColor = new Color(m_Color.r, m_Color.g, m_Color.b, 0.8f);
            m_Estela.endColor = new Color(m_Color.r, m_Color.g, m_Color.b, 0f);
            m_Estela.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Estela.emitting = false;
        }

        void Pieza(PrimitiveType tipo, Vector3 pos, Vector3 escala, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(tipo);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(m_Forma, false);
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
                    // crece latiendo delante del fantasma que lo lanza
                    float k = m_T / k_Carga;
                    if (m_Origen != null)
                    {
                        Vector3 haciaTi = (cam.position - m_Origen.position).normalized;
                        transform.position = m_Origen.position + haciaTi * 0.3f + Vector3.up * 0.05f;
                    }
                    m_Forma.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, k) * (1f + 0.4f * Mathf.Sin(m_T * 30f) * k);
                    if (k >= 1f)
                    {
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
                    transform.position += m_Dir * m_Velocidad * dt;
                    m_Forma.localScale = Vector3.one * (1f + 0.1f * Mathf.Sin(m_T * 25f));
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
                        PeleaBooboo.Humo(transform.position, 0.25f);
                        Destroy(gameObject);
                    }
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
                        if (m_Jefe != null) m_Jefe.AtaqueAbsorbido();
                        Destroy(gameObject);
                    }
                    break;
                }
            }
            if (m_Forma != null && cam != null) m_Forma.rotation = Quaternion.LookRotation(transform.position - cam.position);
        }
    }
}
