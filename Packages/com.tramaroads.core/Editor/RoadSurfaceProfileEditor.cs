using TramaRoads;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadSurfaceProfile))]
    [CanEditMultipleObjects]
    public sealed class RoadSurfaceProfileEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector())
                foreach (Object item in targets) RoadAutoRefresh.Request(item);
            EditorGUILayout.Space();

            foreach (Object selected in targets)
            {
                RoadSurfaceProfile profile = (RoadSurfaceProfile)selected;
                if (!profile.TryValidate(out string message))
                {
                    EditorGUILayout.HelpBox(profile.name + ": " + message, MessageType.Error);
                    continue;
                }

                EditorGUILayout.HelpBox(
                    profile.name + ": values are in range. Empty map slots inherit the shared material's maps.",
                    MessageType.Info);

                ShowTextureImportWarnings(profile);
            }
        }

        private static void ShowTextureImportWarnings(RoadSurfaceProfile profile)
        {
            ShowColorTextureWarning(profile.BaseColorMap, "Base color", shouldBeSrgb: true);
            ShowNormalTextureWarning(profile.NormalMap);
            ShowColorTextureWarning(profile.MaskMap, "Mask", shouldBeSrgb: false);
        }

        private static void ShowColorTextureWarning(Texture2D texture, string label, bool shouldBeSrgb)
        {
            TextureImporter importer = GetTextureImporter(texture);
            if (importer == null || importer.sRGBTexture == shouldBeSrgb)
                return;

            string recommendation = shouldBeSrgb ? "sRGB enabled" : "sRGB disabled (linear data)";
            EditorGUILayout.HelpBox(label + " texture should be imported with " + recommendation + ".", MessageType.Warning);
        }

        private static void ShowNormalTextureWarning(Texture2D texture)
        {
            TextureImporter importer = GetTextureImporter(texture);
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
                EditorGUILayout.HelpBox("Normal texture should use the Normal map import type.", MessageType.Warning);
        }

        private static TextureImporter GetTextureImporter(Texture2D texture)
        {
            if (texture == null)
                return null;

            string assetPath = AssetDatabase.GetAssetPath(texture);
            return string.IsNullOrEmpty(assetPath) ? null : AssetImporter.GetAtPath(assetPath) as TextureImporter;
        }
    }
}
