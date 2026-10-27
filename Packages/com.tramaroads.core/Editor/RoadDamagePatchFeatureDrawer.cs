using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomPropertyDrawer(typeof(RoadDamagePatchFeature))]
    public sealed class RoadDamagePatchFeatureDrawer : PropertyDrawer
    {
        private static float RowHeight => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
            => property.isExpanded ? 10 * RowHeight : EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            int indent = EditorGUI.indentLevel;
            try
            {
                var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
                property.isExpanded = EditorGUI.Foldout(row, property.isExpanded, label, true);
                if (!property.isExpanded) return;
                EditorGUI.indentLevel++;
                row.y += RowHeight;
                Field(ref row, property, "enabled", "Activo");
                Field(ref row, property, "station", "Centro desde inicio (m)");
                Field(ref row, property, "length", "Largo (m)");
                Field(ref row, property, "lateralOffset", "Desplazamiento lateral (m)");
                Field(ref row, property, "width", "Ancho (m)");
                Field(ref row, property, "depth", "Profundidad (m)");
                Field(ref row, property, "rubbleAmount", "Cantidad de escombros");
                Field(ref row, property, "severe", "Cráter severo");
                Field(ref row, property, "blockTraffic", "Bloqueo físico",
                    "Agrega colliders al parche y los escombros. El daño visual conserva la superficie física de la calle.");
            }
            finally
            {
                EditorGUI.indentLevel = indent;
                EditorGUI.EndProperty();
            }
        }

        private static void Field(ref Rect row, SerializedProperty parent, string name, string label, string tooltip = null)
        {
            EditorGUI.PropertyField(row, parent.FindPropertyRelative(name), new GUIContent(label, tooltip));
            row.y += RowHeight;
        }
    }
}
