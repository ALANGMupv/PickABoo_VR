using UnityEditor;
using UnityEngine;

namespace PickABoo.Sotano
{
    /// <summary>Botones en el Inspector de la puerta para probar los orbes sin jugar las peleas (solo en Play).</summary>
    [CustomEditor(typeof(PuertaSotano))]
    public class PuertaSotanoEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var puerta = (PuertaSotano)target;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Probar los orbes", EditorStyles.boldLabel);
            bool jugando = Application.isPlaying && puerta.gameObject.scene.IsValid();
            if (!jugando) EditorGUILayout.HelpBox("Dale a Play para colocar orbes desde aquí.", MessageType.Info);
            else if (puerta.accesoDePrueba)
                EditorGUILayout.HelpBox("Acceso De Prueba está marcado: la puerta deja pasar aunque falten orbes.", MessageType.Warning);

            using (new EditorGUI.DisabledScope(!jugando))
            {
                foreach (var h in puerta.huecos)
                    using (new EditorGUI.DisabledScope(jugando && puerta.TieneOrbe(h.jefe)))
                        if (GUILayout.Button("Colocar orbe de " + h.jefe)) puerta.ColocarOrbe(h.jefe);
                if (GUILayout.Button("Quitar orbes y cerrar")) puerta.QuitarOrbes();
            }
        }
    }
}
