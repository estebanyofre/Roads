using TramaRoads;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    public sealed class RoadConnectionCreationWindow : EditorWindow
    {
        private RoadSection section;

        [MenuItem("Tools/Trama Roads/Add From Free Connector", false, 2)]
        private static void Open()
        {
            RoadConnectionCreationWindow window = GetWindow<RoadConnectionCreationWindow>();
            window.titleContent = new GUIContent(RoadText.T("connWindow.title"));
            window.section = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<RoadSection>()
                : null;
            window.minSize = new Vector2(300f, 160f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField(RoadText.T("section.addFromFree"), EditorStyles.boldLabel);
            section = (RoadSection)EditorGUILayout.ObjectField(RoadText.T("connWindow.section"), section,
                typeof(RoadSection), true);
            if (section == null)
            {
                EditorGUILayout.HelpBox(RoadText.T("connWindow.pick"), MessageType.Info);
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
                    if (GUILayout.Button(RoadText.T("section.addFromStart"), GUILayout.Height(30f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.Start);
                }
                using (new EditorGUI.DisabledScope(!endAvailable))
                {
                    if (GUILayout.Button(RoadText.T("section.addFromEnd"), GUILayout.Height(30f)))
                        RoadConnectionCreationUtility.ShowCreationMenu(section, RoadConnectorEnd.End);
                }
            }

            if (!startAvailable || !endAvailable)
            {
                string start = RoadText.T("common.start"), end = RoadText.T("common.end");
                string status = !startAvailable && !endAvailable
                    ? start + ": " + startReason + "\n" + end + ": " + endReason
                    : !startAvailable ? start + ": " + startReason : end + ": " + endReason;
                EditorGUILayout.HelpBox(status, MessageType.Info);
            }
            EditorGUILayout.HelpBox(RoadText.T("connWindow.help"), MessageType.None);
        }
    }
}
