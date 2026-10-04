using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Applies terrain excavation only from explicit editor commands. Captures only affected
    /// height/detail/hole windows, plus the tree array, and refuses restore after external edits.
    /// </summary>
    public static class RoadTerrainExcavationUtility
    {
        private const int CurrentPrototypeIdentityVersion = 1;
        private const string NullPrototypeReference = "<null>";
        private const string UnstablePrototypeReference = "<untracked-object>";

        public static bool TryBuild(RoadSection road, float startStation, float endStation,
            RoadTerrainExcavationSettings settings, string undoName,
            out RoadTerrainExcavationSnapshot snapshot, out string reason)
        {
            return TryBuild(road, startStation, endStation, RoadStructureKind.Tunnel, settings, undoName,
                out snapshot, out reason);
        }

        public static bool TryBuild(RoadSection road, float startStation, float endStation,
            RoadStructureKind structureKind, RoadTerrainExcavationSettings settings, string undoName,
            out RoadTerrainExcavationSnapshot snapshot, out string reason)
        {
            snapshot = new RoadTerrainExcavationSnapshot();
            if (settings == null || !settings.enabled)
            {
                reason = null;
                return true;
            }
            if (road == null)
            {
                reason = "A road section is required for terrain excavation.";
                return false;
            }
            if (!IsFinite(startStation) || !IsFinite(endStation) || endStation <= startStation)
            {
                reason = "Terrain excavation requires a finite, increasing station range.";
                return false;
            }
            if (!TrySamplePath(road, startStation, endStation, settings.pathSampleSpacing,
                    out List<Vector3> path, out reason))
                return false;

            float corridorWidth = settings.clearanceWidth > 0f
                ? settings.clearanceWidth
                : GetDefaultClearanceWidth(road);
            if (corridorWidth <= 0.1f || !IsFinite(corridorWidth))
            {
                reason = "Excavation clearance width must be a finite positive value.";
                return false;
            }

            Terrain[] activeTerrains = Terrain.activeTerrains;
            var planned = new List<RoadTerrainExcavationTerrainSnapshot>();
            var seenData = new HashSet<TerrainData>();
            for (int i = 0; i < activeTerrains.Length; i++)
            {
                Terrain terrain = activeTerrains[i];
                if (terrain == null || terrain.terrainData == null)
                    continue;
                if (!IsSupportedTerrainTransform(terrain.transform))
                {
                    if (PathBoundsIntersectsTerrain(path, corridorWidth, terrain))
                    {
                        reason = "Terrain excavation supports axis-aligned terrains with unit scale. Terrain '" + terrain.name + "' is rotated or scaled.";
                        return false;
                    }
                    continue;
                }
                if (!PathBoundsIntersectsTerrain(path, corridorWidth, terrain))
                    continue;
                if (!seenData.Add(terrain.terrainData))
                {
                    reason = "Two affected Terrain components share the same TerrainData asset; excavation stopped to avoid ambiguous rollback.";
                    return false;
                }
                if (!TryCaptureTerrain(terrain, path, structureKind, corridorWidth, settings,
                        out RoadTerrainExcavationTerrainSnapshot record, out reason))
                    return false;
                planned.Add(record);
            }

            if (planned.Count == 0)
            {
                reason = null;
                return true;
            }

            // Complete-object Undo records TerrainData's native arrays. The serialized snapshot on
            // the span provides an independent, conflict-checked restore path after editor restarts.
            var undoObjects = new UnityEngine.Object[planned.Count];
            for (int i = 0; i < planned.Count; i++)
                undoObjects[i] = planned[i].terrainData;
            Undo.RegisterCompleteObjectUndo(undoObjects, string.IsNullOrEmpty(undoName) ? "Excavate road structure" : undoName);

            try
            {
                for (int i = 0; i < planned.Count; i++)
                    ApplyExcavation(planned[i], path, startStation, endStation, structureKind, corridorWidth, settings);
                for (int i = 0; i < planned.Count; i++)
                {
                    CaptureAppliedState(planned[i]);
                    planned[i].originalHash = ComputeHash(planned[i], false);
                    planned[i].appliedHash = ComputeHash(planned[i], true);
                    snapshot.Terrains.Add(planned[i]);
                }
                reason = null;
                return true;
            }
            catch (Exception exception)
            {
                for (int i = 0; i < planned.Count; i++)
                {
                    try { RestoreOriginal(planned[i]); }
                    catch (Exception rollbackException) { Debug.LogException(rollbackException, planned[i].terrain); }
                }
                snapshot = new RoadTerrainExcavationSnapshot();
                reason = "Terrain excavation failed and was rolled back: " + exception.Message;
                return false;
            }
        }

        public static bool TryRestore(RoadTerrainExcavationSnapshot snapshot, string undoName, out string reason)
        {
            if (snapshot == null || snapshot.TerrainCount == 0)
            {
                reason = null;
                return true;
            }

            var toRestore = new List<RoadTerrainExcavationTerrainSnapshot>();
            IReadOnlyList<RoadTerrainExcavationTerrainSnapshot> terrains = snapshot.Terrains;
            for (int i = 0; i < terrains.Count; i++)
            {
                RoadTerrainExcavationTerrainSnapshot record = terrains[i];
                if (record == null || record.terrainData == null)
                {
                    reason = "A terrain snapshot has lost its TerrainData reference; nothing was restored.";
                    return false;
                }
                string currentHash;
                try
                {
                    if (!HasValidSnapshotWindows(record, out string compatibilityError))
                    {
                        reason = GetTerrainName(record) + " " + compatibilityError +
                                 " Restore was cancelled for every terrain.";
                        return false;
                    }
                    currentHash = ComputeCurrentHash(record);
                }
                catch (Exception exception)
                {
                    reason = GetTerrainName(record) + " can no longer be read safely (" + exception.Message + "). Restore was cancelled for every terrain.";
                    return false;
                }
                if (currentHash == record.originalHash)
                    continue; // A prior restore (or Undo) already returned this terrain to its original state.
                if (currentHash != record.appliedHash)
                {
                    reason = GetTerrainName(record) + " changed after excavation. Restore was cancelled for every terrain to avoid overwriting edits.";
                    return false;
                }
                toRestore.Add(record);
            }

            if (toRestore.Count == 0)
            {
                snapshot.SetRestored(true);
                reason = null;
                return true;
            }

            var undoObjects = new UnityEngine.Object[toRestore.Count];
            for (int i = 0; i < toRestore.Count; i++)
                undoObjects[i] = toRestore[i].terrainData;
            Undo.RegisterCompleteObjectUndo(undoObjects, string.IsNullOrEmpty(undoName) ? "Restore road terrain" : undoName);
            try
            {
                for (int i = 0; i < toRestore.Count; i++)
                    RestoreOriginal(toRestore[i]);
                snapshot.SetRestored(true);
                reason = null;
                return true;
            }
            catch (Exception exception)
            {
                for (int i = 0; i < toRestore.Count; i++)
                {
                    try { RestoreApplied(toRestore[i]); }
                    catch (Exception rollbackException)
                    {
                        Debug.LogException(rollbackException, toRestore[i].terrain);
                    }
                }
                reason = "Terrain restore failed and the applied state was rolled back where possible: " + exception.Message;
                return false;
            }
        }

        private static bool HasValidSnapshotWindows(RoadTerrainExcavationTerrainSnapshot record, out string reason)
        {
            reason = "has incompatible terrain snapshot data.";
            TerrainData data = record.terrainData;
            if (data == null || record.detailLayers == null) return false;
            int detailPrototypeCount = data.detailPrototypes == null ? 0 : data.detailPrototypes.Length;
            int treePrototypeCount = data.treePrototypes == null ? 0 : data.treePrototypes.Length;
            if (!TryValidatePrototypeIdentities(record, out string prototypeError))
            {
                reason = prototypeError;
                return false;
            }
            if (record.capturesHeights &&
                (data.heightmapResolution != record.savedHeightmapResolution || data.heightmapResolution < 2 ||
                 record.heightWidth <= 0 || record.heightHeight <= 0 ||
                 record.heightX < 0 || record.heightZ < 0 || record.heightX + record.heightWidth > data.heightmapResolution ||
                 record.heightZ + record.heightHeight > data.heightmapResolution ||
                 record.originalHeights == null || record.originalHeights.Length != record.heightWidth * record.heightHeight ||
                 record.appliedHeights == null || record.appliedHeights.Length != record.originalHeights.Length))
                return false;
            if (record.capturesHoles &&
                (data.holesResolution != record.savedHolesResolution || data.holesResolution <= 0 ||
                 record.holesWidth <= 0 || record.holesHeight <= 0 ||
                 record.holesX < 0 || record.holesZ < 0 || record.holesX + record.holesWidth > data.holesResolution ||
                 record.holesZ + record.holesHeight > data.holesResolution ||
                 record.originalHoles == null || record.originalHoles.Length != record.holesWidth * record.holesHeight ||
                 record.appliedHoles == null || record.appliedHoles.Length != record.originalHoles.Length))
                return false;
            if (record.capturesDetails &&
                (data.detailResolution != record.savedDetailResolution ||
                 detailPrototypeCount != record.savedDetailPrototypeCount || record.detailLayers.Count != record.savedDetailPrototypeCount))
                return false;
            for (int i = 0; i < record.detailLayers.Count; i++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[i];
                if (detail == null || detail.layer < 0 || detail.layer >= detailPrototypeCount ||
                    detail.width <= 0 || detail.height <= 0 || detail.x < 0 || detail.z < 0 ||
                    detail.x + detail.width > data.detailResolution || detail.z + detail.height > data.detailResolution ||
                    detail.original == null || detail.applied == null ||
                    detail.original.Length != detail.width * detail.height || detail.applied.Length != detail.original.Length)
                    return false;
            }
            if (record.capturesTrees &&
                (treePrototypeCount != record.savedTreePrototypeCount || record.originalTrees == null ||
                 record.originalTrees.Length != record.savedTreeCount || record.appliedTrees == null ||
                 record.appliedTrees.Length > record.originalTrees.Length))
                return false;
            return true;
        }

        private static bool TryValidatePrototypeIdentities(RoadTerrainExcavationTerrainSnapshot record, out string reason)
        {
            reason = null;
            if ((record.capturesDetails || record.capturesTrees) &&
                record.prototypeIdentityVersion != CurrentPrototypeIdentityVersion)
            {
                reason = "has no supported Terrain prototype identity metadata. This snapshot may have been created by an older version; restore was cancelled to avoid writing into reordered or replaced prototypes.";
                return false;
            }

            TerrainData data = record.terrainData;
            if (data == null)
            {
                reason = "has lost its TerrainData reference.";
                return false;
            }

            if (record.capturesDetails)
            {
                if (!TryValidatePrototypeList(record.savedDetailPrototypeIdentities,
                        CaptureDetailPrototypeIdentities(data.detailPrototypes), "detail", out reason))
                    return false;
            }
            if (record.capturesTrees)
            {
                if (!TryValidatePrototypeList(record.savedTreePrototypeIdentities,
                        CaptureTreePrototypeIdentities(data.treePrototypes), "tree", out reason))
                    return false;
            }
            return true;
        }

        private static bool TryValidatePrototypeList(List<RoadTerrainPrototypeIdentity> saved,
            List<RoadTerrainPrototypeIdentity> current, string category, out string reason)
        {
            reason = null;
            if (saved == null || current == null || saved.Count != current.Count)
            {
                reason = "has missing or incompatible " + category + " prototype identity metadata. Restore was cancelled to avoid overwriting Terrain data.";
                return false;
            }

            for (int i = 0; i < saved.Count; i++)
            {
                RoadTerrainPrototypeIdentity expected = saved[i];
                RoadTerrainPrototypeIdentity actual = current[i];
                if (expected == null || actual == null ||
                    !PrototypeReferenceMatches(expected.primaryReference, expected.primaryStableId,
                        actual.primaryReference, actual.primaryStableId) ||
                    !PrototypeReferenceMatches(expected.secondaryReference, expected.secondaryStableId,
                        actual.secondaryReference, actual.secondaryStableId) ||
                    !string.Equals(expected.configuration, actual.configuration, StringComparison.Ordinal))
                {
                    reason = "has a changed or reordered " + category + " prototype at slot " + i + ". Restore was cancelled to avoid writing Terrain data to a different prototype.";
                    return false;
                }
            }
            return true;
        }

        private static bool PrototypeReferenceMatches(UnityEngine.Object savedReference, string savedId,
            UnityEngine.Object currentReference, string currentId)
        {
            if (string.Equals(savedId, NullPrototypeReference, StringComparison.Ordinal))
                return string.Equals(currentId, NullPrototypeReference, StringComparison.Ordinal);
            if (string.Equals(savedId, UnstablePrototypeReference, StringComparison.Ordinal))
                return string.Equals(currentId, UnstablePrototypeReference, StringComparison.Ordinal) &&
                       savedReference != null && currentReference != null && savedReference == currentReference;
            return !string.IsNullOrEmpty(savedId) && string.Equals(savedId, currentId, StringComparison.Ordinal);
        }

        private static List<RoadTerrainPrototypeIdentity> CaptureDetailPrototypeIdentities(DetailPrototype[] prototypes)
        {
            var result = new List<RoadTerrainPrototypeIdentity>(prototypes == null ? 0 : prototypes.Length);
            if (prototypes == null) return result;
            for (int i = 0; i < prototypes.Length; i++)
            {
                DetailPrototype prototype = prototypes[i];
                if (prototype == null)
                {
                    result.Add(CreatePrototypeIdentity(null, null, "<null-prototype>"));
                    continue;
                }
                var configuration = new StringBuilder(160);
                Append(configuration, prototype.usePrototypeMesh);
                Append(configuration, prototype.minWidth);
                Append(configuration, prototype.maxWidth);
                Append(configuration, prototype.minHeight);
                Append(configuration, prototype.maxHeight);
                Append(configuration, prototype.noiseSpread);
                Append(configuration, prototype.healthyColor);
                Append(configuration, prototype.dryColor);
                Append(configuration, (int)prototype.renderMode);
                Append(configuration, prototype.useInstancing);
                result.Add(CreatePrototypeIdentity(prototype.prototype, prototype.prototypeTexture, configuration.ToString()));
            }
            return result;
        }

        private static List<RoadTerrainPrototypeIdentity> CaptureTreePrototypeIdentities(TreePrototype[] prototypes)
        {
            var result = new List<RoadTerrainPrototypeIdentity>(prototypes == null ? 0 : prototypes.Length);
            if (prototypes == null) return result;
            for (int i = 0; i < prototypes.Length; i++)
            {
                TreePrototype prototype = prototypes[i];
                if (prototype == null)
                {
                    result.Add(CreatePrototypeIdentity(null, null, "<null-prototype>"));
                    continue;
                }
                var configuration = new StringBuilder(32);
                Append(configuration, prototype.bendFactor);
                result.Add(CreatePrototypeIdentity(prototype.prefab, null, configuration.ToString()));
            }
            return result;
        }

        private static RoadTerrainPrototypeIdentity CreatePrototypeIdentity(UnityEngine.Object primary,
            UnityEngine.Object secondary, string configuration)
        {
            return new RoadTerrainPrototypeIdentity
            {
                primaryReference = primary,
                secondaryReference = secondary,
                primaryStableId = GetStableObjectId(primary),
                secondaryStableId = GetStableObjectId(secondary),
                configuration = configuration
            };
        }

        private static string GetStableObjectId(UnityEngine.Object value)
        {
            if (value == null) return NullPrototypeReference;
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long localId) &&
                !string.IsNullOrEmpty(guid))
                return guid + ":" + localId.ToString(CultureInfo.InvariantCulture);
            return UnstablePrototypeReference;
        }

        private static void Append(StringBuilder builder, bool value) => builder.Append(value ? '1' : '0').Append('|');
        private static void Append(StringBuilder builder, int value) => builder.Append(value.ToString(CultureInfo.InvariantCulture)).Append('|');
        private static void Append(StringBuilder builder, float value) => builder.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        private static void Append(StringBuilder builder, Color value)
        {
            Append(builder, value.r);
            Append(builder, value.g);
            Append(builder, value.b);
            Append(builder, value.a);
        }

        private static string GetTerrainName(RoadTerrainExcavationTerrainSnapshot record)
        {
            string name = record.terrain != null ? record.terrain.name : record.terrainData != null ? record.terrainData.name : "Unknown terrain";
            return "Terrain '" + name + "'";
        }

        private static bool TrySamplePath(RoadSection road, float start, float end, float requestedSpacing,
            out List<Vector3> points, out string reason)
        {
            points = new List<Vector3>();
            float spacing = Mathf.Clamp(requestedSpacing, 0.5f, 64f);
            int count = Mathf.Clamp(Mathf.CeilToInt((end - start) / spacing), 1, 8192);
            for (int i = 0; i <= count; i++)
            {
                float station = Mathf.Lerp(start, end, i / (float)count);
                RoadPathSample sample = road.EvaluatePath(station);
                if (!IsFinite(sample.Position.x) || !IsFinite(sample.Position.y) || !IsFinite(sample.Position.z))
                {
                    reason = "Road path returned a non-finite position during terrain sampling.";
                    points.Clear();
                    return false;
                }
                points.Add(sample.Position);
            }
            reason = null;
            return points.Count >= 2;
        }

        private static float GetDefaultClearanceWidth(RoadSection road)
        {
            float roadWidth = road.RoadWidth;
            return roadWidth + road.EffectiveLeftSidewalkWidth + road.EffectiveRightSidewalkWidth + 2f;
        }

        private static bool PathBoundsIntersectsTerrain(List<Vector3> path, float clearanceWidth, Terrain terrain)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            float minX = float.PositiveInfinity;
            float minZ = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxZ = float.NegativeInfinity;
            for (int i = 0; i < path.Count; i++)
            {
                minX = Mathf.Min(minX, path[i].x);
                maxX = Mathf.Max(maxX, path[i].x);
                minZ = Mathf.Min(minZ, path[i].z);
                maxZ = Mathf.Max(maxZ, path[i].z);
            }
            float margin = clearanceWidth * 0.5f + 1f;
            return maxX + margin >= origin.x && minX - margin <= origin.x + size.x &&
                   maxZ + margin >= origin.z && minZ - margin <= origin.z + size.z;
        }

        private static bool IsSupportedTerrainTransform(Transform transform)
        {
            Vector3 scale = transform.lossyScale;
            return Quaternion.Angle(transform.rotation, Quaternion.identity) <= 0.01f &&
                   Mathf.Abs(scale.x - 1f) <= 0.001f && Mathf.Abs(scale.y - 1f) <= 0.001f && Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static bool TryCaptureTerrain(Terrain terrain, List<Vector3> path, RoadStructureKind structureKind,
            float clearanceWidth,
            RoadTerrainExcavationSettings settings, out RoadTerrainExcavationTerrainSnapshot record, out string reason)
        {
            record = new RoadTerrainExcavationTerrainSnapshot { terrain = terrain, terrainData = terrain.terrainData };
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;
            if (data.heightmapResolution < 2 || size.x <= 0f || size.z <= 0f || size.y <= 0f)
            {
                reason = "Terrain '" + terrain.name + "' has invalid dimensions or heightmap resolution.";
                return false;
            }

            record.savedHeightmapResolution = data.heightmapResolution;
            record.savedHolesResolution = data.holesResolution;
            record.savedDetailResolution = data.detailResolution;
            record.savedDetailPrototypeCount = data.detailPrototypes == null ? 0 : data.detailPrototypes.Length;
            record.savedTreePrototypeCount = data.treePrototypes == null ? 0 : data.treePrototypes.Length;
            record.capturesHeights = settings.lowerHeightmap;
            record.capturesHoles = data.holesResolution > 0 &&
                (settings.cutTerrainHoles || (structureKind == RoadStructureKind.Tunnel && settings.cutPortalHoles));
            record.capturesDetails = settings.clearDetails && record.savedDetailPrototypeCount > 0 && data.detailResolution > 0;
            record.capturesTrees = settings.removeTrees;
            record.prototypeIdentityVersion = CurrentPrototypeIdentityVersion;
            record.savedDetailPrototypeIdentities = record.capturesDetails
                ? CaptureDetailPrototypeIdentities(data.detailPrototypes)
                : new List<RoadTerrainPrototypeIdentity>();
            record.savedTreePrototypeIdentities = record.capturesTrees
                ? CaptureTreePrototypeIdentities(data.treePrototypes)
                : new List<RoadTerrainPrototypeIdentity>();

            float margin = clearanceWidth * 0.5f + 1f;
            GetPathBounds(path, out float minX, out float minZ, out float maxX, out float maxZ);
            int heightResolution = data.heightmapResolution;
            GetIndexWindow(minX - margin, maxX + margin, origin.x, size.x, heightResolution,
                out record.heightX, out record.heightWidth, false);
            GetIndexWindow(minZ - margin, maxZ + margin, origin.z, size.z, heightResolution,
                out record.heightZ, out record.heightHeight, false);
            record.heightX = Mathf.Clamp(record.heightX, 0, heightResolution - 1);
            record.heightZ = Mathf.Clamp(record.heightZ, 0, heightResolution - 1);
            record.heightWidth = Mathf.Clamp(record.heightWidth, 1, heightResolution - record.heightX);
            record.heightHeight = Mathf.Clamp(record.heightHeight, 1, heightResolution - record.heightZ);

            if (record.capturesHeights)
            {
                float[,] heights = data.GetHeights(record.heightX, record.heightZ, record.heightWidth, record.heightHeight);
                record.originalHeights = Flatten(heights);
            }

            if (record.capturesHoles)
            {
                int resolution = data.holesResolution;
                if (resolution > 0)
                {
                    GetIndexWindow(minX - margin, maxX + margin, origin.x, size.x, resolution,
                        out record.holesX, out record.holesWidth, true);
                    GetIndexWindow(minZ - margin, maxZ + margin, origin.z, size.z, resolution,
                        out record.holesZ, out record.holesHeight, true);
                    record.holesX = Mathf.Clamp(record.holesX, 0, resolution - 1);
                    record.holesZ = Mathf.Clamp(record.holesZ, 0, resolution - 1);
                    record.holesWidth = Mathf.Clamp(record.holesWidth, 1, resolution - record.holesX);
                    record.holesHeight = Mathf.Clamp(record.holesHeight, 1, resolution - record.holesZ);
                    record.originalHoles = Flatten(data.GetHoles(record.holesX, record.holesZ, record.holesWidth, record.holesHeight));
                }
            }

            if (record.capturesDetails && data.detailPrototypes.Length > 0 && data.detailResolution > 0)
            {
                int resolution = data.detailResolution;
                GetIndexWindow(minX - margin, maxX + margin, origin.x, size.x, resolution,
                    out int x, out int width, true);
                GetIndexWindow(minZ - margin, maxZ + margin, origin.z, size.z, resolution,
                    out int z, out int height, true);
                x = Mathf.Clamp(x, 0, resolution - 1);
                z = Mathf.Clamp(z, 0, resolution - 1);
                width = Mathf.Clamp(width, 1, resolution - x);
                height = Mathf.Clamp(height, 1, resolution - z);
                for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
                {
                    var detail = new RoadTerrainDetailLayerSnapshot { layer = layer, x = x, z = z, width = width, height = height };
                    detail.original = Flatten(data.GetDetailLayer(x, z, width, height, layer));
                    record.detailLayers.Add(detail);
                }
            }

            if (record.capturesTrees)
            {
                record.originalTrees = CaptureTrees(data.treeInstances);
                record.savedTreeCount = record.originalTrees.Length;
            }
            reason = null;
            return true;
        }

        private static void ApplyExcavation(RoadTerrainExcavationTerrainSnapshot record, List<Vector3> path,
            float startStation, float endStation, RoadStructureKind structureKind, float clearanceWidth,
            RoadTerrainExcavationSettings settings)
        {
            Terrain terrain = record.terrain;
            TerrainData data = record.terrainData;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;
            float corridorSq = clearanceWidth * clearanceWidth * 0.25f;

            if (record.capturesHeights)
            {
                float[,] heights = data.GetHeights(record.heightX, record.heightZ, record.heightWidth, record.heightHeight);
                float normalizedDepth = Mathf.Clamp(settings.excavationDepth / size.y, 0f, 1f);
                for (int z = 0; z < record.heightHeight; z++)
                {
                    float worldZ = origin.z + (record.heightZ + z) / (float)(data.heightmapResolution - 1) * size.z;
                    for (int x = 0; x < record.heightWidth; x++)
                    {
                        float worldX = origin.x + (record.heightX + x) / (float)(data.heightmapResolution - 1) * size.x;
                        if (DistanceSquaredToPath(worldX, worldZ, path, out float stationProgress) <= corridorSq)
                        {
                            float depthFactor = GetDepthFactor(stationProgress, endStation - startStation,
                                structureKind, settings.accessRampLength);
                            heights[z, x] = Mathf.Max(0f, heights[z, x] - normalizedDepth * depthFactor);
                        }
                    }
                }
                data.SetHeights(record.heightX, record.heightZ, heights);
            }

            if (record.capturesHoles)
            {
                bool[,] holes = data.GetHoles(record.holesX, record.holesZ, record.holesWidth, record.holesHeight);
                for (int z = 0; z < record.holesHeight; z++)
                {
                    float worldZ = origin.z + (record.holesZ + z + 0.5f) / data.holesResolution * size.z;
                    for (int x = 0; x < record.holesWidth; x++)
                    {
                        float worldX = origin.x + (record.holesX + x + 0.5f) / data.holesResolution * size.x;
                        float stationProgress = 0f;
                        if (DistanceSquaredToPath(worldX, worldZ, path, out stationProgress) <= corridorSq &&
                            ShouldCutHole(stationProgress, endStation - startStation, structureKind, settings))
                            holes[z, x] = false;
                    }
                }
                data.SetHoles(record.holesX, record.holesZ, holes);
            }

            for (int layerIndex = 0; layerIndex < record.detailLayers.Count; layerIndex++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[layerIndex];
                int[,] values = data.GetDetailLayer(detail.x, detail.z, detail.width, detail.height, detail.layer);
                for (int z = 0; z < detail.height; z++)
                {
                    float worldZ = origin.z + (detail.z + z + 0.5f) / data.detailResolution * size.z;
                    for (int x = 0; x < detail.width; x++)
                    {
                        float worldX = origin.x + (detail.x + x + 0.5f) / data.detailResolution * size.x;
                        if (DistanceSquaredToPath(worldX, worldZ, path) <= corridorSq)
                            values[z, x] = 0;
                    }
                }
                data.SetDetailLayer(detail.x, detail.z, detail.layer, values);
            }

            if (record.capturesTrees)
            {
                RoadTerrainTreeSnapshot[] trees = record.originalTrees;
                var retained = new List<RoadTerrainTreeSnapshot>(trees.Length);
                for (int i = 0; i < trees.Length; i++)
                {
                    Vector3 treePosition = trees[i].position;
                    float worldX = origin.x + treePosition.x * size.x;
                    float worldZ = origin.z + treePosition.z * size.z;
                    if (DistanceSquaredToPath(worldX, worldZ, path) > corridorSq)
                        retained.Add(trees[i]);
                }
                data.treeInstances = ToTreeInstances(retained.ToArray());
            }
        }

        private static void CaptureAppliedState(RoadTerrainExcavationTerrainSnapshot record)
        {
            TerrainData data = record.terrainData;
            if (record.capturesHeights)
                record.appliedHeights = Flatten(data.GetHeights(record.heightX, record.heightZ, record.heightWidth, record.heightHeight));
            if (record.capturesHoles)
                record.appliedHoles = Flatten(data.GetHoles(record.holesX, record.holesZ, record.holesWidth, record.holesHeight));
            for (int i = 0; i < record.detailLayers.Count; i++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[i];
                detail.applied = Flatten(data.GetDetailLayer(detail.x, detail.z, detail.width, detail.height, detail.layer));
            }
            if (record.capturesTrees)
                record.appliedTrees = CaptureTrees(data.treeInstances);
        }

        private static void RestoreOriginal(RoadTerrainExcavationTerrainSnapshot record)
        {
            TerrainData data = record.terrainData;
            if (record.capturesHeights)
                data.SetHeights(record.heightX, record.heightZ, Inflate(record.originalHeights, record.heightHeight, record.heightWidth));
            if (record.capturesHoles)
                data.SetHoles(record.holesX, record.holesZ, Inflate(record.originalHoles, record.holesHeight, record.holesWidth));
            for (int i = 0; i < record.detailLayers.Count; i++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[i];
                data.SetDetailLayer(detail.x, detail.z, detail.layer, Inflate(detail.original, detail.height, detail.width));
            }
            if (record.capturesTrees)
                data.treeInstances = ToTreeInstances(record.originalTrees);
        }

        private static void RestoreApplied(RoadTerrainExcavationTerrainSnapshot record)
        {
            TerrainData data = record.terrainData;
            if (record.capturesHeights)
                data.SetHeights(record.heightX, record.heightZ, Inflate(record.appliedHeights, record.heightHeight, record.heightWidth));
            if (record.capturesHoles)
                data.SetHoles(record.holesX, record.holesZ, Inflate(record.appliedHoles, record.holesHeight, record.holesWidth));
            for (int i = 0; i < record.detailLayers.Count; i++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[i];
                if (detail.applied != null)
                    data.SetDetailLayer(detail.x, detail.z, detail.layer, Inflate(detail.applied, detail.height, detail.width));
            }
            if (record.capturesTrees)
                data.treeInstances = ToTreeInstances(record.appliedTrees);
        }

        private static string ComputeCurrentHash(RoadTerrainExcavationTerrainSnapshot record)
        {
            var hash = new HashBuilder();
            TerrainData data = record.terrainData;
            if (record.capturesHeights)
                hash.Add(Flatten(data.GetHeights(record.heightX, record.heightZ, record.heightWidth, record.heightHeight)));
            if (record.capturesHoles)
                hash.Add(Flatten(data.GetHoles(record.holesX, record.holesZ, record.holesWidth, record.holesHeight)));
            for (int i = 0; i < record.detailLayers.Count; i++)
            {
                RoadTerrainDetailLayerSnapshot detail = record.detailLayers[i];
                hash.Add(Flatten(data.GetDetailLayer(detail.x, detail.z, detail.width, detail.height, detail.layer)));
            }
            if (record.capturesTrees)
                hash.Add(CaptureTrees(data.treeInstances));
            return hash.ToString();
        }

        private static string ComputeHash(RoadTerrainExcavationTerrainSnapshot record, bool applied)
        {
            var hash = new HashBuilder();
            if (record.capturesHeights)
                hash.Add(applied ? record.appliedHeights : record.originalHeights);
            if (record.capturesHoles)
                hash.Add(applied ? record.appliedHoles : record.originalHoles);
            for (int i = 0; i < record.detailLayers.Count; i++)
                hash.Add(applied ? record.detailLayers[i].applied : record.detailLayers[i].original);
            if (record.capturesTrees)
                hash.Add(applied ? record.appliedTrees : record.originalTrees);
            return hash.ToString();
        }

        private static void GetPathBounds(List<Vector3> path, out float minX, out float minZ, out float maxX, out float maxZ)
        {
            minX = minZ = float.PositiveInfinity;
            maxX = maxZ = float.NegativeInfinity;
            for (int i = 0; i < path.Count; i++)
            {
                minX = Mathf.Min(minX, path[i].x);
                maxX = Mathf.Max(maxX, path[i].x);
                minZ = Mathf.Min(minZ, path[i].z);
                maxZ = Mathf.Max(maxZ, path[i].z);
            }
        }

        private static void GetIndexWindow(float minimum, float maximum, float origin, float size, int resolution,
            out int start, out int length, bool cellGrid)
        {
            float scale = resolution > 1 ? (cellGrid ? resolution : resolution - 1f) / size : 0f;
            int minIndex = Mathf.FloorToInt((minimum - origin) * scale);
            int maxIndex = Mathf.CeilToInt((maximum - origin) * scale);
            start = Mathf.Clamp(minIndex, 0, resolution - 1);
            length = Mathf.Max(1, Mathf.Clamp(maxIndex, 0, resolution - 1) - start + 1);
        }

        private static float DistanceSquaredToPath(float x, float z, List<Vector3> path)
        {
            return DistanceSquaredToPath(x, z, path, out _);
        }

        private static float DistanceSquaredToPath(float x, float z, List<Vector3> path, out float stationProgress)
        {
            float minimum = float.PositiveInfinity;
            stationProgress = 0f;
            for (int i = 0; i < path.Count - 1; i++)
            {
                float ax = path[i].x;
                float az = path[i].z;
                float dx = path[i + 1].x - ax;
                float dz = path[i + 1].z - az;
                float denominator = dx * dx + dz * dz;
                float t = denominator > 0.000001f
                    ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / denominator)
                    : 0f;
                float ex = ax + dx * t - x;
                float ez = az + dz * t - z;
                float distance = ex * ex + ez * ez;
                if (distance < minimum)
                {
                    minimum = distance;
                    stationProgress = (i + t) / Mathf.Max(1f, path.Count - 1f);
                }
            }
            return minimum;
        }

        private static float GetDepthFactor(float stationProgress, float spanLength,
            RoadStructureKind structureKind, float accessRampLength)
        {
            if (structureKind != RoadStructureKind.Tunnel || accessRampLength <= 0f || spanLength <= 0f)
                return 1f;
            float distanceToPortal = Mathf.Min(stationProgress, 1f - stationProgress) * spanLength;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(distanceToPortal / accessRampLength));
        }

        private static bool ShouldCutHole(float stationProgress, float spanLength,
            RoadStructureKind structureKind, RoadTerrainExcavationSettings settings)
        {
            if (settings.cutTerrainHoles)
                return true;
            if (structureKind != RoadStructureKind.Tunnel || !settings.cutPortalHoles || settings.portalExcavationLength <= 0f)
                return false;
            float distanceToPortal = Mathf.Min(stationProgress, 1f - stationProgress) * spanLength;
            return distanceToPortal <= settings.portalExcavationLength;
        }

        private static float[] Flatten(float[,] values)
        {
            int height = values.GetLength(0);
            int width = values.GetLength(1);
            var result = new float[height * width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[index++] = values[z, x];
            return result;
        }

        private static bool[] Flatten(bool[,] values)
        {
            int height = values.GetLength(0);
            int width = values.GetLength(1);
            var result = new bool[height * width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[index++] = values[z, x];
            return result;
        }

        private static int[] Flatten(int[,] values)
        {
            int height = values.GetLength(0);
            int width = values.GetLength(1);
            var result = new int[height * width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[index++] = values[z, x];
            return result;
        }

        private static RoadTerrainTreeSnapshot[] CaptureTrees(TreeInstance[] trees)
        {
            if (trees == null || trees.Length == 0)
                return Array.Empty<RoadTerrainTreeSnapshot>();
            var result = new RoadTerrainTreeSnapshot[trees.Length];
            for (int i = 0; i < trees.Length; i++)
                result[i] = RoadTerrainTreeSnapshot.Capture(trees[i]);
            return result;
        }

        private static TreeInstance[] ToTreeInstances(RoadTerrainTreeSnapshot[] trees)
        {
            if (trees == null || trees.Length == 0)
                return Array.Empty<TreeInstance>();
            var result = new TreeInstance[trees.Length];
            for (int i = 0; i < trees.Length; i++)
                result[i] = trees[i].ToTreeInstance();
            return result;
        }

        private static float[,] Inflate(float[] values, int height, int width)
        {
            var result = new float[height, width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[z, x] = values[index++];
            return result;
        }

        private static bool[,] Inflate(bool[] values, int height, int width)
        {
            var result = new bool[height, width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[z, x] = values[index++];
            return result;
        }

        private static int[,] Inflate(int[] values, int height, int width)
        {
            var result = new int[height, width];
            int index = 0;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[z, x] = values[index++];
            return result;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private struct HashBuilder
        {
            private ulong value;
            private bool initialized;
            private void EnsureInitialized()
            {
                if (initialized) return;
                value = 14695981039346656037UL;
                initialized = true;
            }
            private void AddInt(int input)
            {
                EnsureInitialized();
                unchecked
                {
                    uint data = (uint)input;
                    for (int i = 0; i < 4; i++) { value ^= (byte)data; value *= 1099511628211UL; data >>= 8; }
                }
            }
            private void AddFloat(float input) => AddInt(BitConverter.SingleToInt32Bits(input));
            public void Add(float[] values)
            {
                if (values == null) { AddInt(-1); return; }
                AddInt(values.Length);
                for (int i = 0; i < values.Length; i++) AddFloat(values[i]);
            }
            public void Add(bool[] values)
            {
                if (values == null) { AddInt(-1); return; }
                AddInt(values.Length);
                EnsureInitialized();
                unchecked { for (int i = 0; i < values.Length; i++) { value ^= values[i] ? (byte)1 : (byte)0; value *= 1099511628211UL; } }
            }
            public void Add(int[] values)
            {
                if (values == null) { AddInt(-1); return; }
                AddInt(values.Length);
                for (int i = 0; i < values.Length; i++) AddInt(values[i]);
            }
            public void Add(RoadTerrainTreeSnapshot[] trees)
            {
                if (trees == null) { AddInt(-1); return; }
                AddInt(trees.Length);
                for (int i = 0; i < trees.Length; i++)
                {
                    RoadTerrainTreeSnapshot tree = trees[i];
                    AddInt(tree.prototypeIndex);
                    AddFloat(tree.position.x); AddFloat(tree.position.y); AddFloat(tree.position.z);
                    AddFloat(tree.widthScale); AddFloat(tree.heightScale); AddFloat(tree.rotation);
                    AddFloat(tree.color.r); AddFloat(tree.color.g); AddFloat(tree.color.b); AddFloat(tree.color.a);
                    AddFloat(tree.lightmapColor.r); AddFloat(tree.lightmapColor.g); AddFloat(tree.lightmapColor.b); AddFloat(tree.lightmapColor.a);
                }
            }
            public override string ToString()
            {
                EnsureInitialized();
                return value.ToString("X16", CultureInfo.InvariantCulture);
            }
        }
    }
}
