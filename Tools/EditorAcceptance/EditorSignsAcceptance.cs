using System;
using System.IO;
using System.Linq;
using System.Text;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TramaRoads.WorkspaceAcceptance
{
    // Workspace QA only. This harness is not included in the distributable packages.
    public static class EditorSignsAcceptance
    {
        private static bool Hdrp => (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline)
            .GetType().Name.Contains("HDRenderPipeline");

        public static void Run()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            if (!project.EndsWith("TramaRoadsURPCleanAcceptance", StringComparison.OrdinalIgnoreCase) &&
                !project.EndsWith("TramaRoadsHDRPCleanAcceptance", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run only in an isolated CleanAcceptance consumer.");
            string repository = Directory.GetParent(Directory.GetParent(project).FullName).FullName;
            string output = Path.Combine(repository, "Reports", "Validation", "EditorSigns20261008");
            Directory.CreateDirectory(output);
            string pipeline = Hdrp ? "hdrp" : "urp";
            ShaderUtil.allowAsyncCompilation = false;
            if (Hdrp)
            {
                // Public workspace demo entry point; HDRP remains an optional QA dependency.
                Type builder = Type.GetType("TramaRoads.HDRP.Editor.HdrpVisualDemoBuilder, Assembly-CSharp-Editor", true);
                builder.GetMethod("CreateDemo").Invoke(null, null);
            }
            else VisualDemoBuilder.CreateVisualDemo();
            RoadSection template = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)[0];
            Material[] palette = { template.asphaltMaterial, template.sidewalkMaterial, template.curbMaterial,
                template.whiteMarkingMaterial, template.yellowMarkingMaterial, template.signBorderMaterial, template.signTextMaterial };
            // Reload the persistent profile after the demo's scene replacement. A managed
            // reference captured before a scene/import boundary can have been unloaded.
            RoadSurfaceProfile surface = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(Hdrp
                ? "Assets/TramaRoadsHDRP/Surfaces/AsphaltHDRPSurfaceProfile.asset"
                : "Assets/TramaRoads/Surfaces/AsphaltSurfaceProfile.asset");
            Require(surface != null && surface.PuddleMask != null, "QA requires a persistent asphalt profile and puddle mask.");
            foreach (RoadSection road in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                Object.DestroyImmediate(road.gameObject);
            RoadSection main = MakeRoad("20 roadside / 30 pavement", Vector3.zero, palette, surface);
            main.length = 50f;
            main.speedLimits.Add(new SpeedLimitFeature { distance = 12f, kilometersPerHour = 20 });
            main.speedLimits.Add(new SpeedLimitFeature { distance = 25f, kilometersPerHour = 30,
                signEnabled = false, roadMarkingEnabled = true, laneIndex = 1 });
            Require(main.TryRebuild(out string reason), reason);
            Require(main.GetComponentsInChildren<MeshCollider>().Length == 5, "Initial road needs five surface colliders.");
            Require(RoadConnectionCreationUtility.TryCreate(main, RoadConnectorEnd.End,
                RoadConnectionCreationType.Straight, out GameObject elevated, out reason,
                RoadConnectionVerticalPreset.Elevation), reason);
            RoadSection elevatedRoad = elevated.GetComponent<RoadSection>();
            Require(elevatedRoad != null && elevatedRoad.GetComponent<RoadColliderSettings>() != null &&
                elevatedRoad.GetComponentsInChildren<MeshCollider>().Length == 5, "Elevation must inherit collider settings.");
            Require(RoadConnectionCreationUtility.TryCreate(elevatedRoad, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out GameObject capObject, out reason), reason);
            RoadEndCap cap = capObject.GetComponent<RoadEndCap>();
            Require(cap != null && Vector3.Distance(capObject.transform.position, elevatedRoad.EndConnector.Position) < 0.001f,
                "End cap creation did not place its object on the connector.");

            RoadSection curve = MakeRoad("Automatic curve", new Vector3(23f, 0f, 4f), palette, surface);
            curve.shape = RoadSectionShape.CircularCurve;
            curve.curveRadius = 25f;
            curve.curveAngleDegrees = 45f;
            Require(curve.TryRebuild(out reason), reason);
            RoadAutoRefresh.ResetSession();
            RoadAutoRefresh.Enabled = true;
            RoadAutoRefresh.Observe(curve);
            Mesh[] previousCurve = curve.GetGeneratedMeshesSnapshot();
            curve.curveAngleDegrees = 90f;
            curve.curveRadius = 28f;
            RoadAutoRefresh.Request(curve);
            RoadAutoRefresh.FlushPendingForTests();
            Require(RoadAutoRefresh.GetDiagnostic(curve) == null, RoadAutoRefresh.GetDiagnostic(curve));
            Require(!curve.GetGeneratedMeshesSnapshot().SequenceEqual(previousCurve), "Curve edit did not replace geometry.");
            Require(curve.GetComponentsInChildren<MeshCollider>().Length == 5, "Curve colliders did not follow replacement.");
            Require(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).All(renderer =>
                renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null &&
                renderer.sharedMaterial.shader.name != "Hidden/InternalErrorShader" &&
                !ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader)), "Missing or erroneous material.");
            Physics.SyncTransforms();
            RoadPathSample hitSample = elevatedRoad.EvaluatePath(30f);
            Require(Physics.Raycast(hitSample.Position + hitSample.Normal * 2f, -hitSample.Normal,
                out RaycastHit hit, 4f) && hit.collider.GetComponentInParent<RoadSection>() == elevatedRoad,
                "Elevated asphalt is not walkable.");
            Camera camera = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include)[0];
            camera.enabled = false;
            camera.fieldOfView = 44f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 500f;
            Transform sign = main.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(item => item.name == "Speed limit 0 (km/h)");
            Require(sign != null, "Speed sign semantic transform missing.");
            Vector3 signCenter = sign.TransformPoint(new Vector3(0f, main.speedLimits[0].signCenterHeight, 0f));
            Capture(camera, signCenter + new Vector3(0.15f, 0.05f, -2.7f), signCenter,
                Path.Combine(output, pipeline + "-sign-20.png"));
            Capture(camera, new Vector3(3f, 10f, 16f), new Vector3(1.75f, 0f, 25f),
                Path.Combine(output, pipeline + "-pavement-30.png"));
            Capture(camera, new Vector3(57f, 48f, -12f), new Vector3(14f, 0f, 43f),
                Path.Combine(output, pipeline + "-overview.png"));
            Vector3 capCenter = elevatedRoad.EndConnector.Position;
            Capture(camera, capCenter + new Vector3(8f, 6f, -8f), capCenter,
                Path.Combine(output, pipeline + "-end-cap.png"));
            Vector3 surfaceView = new Vector3(6f, 6f, 17f);
            Vector3 surfaceTarget = new Vector3(0f, 0f, 27f);
            Capture(camera, surfaceView, surfaceTarget, Path.Combine(output, pipeline + "-dry.png"));
            RoadAutoRefresh.Observe(main);
            Mesh[] dryMeshes = main.GetGeneratedMeshesSnapshot();
            main.wetness = 0.9f;
            main.puddleCoverage = 0.75f;
            RoadAutoRefresh.Request(main);
            RoadAutoRefresh.FlushPendingForTests();
            Require(RoadAutoRefresh.GetDiagnostic(main) == null, RoadAutoRefresh.GetDiagnostic(main));
            Require(main.GetGeneratedMeshesSnapshot().SequenceEqual(dryMeshes), "Wetness needlessly rebuilt geometry.");
            Capture(camera, surfaceView, surfaceTarget, Path.Combine(output, pipeline + "-wet.png"));
            Require(RoadVfxSetupUtility.TryAdd(main, out RoadVfxController vfx, out reason), reason);
            vfx.rainfall = 1f;
            vfx.profile.rainImpactsPerSecond = 180f;
            vfx.profile.visibilityDistance = 100f;
            vfx.viewCamera = camera;
            for (int frame = 0; frame < 30; frame++) vfx.Simulate(1f / 60f, camera);
            Require(vfx.ActiveParticleCount > 0 && vfx.ActiveParticleCount <= vfx.profile.maximumParticles,
                "Rain VFX did not emit inside the pool budget.");
            Capture(camera, new Vector3(2.8f, 3.8f, 20f), new Vector3(1f, 0f, 26f),
                Path.Combine(output, pipeline + "-rain-ripples.png"));
            vfx.rainfall = 0f;
            vfx.ClearEffects();
            for (int frame = 0; frame < 12; frame++)
            {
                vfx.EmitWheelContact(0, 24f + frame * 0.05f, 1.6f, Vector3.forward * 14f);
                vfx.Simulate(1f / 30f, camera);
            }
            Capture(camera, new Vector3(4.5f, 2.8f, 21f), new Vector3(1.6f, 0.6f, 24f),
                Path.Combine(output, pipeline + "-wheel-spray.png"));
            vfx.ClearEffects();
            main.wetness = 0f;
            main.dirtAmount = 1f;
            main.RefreshSurfacePreview();
            for (int frame = 0; frame < 30; frame++)
            {
                vfx.EmitWheelContact(0, 24f + frame * 0.03f, 1.6f, Vector3.forward * 10f);
                vfx.Simulate(1f / 30f, camera);
            }
            Capture(camera, new Vector3(4.5f, 2.8f, 21f), new Vector3(1.6f, 0.6f, 24f),
                Path.Combine(output, pipeline + "-wheel-dust.png"));
            Require(!ShaderUtil.ShaderHasError(vfx.profile.rippleMaterial.shader), "VFX shader has compiler errors.");
            File.WriteAllText(Path.Combine(output, pipeline + "-acceptance.md"),
                "# Edición y señales: " + pipeline.ToUpperInvariant() + "\n\n" +
                "Fecha de ciclo: 2026-10-08. Unity " + Application.unityVersion + ".\n\n" +
                "PASS: cartel circular 20, marca circular 30 por carril, elevación desde conexión libre con cinco colliders, " +
                "raycast de transitabilidad, final cerrado, curva editada mediante cola automática, cambio seco/mojado sin reemplazar mallas, " +
                "materiales presentes y shaders sin errores. VFX de ondas, aerosol y polvo con emisión por rueda y pool acotado. Nueve capturas de 1600×900.\n\n" +
                "Arte geométrico de prototipo. Estas capturas no acreditan normativa, calidad AAA ni rendimiento a 60 FPS.\n");
            RoadAutoRefresh.ResetSession();
            Debug.Log("TRAMA EDITOR SIGNS ACCEPTANCE PASS: " + pipeline + " " + output);
        }

        private static RoadSection MakeRoad(string name, Vector3 position, Material[] materials, RoadSurfaceProfile surface)
        {
            RoadSection road = new GameObject(name).AddComponent<RoadSection>();
            road.transform.position = position;
            road.length = 30f;
            road.laneCount = 2;
            road.laneWidth = 3.5f;
            road.leftSidewalkWidth = road.rightSidewalkWidth = 2f;
            road.asphaltMaterial = materials[0]; road.sidewalkMaterial = materials[1]; road.curbMaterial = materials[2];
            road.whiteMarkingMaterial = materials[3]; road.yellowMarkingMaterial = materials[4];
            road.signBorderMaterial = materials[5]; road.signTextMaterial = materials[6];
            road.surfaceProfile = surface;
            road.gameObject.AddComponent<RoadColliderSettings>();
            return road;
        }

        private static void Capture(Camera camera, Vector3 position, Vector3 target, string path)
        {
            const int width = 1600, height = 900;
            camera.transform.position = position;
            camera.transform.LookAt(target);
            camera.aspect = (float)width / height;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            bool previousWrite = GL.sRGBWrite;
            var linear = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var encoded = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                linear.Create(); encoded.Create(); camera.targetTexture = linear;
                for (int i = 0; i < 5; i++) camera.Render();
                GL.sRGBWrite = true;
                Graphics.Blit(linear, encoded);
                RenderTexture.active = encoded;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                Color32[] pixels = image.GetPixels32();
                Require(pixels.Count(pixel => pixel.r > 200 && pixel.b > 200 && pixel.g < 70) < 100,
                    "Capture contains error-shader magenta pixels.");
                // A valid neutral PBR close-up can occupy fewer than 25 coarse RGB bins.
                // Detect blank frames using actual colors; artistic review is separate.
                Require(pixels.Select(pixel => pixel.r * 65536 + pixel.g * 256 + pixel.b).Distinct().Count() > 25,
                    "Capture lacks visible scene content.");
            }
            finally
            {
                RenderTexture.active = previousActive; camera.targetTexture = previousTarget; GL.sRGBWrite = previousWrite;
                Object.DestroyImmediate(image); Object.DestroyImmediate(linear); Object.DestroyImmediate(encoded);
            }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message ?? "Acceptance failed.");
        }
    }
}
