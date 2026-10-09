using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadVfxController))]
    public sealed class RoadVfxControllerEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            RoadVfxController controller = (RoadVfxController)target;
            if (controller.profile != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Densidad de ondas de lluvia", EditorStyles.boldLabel);
                using (var profileData = new SerializedObject(controller.profile))
                {
                    profileData.Update();
                    EditorGUILayout.PropertyField(profileData.FindProperty("rainRipples"), new GUIContent("Activar ondas"));
                    EditorGUILayout.PropertyField(profileData.FindProperty("rainImpactsPerSecond"), new GUIContent("Impactos por segundo (tramo)", "Se multiplica por Rainfall, Wetness y Puddle Coverage."));
                    EditorGUILayout.PropertyField(profileData.FindProperty("rippleLifetime"), new GUIContent("Duración de cada onda (s)"));
                    EditorGUILayout.PropertyField(profileData.FindProperty("maximumParticles"), new GUIContent("Máximo de partículas", "Presupuesto compartido por ondas, salpicaduras y polvo."));
                    profileData.ApplyModifiedProperties();
                }
                EditorGUILayout.HelpBox("Estos controles editan el perfil compartido. Duplicalo y reasignalo si querés una densidad distinta solo en esta calle.", MessageType.Info);
                EditorGUILayout.LabelField("Impactos efectivos por segundo", controller.EffectiveRainImpactsPerSecond.ToString("0.##"));
                EditorGUILayout.LabelField("Ondas simultáneas estimadas", controller.EstimatedSteadyStateRainParticles.ToString("0.##"));
                EditorGUILayout.HelpBox("Emisión = impactos/s × Rainfall × Wetness × Puddle Coverage. La estimación se multiplica por la duración; techos, distancia, máscara de charcos y otros efectos pueden reducir las ondas visibles.", MessageType.Info);
                if (controller.profile.rainRipples && controller.EstimatedSteadyStateRainParticles < 2f)
                    EditorGUILayout.HelpBox("La configuración produce menos de dos ondas simultáneas estimadas. Subí impactos/s o revisá Rainfall y los valores Wetness/Puddle Coverage de la calle.", MessageType.Warning);
            }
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
            EditorGUILayout.LabelField("Ondas de lluvia activas", controller.ActiveRainParticleCount.ToString());
        }
    }
}
