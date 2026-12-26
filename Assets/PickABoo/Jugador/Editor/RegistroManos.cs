using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Solo en el editor: mientras se juega con las manos, apunta en Logs/manos.csv cómo ven las gafas cada dedo y qué
    /// está haciendo la mano. Sirve para ajustar los gestos con datos reales. Se reescribe en cada Play y no va en la build.
    /// </summary>
    static class RegistroManos
    {
        static StreamWriter s_Archivo;
        static GestosMano[] s_Manos;
        static float s_Siguiente, s_Buscar;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Empezar()
        {
            s_Siguiente = s_Buscar = 0f;
            Application.onBeforeRender += Apuntar;
            EditorApplication.playModeStateChanged += AlCambiar;
        }

        static void AlCambiar(PlayModeStateChange c)
        {
            if (c != PlayModeStateChange.ExitingPlayMode) return;
            Application.onBeforeRender -= Apuntar;
            EditorApplication.playModeStateChanged -= AlCambiar;
            s_Archivo?.Dispose();
            s_Archivo = null;
        }

        static void Apuntar()
        {
            float t = Time.unscaledTime;
            if (t < s_Siguiente) return;
            s_Siguiente = t + 0.05f;
            if (t > s_Buscar)
            {
                s_Buscar = t + 1f;
                s_Manos = Object.FindObjectsByType<GestosMano>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                s_Archivo?.Flush();
            }
            if (s_Manos == null) return;
            foreach (var g in s_Manos)
            {
                if (!g || !g.mano.rastreo) continue;
                bool activa = g.isActiveAndEnabled;
                if (!activa && !g.mano.derecha && s_Archivo == null) continue; // aún no se han usado las manos
                if (s_Archivo == null)
                {
                    if (!activa) continue;
                    Directory.CreateDirectory("Logs");
                    s_Archivo = new StreamWriter("Logs/manos.csv");
                    s_Archivo.WriteLine("t;mano;modo;activa;vista;pulgar;indice;corazon;anular;menique;pinza_cm;pellizco;cuernos;apunta;sostiene");
                }
                var rastreo = g.mano.rastreo;
                var sub = rastreo.subsystem;
                string dedos = ";;;;;", cuernos = "";
                if (activa && sub != null)
                {
                    var h = g.mano.derecha ? sub.rightHand : sub.leftHand;
                    dedos = string.Join(";", Enumerable.Range(0, 5).Select(i => FormaCuernos.Curva(h, (XRHandFingerID)i, out float c) ? N(c) : "")) + ";";
                    if (h.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var a) && h.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var b))
                        dedos += N(Vector3.Distance(a.position, b.position) * 100f);
                    cuernos = FormaCuernos.Es(h) ? "1" : "0";
                }
                var rayo = g.teletransporte.GetComponent<TeletransporteMano>();
                s_Archivo.WriteLine(string.Join(";", N(t), g.mano.derecha ? "D" : "I", XRInputModalityManager.currentInputMode.Value, activa ? 1 : 0,
                    rastreo.handIsTracked ? 1 : 0, dedos, g.pellizco.ReadIsPerformed() ? 1 : 0, cuernos, rayo.Apuntando ? 1 : 0, g.mano.Objeto ? g.mano.Objeto.name : ""));
            }
        }

        static string N(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
    }
}
