using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadVfxController))]
    public sealed class RoadVfxControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            RoadVfxController controller = (RoadVfxController)target;
            EditorGUILayout.HelpBox("Las ruedas llaman EmitWheelContact con su identificador, estación y velocidad. Agua y polvo se regulan con Wetness y Dirt amount del tramo. No se modifica Terrain.", MessageType.Info);
            if (!string.IsNullOrEmpty(controller.Diagnostic)) EditorGUILayout.HelpBox(controller.Diagnostic, MessageType.Warning);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (GUILayout.Button("Previsualizar lluvia durante 1 segundo"))
                {
                    Camera camera = controller.viewCamera != null ? controller.viewCamera : SceneView.lastActiveSceneView?.camera;
                    if (camera != null)
                        for (int i = 0; i < 60; i++) controller.Simulate(1f / 60f, camera);
                    SceneView.RepaintAll();
                }
                if (GUILayout.Button("Limpiar previsualización")) controller.ClearEffects();
            }
            EditorGUILayout.LabelField("Partículas activas", controller.ActiveParticleCount.ToString());
        }
    }
}
