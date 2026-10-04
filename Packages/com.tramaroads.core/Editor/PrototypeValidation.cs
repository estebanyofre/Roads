using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Small integration check for the first visual slice, runnable through Unity CLI.</summary>
    public static class PrototypeValidation
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/TramaRoads/Scenes/VisualDemo.unity", OpenSceneMode.Single);
            Scene original = SceneManager.GetActiveScene();
            Scene scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            GameObject testObject = new GameObject("Prototype validation");
            SceneManager.MoveGameObjectToScene(testObject, scratch);
            RoadSection section = testObject.AddComponent<RoadSection>();
            try
            {
                foreach (float width in new[] { 5f, 10f, 12f })
                {
                    section.laneCount = width >= 10f ? 4 : 2;
                    section.laneWidth = width / section.laneCount;
                    section.length = 30f;
                    section.Rebuild();
                    MeshFilter asphalt = section.GetComponentsInChildren<MeshFilter>().Single(x => x.name == "Asphalt");
                    Require(Mathf.Abs(asphalt.sharedMesh.bounds.size.x - width) < 0.001f, "Incorrect road width: " + width);
                    Require(Mathf.Abs(asphalt.sharedMesh.bounds.size.z - 30f) < 0.001f, "Incorrect road length");
                }

                section.crosswalks.Add(new CrosswalkFeature { distance = 7f });
                section.crosswalks.Add(new CrosswalkFeature { distance = 23f });
                section.speedLimits.Add(new SpeedLimitFeature { distance = 15f, kilometersPerHour = 40 });
                section.Rebuild();
                Require(Count(section, "Crosswalk 0") > 0 && Count(section, "Crosswalk 1") > 0, "Crosswalks must coexist");
                int secondCount = Count(section, "Crosswalk 1");
                section.crosswalks[0].enabled = false;
                section.Rebuild();
                Require(Count(section, "Crosswalk 0") == 0, "Disabled crossing still generated");
                Require(Count(section, "Crosswalk 1") == secondCount, "Other crossing was modified");
                Require(Count(section, "Speed limit 0 (km/h)") == 1, "Speed sign was removed");
                Require(Count(section, "Center dash") > 0, "Center line was removed");

                section.length = 35f;
                Mesh previousAsphalt = section.GetComponentsInChildren<MeshFilter>().Single(x => x.name == "Asphalt").sharedMesh;
                section.Rebuild();
                Require(previousAsphalt == null, "Rebuild retained its old generated mesh");
                Require(section.crosswalks[1].distance == 23f, "Length edit changed an in-range feature position");
                foreach (MeshFilter marking in section.GetComponentsInChildren<MeshFilter>().Where(x => x.name == "Center dash"))
                {
                    Bounds bounds = marking.sharedMesh.bounds;
                    Require(bounds.max.z <= 23f || bounds.min.z >= 25.5f, "Longitudinal line overlaps crossing");
                }

                GameObject previousObject = new GameObject("Connector previous");
                previousObject.transform.SetParent(testObject.transform, false);
                previousObject.transform.SetPositionAndRotation(new Vector3(3f, 0f, -2f), Quaternion.Euler(0f, 25f, 0f));
                RoadSection previous = previousObject.AddComponent<RoadSection>();
                previous.length = 17f;
                previous.laneCount = 2;
                previous.laneWidth = 3f;
                previous.leftSidewalkWidth = 2f;
                previous.rightSidewalkWidth = 2f;

                GameObject curveObject = new GameObject("Connector curve");
                curveObject.transform.SetParent(testObject.transform, false);
                RoadSection curve = curveObject.AddComponent<RoadSection>();
                curve.shape = RoadSectionShape.CircularCurve;
                curve.curveRadius = 18f;
                curve.curveAngleDegrees = 55f;
                curve.laneCount = 2;
                curve.laneWidth = 3f;
                curve.leftSidewalkWidth = 2f;
                curve.rightSidewalkWidth = 2f;
                Require(curve.TryConnectStartTo(previous, out string snapReason), "Compatible connector snap failed: " + snapReason);
                Require(curve.ConnectedFrom == previous, "Persistent upstream connection was not recorded");
                Require(Vector3.Distance(curve.StartConnector.Position, previous.EndConnector.Position) < 0.001f,
                    "Snapped connectors do not share a position");
                Require(Vector3.Dot(curve.StartConnector.OutwardDirection, previous.EndConnector.OutwardDirection) < -0.999f,
                    "Snapped connector orientations are not opposed");
                Require(Mathf.Abs(curve.PathLength - 18f * 55f * Mathf.Deg2Rad) < 0.001f,
                    "Curve path length is incorrect");
                curve.Rebuild();
                MeshFilter curveAsphalt = curve.GetComponentsInChildren<MeshFilter>().Single(x => x.name == "Asphalt");
                Require(curveAsphalt.sharedMesh.vertexCount > 4, "Curve asphalt was not tessellated");

                Vector3 originalCurveStart = curve.StartConnector.Position;
                previous.length = 21f;
                previous.Rebuild();
                Require(Vector3.Distance(curve.StartConnector.Position, previous.EndConnector.Position) < 0.001f,
                    "Rebuilding an upstream section did not propagate its connection");
                Require(Vector3.Distance(curve.StartConnector.Position, originalCurveStart) > 1f,
                    "Upstream length change did not move the connected section");
                Require(!previous.TryConnectStartTo(curve, out string cycleReason) && !string.IsNullOrEmpty(cycleReason),
                    "Connection cycles must be rejected with a reason");

                Vector3 snappedPosition = curve.transform.position;
                Quaternion snappedRotation = curve.transform.rotation;
                curve.laneCount = 4;
                Require(!curve.TrySnapStartTo(previous, out string mismatchReason) && !string.IsNullOrEmpty(mismatchReason),
                    "Incompatible road profiles must be rejected with a reason");
                Require(Vector3.Distance(curve.transform.position, snappedPosition) < 0.001f &&
                        Quaternion.Angle(curve.transform.rotation, snappedRotation) < 0.001f,
                    "Rejected snap modified the section transform");
            }
            finally
            {
                // Dispose temporary meshes from the verification scene before closing it.
                foreach (MeshFilter filter in testObject.GetComponentsInChildren<MeshFilter>())
                    if (filter.sharedMesh != null && !AssetDatabase.Contains(filter.sharedMesh))
                        Object.DestroyImmediate(filter.sharedMesh);
                Object.DestroyImmediate(testObject);
                EditorSceneManager.CloseScene(scratch, true);
                if (original.IsValid()) SceneManager.SetActiveScene(original);
            }

            Scene demo = EditorSceneManager.OpenScene("Assets/TramaRoads/Scenes/VisualDemo.unity", OpenSceneMode.Single);
            RoadSection[] sections = demo.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<RoadSection>()).ToArray();
            Require(sections.Length == 3, "Demo must preserve three connected sections after reload");
            Require(sections.Sum(x => x.crosswalks.Count) == 2, "Demo must preserve both crossing definitions");
            Require(sections.SelectMany(x => x.GetComponentsInChildren<MeshFilter>()).All(x => x.sharedMesh != null), "Missing mesh after reload");
            Require(sections.All(x => x.GetComponent<RoadColliderSettings>() != null),
                "Every demo section must preserve its collider settings");
            Require(sections.SelectMany(x => x.GetComponentsInChildren<MeshCollider>(true)).Count() == 15,
                "Demo must preserve five generated surface colliders per section");
            Require(sections.SelectMany(x => x.GetComponentsInChildren<MeshCollider>(true)).All(x => x.sharedMesh != null),
                "Generated road collider is missing its mesh");
            RoadSection[] ordered = sections.OrderBy(x => x.name).ToArray();
            Require(ordered.All(x => x.surfaceProfile != null),
                "Every demo section must preserve its shared asphalt surface profile");
            Require(ordered.Select(x => x.surfaceProfile).Distinct().Count() == 1,
                "Demo sections must reuse one surface profile instead of duplicating assets");
            Require(ordered[0].surfaceProfile.TryValidate(out string surfaceProfileError),
                "The shared asphalt surface profile is invalid: " + surfaceProfileError);
            Require(ordered[0].surfaceProfile.BaseColorMap != null,
                "The shared asphalt surface profile must preserve its base color map");
            Require(ordered[0].surfaceProfile.NormalMap != null,
                "The shared asphalt surface profile must preserve its prototype normal map");
            Require(ordered[0].surfaceProfile.PuddleMask != null,
                "The shared asphalt surface profile must preserve its puddle mask");
            Require(ordered[0].asphaltMaterial != null &&
                    ordered[0].asphaltMaterial.GetTexture("_OcclusionMap") != null,
                "The URP asphalt material must preserve its prototype AO map");
            Require(ordered[0].asphaltMaterial.shader != null &&
                    ordered[0].asphaltMaterial.shader.name == "Trama Roads/URP/Road Surface",
                "The URP asphalt material must use the Trama Roads puddle shader");
            TextureImporter asphaltNormalImporter = AssetImporter.GetAtPath(
                "Assets/TramaRoads/Textures/Generated/asphalt-normal-v1.png") as TextureImporter;
            TextureImporter asphaltMaskImporter = AssetImporter.GetAtPath(
                "Assets/TramaRoads/Textures/Generated/asphalt-mask-v1.png") as TextureImporter;
            Require(asphaltNormalImporter != null &&
                    asphaltNormalImporter.textureType == TextureImporterType.NormalMap &&
                    !asphaltNormalImporter.sRGBTexture,
                "The asphalt normal map must import as linear NormalMap data");
            Require(asphaltMaskImporter != null && !asphaltMaskImporter.sRGBTexture,
                "The asphalt packed mask must import as linear data");
            Require(ordered.All(x => x.GetComponentsInChildren<MeshRenderer>(true)
                    .Single(renderer => renderer.name == "Asphalt").HasPropertyBlock()),
                "Every asphalt renderer must receive its per-section surface property block");
            MeshRenderer wetAsphalt = ordered[1].GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            MaterialPropertyBlock wetBlock = new MaterialPropertyBlock();
            wetAsphalt.GetPropertyBlock(wetBlock);
            Require(Mathf.Abs(wetBlock.GetFloat("_TramaPuddleCoverage") -
                    ordered[1].wetness * ordered[1].puddleCoverage) < 0.001f,
                "The wet section must preserve its effective puddle coverage");
            Require(wetBlock.GetTexture("_TramaPuddleMask") == ordered[1].surfaceProfile.PuddleMask,
                "The wet section must bind the profile puddle mask through its property block");
            Require(ordered.Count(x => x.shape == RoadSectionShape.CircularCurve) == 1,
                "Demo must preserve one circular curve");
            Require(ordered[0].puddleCoverage == 0f && ordered[1].puddleCoverage > 0.7f &&
                    ordered[2].puddleCoverage == 0f && ordered[1].wetness > 0.7f &&
                    ordered[1].dirtAmount > 0f && ordered[2].dirtAmount > 0.5f,
                "Demo must preserve dry, wet-plus-dirt and dirt surface configurations");
            for (int i = 1; i < ordered.Length; i++)
            {
                Require(Vector3.Distance(ordered[i].StartConnector.Position, ordered[i - 1].EndConnector.Position) < 0.001f,
                    "Demo connector gap between sections " + (i - 1) + " and " + i);
                Require(Vector3.Dot(ordered[i].StartConnector.OutwardDirection, ordered[i - 1].EndConnector.OutwardDirection) < -0.999f,
                    "Demo connector orientation mismatch between sections " + (i - 1) + " and " + i);
                Require(ordered[i].ConnectedFrom == ordered[i - 1],
                    "Demo must preserve its serialized connection chain");
            }

            string root = Directory.GetParent(Application.dataPath).Parent.Parent.FullName;
            string folder = Path.Combine(root, "Reports", "Validation");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "prototype-validation.md"),
                "# Verificación del prototipo\n\n" +
                "- Resultado: PASS.\n- Unity: " + Application.unityVersion + "\n" +
                "- UTC: " + DateTime.UtcNow.ToString("O") + "\n" +
                "- Anchos geométricos: 5, 10 y 12 m. Longitud: 30 m.\n" +
                "- Dos sendas simultáneas; desactivar una preserva la otra, el cartel y las líneas.\n" +
                "- Cambio de longitud preserva posición de señal dentro del tramo.\n" +
                "- Regenerar libera la malla anterior y recorta las líneas ante sendas activas.\n" +
                "- Curva circular teselada y longitud de arco verificadas.\n" +
                "- Conexión persistente propaga cambios aguas abajo; ciclos y perfiles incompatibles se rechazan.\n" +
                "- Estados por sección preservados: seco, húmedo con tierra y tierra.\n" +
                "- Perfil de asfalto compartido preservado y aplicado mediante MaterialPropertyBlock.\n" +
                "- Mapas técnicos normal, AO y máscara de charcos preservados; shader URP específico aplicado.\n" +
                "- Cobertura de charcos efectiva combina humedad y cobertura por sección sin instanciar materiales.\n" +
                "- Quince colliders de superficie preservados: calzada, veredas y cordones por sección.\n" +
                "- Escena reabierta: tres secciones conectadas, una curva, dos sendas y mallas presentes.\n\n" +
                "Alcance: validación de la cadena original. Red y HDRP se verifican en sus informes separados; accesibilidad, colliders simplificados y presupuestos de rendimiento siguen pendientes.\n");
            Debug.Log("TRAMA PROTOTYPE VALIDATION: PASS");
        }

        private static int Count(RoadSection section, string name)
        {
            return section.GetComponentsInChildren<Transform>().Count(x => x.name == name);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
