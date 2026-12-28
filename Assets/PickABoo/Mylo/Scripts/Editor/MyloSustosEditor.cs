using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace PickABoo.Mylo
{
    [CustomEditor(typeof(MyloSustos))]
    public class MyloSustosEditor : Editor
    {
        const string k_Ruta = "Assets/PickABoo/Mylo/Navegacion_Mylo.asset";

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var m = (MyloSustos)target;
            EditorGUILayout.Space();
            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("Probar a Mylo", "Ahora: " + m.EstadoActual, EditorStyles.boldLabel);
                if (GUILayout.Button("Que corra ahora")) m.CorrerAhora();
                if (GUILayout.Button("Que se siente en un sillón ahora")) m.SentarseAhora();
                Repaint();
            }
            else if (GUILayout.Button("Rehacer por dónde puede correr")) Navegacion(m);
        }

        /// <summary>Calcula por dónde cabe Mylo, contando paredes (colisiones) y muebles (también los que no tienen colisión).</summary>
        public static NavMeshData Navegacion(MyloSustos m)
        {
            var fuentes = new List<NavMeshBuildSource>();
            var marcas = new List<NavMeshBuildMarkup>();
            foreach (var raiz in m.gameObject.scene.GetRootGameObjects().Where(r => r.activeInHierarchy && (r.name == "Casa" || r.name == "AparicionJefes" || r.name == "PuertaSotano")))
            {
                var l = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(raiz.transform, 1, NavMeshCollectGeometry.PhysicsColliders, 0, marcas, l);
                fuentes.AddRange(l);
                var muebles = raiz.transform.Find("Muebles");
                if (!muebles) continue;
                NavMeshBuilder.CollectSources(muebles, ~0, NavMeshCollectGeometry.RenderMeshes, 0, marcas, l);
                fuentes.AddRange(l);
            }
            var ajustes = NavMesh.GetSettingsByID(MyloSustos.Agente(m.agente));
            var zona = new Bounds(new Vector3(0, 0.3f, 2.3f), new Vector3(52, 2.4f, 34));
            var datos = NavMeshBuilder.BuildNavMeshData(ajustes, fuentes, zona, Vector3.zero, Quaternion.identity);
            var viejo = AssetDatabase.LoadAssetAtPath<NavMeshData>(k_Ruta);
            if (viejo) { EditorUtility.CopySerialized(datos, viejo); datos = viejo; }
            else AssetDatabase.CreateAsset(datos, k_Ruta);
            AssetDatabase.SaveAssets();
            m.navegacion = datos;
            EditorUtility.SetDirty(m);
            EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            return datos;
        }
    }
}
