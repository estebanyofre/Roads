using TramaRoads;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    public sealed class RoadConnectionCreationWindow : EditorWindow
    {
        private RoadSection section;

        [MenuItem("Tools/Trama Roads/Crear desde una conexión libre")]
        private static void Open()
        {
            RoadConnectionCreationWindow window = GetWindow<RoadConnectionCreationWindow>();
            window.titleContent = new GUIContent("Conexiones de calle");
            window.section = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<RoadSection>()
                : null;
            window.minSize = new Vector2(300f, 160f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Agregar desde una conexión libre", EditorStyles.boldLabel);
            section = (RoadSection)EditorGUILayout.ObjectField("Tramo", section,
                typeof(RoadSection), true);
            if (section == null)
            {
                EditorGUILayout.HelpBox("Selecciona un tramo de calle de la escena.", MessageType.Info);
                return;
            }

            bool startAvailable = RoadConnectionCreationUtility.TryValidateSource(
                section, RoadConnectorEnd.Start, out string startReason);
            bool endAvailable = RoadConnectionCreationUtility.TryValidateSource(
                section, RoadConnectorEnd.End, out string endReason);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!startAvailable))
                {
                    if (GUILayout.Button("Agregar desde inicio", GUILayout.Height(30f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.Start);
                }
                using (new EditorGUI.DisabledScope(!endAvailable))
                {
                    if (GUILayout.Button("Agregar desde final", GUILayout.Height(30f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.End);
                }
            }

            if (!startAvailable || !endAvailable)
            {
                string status = !startAvailable && !endAvailable
                    ? "Inicio: " + startReason + "\nFinal: " + endReason
                    : !startAvailable ? "Inicio: " + startReason : "Final: " + endReason;
                EditorGUILayout.HelpBox(status, MessageType.Info);
            }
            EditorGUILayout.HelpBox(
                "Los cruces comparten el plano inclinado del tramo. Puentes y túneles muestran su geometría al crearse; el terreno no se modifica y el gálibo se configura en el inspector.",
                MessageType.None);
        }
    }
}
