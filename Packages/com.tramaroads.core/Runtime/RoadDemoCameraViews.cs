using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>Named camera viewpoints for example scenes, chosen with on-screen buttons in Play mode.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Demo Camera Views")]
    public sealed class RoadDemoCameraViews : MonoBehaviour
    {
        [Serializable]
        public sealed class View
        {
            public string label = "View";
            public Vector3 position;
            public Vector3 lookAt;
            [Range(20f, 90f)] public float fieldOfView = 55f;
        }

        [Tooltip("Camera moved by the buttons. Empty uses Camera.main.")]
        public Camera targetCamera;
        public List<View> views = new List<View>();
        public int current;
        public bool showButtons = true;
        public string title = "Views";
        public Vector2 panelPosition = new Vector2(12f, 172f);

        public void Show(int index)
        {
            Camera view = targetCamera != null ? targetCamera : Camera.main;
            if (view == null || index < 0 || index >= views.Count)
                return;
            current = index;
            View item = views[index];
            view.transform.position = item.position;
            view.transform.LookAt(item.lookAt);
            view.fieldOfView = item.fieldOfView;
        }

        private void Start()
        {
            if (views.Count > 0)
                Show(Mathf.Clamp(current, 0, views.Count - 1));
        }

        private void OnGUI()
        {
            if (!showButtons || views.Count == 0)
                return;
            const float width = 170f;
            float height = 34f + views.Count * 30f;
            GUILayout.BeginArea(new Rect(panelPosition.x, panelPosition.y, width, height), title, GUI.skin.window);
            for (int i = 0; i < views.Count; i++)
            {
                GUI.enabled = i != current;
                if (GUILayout.Button(views[i].label, GUILayout.Height(24f)))
                    Show(i);
            }
            GUI.enabled = true;
            GUILayout.EndArea();
        }
    }
}
