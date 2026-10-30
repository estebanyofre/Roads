using System;
using System.Collections.Generic;
using System.Linq;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Adds a small, pipeline-aware starter network to the active scene. Optional visual-package
    /// materials are reused; Core-only projects receive persistent fallback materials under
    /// Assets/TramaRoadsUser/StarterMaterials. Those material assets remain after Undo.
    /// </summary>
    public static class RoadPackageStarter
    {
        private const string UndoName = "Create Trama Roads Starter Network";
        private const string FallbackMaterialFolder = "Assets/TramaRoadsUser/StarterMaterials";
        private const string UrpMaterialFolder = "Packages/com.tramaroads.urp/Runtime/Materials";
        private const string HdrpMaterialFolder = "Packages/com.tramaroads.hdrp/Runtime/Materials";
        private const string UrpSurfaceProfilePath = "Packages/com.tramaroads.urp/Runtime/Surfaces/AsphaltSurfaceProfile.asset";
        private const string HdrpSurfaceProfilePath = "Packages/com.tramaroads.hdrp/Runtime/Surfaces/AsphaltHDRPSurfaceProfile.asset";
        private const string UrpRoadShaderName = "Trama Roads/URP/Road Surface";
        private const string HdrpRoadShaderName = "Trama Roads/HDRP/Road Surface";

        private enum PipelineKind
        {
            BuiltIn,
            Universal,
            HighDefinition
        }

        private sealed class MaterialPlan
        {
            public PipelineKind Pipeline;
            public string PipelineLabel;
            public Shader FallbackShader;
            public Material[] Materials;
            public RoadSurfaceProfile SurfaceProfile;
            public bool UsesPackageMaterials;
            public readonly List<string> CreatedAssetPaths = new List<string>();
        }

        private sealed class ExistingSceneSnapshot
        {
            public readonly List<SectionSnapshot> Sections = new List<SectionSnapshot>();
            public readonly List<JunctionSnapshot> Junctions = new List<JunctionSnapshot>();
            public readonly List<StructureSnapshot> Structures = new List<StructureSnapshot>();
            public string[] NetworkNodeIds = Array.Empty<string>();
            public string[] NetworkConnectionIds = Array.Empty<string>();
        }

        private sealed class SectionSnapshot
        {
            public RoadSection Section;
            public string StableId;
            public RoadSection ConnectedFrom;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public Mesh[] GeneratedMeshes;
        }

        private sealed class JunctionSnapshot
        {
            public RoadJunction Junction;
            public string StableId;
            public string[] AccessIds;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        private sealed class StructureSnapshot
        {
            public RoadStructureSpan Structure;
            public string StableId;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        [MenuItem("Tools/Trama Roads/Create Starter Roads")]
        public static void CreateStarterRoads()
        {
            if (!TryCreateStarterRoads(out GameObject root, out string reason))
            {
                Debug.LogError("Trama Roads starter: " + reason);
                if (Application.isBatchMode)
                    throw new InvalidOperationException(reason);
                EditorUtility.DisplayDialog("Trama Roads", reason, "OK");
                return;
            }

            if (!Application.isBatchMode)
            {
                Selection.activeGameObject = root;
                EditorGUIUtility.PingObject(root);
            }
            Debug.Log(reason, root);
        }

        /// <summary>
        /// Creates the starter roads in the active scene and returns their root for CLI acceptance.
        /// A successful call returns a concise description in <paramref name="reason"/> as well.
        /// </summary>
        public static bool TryCreateStarterRoads(out GameObject root, out string reason)
        {
            root = null;
            reason = null;

            if (!TryGetActiveScene(out Scene scene, out reason))
                return false;

            RoadNetwork[] existingNetworks = GetSceneNetworks(scene);
            if (existingNetworks.Length > 1)
            {
                reason = "La escena activa contiene más de un RoadNetwork. Resuelve esa ambigüedad antes de crear la red inicial.";
                return false;
            }

            if (!TryBuildMaterialPlan(out MaterialPlan materialPlan, out reason))
                return false;

            if (!materialPlan.UsesPackageMaterials && !CanCreateFallbackMaterials(out reason))
                return false;

            ExistingSceneSnapshot before = CaptureExistingScene(scene, existingNetworks.FirstOrDefault());
            Vector3 origin = FindStarterOrigin(scene);
            string rootName = GetUniqueRootName(scene, "Trama Roads Starter Network");

            if (!materialPlan.UsesPackageMaterials && !CreateFallbackMaterials(materialPlan, out reason))
            {
                DeleteCreatedMaterialAssets(materialPlan);
                return false;
            }

            int undoGroup = -1;
            GameObject stagedRoot = null;
            try
            {
                Undo.IncrementCurrentGroup();
                undoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(UndoName);

                RecordExistingSceneForUndo(scene, existingNetworks.FirstOrDefault());

                stagedRoot = new GameObject(rootName);
                SceneManager.MoveGameObjectToScene(stagedRoot, scene);
                stagedRoot.transform.SetPositionAndRotation(origin, Quaternion.identity);

                RoadSection first = CreateSection(stagedRoot.transform, "Road 01", Vector3.zero, materialPlan, true);
                if (!first.TryRebuild(out string firstError))
                    throw new InvalidOperationException("No se pudo generar la primera calle: " + firstError);

                RoadSection second = CreateSection(stagedRoot.transform, "Road 02", new Vector3(0f, 0f, 20f), materialPlan, false);
                if (!second.TryConnectStartTo(first, out string connectionError))
                    throw new InvalidOperationException("No se pudo conectar la segunda calle: " + connectionError);
                if (!second.TryRebuild(out string secondError))
                    throw new InvalidOperationException("No se pudo generar la segunda calle: " + secondError);

                RoadNetwork network = existingNetworks.FirstOrDefault();
                if (network == null)
                    network = stagedRoot.AddComponent<RoadNetwork>();

                network.SynchronizeFromLegacyConnections();
                Undo.FlushUndoRecordObjects();

                if (!network.TryValidateTopology(out string topologyError))
                    throw new InvalidOperationException("La red creada no pasó la validación de topología: " + topologyError);
                if (!TryVerifyExistingScenePreserved(before, network, out string preservationError))
                    throw new InvalidOperationException(preservationError);

                MarkGraphOwnersDirty(scene, network);
                RegisterCreatedMeshesAndRoot(stagedRoot);
                Undo.CollapseUndoOperations(undoGroup);
                EditorSceneManager.MarkSceneDirty(scene);
                SceneView.RepaintAll();

                root = stagedRoot;
                reason = BuildSuccessMessage(root, origin, materialPlan, existingNetworks.Length != 0);
                return true;
            }
            catch (Exception exception)
            {
                var rollbackFailures = new List<string>();
                if (undoGroup >= 0)
                {
                    try
                    {
                        Undo.RevertAllDownToGroup(undoGroup);
                    }
                    catch (Exception rollbackException)
                    {
                        rollbackFailures.Add("Undo rollback: " + rollbackException.Message);
                    }
                }
                if (stagedRoot != null)
                {
                    try
                    {
                        UnityEngine.Object.DestroyImmediate(stagedRoot);
                    }
                    catch (Exception rollbackException)
                    {
                        rollbackFailures.Add("Scene cleanup: " + rollbackException.Message);
                    }
                }
                try
                {
                    DeleteCreatedMaterialAssets(materialPlan);
                }
                catch (Exception rollbackException)
                {
                    rollbackFailures.Add("Material cleanup: " + rollbackException.Message);
                }
                root = null;
                reason = "No se creó la red inicial; la escena se revirtió. " + exception.Message;
                if (rollbackFailures.Count != 0)
                    reason += " Fallos durante la reversión: " + string.Join("; ", rollbackFailures);
                return false;
            }
        }

        /// <summary>
        /// Materials for a new standalone road: copied from an existing road in the scene, else the
        /// installed URP/HDRP visual package, else reused or newly created Starter Lit materials.
        /// Order: asphalt, sidewalk, curb, white paint, yellow paint, sign border, sign text.
        /// </summary>
        internal static bool TryResolveDefaultMaterials(Scene scene, out Material[] materials,
            out RoadSurfaceProfile surfaceProfile, out string reason)
        {
            materials = null;
            surfaceProfile = null;
            RoadSection template = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == scene && section.asphaltMaterial != null)
                .OrderBy(section => section.StableId, StringComparer.Ordinal)
                .FirstOrDefault();
            if (template != null)
            {
                materials = new[]
                {
                    template.asphaltMaterial, template.sidewalkMaterial, template.curbMaterial,
                    template.whiteMarkingMaterial, template.yellowMarkingMaterial,
                    template.signBorderMaterial, template.signTextMaterial
                };
                surfaceProfile = template.surfaceProfile;
                reason = null;
                return true;
            }

            if (!TryBuildMaterialPlan(out MaterialPlan plan, out reason))
                return false;
            if (!plan.UsesPackageMaterials)
            {
                string[] names = { "Asphalt", "Sidewalk", "Curb", "PaintWhite", "PaintYellow", "SignRed", "SignText" };
                Material[] existing = names
                    .Select(name => AssetDatabase.LoadAssetAtPath<Material>(FallbackMaterialFolder + "/Starter" + name + ".mat"))
                    .ToArray();
                if (existing.All(material => material != null && IsShaderCompatible(material.shader, plan.Pipeline)))
                    plan.Materials = existing;
                else if (!CanCreateFallbackMaterials(out reason) || !CreateFallbackMaterials(plan, out reason))
                {
                    DeleteCreatedMaterialAssets(plan);
                    return false;
                }
            }
            materials = plan.Materials;
            surfaceProfile = plan.SurfaceProfile;
            return true;
        }

        internal static void ApplyMaterials(RoadSection section, Material[] materials, RoadSurfaceProfile surfaceProfile)
        {
            if (section == null || materials == null || materials.Length < 7)
                return;
            section.asphaltMaterial = materials[0];
            section.sidewalkMaterial = materials[1];
            section.curbMaterial = materials[2];
            section.whiteMarkingMaterial = materials[3];
            section.yellowMarkingMaterial = materials[4];
            section.signBorderMaterial = materials[5];
            section.signTextMaterial = materials[6];
            section.surfaceProfile = surfaceProfile;
        }

        private static bool TryGetActiveScene(out Scene scene, out string reason)
        {
            scene = SceneManager.GetActiveScene();
            reason = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                reason = "La red inicial solo se puede crear en modo Edición.";
                return false;
            }

            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
            {
                reason = "La escena activa no es una escena cargada normal. Activa una escena del proyecto e inténtalo de nuevo.";
                return false;
            }

            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                reason = "No se crean calles desde la etapa de edición de Prefab. Vuelve a una escena normal e inténtalo de nuevo.";
                return false;
            }

            return true;
        }

        private static bool TryBuildMaterialPlan(out MaterialPlan plan, out string reason)
        {
            plan = null;
            reason = null;

            RenderPipelineAsset activePipeline = QualitySettings.renderPipeline;
            if (activePipeline == null)
                activePipeline = GraphicsSettings.defaultRenderPipeline;

            PipelineKind kind;
            string label;
            if (activePipeline == null)
            {
                kind = PipelineKind.BuiltIn;
                label = "Built-in";
            }
            else
            {
                string typeName = activePipeline.GetType().FullName ?? activePipeline.GetType().Name;
                if (typeName.IndexOf("UniversalRenderPipeline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    kind = PipelineKind.Universal;
                    label = "URP";
                }
                else if (typeName.IndexOf("HDRenderPipeline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    kind = PipelineKind.HighDefinition;
                    label = "HDRP";
                }
                else
                {
                    reason = "El pipeline activo " + typeName + " no es URP ni HDRP. El starter solo elige materiales para Built-in, URP o HDRP.";
                    return false;
                }
            }

            plan = new MaterialPlan
            {
                Pipeline = kind,
                PipelineLabel = label,
                Materials = new Material[7]
            };

            string[] packagePaths = GetOptionalMaterialPaths(kind);
            Material[] packageMaterials = packagePaths.Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray();
            if (packageMaterials.Length == 7 && packageMaterials.All(material => material != null) &&
                packageMaterials.All(material => IsShaderCompatible(material.shader, kind)))
            {
                plan.Materials = packageMaterials;
                plan.UsesPackageMaterials = true;
                string expectedRoadShader = kind == PipelineKind.HighDefinition
                    ? HdrpRoadShaderName : kind == PipelineKind.Universal ? UrpRoadShaderName : null;
                if (!string.IsNullOrEmpty(expectedRoadShader) &&
                    packageMaterials[0].shader.name == expectedRoadShader)
                {
                    string profilePath = kind == PipelineKind.HighDefinition
                        ? HdrpSurfaceProfilePath : UrpSurfaceProfilePath;
                    RoadSurfaceProfile profile = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(profilePath);
                    if (profile != null && profile.TryValidate(out _))
                        plan.SurfaceProfile = profile;
                }
                return true;
            }

            string fallbackShaderName = kind == PipelineKind.HighDefinition
                ? "HDRP/Lit" : kind == PipelineKind.Universal ? "Universal Render Pipeline/Lit" : "Standard";
            Shader fallback = Shader.Find(fallbackShaderName);
            if (!IsShaderCompatible(fallback, kind))
            {
                reason = "No se encontró un shader Lit compatible con el pipeline activo " + label +
                         " (se buscó “" + fallbackShaderName + "”). Instala/activa el pipeline correspondiente antes de crear calles.";
                plan = null;
                return false;
            }

            plan.FallbackShader = fallback;
            return true;
        }

        private static string[] GetOptionalMaterialPaths(PipelineKind kind)
        {
            string folder = kind == PipelineKind.HighDefinition
                ? HdrpMaterialFolder : kind == PipelineKind.Universal ? UrpMaterialFolder : null;
            if (folder == null)
                return Array.Empty<string>();

            string suffix = kind == PipelineKind.HighDefinition ? "HDRP" : string.Empty;
            return new[]
            {
                folder + "/Asphalt" + suffix + ".mat",
                folder + "/Sidewalk" + suffix + ".mat",
                folder + "/Curb" + suffix + ".mat",
                folder + "/PaintWhite" + suffix + ".mat",
                folder + "/PaintYellow" + suffix + ".mat",
                folder + "/SignRed" + suffix + ".mat",
                folder + "/SignText" + suffix + ".mat"
            };
        }

        private static bool IsShaderCompatible(Shader shader, PipelineKind pipeline)
        {
            if (shader == null)
                return false;
            if (pipeline == PipelineKind.BuiltIn)
                return shader.name == "Standard";

            string expectedTag = pipeline == PipelineKind.HighDefinition
                ? "HDRenderPipeline" : "UniversalPipeline";
            ShaderTagId renderPipelineTag = new ShaderTagId("RenderPipeline");
            for (int i = 0; i < shader.subshaderCount; i++)
            {
                string value = shader.FindSubshaderTagValue(i, renderPipelineTag).name;
                if (string.Equals(value, expectedTag, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool CanCreateFallbackMaterials(out string reason)
        {
            reason = null;
            string[] folders = { "Assets/TramaRoadsUser", FallbackMaterialFolder };
            foreach (string folder in folders)
            {
                if (AssetDatabase.IsValidFolder(folder))
                    continue;
                if (AssetDatabase.LoadMainAssetAtPath(folder) != null)
                {
                    reason = "No se puede crear el starter porque “" + folder + "” ya está ocupado por un asset que no es una carpeta.";
                    return false;
                }
            }
            return true;
        }

        private static bool CreateFallbackMaterials(MaterialPlan plan, out string reason)
        {
            reason = null;
            try
            {
                EnsureAssetFolder(FallbackMaterialFolder);
                string[] names = { "Asphalt", "Sidewalk", "Curb", "PaintWhite", "PaintYellow", "SignRed", "SignText" };
                Color[] colors =
                {
                    new Color(0.22f, 0.23f, 0.24f, 1f),
                    new Color(0.60f, 0.59f, 0.55f, 1f),
                    new Color(0.38f, 0.38f, 0.36f, 1f),
                    new Color(0.92f, 0.91f, 0.85f, 1f),
                    new Color(0.95f, 0.68f, 0.10f, 1f),
                    new Color(0.76f, 0.08f, 0.06f, 1f),
                    new Color(0.035f, 0.035f, 0.035f, 1f)
                };

                for (int i = 0; i < names.Length; i++)
                {
                    string path = AssetDatabase.GenerateUniqueAssetPath(
                        FallbackMaterialFolder + "/Starter" + names[i] + ".mat");
                    Material material = new Material(plan.FallbackShader) { name = "Starter " + names[i] };
                    SetMaterialColor(material, colors[i]);
                    if (material.HasProperty("_Smoothness"))
                        material.SetFloat("_Smoothness", i == 0 ? 0.16f : 0.08f);
                    if (material.HasProperty("_Metallic"))
                        material.SetFloat("_Metallic", 0f);
                    AssetDatabase.CreateAsset(material, path);
                    plan.CreatedAssetPaths.Add(path);
                    AssetDatabase.SaveAssetIfDirty(material);
                    plan.Materials[i] = material;
                }
                return true;
            }
            catch (Exception exception)
            {
                reason = "No se pudieron preparar los materiales Lit del starter: " + exception.Message;
                return false;
            }
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        private static void EnsureAssetFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;

            int separator = folder.LastIndexOf('/');
            string parent = folder.Substring(0, separator);
            string name = folder.Substring(separator + 1);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureAssetFolder(parent);
            string guid = AssetDatabase.CreateFolder(parent, name);
            if (string.IsNullOrEmpty(guid) || !AssetDatabase.IsValidFolder(folder))
                throw new InvalidOperationException("No se pudo crear la carpeta de materiales " + folder + ".");
        }

        private static RoadSection CreateSection(Transform parent, string name, Vector3 localPosition,
            MaterialPlan materialPlan, bool includeFeatures)
        {
            var sectionObject = new GameObject(name);
            sectionObject.transform.SetParent(parent, false);
            sectionObject.transform.localPosition = localPosition;
            sectionObject.transform.localRotation = Quaternion.identity;
            sectionObject.transform.localScale = Vector3.one;

            RoadSection section = sectionObject.AddComponent<RoadSection>();
            section.shape = RoadSectionShape.Straight;
            section.length = 20f;
            section.laneCount = 2;
            section.laneWidth = 3.2f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            section.centerLine = CenterLineStyle.Dashed;
            section.centerLineColor = RoadLineColor.Yellow;
            section.laneDividerLines = true;
            section.asphaltMaterial = materialPlan.Materials[0];
            section.sidewalkMaterial = materialPlan.Materials[1];
            section.curbMaterial = materialPlan.Materials[2];
            section.whiteMarkingMaterial = materialPlan.Materials[3];
            section.yellowMarkingMaterial = materialPlan.Materials[4];
            section.signBorderMaterial = materialPlan.Materials[5];
            section.signTextMaterial = materialPlan.Materials[6];
            section.surfaceProfile = materialPlan.SurfaceProfile;
            section.wetness = 0f;
            section.dirtAmount = 0f;
            section.puddleCoverage = 0f;

            if (includeFeatures)
            {
                section.crosswalks = new List<CrosswalkFeature>
                {
                    new CrosswalkFeature { distance = 7.5f, depth = 2.5f }
                };
                section.speedLimits = new List<SpeedLimitFeature>
                {
                    new SpeedLimitFeature { kilometersPerHour = 40, distance = 14f }
                };
            }
            else
            {
                section.crosswalks = new List<CrosswalkFeature>();
                section.speedLimits = new List<SpeedLimitFeature>();
            }

            sectionObject.AddComponent<RoadColliderSettings>();
            return section;
        }

        private static bool TryVerifyExistingScenePreserved(ExistingSceneSnapshot snapshot,
            RoadNetwork network, out string reason)
        {
            reason = null;
            foreach (SectionSnapshot item in snapshot.Sections)
            {
                if (item.Section == null || item.Section.ConnectedFrom != item.ConnectedFrom ||
                    !SameTransform(item.Section.transform, item.Position, item.Rotation, item.Scale) ||
                    !SameMeshes(item.Section.GetGeneratedMeshesSnapshot(), item.GeneratedMeshes))
                {
                    reason = "La operación detectó un cambio en una calle existente; se cancela para conservar su geometría y su cadena.";
                    return false;
                }
                if (!string.IsNullOrEmpty(item.StableId) &&
                    ReadSerializedString(item.Section, "stableId") != item.StableId)
                {
                    reason = "La sincronización habría cambiado la identidad de una calle existente; se cancela para preservarla.";
                    return false;
                }
            }

            foreach (JunctionSnapshot item in snapshot.Junctions)
            {
                if (item.Junction == null ||
                    !SameTransform(item.Junction.transform, item.Position, item.Rotation, item.Scale))
                {
                    reason = "La operación detectó un cambio en un cruce existente; se cancela para conservarlo.";
                    return false;
                }
                if (!string.IsNullOrEmpty(item.StableId) &&
                    ReadSerializedString(item.Junction, "stableId") != item.StableId)
                {
                    reason = "La sincronización habría cambiado la identidad de un cruce existente; se cancela para preservarla.";
                    return false;
                }
                string[] currentAccessIds = ReadSerializedStringList(item.Junction, "accesses", "stableId");
                if (item.AccessIds.Length != currentAccessIds.Length)
                {
                    reason = "La sincronización habría cambiado la cantidad de accesos de un cruce existente; se cancela para preservarlo.";
                    return false;
                }
                for (int i = 0; i < item.AccessIds.Length; i++)
                {
                    if (!string.IsNullOrEmpty(item.AccessIds[i]) && item.AccessIds[i] != currentAccessIds[i])
                    {
                        reason = "La sincronización habría cambiado la identidad de un acceso existente; se cancela para preservarla.";
                        return false;
                    }
                }
            }

            foreach (StructureSnapshot item in snapshot.Structures)
            {
                if (item.Structure == null ||
                    !SameTransform(item.Structure.transform, item.Position, item.Rotation, item.Scale))
                {
                    reason = "La operación detectó un cambio en una estructura existente; se cancela para conservarla.";
                    return false;
                }
                if (!string.IsNullOrEmpty(item.StableId) &&
                    ReadSerializedString(item.Structure, "stableId") != item.StableId)
                {
                    reason = "La sincronización habría cambiado la identidad de una estructura existente; se cancela para preservarla.";
                    return false;
                }
            }

            HashSet<string> nodeIds = new HashSet<string>((network.Nodes ?? Array.Empty<RoadNode>())
                .Where(node => node != null).Select(node => node.Id).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            HashSet<string> connectionIds = new HashSet<string>((network.Connections ?? Array.Empty<RoadNetwork.Connection>())
                .Where(connection => connection != null).Select(connection => connection.Id)
                .Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            if (snapshot.NetworkNodeIds.Any(id => !nodeIds.Contains(id)) ||
                snapshot.NetworkConnectionIds.Any(id => !connectionIds.Contains(id)))
            {
                reason = "La sincronización habría eliminado una identidad o conexión de la red existente; se cancela para preservarla.";
                return false;
            }

            return true;
        }

        private static ExistingSceneSnapshot CaptureExistingScene(Scene scene, RoadNetwork network)
        {
            var snapshot = new ExistingSceneSnapshot();
            foreach (RoadSection section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                         .Where(section => section != null && section.gameObject.scene == scene))
            {
                snapshot.Sections.Add(new SectionSnapshot
                {
                    Section = section,
                    StableId = ReadSerializedString(section, "stableId"),
                    ConnectedFrom = section.ConnectedFrom,
                    Position = section.transform.position,
                    Rotation = section.transform.rotation,
                    Scale = section.transform.localScale,
                    GeneratedMeshes = section.GetGeneratedMeshesSnapshot()
                });
            }

            foreach (RoadJunction junction in UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                         .Where(junction => junction != null && junction.gameObject.scene == scene))
            {
                snapshot.Junctions.Add(new JunctionSnapshot
                {
                    Junction = junction,
                    StableId = ReadSerializedString(junction, "stableId"),
                    AccessIds = ReadSerializedStringList(junction, "accesses", "stableId"),
                    Position = junction.transform.position,
                    Rotation = junction.transform.rotation,
                    Scale = junction.transform.localScale
                });
            }

            foreach (RoadStructureSpan structure in UnityEngine.Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                         .Where(structure => structure != null && structure.gameObject.scene == scene))
            {
                snapshot.Structures.Add(new StructureSnapshot
                {
                    Structure = structure,
                    StableId = ReadSerializedString(structure, "stableId"),
                    Position = structure.transform.position,
                    Rotation = structure.transform.rotation,
                    Scale = structure.transform.localScale
                });
            }

            if (network != null)
            {
                snapshot.NetworkNodeIds = (network.Nodes ?? Array.Empty<RoadNode>())
                    .Where(node => node != null).Select(node => node.Id)
                    .Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
                snapshot.NetworkConnectionIds = (network.Connections ?? Array.Empty<RoadNetwork.Connection>())
                    .Where(connection => connection != null).Select(connection => connection.Id)
                    .Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
            }

            return snapshot;
        }

        private static string ReadSerializedString(UnityEngine.Object target, string propertyName)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            return property != null ? property.stringValue : null;
        }

        private static string[] ReadSerializedStringList(UnityEngine.Object target, string listPropertyName,
            string elementPropertyName)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty list = serialized.FindProperty(listPropertyName);
            if (list == null || !list.isArray)
                return Array.Empty<string>();

            var result = new string[list.arraySize];
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                SerializedProperty property = element.FindPropertyRelative(elementPropertyName);
                result[i] = property != null ? property.stringValue : null;
            }
            return result;
        }

        private static bool SameTransform(Transform target, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            return target != null &&
                   (target.position - position).sqrMagnitude <= 0.00000001f &&
                   Quaternion.Angle(target.rotation, rotation) <= 0.001f &&
                   (target.localScale - scale).sqrMagnitude <= 0.00000001f;
        }

        private static bool SameMeshes(Mesh[] current, Mesh[] previous)
        {
            if (current == null || previous == null || current.Length != previous.Length)
                return false;
            for (int i = 0; i < current.Length; i++)
                if (current[i] != previous[i])
                    return false;
            return true;
        }

        private static void RecordExistingSceneForUndo(Scene scene, RoadNetwork network)
        {
            var objects = new HashSet<UnityEngine.Object>();
            if (network != null)
                objects.Add(network);
            foreach (RoadSection section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
            {
                if (section == null || section.gameObject.scene != scene)
                    continue;
                objects.Add(section);
                objects.Add(section.transform);
            }
            foreach (RoadJunction junction in UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
            {
                if (junction == null || junction.gameObject.scene != scene)
                    continue;
                objects.Add(junction);
                objects.Add(junction.transform);
            }
            foreach (RoadStructureSpan structure in UnityEngine.Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
            {
                if (structure == null || structure.gameObject.scene != scene)
                    continue;
                objects.Add(structure);
                objects.Add(structure.transform);
            }
            if (objects.Count != 0)
                Undo.RegisterCompleteObjectUndo(objects.ToArray(), UndoName);
        }

        private static void RegisterCreatedMeshesAndRoot(GameObject root)
        {
            var meshes = new HashSet<Mesh>();
            foreach (RoadSection section in root.GetComponentsInChildren<RoadSection>(true))
                foreach (Mesh mesh in section.GetGeneratedMeshesSnapshot())
                    if (mesh != null)
                        meshes.Add(mesh);
            foreach (Mesh mesh in meshes)
                Undo.RegisterCreatedObjectUndo(mesh, UndoName);
            Undo.RegisterCreatedObjectUndo(root, UndoName);
        }

        private static void MarkGraphOwnersDirty(Scene scene, RoadNetwork network)
        {
            EditorUtility.SetDirty(network);
            if (PrefabUtility.IsPartOfPrefabInstance(network))
                PrefabUtility.RecordPrefabInstancePropertyModifications(network);
            foreach (RoadSection section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
            {
                if (section == null || section.gameObject.scene != scene)
                    continue;
                EditorUtility.SetDirty(section);
                if (PrefabUtility.IsPartOfPrefabInstance(section))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(section);
            }
            foreach (RoadJunction junction in UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
            {
                if (junction == null || junction.gameObject.scene != scene)
                    continue;
                EditorUtility.SetDirty(junction);
                if (PrefabUtility.IsPartOfPrefabInstance(junction))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(junction);
            }
            foreach (RoadStructureSpan structure in UnityEngine.Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
            {
                if (structure == null || structure.gameObject.scene != scene)
                    continue;
                EditorUtility.SetDirty(structure);
                if (PrefabUtility.IsPartOfPrefabInstance(structure))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(structure);
            }
        }

        private static RoadNetwork[] GetSceneNetworks(Scene scene)
        {
            return UnityEngine.Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene).ToArray();
        }

        private static Vector3 FindStarterOrigin(Scene scene)
        {
            RoadSection[] sections = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == scene).ToArray();
            if (sections.Length == 0)
                return Vector3.zero;

            float maximumX = float.NegativeInfinity;
            foreach (RoadSection section in sections)
            {
                float halfWidth = section.RoadWidth * 0.5f +
                                  Mathf.Max(section.EffectiveLeftSidewalkWidth, section.EffectiveRightSidewalkWidth);
                float halfLength = section.PathLength * 0.5f;
                float footprintRadius = Mathf.Sqrt(halfWidth * halfWidth + halfLength * halfLength);
                maximumX = Mathf.Max(maximumX, section.transform.position.x + footprintRadius);
            }
            return new Vector3(maximumX + 12f, 0f, 0f);
        }

        private static string GetUniqueRootName(Scene scene, string baseName)
        {
            var names = new HashSet<string>(scene.GetRootGameObjects().Select(gameObject => gameObject.name),
                StringComparer.Ordinal);
            if (!names.Contains(baseName))
                return baseName;
            int suffix = 2;
            while (names.Contains(baseName + " " + suffix))
                suffix++;
            return baseName + " " + suffix;
        }

        private static string BuildSuccessMessage(GameObject root, Vector3 origin,
            MaterialPlan materialPlan, bool reusedNetwork)
        {
            string materialSource = materialPlan.UsesPackageMaterials
                ? "materiales compartidos del paquete visual"
                : "materiales Lit fallback en " + FallbackMaterialFolder + " (persisten después de Deshacer)";
            string networkSource = reusedNetwork ? "red existente reutilizada" : "RoadNetwork creado";
            return "Se creó “" + root.name + "” en la escena activa, con dos calles rectas conectadas de 20 m, " +
                   "dos carriles de 3,2 m, veredas de 2 m, senda peatonal, límite de velocidad y colliders. " +
                   "Pipeline: " + materialPlan.PipelineLabel + "; " + materialSource + "; " + networkSource +
                   ". Posición de inicio: " + origin.ToString("F1") + ". La creación completa se deshace con una sola acción.";
        }

        private static void DeleteCreatedMaterialAssets(MaterialPlan plan)
        {
            for (int i = plan.CreatedAssetPaths.Count - 1; i >= 0; i--)
                AssetDatabase.DeleteAsset(plan.CreatedAssetPaths[i]);
            plan.CreatedAssetPaths.Clear();
        }
    }
}
