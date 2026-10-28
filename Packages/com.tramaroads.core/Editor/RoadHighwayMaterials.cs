using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads.Editor
{
    /// <summary>Assigns the matching installed pipeline's road materials without editing assets.</summary>
    public static class RoadHighwayMaterials
    {
        private static Material Load(string name)
        {
            bool hdrp = GraphicsSettings.defaultRenderPipeline != null && GraphicsSettings.defaultRenderPipeline.GetType().Name.Contains("HDRenderPipeline");
            string suffix = hdrp ? "HDRP" : "";
            var material = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.tramaroads." + (hdrp ? "hdrp" : "urp") + "/Runtime/Materials/" + name + suffix + ".mat");
            if (material == null) material = AssetDatabase.LoadAssetAtPath<Material>("Assets/" + (hdrp ? "TramaRoadsHDRP" : "TramaRoads") + "/Materials/" + name + suffix + ".mat");
            if (material != null) return material;
            if (!AssetDatabase.IsValidFolder("Assets/TramaRoadsUser")) AssetDatabase.CreateFolder("Assets", "TramaRoadsUser");
            if (!AssetDatabase.IsValidFolder("Assets/TramaRoadsUser/HighwayMaterials")) AssetDatabase.CreateFolder("Assets/TramaRoadsUser", "HighwayMaterials");
            string path = "Assets/TramaRoadsUser/HighwayMaterials/" + name + suffix + ".mat";
            material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find(hdrp ? "HDRP/Lit" : "Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) throw new System.InvalidOperationException("No compatible road material shader is available.");
            material = new Material(shader) { name = "Highway " + name };
            Color color = name == "Asphalt" ? new Color(.12f, .12f, .12f) : name == "PaintYellow" ? Color.yellow : name == "PaintWhite" ? Color.white : new Color(.45f, .45f, .45f);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
        public static void Apply(RoadSection road)
        {
            if (road == null) return;
            road.asphaltMaterial = Load("Asphalt"); road.whiteMarkingMaterial = Load("PaintWhite");
            road.yellowMarkingMaterial = Load("PaintYellow"); road.curbMaterial = Load("Curb"); road.sidewalkMaterial = Load("Sidewalk");
        }
        public static void Apply(RoadNetworkPiece piece)
        {
            if (piece == null) return;
            piece.asphaltMaterial = Load("Asphalt"); piece.markingMaterial = Load("PaintWhite");
            piece.curbMaterial = Load("Curb"); piece.islandMaterial = Load("Sidewalk");
        }
    }
}
