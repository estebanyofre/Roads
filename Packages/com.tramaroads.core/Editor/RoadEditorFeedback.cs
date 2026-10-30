using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Shows editor results where the user is looking: a Scene view notification, plus a Console
    /// entry that pings the related object. Batch mode only logs.
    /// </summary>
    public static class RoadEditorFeedback
    {
        public static void Info(string message, Object context = null) => Show(message, context, false);

        public static void Warning(string message, Object context = null) => Show(message, context, true);

        private static void Show(string message, Object context, bool warning)
        {
            if (string.IsNullOrEmpty(message))
                return;
            string text = RoadText.T("common.failed", message);
            if (warning)
                Debug.LogWarning(text, context);
            else
                Debug.Log(text, context);
            if (Application.isBatchMode)
                return;
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                view.ShowNotification(new GUIContent(message), warning ? 4f : 2.5f);
                view.Repaint();
            }
        }
    }
}
