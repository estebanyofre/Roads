using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Captures static scene complexity for the saved visual demo. This is a data baseline,
    /// not a CPU/GPU profiler and not a performance gate.
    /// </summary>
    public static class PerformanceBaselineAnalyzer
    {
        private const string DemoScenePath = "Assets/TramaRoads/Scenes/VisualDemo.unity";
        private const string GeneratedRootName = "__TramaGenerated";
        private const string ReportRelativePath = "Reports/Validation/performance-baseline.md";

        [MenuItem("Tools/Trama Roads/Analyze Performance Baseline")]
        public static void AnalyzeFromMenu()
        {
            try
            {
                AnalyzeAndWrite();
                string reportPath = GetReportPath(FindRepositoryRoot());
                EditorUtility.DisplayDialog("Trama Roads", "Línea base guardada en:\n" + reportPath, "Aceptar");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Trama Roads", exception.Message, "Aceptar");
            }
        }

        /// <summary>
        /// CLI entry point: -executeMethod TramaRoads.Editor.PerformanceBaselineAnalyzer.AnalyzeAndWrite
        /// Writes the report even when input data is invalid, then throws so batch validation fails.
        /// Proposed budgets never affect the exit result.
        /// </summary>
        public static void AnalyzeAndWrite()
        {
            string repositoryRoot = FindRepositoryRoot();
            string reportPath = GetReportPath(repositoryRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));

            string fullScenePath = Path.Combine(repositoryRoot, "Unity", "TramaRoadsURP", DemoScenePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullScenePath))
            {
                string missingSceneReport = BuildUnavailableReport(
                    "No se encontró la escena guardada de la demo: " + fullScenePath,
                    Application.unityVersion);
                File.WriteAllText(reportPath, missingSceneReport, new UTF8Encoding(false));
                throw new InvalidOperationException("Datos inválidos: no existe la escena de demostración. Informe: " + reportPath);
            }

            Scene previewScene = default(Scene);
            bool previewCreated = false;
            AnalysisResult result;
            try
            {
                previewScene = EditorSceneManager.OpenPreviewScene(DemoScenePath);
                previewCreated = previewScene.IsValid();
                if (!previewCreated || !previewScene.isLoaded)
                {
                    result = new AnalysisResult();
                    result.Errors.Add("Unity no pudo abrir la escena guardada en modo de lectura.");
                }
                else
                {
                    result = AnalyzeScene(previewScene);
                }
            }
            finally
            {
                if (previewCreated && previewScene.IsValid())
                    EditorSceneManager.ClosePreviewScene(previewScene);
            }

            string report = BuildReport(result, fullScenePath, Application.unityVersion);
            File.WriteAllText(reportPath, report, new UTF8Encoding(false));

            Debug.Log("Trama Roads performance baseline saved to " + reportPath +
                      ". Data status: " + (result.Errors.Count == 0 ? "VALID" : "INVALID") +
                      ". Performance budgets are informational only.");

            if (result.Errors.Count > 0)
                throw new InvalidOperationException("Datos inválidos en la demo. Revisar " + reportPath);

        }

        private static AnalysisResult AnalyzeScene(Scene scene)
        {
            var result = new AnalysisResult();
            RoadSection[] sections = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<RoadSection>(true))
                .Where(section => section != null)
                .Distinct()
                .ToArray();

            if (sections.Length == 0)
            {
                result.Errors.Add("La escena no contiene ningún componente RoadSection.");
                return result;
            }

            result.SectionCount = sections.Length;
            foreach (RoadSection section in sections)
            {
                var metrics = new SectionMetrics
                {
                    Name = GetHierarchyPath(section.transform),
                    Shape = section.shape.ToString(),
                    LaneCount = section.laneCount,
                    RoadWidth = section.RoadWidth
                };

                ValidateSectionSettings(section, metrics);

                Transform generatedRoot = section.transform.Find(GeneratedRootName);
                if (generatedRoot == null)
                {
                    metrics.Errors.Add("Falta el hijo generado " + GeneratedRootName + ". Ejecutar Rebuild antes de medir.");
                    result.Errors.AddRange(PrefixErrors(metrics));
                    result.Sections.Add(metrics);
                    continue;
                }

                Transform[] generatedObjects = generatedRoot.GetComponentsInChildren<Transform>(true);
                MeshFilter[] meshFilters = generatedRoot.GetComponentsInChildren<MeshFilter>(true);
                Renderer[] renderers = generatedRoot.GetComponentsInChildren<Renderer>(true);
                metrics.GeneratedGameObjects = generatedObjects.Length;
                metrics.MeshFilterCount = meshFilters.Length;
                metrics.RenderableMeshFilterCount = meshFilters.Count(meshFilter =>
                    meshFilter != null && meshFilter.GetComponent<Renderer>() != null);
                metrics.SemanticSourceMeshFilterCount = metrics.MeshFilterCount - metrics.RenderableMeshFilterCount;
                metrics.RendererCount = renderers.Length;
                metrics.ActiveRendererCount = renderers.Count(renderer =>
                    renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy);

                if (meshFilters.Length == 0)
                    metrics.Errors.Add("La jerarquía generada no contiene MeshFilters.");
                if (renderers.Length == 0)
                    metrics.Errors.Add("La jerarquía generada no contiene renderers.");

                var sectionMaterials = new HashSet<Material>();
                foreach (Renderer renderer in renderers)
                {
                    if (renderer == null)
                    {
                        metrics.Errors.Add("Se encontró una referencia Renderer nula.");
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    if (materials == null || materials.Length == 0)
                    {
                        metrics.Errors.Add("El renderer " + GetHierarchyPath(renderer.transform) + " no tiene materiales asignados.");
                        continue;
                    }

                    foreach (Material material in materials)
                    {
                        if (material == null || material.shader == null)
                        {
                            metrics.Errors.Add("El renderer " + GetHierarchyPath(renderer.transform) + " tiene un material o shader faltante.");
                            continue;
                        }

                        if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                        {
                            sectionMaterials.Add(material);
                            result.ActiveMaterials.Add(material);
                        }
                    }
                }
                metrics.UniqueMaterialCount = sectionMaterials.Count;

                foreach (MeshFilter meshFilter in meshFilters)
                {
                    if (meshFilter == null || meshFilter.sharedMesh == null)
                    {
                        metrics.Errors.Add("Se encontró un MeshFilter sin una malla asignada.");
                        continue;
                    }

                    Mesh mesh = meshFilter.sharedMesh;
                    metrics.VertexCount += (ulong)mesh.vertexCount;
                    if (meshFilter.GetComponent<Renderer>() != null)
                        metrics.RenderedVertexCount += (ulong)mesh.vertexCount;
                    else
                        metrics.SemanticSourceVertexCount += (ulong)mesh.vertexCount;
                    if (mesh.vertexCount == 0 || mesh.subMeshCount == 0)
                    {
                        metrics.Errors.Add("La malla " + mesh.name + " no contiene vértices o submallas.");
                        continue;
                    }

                    for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                    {
                        if (mesh.GetTopology(subMesh) != MeshTopology.Triangles)
                        {
                            metrics.Errors.Add("La malla " + mesh.name + " contiene topología que no es de triángulos.");
                            continue;
                        }

                        ulong indexCount = mesh.GetIndexCount(subMesh);
                        if (indexCount % 3UL != 0UL)
                            metrics.Errors.Add("La malla " + mesh.name + " tiene un índice de triángulos incompleto.");
                        metrics.TriangleCount += indexCount / 3UL;
                    }

                    Vector3[] vertices = mesh.vertices;
                    for (int vertex = 0; vertex < vertices.Length; vertex++)
                    {
                        if (IsFinite(vertices[vertex].x) && IsFinite(vertices[vertex].y) && IsFinite(vertices[vertex].z))
                            continue;
                        metrics.Errors.Add("La malla " + mesh.name + " contiene una posición no finita.");
                        break;
                    }
                }

                result.GeneratedGameObjects += metrics.GeneratedGameObjects;
                result.MeshFilterCount += metrics.MeshFilterCount;
                result.RenderableMeshFilterCount += metrics.RenderableMeshFilterCount;
                result.SemanticSourceMeshFilterCount += metrics.SemanticSourceMeshFilterCount;
                result.RendererCount += metrics.RendererCount;
                result.ActiveRendererCount += metrics.ActiveRendererCount;
                result.VertexCount += metrics.VertexCount;
                result.RenderedVertexCount += metrics.RenderedVertexCount;
                result.SemanticSourceVertexCount += metrics.SemanticSourceVertexCount;
                result.TriangleCount += metrics.TriangleCount;
                result.Sections.Add(metrics);
                result.Errors.AddRange(PrefixErrors(metrics));
            }

            result.UniqueActiveMaterialCount = result.ActiveMaterials.Count;
            return result;
        }

        private static void ValidateSectionSettings(RoadSection section, SectionMetrics metrics)
        {
            if (!Enum.IsDefined(typeof(RoadSectionShape), section.shape))
                metrics.Errors.Add("El tipo de sección vial no está definido.");
            if (!IsFinite(section.length) || section.length < 1f)
                metrics.Errors.Add("La longitud debe ser finita y de al menos 1 m.");
            if (!IsFinite(section.curveRadius) || section.curveRadius < 0.5f)
                metrics.Errors.Add("El radio de curva debe ser finito y de al menos 0,5 m.");
            if (!IsFinite(section.curveAngleDegrees) || section.curveAngleDegrees < -170f || section.curveAngleDegrees > 170f)
                metrics.Errors.Add("El ángulo de curva debe ser finito y estar entre -170 y 170 grados.");
            if (section.laneCount < 1 || section.laneCount > 12)
                metrics.Errors.Add("La cantidad de carriles debe estar entre 1 y 12.");
            if (!IsFinite(section.laneWidth) || section.laneWidth < 2f)
                metrics.Errors.Add("El ancho de carril debe ser finito y de al menos 2 m.");
            if (!IsFinite(section.leftSidewalkWidth) || section.leftSidewalkWidth < 0f ||
                !IsFinite(section.rightSidewalkWidth) || section.rightSidewalkWidth < 0f)
                metrics.Errors.Add("Los anchos de vereda deben ser finitos y no negativos.");
            if (!Enum.IsDefined(typeof(CenterLineStyle), section.centerLine) ||
                !Enum.IsDefined(typeof(RoadLineColor), section.centerLineColor))
                metrics.Errors.Add("La configuración de línea central no está definida.");
            if (!IsFinite(section.wetness) || section.wetness < 0f || section.wetness > 1f ||
                !IsFinite(section.dirtAmount) || section.dirtAmount < 0f || section.dirtAmount > 1f)
                metrics.Errors.Add("Humedad y tierra deben ser valores finitos entre 0 y 1.");

            float pathLength = section.PathLength;

            if (section.crosswalks != null)
            {
                for (int i = 0; i < section.crosswalks.Count; i++)
                {
                    CrosswalkFeature feature = section.crosswalks[i];
                    if (feature == null)
                    {
                        metrics.Errors.Add("La senda " + i + " tiene una referencia nula.");
                        continue;
                    }

                    if (!feature.enabled)
                        continue;

                    float crosswalkEnd = feature.distance + feature.depth;
                    if (!IsFinite(feature.distance) || feature.distance < 0f ||
                        !IsFinite(feature.depth) || feature.depth < 0.5f ||
                        !IsFinite(feature.stripeWidth) || feature.stripeWidth < 0.2f ||
                        !IsFinite(feature.stripeGap) || feature.stripeGap < 0.1f ||
                        !IsFinite(crosswalkEnd) || feature.distance >= pathLength || crosswalkEnd > pathLength)
                        metrics.Errors.Add("La senda " + i + " tiene dimensiones fuera de sus rangos válidos.");
                }
            }

            if (section.speedLimits != null)
            {
                for (int i = 0; i < section.speedLimits.Count; i++)
                {
                    SpeedLimitFeature feature = section.speedLimits[i];
                    if (feature == null)
                    {
                        metrics.Errors.Add("El límite de velocidad " + i + " tiene una referencia nula.");
                        continue;
                    }

                    if (!feature.enabled)
                        continue;

                    if (feature.kilometersPerHour < 1 || !IsFinite(feature.distance) ||
                        feature.distance < 0f || feature.distance > pathLength - 0.5f)
                        metrics.Errors.Add("El límite de velocidad " + i + " tiene valor o posición inválidos.");
                }
            }
        }

        private static IEnumerable<string> PrefixErrors(SectionMetrics metrics)
        {
            return metrics.Errors.Select(error => metrics.Name + ": " + error);
        }

        private static string BuildReport(AnalysisResult result, string scenePath, string unityVersion)
        {
            var builder = new StringBuilder();
            builder.AppendLine("# Línea base de rendimiento — demo URP");
            builder.AppendLine();
            builder.AppendLine("- Escena analizada: `" + DemoScenePath + "` (" + scenePath + ")");
            builder.AppendLine("- Unity: " + unityVersion);
            builder.AppendLine("- Fecha de análisis UTC: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            builder.AppendLine("- Validez de datos: **" + (result.Errors.Count == 0 ? "VÁLIDA" : "INVÁLIDA") + "**");
            builder.AppendLine("- Alcance: jerarquías `__TramaGenerated` de los `RoadSection` de la escena guardada.");
            builder.AppendLine("- Las métricas describen complejidad estática; no son mediciones de tiempo de CPU/GPU ni draw calls del Player.");
            builder.AppendLine();
            builder.AppendLine("## Medidas agregadas");
            builder.AppendLine();
            builder.AppendLine("| Métrica | Medición |");
            builder.AppendLine("| --- | ---: |");
            builder.AppendLine("| Secciones viales | " + Number(result.SectionCount) + " |");
            builder.AppendLine("| GameObjects generados (incluye cada raíz `__TramaGenerated`) | " + Number(result.GeneratedGameObjects) + " |");
            builder.AppendLine("| MeshFilters | " + Number(result.MeshFilterCount) + " |");
            builder.AppendLine("| MeshFilters renderizados | " + Number(result.RenderableMeshFilterCount) + " |");
            builder.AppendLine("| MeshFilters fuente sin renderer | " + Number(result.SemanticSourceMeshFilterCount) + " |");
            builder.AppendLine("| Renderers totales | " + Number(result.RendererCount) + " |");
            builder.AppendLine("| Renderers activos y habilitados | " + Number(result.ActiveRendererCount) + " |");
            builder.AppendLine("| Materiales únicos referenciados por renderers activos | " + Number(result.UniqueActiveMaterialCount) + " |");
            builder.AppendLine("| Vértices por instancia de MeshFilter | " + Number(result.VertexCount) + " |");
            builder.AppendLine("| Vértices en mallas renderizadas | " + Number(result.RenderedVertexCount) + " |");
            builder.AppendLine("| Vértices en mallas fuente sin renderer | " + Number(result.SemanticSourceVertexCount) + " |");
            builder.AppendLine("| Triángulos por instancia de MeshFilter | " + Number(result.TriangleCount) + " |");
            builder.AppendLine();
            builder.AppendLine("Los GameObjects, MeshFilters, vértices y triángulos incluyen objetos inactivos bajo la raíz generada; el conteo de renderers activos y materiales únicos activos excluye renderers deshabilitados o inactivos. Las mallas fuente sin renderer conservan semántica y colisión después del batching, pero ocupan memoria. Una malla reutilizada se cuenta por cada MeshFilter que la presenta. El conteo de renderers sirve como indicador de granularidad, no equivale a draw calls: influyen submallas, pases, sombras, instancing y batching.");
            builder.AppendLine();
            builder.AppendLine("## Medición por sección");
            builder.AppendLine();
            builder.AppendLine("| Sección | Forma | Carriles | Ancho calzada (m) | GameObjects | MeshFilters | Fuente sin renderer | Renderers | Activos | Materiales únicos | Vértices | Triángulos |");
            builder.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            foreach (SectionMetrics section in result.Sections)
            {
                builder.AppendLine("| " + EscapeCell(section.Name) + " | " + EscapeCell(section.Shape) + " | " + Number(section.LaneCount) + " | " +
                                  section.RoadWidth.ToString("0.###", CultureInfo.InvariantCulture) + " | " +
                                  Number(section.GeneratedGameObjects) + " | " + Number(section.MeshFilterCount) + " | " +
                                  Number(section.SemanticSourceMeshFilterCount) + " | " +
                                  Number(section.RendererCount) + " | " + Number(section.ActiveRendererCount) + " | " +
                                  Number(section.UniqueMaterialCount) + " | " + Number(section.VertexCount) + " | " +
                                  Number(section.TriangleCount) + " |");
            }
            builder.AppendLine();

            if (result.Errors.Count > 0)
            {
                builder.AppendLine("## Datos inválidos");
                builder.AppendLine();
                foreach (string error in result.Errors.Distinct())
                    builder.AppendLine("- " + error);
                builder.AppendLine();
            }
            else
            {
                builder.AppendLine("## Datos inválidos");
                builder.AppendLine();
                builder.AppendLine("Ninguno detectado por este analizador.");
                builder.AppendLine();
            }

            AppendProposals(builder);
            return builder.ToString();
        }

        private static void AppendProposals(StringBuilder builder)
        {
            builder.AppendLine("## Límites provisionales propuestos — no aprobados y no usados como criterio de aprobación");
            builder.AppendLine();
            builder.AppendLine("Estos valores son propuestas para discutir y medir en hardware objetivo. No cambian el estado de validez ni hacen fallar el analizador.");
            builder.AppendLine();
            builder.AppendLine("| Caso | Propuesta provisional | Estado |");
            builder.AppendLine("| --- | --- | --- |");
            builder.AppendLine("| Tramo recto simple de 30 m, ya horneado | Hasta 8 renderers activos | Pendiente de ratificación; medir con marcas y accesorios representativos |");
            builder.AppendLine("| Demo visual completa | Hasta 8 materiales únicos activos | Pendiente de ratificación; perfiles visuales pueden requerir más |");
            builder.AppendLine("| Previsualización de un tramo sencillo en Editor | Objetivo orientativo de 100 ms o menos | Requiere instrumentación temporal y hardware fijado |");
            builder.AppendLine("| Escena de barrio de 1 km | Sin umbral todavía | Definir después de perfilar un build y fijar resolución, hardware y calidad |");
            builder.AppendLine();
            builder.AppendLine("## Recomendaciones para reducir draw calls");
            builder.AppendLine();
            builder.AppendLine("- El batching por sección y material ya agrupa marcas, sendas, veredas, cordones y carteles; confirmar su reducción de draw calls en un build con Frame Debugger.");
            builder.AppendLine("- Reducir o serializar aparte las mallas fuente sin renderer cuando una fase de horneado pueda preservar semántica y colliders sin duplicar geometría visual.");
            builder.AppendLine("- Hornear geometría estática en zonas de tamaño controlado para equilibrar culling y cantidad de renderers; mantener colisiones en mallas simplificadas independientes.");
            builder.AppendLine("- Reutilizar materiales compartidos y evitar crear instancias de Material durante la generación. Usar instancing para accesorios repetidos cuando el perfilado confirme beneficio.");
            builder.AppendLine("- Confirmar draw calls, pases y coste CPU/GPU con Unity Profiler o Frame Debugger en un build; este informe no pretende sustituir esas mediciones.");
        }

        private static string BuildUnavailableReport(string reason, string unityVersion)
        {
            var builder = new StringBuilder();
            builder.AppendLine("# Línea base de rendimiento — demo URP");
            builder.AppendLine();
            builder.AppendLine("- Unity: " + unityVersion);
            builder.AppendLine("- Fecha de análisis UTC: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            builder.AppendLine("- Validez de datos: **INVÁLIDA**");
            builder.AppendLine("- Motivo: " + reason);
            builder.AppendLine();
            builder.AppendLine("No se registraron métricas porque no se pudo abrir la fuente esperada.");
            builder.AppendLine();
            AppendProposals(builder);
            return builder.ToString();
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(Application.dataPath);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "TRAMA_ROADS_DISENO.md")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("No se encontró la raíz del proyecto Trama Roads (falta TRAMA_ROADS_DISENO.md en los directorios superiores al proyecto Unity).");
        }

        private static string GetReportPath(string repositoryRoot)
        {
            return Path.Combine(repositoryRoot, ReportRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string GetHierarchyPath(Transform transform)
        {
            var parts = new Stack<string>();
            while (transform != null)
            {
                parts.Push(transform.name);
                transform = transform.parent;
            }
            return string.Join("/", parts.ToArray());
        }

        private static string EscapeCell(string value)
        {
            return (value ?? string.Empty).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        private static string Number(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string Number(ulong value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private sealed class AnalysisResult
        {
            public int SectionCount;
            public int GeneratedGameObjects;
            public int MeshFilterCount;
            public int RenderableMeshFilterCount;
            public int SemanticSourceMeshFilterCount;
            public int RendererCount;
            public int ActiveRendererCount;
            public int UniqueActiveMaterialCount;
            public ulong VertexCount;
            public ulong RenderedVertexCount;
            public ulong SemanticSourceVertexCount;
            public ulong TriangleCount;
            public readonly HashSet<Material> ActiveMaterials = new HashSet<Material>();
            public readonly List<SectionMetrics> Sections = new List<SectionMetrics>();
            public readonly List<string> Errors = new List<string>();
        }

        private sealed class SectionMetrics
        {
            public string Name;
            public string Shape;
            public int LaneCount;
            public float RoadWidth;
            public int GeneratedGameObjects;
            public int MeshFilterCount;
            public int RenderableMeshFilterCount;
            public int SemanticSourceMeshFilterCount;
            public int RendererCount;
            public int ActiveRendererCount;
            public int UniqueMaterialCount;
            public ulong VertexCount;
            public ulong RenderedVertexCount;
            public ulong SemanticSourceVertexCount;
            public ulong TriangleCount;
            public readonly List<string> Errors = new List<string>();
        }
    }
}
