using System.Collections;
using System.Collections.Generic;
using PickABoo.Sonido;
using PickABoo.Sotano;
using PickABoo.Transiciones;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace PickABoo.Mylo
{
    /// <summary>
    /// Decide cuándo aparece Mylo por la casa. Sale muy poco: una o dos carreras por partida, en momentos al azar:
    /// 1) suelta su risa y cruza correteando por delante del jugador; siempre es más rápido y, si lo persiguen, cambia de rumbo;
    /// 2) a veces, al rato aparece sentado en un sillón que el jugador no está viendo. Desaparece cuando se deja de mirar y,
    ///    si alguien se acerca, se ríe y sale corriendo.
    /// Nunca aparece ni desaparece a la vista. No choca con nada ni afecta a la partida.
    /// Corre por su propia malla de navegación (<see cref="navegacion"/>): si se mueven muebles o paredes, hay que rehacerla
    /// con el botón del Inspector.
    /// </summary>
    public class MyloSustos : MonoBehaviour
    {
        enum Estado { Oculto, Preparando, Corriendo, Sentado }

        public MyloPersonaje mylo;
        [Tooltip("Sitios donde se sienta: punto de apoyo y hacia dónde mira")]
        public Transform[] asientos;
        public NavMeshData navegacion;
        [Tooltip("Agente con el tamaño de Mylo (Window > AI > Navigation)")]
        public string agente = "Mylo";

        [Header("Cuánto sale")]
        [Tooltip("Carreras en toda la partida: se sortea al empezar entre estos dos números")]
        public Vector2Int carrerasPorPartida = new Vector2Int(1, 2);
        [Tooltip("Después de una carrera, probabilidad de encontrárselo luego sentado en un sillón")]
        [Range(0, 1)] public float probabilidadSentarse = 0.6f;

        [Header("Cuándo (segundos, al azar entre los dos)")]
        public Vector2 primeraVez = new Vector2(120, 240);
        public Vector2 entreSustos = new Vector2(240, 720);
        [Tooltip("Desde que se va corriendo hasta que está sentado en un sillón")]
        public Vector2 hastaSentarse = new Vector2(12, 40);

        [Header("Carrera")]
        [Tooltip("El jugador camina a 2,5 m/s")]
        public float velocidad = 5.5f;
        [Tooltip("Si te acercas a menos de esto, cambia de rumbo y acelera")]
        public float distanciaHuida = 3.2f;

        [Header("Sentado")]
        [Tooltip("Si te acercas a menos de esto, se ríe y se escapa")]
        public float distanciaSusto = 2f;
        [Tooltip("Si nadie lo encuentra, se marcha pasado este tiempo")]
        public float maximoSentado = 150f;

        const float k_AnguloVista = 62f; // algo más que el campo de visión de las gafas

        Estado m_Estado;
        float m_Siguiente, m_Tiempo, m_SinVer, m_Paso, m_CambioRumbo;
        bool m_TocaSentarse, m_Visto;
        NavMeshDataInstance m_Malla;
        NavMeshQueryFilter m_Filtro;
        NavMeshPath m_Camino;
        readonly List<Vector3> m_Ruta = new List<Vector3>();
        int m_Punto;
        Transform m_UltimoAsiento;
        int m_Quedan;
        bool m_Contar;

        public string EstadoActual => m_Estado.ToString();

        void OnEnable()
        {
            m_Camino = new NavMeshPath();
            if (navegacion) m_Malla = NavMesh.AddNavMeshData(navegacion);
            m_Filtro = new NavMeshQueryFilter { areaMask = NavMesh.AllAreas, agentTypeID = Agente(agente) };
            m_Quedan = Random.Range(carrerasPorPartida.x, carrerasPorPartida.y + 1);
            Ocultar(primeraVez, false);
        }

        void OnDisable()
        {
            StopAllCoroutines();
            m_Malla.Remove();
            if (mylo) mylo.gameObject.SetActive(false);
        }

        public static int Agente(string nombre)
        {
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                int id = NavMesh.GetSettingsByIndex(i).agentTypeID;
                if (NavMesh.GetSettingsNameFromID(id) == nombre) return id;
            }
            return 0;
        }

        static bool JugadorEnCasa =>
            !SceneManager.GetSceneByName("Menu").isLoaded && !CargadorEscenas.Cargando &&
            !(PuertaSotano.Instancia && PuertaSotano.Instancia.Abajo);

        void Ocultar(Vector2 espera, bool tocaSentarse)
        {
            StopAllCoroutines();
            m_Estado = Estado.Oculto;
            m_TocaSentarse = tocaSentarse;
            m_Siguiente = Random.Range(espera.x, espera.y);
            mylo.gameObject.SetActive(false);
        }

        void Update()
        {
            var cam = Camera.main;
            if (!cam || !JugadorEnCasa)
            {
                if (m_Estado != Estado.Oculto) Ocultar(entreSustos, false);
                return;
            }
            switch (m_Estado)
            {
                case Estado.Oculto:
                    if (!m_TocaSentarse && m_Quedan <= 0) break; // ya ha salido lo que le tocaba en esta partida
                    m_Siguiente -= Time.deltaTime;
                    if (m_Siguiente > 0) break;
                    if (m_TocaSentarse) SentarseAhora(); else EmpezarCarrera(true);
                    break;
                case Estado.Corriendo: Correr(cam.transform); break;
                case Estado.Sentado: EstarSentado(cam.transform); break;
            }
        }

        // ---------- Carrera ----------

        /// <summary>Hace que corra ya, sin gastar las carreras de la partida.</summary>
        public void CorrerAhora() => EmpezarCarrera(false);

        /// <summary>Busca una carrera que cruce por delante del jugador y la empieza.</summary>
        void EmpezarCarrera(bool contar)
        {
            if (!Application.isPlaying || !Camera.main) return;
            Ocultar(Vector2.zero, false);
            m_Contar = contar;
            m_Estado = Estado.Preparando;
            StartCoroutine(PrepararCarrera(Camera.main.transform));
        }

        IEnumerator PrepararCarrera(Transform cam)
        {
            var mejor = new List<Vector3>();
            float nota = 0;
            // Poco trabajo por fotograma para que no se note en las gafas: 6 sorteos o 2 caminos
            int caminos = 0;
            for (int i = 0; i < 700 && caminos < 160 && !(caminos > 50 && nota > 3f); i++)
            {
                if (i % 6 == 0) yield return null;
                Vector3 yo = cam.position;
                if (!PuntoAlAzar(yo, 2f, 11f, out var ini) || Ve(cam, ini)) continue;
                if (!PuntoAlAzar(yo, 2f, 13f, out var fin) || Ve(cam, fin)) continue;
                if (++caminos % 2 == 0) yield return null;
                if (!Camino(ini, fin)) continue;
                float n = Nota(cam, m_Camino.corners);
                if (n <= nota) continue;
                nota = n;
                mejor.Clear();
                mejor.AddRange(m_Camino.corners);
            }
            if (nota < 1.5f || Ve(cam, mejor[0]))
            {
                // Mal momento (una esquina sin vistas): se intenta en unos segundos
                Ocultar(new Vector2(4, 9), false);
                yield break;
            }
            Ruta(mejor);
            mylo.transform.position = mejor[0];
            Vector3 d = mejor[1] - mejor[0]; d.y = 0;
            if (d.sqrMagnitude > 0.001f) mylo.transform.rotation = Quaternion.LookRotation(d);
            Arrancar();
        }

        void Arrancar()
        {
            if (m_Contar) m_Quedan--;
            mylo.gameObject.SetActive(true);
            mylo.Correr();
            mylo.Reir();
            m_Tiempo = m_Paso = 0;
            m_CambioRumbo = 0.6f;
            m_Estado = Estado.Corriendo;
        }

        /// <summary>Metros de camino que el jugador vería; 0 si le pasa por encima o es demasiado corto o largo.</summary>
        float Nota(Transform cam, Vector3[] p)
        {
            float total = 0, visto = 0;
            for (int i = 1; i < p.Length; i++)
            {
                float largo = Vector3.Distance(p[i - 1], p[i]);
                total += largo;
                for (float s = 0.25f; s < largo; s += 0.5f)
                {
                    Vector3 q = Vector3.Lerp(p[i - 1], p[i], s / largo);
                    if (Plano(q - cam.position) < 1.1f) return 0;
                    if (MyloPersonaje.SeVe(cam, q, 42f, mylo.paredes)) visto += 0.5f;
                }
            }
            return total < 4f || total > 22f ? 0 : visto;
        }

        void Correr(Transform cam)
        {
            m_Tiempo += Time.deltaTime;
            m_CambioRumbo -= Time.deltaTime;
            float cerca = Plano(mylo.transform.position - cam.position);
            float v = velocidad * (cerca < distanciaHuida || m_Tiempo > 12f ? 1.35f : 1f);

            if (cerca < distanciaHuida && m_CambioRumbo <= 0) Huir(cam);
            Avanzar(v * Time.deltaTime);
            mylo.animador.speed = v / velocidad * 1.35f;

            m_Paso -= Time.deltaTime * v / velocidad;
            if (m_Paso <= 0)
            {
                m_Paso = 0.15f;
                AudioDemo.Efecto("sonidoPisadaMadera" + Random.Range(1, 5), mylo.transform.position, 0.3f, Random.Range(1.35f, 1.6f));
            }
            if (m_Punto < m_Ruta.Count) return;
            // Ha llegado: solo desaparece si no lo están viendo
            if (Ve(cam, mylo.transform.position)) Huir(cam);
            else if (Random.value < probabilidadSentarse) Ocultar(hastaSentarse, true);
            else Ocultar(entreSustos, false);
        }

        void Avanzar(float d)
        {
            var t = mylo.transform;
            while (d > 0 && m_Punto < m_Ruta.Count)
            {
                Vector3 paso = m_Ruta[m_Punto] - t.position;
                float largo = paso.magnitude;
                if (largo <= d) { t.position = m_Ruta[m_Punto++]; d -= largo; continue; }
                t.position += paso / largo * d;
                d = 0;
                paso.y = 0;
                if (paso.sqrMagnitude > 1e-4f)
                    t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(paso), 1f - Mathf.Exp(-14f * Time.deltaTime));
            }
        }

        /// <summary>Nuevo destino fuera de la vista, por un camino que se aleja del jugador.</summary>
        void Huir(Transform cam)
        {
            m_CambioRumbo = 0.7f;
            Vector3 desde = mylo.transform.position;
            float mejor = float.MinValue;
            List<Vector3> ruta = null;
            for (int i = 0; i < 16; i++)
            {
                if (!PuntoAlAzar(cam.position, 5f, 16f, out var fin) || !Camino(desde, fin)) continue;
                var p = m_Camino.corners;
                if (p.Length < 2) continue;
                Vector3 sale = p[1] - p[0], aparta = desde - cam.position;
                sale.y = aparta.y = 0;
                float n = Vector3.Dot(sale.normalized, aparta.normalized) * 6f + (Ve(cam, fin) ? -5f : 0f);
                n -= Mathf.Max(0, 2.2f - Acercamiento(p, cam.position)) * 12f;
                if (n <= mejor) continue;
                mejor = n;
                ruta = new List<Vector3>(p);
            }
            if (ruta != null) Ruta(ruta);
        }

        /// <summary>Lo más cerca que pasa del jugador en los primeros metros, sin contar el arranque.</summary>
        static float Acercamiento(Vector3[] p, Vector3 jugador)
        {
            float min = 99f, hecho = 0;
            for (int i = 1; i < p.Length && hecho < 7f; i++)
            {
                float largo = Vector3.Distance(p[i - 1], p[i]);
                for (float s = 0.3f; s <= largo + 0.3f && hecho + s < 7f; s += 0.3f)
                    if (hecho + s > 0.5f) min = Mathf.Min(min, Plano(Vector3.Lerp(p[i - 1], p[i], s / largo) - jugador));
                hecho += largo;
            }
            return min;
        }

        void Ruta(List<Vector3> p) { m_Ruta.Clear(); m_Ruta.AddRange(p); m_Punto = 1; }

        bool Camino(Vector3 a, Vector3 b) =>
            NavMesh.CalculatePath(a, b, m_Filtro, m_Camino) && m_Camino.status == NavMeshPathStatus.PathComplete;

        bool PuntoAlAzar(Vector3 centro, float min, float max, out Vector3 punto)
        {
            Vector2 d = Random.insideUnitCircle.normalized * Random.Range(min, max);
            // El suelo está a la altura de los pies: se busca desde ahí para no acabar encima de un mueble
            var origen = transform.position;
            var q = new Vector3(centro.x + d.x, origen.y, centro.z + d.y);
            punto = q;
            if (!NavMesh.SamplePosition(q, out var h, 1f, m_Filtro) || Mathf.Abs(h.position.y - origen.y) > 0.3f) return false;
            punto = h.position;
            return true;
        }

        bool Ve(Transform cam, Vector3 pies, bool enSillon = false) => MyloPersonaje.SeVe(cam, pies, k_AnguloVista, mylo.paredes, enSillon);
        static float Plano(Vector3 v) { v.y = 0; return v.magnitude; }

        // ---------- Sillones ----------

        /// <summary>Lo sienta en un sillón que el jugador no esté viendo.</summary>
        public void SentarseAhora()
        {
            var cam = Application.isPlaying ? Camera.main : null;
            if (!cam) return;
            var libres = new List<Transform>();
            foreach (var a in asientos)
                if (a && a != m_UltimoAsiento && Plano(a.position - cam.transform.position) > 3.5f && !Ve(cam.transform, a.position, true)) libres.Add(a);
            if (libres.Count == 0) { Ocultar(new Vector2(3, 6), true); return; }

            // Los cercanos tienen más papeletas: así es más fácil encontrárselo
            libres.Sort((x, y) => Plano(x.position - cam.transform.position).CompareTo(Plano(y.position - cam.transform.position)));
            var s = libres[Mathf.Min(Random.Range(0, libres.Count), Random.Range(0, libres.Count))];
            Ocultar(Vector2.zero, false);
            m_UltimoAsiento = s;
            mylo.transform.SetPositionAndRotation(s.position, s.rotation);
            mylo.gameObject.SetActive(true);
            mylo.animador.speed = 1;
            mylo.Sentar();
            m_Estado = Estado.Sentado;
            m_Tiempo = m_SinVer = 0;
            m_Visto = false;
        }

        void EstarSentado(Transform cam)
        {
            m_Tiempo += Time.deltaTime;
            bool ve = Ve(cam, mylo.transform.position, true);
            m_SinVer = ve ? 0 : m_SinVer + Time.deltaTime;
            if (ve && mylo.LoVe(cam, 28f)) m_Visto = true;

            if (ve && Plano(mylo.transform.position - cam.position) < distanciaSusto) { StartCoroutine(Escapar(cam)); return; }
            // Lo has visto y miras a otro lado: ya no está
            if ((m_Visto && m_SinVer > 1.2f) || (m_Tiempo > maximoSentado && !ve)) Ocultar(entreSustos, false);
        }

        IEnumerator Escapar(Transform cam)
        {
            m_Estado = Estado.Preparando;
            mylo.Reir();
            yield return new WaitForSeconds(0.55f);
            var t = mylo.transform;
            Vector3 a = t.position;
            if (!NavMesh.SamplePosition(a + t.forward * 0.75f, out var h, 1.5f, m_Filtro)) { m_Estado = Estado.Sentado; yield break; }
            mylo.Correr();
            for (float k = 0; k < 1; k += Time.deltaTime / 0.28f)
            {
                t.position = Vector3.Lerp(a, h.position, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.18f);
                yield return null;
            }
            t.position = h.position;
            m_Ruta.Clear();
            m_Punto = 0;
            m_Tiempo = m_Paso = 0;
            m_Estado = Estado.Corriendo;
            Huir(cam);
        }
    }
}
