using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>Bounded, pooled road effects. Vehicle integrations submit wheel contacts explicitly.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Road VFX Controller")]
    public sealed class RoadVfxController : MonoBehaviour
    {
        public RoadSection section;
        public RoadVfxProfile profile;
        [Range(0f, 1f)] public float rainfall;
        [Tooltip("Explicit view camera. Defaults to Camera.main during Play.")]
        public Camera viewCamera;
        public uint randomSeed = 713u;

        private struct Effect
        {
            public Vector3 Position, Velocity, Normal;
            public Vector3 SurfaceLateral, SurfaceTangent;
            public Vector2 SurfaceMeters;
            public float Age, Lifetime, Size, Opacity;
            public int Kind;
            public bool Alive;
        }
        private Effect[] pool;
        private Vector3[] vertices;
        private Color[] colors;
        private Vector2[] uv;
        private Vector2[] surfaceUv;
        private MaterialPropertyBlock surfaceBlock;
        private int[][] indices;
        private readonly int[] indexCounts = new int[3];
        private readonly Dictionary<int, double> wheelNextEmission = new Dictionary<int, double>();
        private readonly int[] expiredWheelIds = new int[256];
        private GameObject generated;
        private Mesh mesh;
        private MeshRenderer meshRenderer;
        private uint randomState;
        private float rainAccumulator;
        private double simulationTime;
        private Material[] palette;
        private RoadVfxProfile initializedProfile;
        public int ActiveParticleCount { get; private set; }
        public int ActiveRainParticleCount { get; private set; }
        public string Diagnostic { get; private set; }

        /// <summary>Potential rain emission before camera distance, roof occlusion and pool saturation.</summary>
        public float EffectiveRainImpactsPerSecond
        {
            get
            {
                if (section == null || profile == null || !profile.rainRipples ||
                    !Finite(profile.rainImpactsPerSecond) || !Finite(rainfall) ||
                    !Finite(section.wetness) || !Finite(section.puddleCoverage)) return 0f;
                return Mathf.Max(0f, profile.rainImpactsPerSecond) * Mathf.Clamp01(rainfall) *
                    Mathf.Clamp01(section.wetness) * Mathf.Clamp01(section.puddleCoverage);
            }
        }

        /// <summary>Upper estimate at steady state; the budget is shared with spray/dust.</summary>
        public float EstimatedSteadyStateRainParticles => profile != null &&
            Finite(profile.rippleLifetime) && profile.rippleLifetime > 0f
                ? Mathf.Min(Mathf.Clamp(profile.maximumParticles, 8, 512),
                    EffectiveRainImpactsPerSecond * profile.rippleLifetime) : 0f;

        private void Update()
        {
            if (Application.isPlaying) Simulate(Time.deltaTime, viewCamera != null ? viewCamera : Camera.main);
        }

        public bool TryInitialize(out string reason)
        {
            if (section == null) section = GetComponent<RoadSection>();
            if (section == null || profile == null)
            { Diagnostic = reason = "Assign a road section and a VFX profile."; return false; }
            if (!profile.TryValidate(out reason)) { Diagnostic = reason; return false; }
            if (pool != null && pool.Length == profile.maximumParticles && initializedProfile == profile && mesh != null)
            {
                if (palette[0] != profile.rippleMaterial || palette[1] != profile.sprayMaterial || palette[2] != profile.dustMaterial)
                {
                    palette[0] = profile.rippleMaterial; palette[1] = profile.sprayMaterial; palette[2] = profile.dustMaterial;
                    meshRenderer.sharedMaterials = palette;
                }
                Diagnostic = null;
                return true;
            }
            if (!section.TryValidateForRebuild(out reason, out _)) { Diagnostic = reason; return false; }
            Release();
            int capacity = profile.maximumParticles;
            pool = new Effect[capacity]; vertices = new Vector3[capacity * 4];
            colors = new Color[capacity * 4]; uv = new Vector2[capacity * 4];
            surfaceUv = new Vector2[capacity * 4];
            surfaceBlock = new MaterialPropertyBlock();
            indices = new[] { new int[capacity * 6], new int[capacity * 6], new int[capacity * 6] };
            randomState = randomSeed == 0 ? 713u : randomSeed;
            initializedProfile = profile;
            palette = new[] { profile.rippleMaterial, profile.sprayMaterial, profile.dustMaterial };
            generated = new GameObject("__TramaRoadVfx") { hideFlags = HideFlags.DontSave };
            generated.transform.SetParent(transform, false);
            mesh = new Mesh { name = "Trama road pooled VFX", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.subMeshCount = 3;
            generated.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = generated.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = palette;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.enabled = false;
            Diagnostic = reason = null;
            return true;
        }

        /// <summary>Station/lateral are measured in the road frame. A wheel ID prevents unbounded per-frame bursts.</summary>
        public bool EmitWheelContact(int wheelId, float station, float lateral, Vector3 velocity)
        {
            if (!Finite(station) || !Finite(lateral) || !Finite(velocity.x) || !Finite(velocity.y) || !Finite(velocity.z) ||
                !TryInitialize(out _)) return false;
            if (station < 0f || station > section.PathLength || Mathf.Abs(lateral) > section.RoadWidth * 0.5f ||
                velocity.magnitude < profile.minimumVehicleSpeed) return false;
            if (wheelNextEmission.TryGetValue(wheelId, out double next) && simulationTime < next) return false;
            // The map is bounded as well as the particle pool. Integrations should reuse stable wheel IDs.
            if (!wheelNextEmission.ContainsKey(wheelId) && wheelNextEmission.Count >= 256) return false;
            RoadPathSample sample = section.EvaluatePath(station);
            Vector3 position = sample.Position + sample.Lateral * lateral + sample.Normal * 0.03f;
            bool emitted = false;
            if (profile.vehicleSpray && section.wetness > 0f)
                emitted |= Spawn(1, position, velocity * -0.12f + sample.Normal * 1.5f,
                    sample.Normal, profile.sprayLifetime, 0.25f, Mathf.Clamp01(section.wetness));
            if (profile.vehicleDust && section.dirtAmount > 0f)
                emitted |= Spawn(2, position, velocity * -0.08f + sample.Normal * 0.6f,
                    sample.Normal, profile.dustLifetime, 0.45f,
                    Mathf.Clamp01(section.dirtAmount) * (1f - Mathf.Clamp01(section.wetness)));
            if (emitted) wheelNextEmission[wheelId] = simulationTime + profile.wheelEmissionInterval;
            return emitted;
        }

        /// <summary>Explicit deterministic preview entry point; no effect objects are created by OnValidate.</summary>
        public void Simulate(float deltaTime, Camera camera)
        {
            if (!Finite(deltaTime) || deltaTime <= 0f || !TryInitialize(out _)) return;
            float dt = Mathf.Min(deltaTime, 0.1f);
            simulationTime += dt;
            int expiredCount = 0;
            foreach (var item in wheelNextEmission)
                if (item.Value <= simulationTime) expiredWheelIds[expiredCount++] = item.Key;
            for (int i = 0; i < expiredCount; i++) wheelNextEmission.Remove(expiredWheelIds[i]);
            bool visible = camera != null && IsWithinView(camera);
            if (visible && profile.rainRipples && Finite(rainfall))
            {
                rainAccumulator = Mathf.Min(pool.Length, rainAccumulator + dt * EffectiveRainImpactsPerSecond);
                while (rainAccumulator >= 1f)
                {
                    rainAccumulator -= 1f;
                    float station = Random01() * section.PathLength;
                    float lateral = (Random01() - 0.5f) * section.RoadWidth;
                    RoadPathSample sample = section.EvaluatePath(station);
                    Vector3 position = sample.Position + sample.Lateral * lateral +
                        sample.Normal * 0.014f;
                    if (profile.checkRainOcclusion && Physics.Raycast(position + sample.Normal * 0.02f,
                        Vector3.up, profile.rainCeilingCheckHeight, profile.rainOcclusionLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    Spawn(0, position, Vector3.zero, sample.Normal, profile.rippleLifetime,
                        profile.rippleDiameter, Mathf.Clamp01(section.wetness), sample.Lateral, sample.Tangent,
                        new Vector2(lateral, station));
                }
            }
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].Alive) continue;
                pool[i].Age += dt;
                if (pool[i].Age >= pool[i].Lifetime) { pool[i].Alive = false; continue; }
                pool[i].Position += pool[i].Velocity * dt;
                if (pool[i].Kind == 1) pool[i].Velocity += Vector3.down * (3.5f * dt);
            }
            Render(camera, visible);
        }

        private bool IsWithinView(Camera camera)
        {
            // Sample the road instead of its origin so a nearby end of a long section remains active.
            for (int i = 0; i <= 8; i++)
                if ((section.EvaluatePath(section.PathLength * i / 8f).Position - camera.transform.position).sqrMagnitude <=
                    profile.visibilityDistance * profile.visibilityDistance) return true;
            return false;
        }

        private bool Spawn(int kind, Vector3 position, Vector3 velocity, Vector3 normal, float lifetime, float size, float opacity,
            Vector3 surfaceLateral = default, Vector3 surfaceTangent = default, Vector2 surfaceMeters = default)
        {
            if (opacity <= 0f) return false;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].Alive) continue;
                pool[i] = new Effect { Alive = true, Kind = kind, Position = position, Velocity = velocity,
                    Normal = normal, Lifetime = lifetime, Size = size, Opacity = opacity,
                    SurfaceLateral = surfaceLateral, SurfaceTangent = surfaceTangent, SurfaceMeters = surfaceMeters };
                return true;
            }
            return false;
        }

        private void Render(Camera camera, bool visible)
        {
            Array.Clear(indexCounts, 0, indexCounts.Length);
            int count = 0;
            int rainCount = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                Effect effect = pool[i];
                if (!effect.Alive) continue;
                if (effect.Kind == 0) rainCount++;
                float age = effect.Age / effect.Lifetime;
                Vector3 right, up;
                if (effect.Kind == 0)
                {
                    right = Vector3.Cross(effect.Normal, Vector3.forward);
                    if (right.sqrMagnitude < 0.001f) right = Vector3.Cross(effect.Normal, Vector3.right);
                    right.Normalize(); up = Vector3.Cross(right, effect.Normal).normalized;
                }
                else { right = camera != null ? camera.transform.right : Vector3.right; up = camera != null ? camera.transform.up : Vector3.up; }
                float size = effect.Size * (effect.Kind == 0 ? Mathf.Lerp(0.15f, 1f, age) : Mathf.Lerp(1f, 2.4f, age)) * 0.5f;
                Color color = effect.Kind == 2 ? profile.dustColor : profile.waterColor;
                color.a *= effect.Opacity * Mathf.Sin(age * Mathf.PI);
                int vertex = count * 4;
                vertices[vertex] = transform.InverseTransformPoint(effect.Position - right * size - up * size);
                vertices[vertex + 1] = transform.InverseTransformPoint(effect.Position + right * size - up * size);
                vertices[vertex + 2] = transform.InverseTransformPoint(effect.Position + right * size + up * size);
                vertices[vertex + 3] = transform.InverseTransformPoint(effect.Position - right * size + up * size);
                uv[vertex] = Vector2.zero; uv[vertex + 1] = Vector2.right;
                uv[vertex + 2] = Vector2.one; uv[vertex + 3] = Vector2.up;
                for (int corner = 0; corner < 4; corner++)
                {
                    colors[vertex + corner] = color;
                    Vector3 delta = transform.TransformPoint(vertices[vertex + corner]) - effect.Position;
                    surfaceUv[vertex + corner] = effect.SurfaceMeters + new Vector2(
                        Vector3.Dot(delta, effect.SurfaceLateral), Vector3.Dot(delta, effect.SurfaceTangent));
                }
                int index = indexCounts[effect.Kind];
                int[] buffer = indices[effect.Kind];
                buffer[index++] = vertex; buffer[index++] = vertex + 1; buffer[index++] = vertex + 2;
                buffer[index++] = vertex; buffer[index++] = vertex + 2; buffer[index++] = vertex + 3;
                indexCounts[effect.Kind] = index;
                count++;
            }
            ActiveParticleCount = count;
            ActiveRainParticleCount = rainCount;
            meshRenderer.enabled = visible && count > 0;
            if (!visible) return;
            mesh.Clear(); mesh.subMeshCount = 3;
            mesh.SetVertices(vertices, 0, count * 4); mesh.SetColors(colors, 0, count * 4); mesh.SetUVs(0, uv, 0, count * 4);
            mesh.SetUVs(1, surfaceUv, 0, count * 4);
            RoadSurfaceProfile surface = section.surfaceProfile;
            surfaceBlock.Clear();
            surfaceBlock.SetFloat("_TramaVfxPuddleMaskEnabled", surface != null && surface.PuddleMask != null ? 1f : 0f);
            if (surface != null && surface.PuddleMask != null)
            {
                surfaceBlock.SetTexture("_TramaPuddleMask", surface.PuddleMask);
                Vector2 tile = surface.TileSizeMeters;
                surfaceBlock.SetVector("_TramaVfxTileMeters", new Vector4(tile.x, tile.y, 0, 0));
                surfaceBlock.SetFloat("_TramaPuddleCoverage", Mathf.Clamp01(section.wetness * section.puddleCoverage));
                surfaceBlock.SetFloat("_TramaPuddleEdgeSoftness", surface.PuddleEdgeSoftness);
            }
            meshRenderer.SetPropertyBlock(surfaceBlock);
            for (int kind = 0; kind < 3; kind++) mesh.SetTriangles(indices[kind], 0, indexCounts[kind], kind, false);
            mesh.RecalculateBounds();
        }

        public void ClearEffects()
        {
            if (pool != null) Array.Clear(pool, 0, pool.Length);
            wheelNextEmission.Clear(); rainAccumulator = 0f; simulationTime = 0;
            ActiveParticleCount = 0;
            ActiveRainParticleCount = 0;
            if (meshRenderer != null) meshRenderer.enabled = false;
        }

        private float Random01() { randomState = randomState * 1664525u + 1013904223u; return (randomState >> 8) / 16777216f; }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        private void Release()
        {
            if (generated != null) { if (Application.isPlaying) Destroy(generated); else DestroyImmediate(generated); }
            if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            generated = null; mesh = null; meshRenderer = null; pool = null; initializedProfile = null;
            vertices = null; colors = null; uv = null; surfaceUv = null; indices = null; palette = null; surfaceBlock = null;
            ClearEffects();
        }
    }
}
