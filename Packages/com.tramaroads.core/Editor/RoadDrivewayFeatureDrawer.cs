using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomPropertyDrawer(typeof(RoadDrivewayFeature))]
    public sealed class RoadDrivewayFeatureDrawer : PropertyDrawer
    {
        private const int Rows = 8;
        private static float RowHeight => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
            => property.isExpanded ? Rows * RowHeight : EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            int previousIndent = EditorGUI.indentLevel;
            try
            {
                Rect row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
                property.isExpanded = EditorGUI.Foldout(row, property.isExpanded, label, true);
                if (!property.isExpanded) return;
                EditorGUI.indentLevel++;
                row.y += RowHeight;
                Field(ref row, property, "enabled", "Activa");
                SerializedProperty side = property.FindPropertyRelative("side");
                side.enumValueIndex = EditorGUI.Popup(row, new GUIContent("Lado", "Visto hacia el final de la sección."), side.enumValueIndex,
                    new[] { new GUIContent("Izquierda"), new GUIContent("Derecha") });
                row.y += RowHeight;
                Field(ref row, property, "station", "Centro desde inicio (m)", "Centro de la apertura medido sobre la distancia horizontal del recorrido.");
                Field(ref row, property, "width", "Ancho libre (m)", "Apertura del cordón a lo largo de la calle. Mínimo técnico: 0,5 m.");
                Field(ref row, property, "transitionLength", "Transición por extremo (m)", "Longitud adicional a cada lado de la apertura. Mínimo técnico: 0,1 m para evitar un escalón abrupto.");
                Field(ref row, property, "height", "Altura exterior (m)", "Altura de la rampa en el borde exterior de la vereda: 0 a 0,12 m. No constituye una validación de accesibilidad.");
                EditorGUI.LabelField(row, "Lados vistos hacia el final de la sección.", EditorStyles.miniLabel);
            }
            finally
            {
                EditorGUI.indentLevel = previousIndent;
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
