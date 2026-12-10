using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Flechas de luz que recorren la cuerda del fantasma hacia la boquilla mientras dice "¡TIRA!":
    /// enseñan el gesto (tira hacia ti). Las primeras veces son grandes y claras; cuantos más tirones
    /// ganas en la sesión, más discretas. La crea y actualiza el <see cref="Boocatcher"/>.
    /// </summary>
    public class GuiaTiron
    {
        const int k_Flechas = 3;
        readonly LineRenderer[] m_Flechas = new LineRenderer[k_Flechas];
        readonly Vector3[] m_V = new Vector3[3];
        float m_Visible;
        bool m_HaciaFantasma;

        public GuiaTiron(Transform padre, Material material)
        {
            var raiz = new GameObject("GuiaTiron").transform;
            raiz.SetParent(padre, false);
            for (int i = 0; i < k_Flechas; i++)
            {
                var lr = new GameObject("Flecha").AddComponent<LineRenderer>();
                lr.transform.SetParent(raiz, false);
                lr.useWorldSpace = true;
                lr.positionCount = 3;
                lr.numCapVertices = 2;
                lr.numCornerVertices = 2;
                lr.sharedMaterial = material;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                m_Flechas[i] = lr;
            }
        }

        /// <summary>'puntos' va de la boquilla (0) al fantasma (último).</summary>
        public void Actualizar(FantasmaCapturable f, Vector3[] puntos)
        {
            // ¡TIRA!: hacia ti. Brazo recogido / berrinche: hacia el fantasma (estira y apúntale)
            bool tirar = f != null && f.Tirando && f.ProgresoContra < 1f;
            bool estirar = f != null && !tirar && (f.EsperandoBrazo || f.Enojado);
            if (tirar || estirar) m_HaciaFantasma = estirar;
            bool mostrar = (tirar || estirar) && puntos != null && puntos.Length > 2;
            m_Visible = Mathf.MoveTowards(m_Visible, mostrar ? 1f : 0f, Time.unscaledDeltaTime * 6f);
            if (m_Visible <= 0f || puntos == null)
            {
                foreach (var lr in m_Flechas) if (lr) lr.enabled = false;
                return;
            }

            // aprende: después de ~6 tirones ganados queda en un recordatorio sutil
            float guia = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(FantasmaCapturable.TironesGanadosSesion / 6f));
            bool enojado = f != null && f.Enojado;
            if (enojado) guia = 1f;                                           // en el berrinche, siempre claras
            else if (f != null && f.Tirando) guia *= 1f - 0.5f * f.ProgresoContra;   // según le vas ganando, molesta menos
            Color tinte = !m_HaciaFantasma ? new Color(1.4f, 1.6f, 1.5f, 1f)
                        : enojado ? new Color(2f, 0.55f, 0.3f, 1f) : new Color(0.7f, 1.4f, 1.8f, 1f);
            var cam = Camera.main ? Camera.main.transform : null;
            int n = puntos.Length;
            float t = Time.unscaledTime;

            for (int i = 0; i < k_Flechas; i++)
            {
                var lr = m_Flechas[i];
                float u = Mathf.Repeat(t * 1.4f + i / (float)k_Flechas, 1f);   // 0 = en el fantasma, 1 = en la boquilla
                float idx = (m_HaciaFantasma ? u : 1f - u) * (n - 1);
                int k = Mathf.Clamp(Mathf.FloorToInt(idx), 0, n - 2);
                Vector3 p = Vector3.Lerp(puntos[k], puntos[k + 1], idx - k);
                Vector3 dir = m_HaciaFantasma ? puntos[k + 1] - puntos[k] : puntos[k] - puntos[k + 1];   // sentido del gesto
                if (dir.sqrMagnitude < 1e-6f) { lr.enabled = false; continue; }
                dir.Normalize();
                Vector3 haciaCam = cam ? (cam.position - p).normalized : Vector3.back;
                Vector3 lado = Vector3.Cross(dir, haciaCam);
                if (lado.sqrMagnitude < 1e-6f) lado = Vector3.up;
                lado.Normalize();

                float tam = Mathf.Lerp(0.035f, 0.075f, guia);
                m_V[0] = p - dir * tam + lado * tam;   // ">" apuntando hacia ti
                m_V[1] = p;
                m_V[2] = p - dir * tam - lado * tam;
                lr.SetPositions(m_V);
                lr.widthMultiplier = Mathf.Lerp(0.008f, 0.018f, guia);
                float alfa = m_Visible * guia * Mathf.Sin(u * Mathf.PI);       // aparece y se apaga a lo largo de la cuerda
                Color c = new Color(1f, 1f, 1f, alfa) * tinte;
                lr.startColor = lr.endColor = c;
                lr.enabled = alfa > 0.01f;
            }
        }
    }
}
