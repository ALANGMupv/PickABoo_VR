using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PickABoo.Jugador.EditorTools
{
    /// <summary>
    /// Crea las animaciones de las manos tal y como se explica en el PDF "05-objetos parte1" (diapos 35-36):
    /// tres clips de 1 frame por mano (Iddle, Grip y Trigger) con un keyframe en cada articulación de dedo,
    /// y un Animator con un único Blend Tree 2D Freeform Cartesian manejado por los parámetros Grip y Trigger.
    /// Los clips se pueden retocar después a mano en la ventana Animation.
    /// </summary>
    public static class GenerarAnimacionesMano
    {
        const string k_Carpeta = "Assets/PickABoo/Jugador/Manos";
        const string k_Salida = k_Carpeta + "/Animaciones";

        static readonly string[] k_Dedos = { "Thumb", "Index", "Middle", "Ring", "Little" };
        // Grados de cierre por articulación (mismos que usaba ManoMando)
        static readonly float[] k_Angulos = { 70f, 85f, 45f };
        static readonly float[] k_AngulosPulgar = { 20f, 35f, 40f };

        // Cierre (0 abierto .. 1 cerrado) de [pulgar, índice, corazón, anular, meñique]
        // Iddle: mano abierta y relajada, como en la diapositiva del profesor
        static readonly float[] k_Iddle = { 0.05f, 0.03f, 0.05f, 0.07f, 0.09f };
        static readonly float[] k_Grip = { 1f, 1f, 1f, 1f, 1f };
        static readonly float[] k_Trigger = { 0.7f, 1f, 0.3f, 0.3f, 0.3f };

        [MenuItem("PickABoo/Generar animaciones de manos")]
        public static void Generar()
        {
            if (!AssetDatabase.IsValidFolder(k_Salida)) AssetDatabase.CreateFolder(k_Carpeta, "Animaciones");
            GenerarMano(false, "LeftHand", "izda");
            GenerarMano(true, "RightHand", "dcha");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PickABoo] Animaciones de manos generadas en " + k_Salida);
        }

        static void GenerarMano(bool derecha, string modelo, string prefijo)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{k_Carpeta}/{modelo}.fbx");
            if (fbx == null) { Debug.LogError("No se encuentra " + modelo + ".fbx"); return; }

            var iddle = CrearClip(fbx.transform, derecha, $"{prefijo}Iddle", k_Iddle);
            var grip = CrearClip(fbx.transform, derecha, $"{prefijo}Grip", k_Grip);
            var trigger = CrearClip(fbx.transform, derecha, $"{prefijo}Trigger", k_Trigger);

            string ruta = $"{k_Salida}/{modelo}.controller";
            AssetDatabase.DeleteAsset(ruta);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ruta);
            ctrl.AddParameter("Grip", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Trigger", AnimatorControllerParameterType.Float);

            var estado = ctrl.CreateBlendTreeInController("Blend Tree", out BlendTree arbol, 0);
            arbol.blendType = BlendTreeType.FreeformCartesian2D;
            arbol.blendParameter = "Grip";
            arbol.blendParameterY = "Trigger";
            arbol.useAutomaticThresholds = false;
            arbol.AddChild(iddle, new Vector2(0, 0));
            arbol.AddChild(trigger, new Vector2(0, 1));
            arbol.AddChild(grip, new Vector2(1, 0));
            arbol.AddChild(grip, new Vector2(1, 1));
            ctrl.layers[0].stateMachine.defaultState = estado;
            EditorUtility.SetDirty(ctrl);
        }

        static AnimationClip CrearClip(Transform raiz, bool derecha, string nombre, float[] cierre)
        {
            string ruta = $"{k_Salida}/{nombre}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ruta);
            if (clip == null) { clip = new AnimationClip { name = nombre }; AssetDatabase.CreateAsset(clip, ruta); }
            clip.ClearCurves();

            string p = derecha ? "R_" : "L_";
            for (int d = 0; d < 5; d++)
            {
                string[] art = d == 0 ? new[] { "Metacarpal", "Proximal", "Distal" } : new[] { "Proximal", "Intermediate", "Distal" };
                var angulos = d == 0 ? k_AngulosPulgar : k_Angulos;
                for (int a = 0; a < 3; a++)
                {
                    var hueso = Buscar(raiz, p + k_Dedos[d] + art[a]);
                    if (hueso == null) { Debug.LogWarning("Falta el hueso " + p + k_Dedos[d] + art[a]); continue; }
                    Quaternion q = hueso.localRotation * Quaternion.Euler(angulos[a] * cierre[d], 0, 0);
                    string camino = AnimationUtility.CalculateTransformPath(hueso, raiz);
                    Clave(clip, camino, "m_LocalRotation.x", q.x);
                    Clave(clip, camino, "m_LocalRotation.y", q.y);
                    Clave(clip, camino, "m_LocalRotation.z", q.z);
                    Clave(clip, camino, "m_LocalRotation.w", q.w);
                }
            }
            clip.EnsureQuaternionContinuity();
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static void Clave(AnimationClip clip, string camino, string propiedad, float valor)
        {
            clip.SetCurve(camino, typeof(Transform), propiedad, new AnimationCurve(new Keyframe(0f, valor)));
        }

        static Transform Buscar(Transform t, string nombre)
        {
            if (t.name == nombre) return t;
            foreach (Transform c in t) { var r = Buscar(c, nombre); if (r) return r; }
            return null;
        }
    }
}
