using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Explicit, Undo-aware editor build path for procedural bridge and tunnel previews.</summary>
    public static class RoadStructureBuildUtility
    {
        private const string GeneratedRootName = "__TramaRoadStructure";
        public const float RigidModuleCurveWarningDegrees = 10f;

        public struct StructureSegmentFrame
        {
            public Vector3 startPosition;
            public Vector3 endPosition;
            public Vector3 center;
            public Quaternion rotation;
            public float length;
        }

        private sealed class BuildContext
        {
            public RoadStructureSpan Span;
            public RoadSection Road;
            public Transform Root;
            public readonly List<Renderer> Detailed = new List<Renderer>();
            public readonly List<Renderer> Proxy = new List<Renderer>();
            public string UndoName;
        }

        /// <summary>Frames a rigid module to the endpoint chord and adds a small seam overlap.</summary>
        public static bool TryGetStructureSegmentFrame(RoadSection road, float startStation, float endStation,
            float seamOverlap, out StructureSegmentFrame frame)
        {
            frame = default;
            if (road == null || !IsFinite(startStation) || !IsFinite(endStation) || endStation <= startStation)
                return false;
            RoadPathSample start = road.EvaluatePath(startStation);
            RoadPathSample end = road.EvaluatePath(endStation);
            RoadPathSample middle = road.EvaluatePath((startStation + endStation) * 0.5f);
            Vector3 chord = end.Position - start.Position;
            float chordLength = chord.magnitude;
            if (!IsFinite(chordLength) || chordLength < 0.001f)
                return false;
            Vector3 forward = chord / chordLength;
            Vector3 up = middle.Normal;
            if (Vector3.Cross(forward, up).sqrMagnitude < 0.0001f)
                up = Vector3.up;
            frame = new StructureSegmentFrame
            {
                startPosition = start.Position,
                endPosition = end.Position,
                center = (start.Position + end.Position) * 0.5f,
                rotation = Quaternion.LookRotation(forward, up),
                length = chordLength + Mathf.Max(0f, seamOverlap)
            };
            return true;
        }

        public static float GetSegmentTangentTurnAngle(RoadSection road, float startStation, float endStation)
        {
            if (road == null || endStation <= startStation)
                return 0f;
            return Vector3.Angle(road.EvaluatePath(startStation).Tangent, road.EvaluatePath(endStation).Tangent);
        }

        public static bool RigidModulesNeedCurveWarning(RoadSection road, float startStation, float endStation,
            float moduleStationLength, out float maximumTurnDegrees)
        {
            maximumTurnDegrees = 0f;
            if (road == null || !IsFinite(startStation) || !IsFinite(endStation) || endStation <= startStation)
                return false;
            float moduleLength = Mathf.Clamp(moduleStationLength, 1f, 80f);
            for (float station = startStation; station < endStation - 0.001f;)
            {
                float next = Mathf.Min(endStation, station + moduleLength);
                maximumTurnDegrees = Mathf.Max(maximumTurnDegrees, GetSegmentTangentTurnAngle(road, station, next));
                station = next;
            }
            return maximumTurnDegrees > RigidModuleCurveWarningDegrees;
        }

        private static float GetCurveLimitedSegmentEnd(RoadSection road, float startStation, float requestedEnd)
        {
            if (road == null || requestedEnd - startStation <= 0.5f ||
                GetSegmentTangentTurnAngle(road, startStation, requestedEnd) <= RigidModuleCurveWarningDegrees)
                return requestedEnd;
            float low = startStation;
            float high = requestedEnd;
            for (int iteration = 0; iteration < 12; iteration++)
            {
                float middle = (low + high) * 0.5f;
                if (GetSegmentTangentTurnAngle(road, startStation, middle) <= RigidModuleCurveWarningDegrees)
                    low = middle;
                else
                    high = middle;
            }
            return Mathf.Clamp(low, startStation + 0.5f, requestedEnd);
        }

        public static bool TryBuild(RoadStructureSpan span, out string reason)
        {
            if (span == null)
            {
                reason = "Select a RoadStructureSpan to build.";
                return false;
            }
            if (!span.TryGetEffectiveStations(out float start, out float end, out reason))
                return false;
            if (!HasUnitScale(span.transform))
            {
                reason = "The RoadStructureSpan transform must have unit world scale so kit dimensions remain in metres.";
                return false;
            }

            RoadSection road = span.EffectiveSection;
            if (!road.TryValidateForRebuild(out reason, out string roadWarning))
            {
                reason = "The structure's road section is invalid: " + reason;
                return false;
            }
            if (!string.IsNullOrEmpty(roadWarning))
                Debug.LogWarning(roadWarning, road);
            if (!TryValidateBuildInputs(span, road, out reason))
                return false;
            int group = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            group = Undo.GetCurrentGroup();
            string undoName = span.Kind == RoadStructureKind.Bridge ? "Build road bridge" : "Build road tunnel";
            Undo.SetCurrentGroupName(undoName);
            // Created/destroyed objects flush diff-based records before build state is assigned.
            Undo.RegisterCompleteObjectUndo(span, undoName);

            RoadTerrainExcavationSnapshot previousSnapshot = span.ExcavationSnapshot;
            if (previousSnapshot != null && !previousSnapshot.IsRestored && previousSnapshot.TerrainCount > 0)
            {
                if (!RoadTerrainExcavationUtility.TryRestore(previousSnapshot, "Replace road structure", out reason))
                {
                    Undo.RevertAllDownToGroup(group);
                    return false;
                }
            }

            Transform existing = span.transform.Find(GeneratedRootName);
            if (existing != null)
            {
                DestroyStaleCutEdgeMeshes(existing, undoName);
                Undo.DestroyObjectImmediate(existing.gameObject);
            }

            RoadTerrainExcavationSnapshot snapshot = null;
            if (!RoadTerrainExcavationUtility.TryBuild(road, start, end, span.Kind, span.Excavation, undoName,
                    out snapshot, out reason))
            {
                Undo.RevertAllDownToGroup(group);
                return false;
            }

            GameObject generated = new GameObject(GeneratedRootName);
            generated.transform.SetParent(span.transform, false);
            Undo.RegisterCreatedObjectUndo(generated, undoName);
            var context = new BuildContext
            {
                Span = span,
                Road = road,
                Root = generated.transform,
                UndoName = undoName
            };

            try
            {
                if (span.Kind == RoadStructureKind.Bridge)
                    BuildBridge(context, start, end, span.BridgeKit);
                else
                    BuildTunnel(context, start, end, span.TunnelKit);
                AddLodGroup(context, start, end);
                // Record the reference change after Unity has registered the created hierarchy.
                // The complete-object snapshot above preserves Undo; this flushed diff ensures
                // Redo reapplies GeneratedRoot only after the new object exists again.
                Undo.RecordObject(span, undoName);
                span.SetEditorBuildState(generated, snapshot != null && snapshot.TerrainCount > 0 ? snapshot : null);
                EditorUtility.SetDirty(span);
                PrefabUtility.RecordPrefabInstancePropertyModifications(span);
                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(group);
                reason = null;
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                reason = "Structure generation failed: " + exception.Message;
                return false;
            }
        }

        public static bool TryRestore(RoadStructureSpan span, out string reason)
        {
            if (span == null)
            {
                reason = "Select a RoadStructureSpan to restore.";
                return false;
            }
            int group = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Restore road structure");
            Undo.RegisterCompleteObjectUndo(span, "Restore road structure");

            RoadTerrainExcavationSnapshot snapshot = span.ExcavationSnapshot;
            if (snapshot != null && !snapshot.IsRestored && snapshot.TerrainCount > 0 &&
                !RoadTerrainExcavationUtility.TryRestore(snapshot, "Restore road terrain", out reason))
            {
                Undo.RevertAllDownToGroup(group);
                return false;
            }

            if (span.GeneratedRoot != null)
            {
                DestroyStaleCutEdgeMeshes(span.GeneratedRoot.transform, "Restore road structure");
                Undo.DestroyObjectImmediate(span.GeneratedRoot);
            }
            else
            {
                Transform generated = span.transform.Find(GeneratedRootName);
                if (generated != null)
                {
                    DestroyStaleCutEdgeMeshes(generated, "Restore road structure");
                    Undo.DestroyObjectImmediate(generated.gameObject);
                }
            }
            // As in TryBuild, record the serialized reference update after the hierarchy's
            // Undo operation so Redo leaves a null root after the deleted object is removed.
            Undo.RecordObject(span, "Restore road structure");
            span.ClearEditorBuildState();
            EditorUtility.SetDirty(span);
            PrefabUtility.RecordPrefabInstancePropertyModifications(span);
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
            reason = null;
            return true;
        }

        /// <summary>Destroys the generated cut break edge meshes before their hierarchy is
        /// destroyed. The meshes are standalone scene objects created with <c>new Mesh</c>, so
        /// destroying the generated root alone would leave orphaned meshes behind on rebuild,
        /// restore and Undo/Redo.</summary>
        private static void DestroyStaleCutEdgeMeshes(Transform root, string undoName)
        {
            if (root == null)
                return;
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh mesh = filters[i].sharedMesh;
                if (mesh != null && mesh.name.StartsWith("Bridge cut break edge", StringComparison.Ordinal))
                    Undo.DestroyObjectImmediate(mesh);
            }
        }

        private static void BuildBridge(BuildContext context, float start, float end, RoadBridgeKit kit)
        {
            RoadSection road = context.Road;
            float roadWidth = road.RoadWidth + road.EffectiveLeftSidewalkWidth + road.EffectiveRightSidewalkWidth;
            float deckWidth = roadWidth + kit.deckOverhang * 2f;
            float moduleLength = Mathf.Clamp(kit.moduleLength, 1f, 80f);
            // Keep the structure top below the procedural asphalt so markings remain visible.
            float deckTopOffset = -0.02f;
            RoadBridgeCutEnds cutEnds = context.Span.BridgeCutEnds;
            if (!Enum.IsDefined(typeof(RoadBridgeCutEnds), cutEnds))
                cutEnds = RoadBridgeCutEnds.None;
            bool cutStart = cutEnds == RoadBridgeCutEnds.Start || cutEnds == RoadBridgeCutEnds.Both;
            bool cutEnd = cutEnds == RoadBridgeCutEnds.End || cutEnds == RoadBridgeCutEnds.Both;
            // A cut end keeps the deck but breaks it off: barriers stop short of the break face
            // and no abutment or bearing line is generated on that station.
            float barrierTrim = Mathf.Min(0.45f, moduleLength * 0.4f);
            bool hasRigidModulePrefabs = kit.deckModulePrefab != null ||
                                         (kit.style == RoadBridgeStyle.SteelThrough
                                             ? kit.railingModulePrefab != null || kit.steelGirderPrefab != null
                                             : kit.barrierModulePrefab != null) ||
                                         ((kit.style == RoadBridgeStyle.PrecastGirder || kit.style == RoadBridgeStyle.Viaduct) &&
                                          kit.precastGirderPrefab != null);
            WarnForRigidModuleCurve(context, start, end, moduleLength, hasRigidModulePrefabs);
            for (float station = start; station < end - 0.001f;)
            {
                float next = Mathf.Min(end, station + moduleLength);
                float barrierStart = cutStart && station <= start + 0.001f ? station + barrierTrim : station;
                float barrierEnd = cutEnd && next >= end - 0.001f ? next - barrierTrim : next;
                bool hasBarrierRange = barrierEnd - barrierStart > 0.05f;
                AddPathSegmentBox(context, "Deck module", station, next, 0f,
                    -Mathf.Max(0.2f, kit.deckThickness) * 0.5f + deckTopOffset,
                    deckWidth, Mathf.Max(0.2f, kit.deckThickness), 0.08f,
                    kit.deckMaterial != null ? kit.deckMaterial : kit.concreteMaterial, false, kit.deckModulePrefab);

                if (kit.style == RoadBridgeStyle.PrecastGirder || kit.style == RoadBridgeStyle.Viaduct)
                {
                    int girders = roadWidth > 11f ? 4 : 3;
                    for (int girder = 0; girder < girders; girder++)
                    {
                        float x = Mathf.Lerp(-deckWidth * 0.36f, deckWidth * 0.36f, girder / (float)(girders - 1));
                        AddPathSegmentBox(context, "Precast girder", station, next, x,
                            -kit.deckThickness - 0.35f, 0.36f, 0.7f, 0.08f,
                            kit.concreteMaterial, false, kit.precastGirderPrefab);
                    }
                }
                else if (kit.style == RoadBridgeStyle.SteelThrough)
                {
                    for (int side = -1; side <= 1; side += 2)
                        AddPathSegmentBox(context, "Steel longitudinal girder", station, next,
                            side * (deckWidth * 0.38f), -kit.deckThickness - 0.35f,
                            0.32f, 0.7f, 0.08f, kit.steelMaterial, false, kit.steelGirderPrefab);
                }

                if (hasBarrierRange)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = side * (deckWidth * 0.5f - kit.barrierWidth * 0.5f);
                        bool steelRail = kit.style == RoadBridgeStyle.SteelThrough;
                        Material railMaterial = steelRail ? kit.steelMaterial : kit.concreteMaterial;
                        float railHeight = Mathf.Max(0.5f, kit.barrierHeight);
                        if (!steelRail)
                        {
                            AddPathSegmentBox(context, "Concrete safety barrier", barrierStart, barrierEnd, x,
                                deckTopOffset + railHeight * 0.5f, kit.barrierWidth, railHeight,
                                0.08f, railMaterial, false, kit.barrierModulePrefab);
                        }
                        else
                        {
                            if (kit.railingModulePrefab != null)
                            {
                                AddPathSegmentBox(context, "Steel railing module", barrierStart, barrierEnd, x,
                                    deckTopOffset + railHeight * 0.5f, 0.16f, railHeight,
                                    0.08f, railMaterial, false, kit.railingModulePrefab);
                            }
                            else
                            {
                                AddPathSegmentBox(context, "Steel barrier top rail", barrierStart, barrierEnd, x,
                                    deckTopOffset + railHeight, 0.12f, 0.16f, 0.08f, railMaterial, false);
                                AddPathSegmentBox(context, "Steel barrier lower rail", barrierStart, barrierEnd, x,
                                    deckTopOffset + railHeight * 0.45f, 0.1f, 0.12f, 0.08f, railMaterial, false);
                                float postRange = barrierEnd - barrierStart;
                                int posts = Mathf.Max(1, Mathf.CeilToInt(postRange / 2f));
                                for (int post = 0; post <= posts; post++)
                                {
                                    float s = Mathf.Lerp(barrierStart, barrierEnd, post / (float)posts);
                                    AddPathBox(context, "Steel rail post", s, x,
                                        deckTopOffset + railHeight * 0.5f, 0.12f, railHeight, 0.14f, railMaterial, false);
                                }
                            }
                        }
                    }

                    if (kit.style == RoadBridgeStyle.SteelThrough)
                        AddSteelTrussBay(context, barrierStart, barrierEnd, deckWidth, kit);
                }
                station = next;
            }

            if (!cutStart)
            {
                AddAbutment(context, start, -1f, deckWidth, kit);
                AddBearingLine(context, start, deckWidth, kit);
            }
            if (!cutEnd)
            {
                AddAbutment(context, end, 1f, deckWidth, kit);
                AddBearingLine(context, end, deckWidth, kit);
            }
            float rubbleAmount = Mathf.Clamp01(kit.cutRubbleAmount);
            if (cutStart)
                AddCutEndPieces(context, start, false, deckWidth, kit, rubbleAmount);
            if (cutEnd)
                AddCutEndPieces(context, end, true, deckWidth, kit, rubbleAmount);
            ValidateBridgeClearance(context, start, end, deckWidth, kit);
            AddPiers(context, start, end, deckWidth, kit);
            AddBridgeJoints(context, start, end, deckWidth, kit);
            AddBridgeDrains(context, start, end, deckWidth, kit);

            float proxyModule = Mathf.Min(Mathf.Max(12f, (end - start) * 0.5f), 40f);
            for (float station = start; station < end - 0.001f;)
            {
                float next = Mathf.Min(end, station + proxyModule);
                next = GetCurveLimitedSegmentEnd(road, station, next);
                AddPathSegmentBox(context, "Bridge LOD proxy", station, next, 0f,
                    -kit.deckThickness * 0.5f, deckWidth, Mathf.Max(0.3f, kit.deckThickness),
                    0.12f, kit.deckMaterial != null ? kit.deckMaterial : kit.concreteMaterial, true);
                station = next;
            }
        }

        /// <summary>Generates the broken-off edge of a cut deck end: irregular break face,
        /// exposed rebar and a rubble pile resting on the ground below.</summary>
        private static void AddCutEndPieces(BuildContext context, float station, bool atEnd,
            float deckWidth, RoadBridgeKit kit, float rubbleAmount)
        {
            int seed = GetStableCutSeed(context.Span.StableId, atEnd);
            Material edgeMaterial = kit.concreteMaterial;
            AddCutBreakEdge(context, atEnd ? "Bridge cut break edge (end)" : "Bridge cut break edge (start)",
                context.Road, station, atEnd, deckWidth, Mathf.Max(0.2f, kit.deckThickness), edgeMaterial, seed);
            int rebarCount = Mathf.Clamp(Mathf.RoundToInt(2f + 4f * rubbleAmount), 2, 6);
            AddCutRebar(context, context.Road, station, atEnd, deckWidth,
                Mathf.Max(0.2f, kit.deckThickness),
                kit.rebarMaterial != null ? kit.rebarMaterial : kit.steelMaterial, rebarCount, seed);
            AddCutRubblePile(context, context.Road, station, atEnd, deckWidth, kit, rubbleAmount, seed);
        }

        private static int GetStableCutSeed(string stableId, bool atEnd)
        {
            unchecked
            {
                string text = (stableId ?? string.Empty) + "|" + (atEnd ? "end" : "start");
                uint hash = 2166136261u;
                for (int i = 0; i < text.Length; i++)
                {
                    hash ^= text[i];
                    hash *= 16777619u;
                }
                return (int)hash;
            }
        }

        private static float Hash01(uint state)
        {
            // xorshift32: deterministic pseudo-random float in [0, 1] without UnityEngine.Random.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state * (1f / 4294967295f);
        }

        private static uint HashChannel(int seed, int index, int channel)
        {
            unchecked
            {
                return (uint)seed ^ (uint)(index * 747796405) ^ (uint)(channel * 1431655765);
            }
        }

        private static void AddCutBreakEdge(BuildContext context, string name, RoadSection road,
            float station, bool atEnd, float deckWidth, float deckThickness, Material material, int seed)
        {
            // The deck modules overlap the end station by their seam, so the break face sits
            // slightly beyond it and still fully covers the open deck cross-section.
            float faceOffset = atEnd ? 0.06f : -0.06f;
            RoadPathSample face = road.EvaluatePath(station);
            int columns = Mathf.Clamp(Mathf.RoundToInt(deckWidth / 0.5f), 5, 16);
            float depth = Mathf.Min(0.24f, Mathf.Max(0.12f, deckThickness * 0.35f));
            Vector3 inward = atEnd ? -face.Tangent : face.Tangent;

            var frontBottom = new Vector3[columns + 1];
            var frontTop = new Vector3[columns + 1];
            var backBottom = new Vector3[columns + 1];
            var backTop = new Vector3[columns + 1];
            for (int i = 0; i <= columns; i++)
            {
                float lateral = Mathf.Lerp(-deckWidth * 0.5f, deckWidth * 0.5f, i / (float)columns) +
                                (Hash01(HashChannel(seed, i, 1)) - 0.5f) * 0.12f;
                float topDrop = deckThickness * (0.1f + 0.45f * Hash01(HashChannel(seed, i, 2)));
                float bottomLift = deckThickness * 0.08f * Hash01(HashChannel(seed, i, 3));
                float backLateral = (Hash01(HashChannel(seed, i, 4)) - 0.5f) * 0.1f;
                float backTopDrop = deckThickness * (0.05f + 0.3f * Hash01(HashChannel(seed, i, 5)));
                frontBottom[i] = face.Lateral * lateral + face.Normal * (-deckThickness + bottomLift);
                frontTop[i] = face.Lateral * lateral + face.Normal * (-topDrop);
                backBottom[i] = face.Lateral * (lateral + backLateral) +
                                face.Normal * (-deckThickness + bottomLift) + inward * depth;
                backTop[i] = face.Lateral * (lateral + backLateral) + face.Normal * (-backTopDrop) + inward * depth;
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            // Quads are emitted double-sided so the jagged face stays visible from both sides
            // regardless of the winding handedness at each end of the deck.
            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB,
                Vector2 uvC, Vector2 uvD, Vector3 normal)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                normals.Add(normal); normals.Add(normal); normals.Add(normal); normals.Add(normal);
                uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
                first = vertices.Count;
                vertices.Add(a); vertices.Add(d); vertices.Add(c); vertices.Add(b);
                normals.Add(-normal); normals.Add(-normal); normals.Add(-normal); normals.Add(-normal);
                uvs.Add(uvA); uvs.Add(uvD); uvs.Add(uvC); uvs.Add(uvB);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
            }

            for (int i = 0; i < columns; i++)
            {
                float u0 = i / (float)columns;
                float u1 = (i + 1) / (float)columns;
                AddQuad(frontBottom[i], frontBottom[i + 1], frontTop[i + 1], frontTop[i],
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), inward);
                AddQuad(backBottom[i], backBottom[i + 1], backTop[i + 1], backTop[i],
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), -inward);
                AddQuad(frontTop[i], frontTop[i + 1], backTop[i + 1], backTop[i],
                    new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 1f), new Vector2(u0, 1f), face.Normal);
                AddQuad(backBottom[i], backBottom[i + 1], frontBottom[i + 1], frontBottom[i],
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 0f), new Vector2(u0, 0f), -face.Normal);
            }
            AddQuad(backBottom[0], backTop[0], frontTop[0], frontBottom[0],
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), -face.Lateral);
            AddQuad(frontBottom[columns], frontTop[columns], backTop[columns], backBottom[columns],
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), face.Lateral);

            var mesh = new Mesh { name = name + " mesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            GameObject part = new GameObject(name);
            part.transform.SetParent(context.Root, false);
            part.transform.position = face.Position + face.Tangent * faceOffset;
            // Vertices and normals above already use the world-space road frame.
            part.transform.rotation = Quaternion.identity;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            context.Detailed.Add(renderer);
            Undo.RegisterCreatedObjectUndo(part, context.UndoName);
            Undo.RegisterCreatedObjectUndo(mesh, context.UndoName);
        }

        private static void AddCutRebar(BuildContext context, RoadSection road, float station, bool atEnd,
            float deckWidth, float deckThickness, Material material, int count, int seed)
        {
            RoadPathSample sample = road.EvaluatePath(station);
            float protrusion = 0.55f;
            float outward = atEnd ? 1f : -1f;
            for (int i = 0; i < count; i++)
            {
                float lateral = Mathf.Lerp(-deckWidth * 0.42f, deckWidth * 0.42f,
                    count <= 1 ? 0.5f : i / (float)(count - 1)) +
                    (Hash01(HashChannel(seed, i, 6)) - 0.5f) * 0.3f;
                float vertical = -deckThickness * (0.25f + 0.6f * Hash01(HashChannel(seed, i, 7)));
                float tilt = (Hash01(HashChannel(seed, i, 8)) - 0.5f) * 50f;
                Vector3 center = sample.Position + sample.Lateral * lateral +
                                 sample.Normal * vertical +
                                 sample.Tangent * (outward * (0.06f + protrusion * 0.5f));
                Quaternion rotation = sample.Rotation * Quaternion.Euler(0f, tilt,
                    (Hash01(HashChannel(seed, i, 9)) - 0.5f) * 40f);
                AddWorldBox(context, atEnd ? "Bridge cut rebar (end) " + i : "Bridge cut rebar (start) " + i,
                    center, rotation, new Vector3(0.05f, 0.05f, protrusion), material, false, null, false);
            }
        }

        private static void AddCutRubblePile(BuildContext context, RoadSection road, float station, bool atEnd,
            float deckWidth, RoadBridgeKit kit, float amount, int seed)
        {
            Material material = kit.rubbleMaterial != null ? kit.rubbleMaterial : kit.concreteMaterial;
            RoadBridgeSupportSettings settings = context.Span.BridgeSupportSettings;
            int count = Mathf.Clamp(Mathf.RoundToInt(4f + 12f * amount), 4, 16);
            for (int i = 0; i < count; i++)
            {
                float along = (Hash01(HashChannel(seed, i, 10)) - 0.5f) * 2.4f;
                float lateral = (Hash01(HashChannel(seed, i, 11)) - 0.5f) * (deckWidth + 0.8f);
                float stationOffset = along * (atEnd ? 1f : -1f);
                RoadPathSample sample = road.EvaluatePath(Mathf.Clamp(station + stationOffset, 0f, road.PathLength));
                float size = 0.2f + 0.6f * Hash01(HashChannel(seed, i, 12));
                if (!TryGetBaseSurfaceHeight(sample.Position, settings, out float ground))
                    ground = settings != null ? settings.fallbackBaseElevation : 0f;
                Vector3 center = new Vector3(sample.Position.x, ground + size * 0.5f - 0.05f, sample.Position.z) +
                                 sample.Lateral * lateral;
                Quaternion rotation = sample.Rotation * Quaternion.Euler(
                    (Hash01(HashChannel(seed, i, 13)) - 0.5f) * 20f,
                    Hash01(HashChannel(seed, i, 14)) * 360f,
                    (Hash01(HashChannel(seed, i, 15)) - 0.5f) * 20f);
                AddWorldBox(context, atEnd ? "Bridge cut rubble (end) " + i : "Bridge cut rubble (start) " + i,
                    center, rotation,
                    new Vector3(size, size * (0.5f + 0.5f * Hash01(HashChannel(seed, i, 16))), size),
                    material, false, null, false);
            }
        }

        private static void AddAbutment(BuildContext context, float station, float outward, float deckWidth, RoadBridgeKit kit)
        {
            RoadPathSample sample = context.Road.EvaluatePath(station);
            float length = Mathf.Max(0.4f, kit.abutmentLength);
            Vector3 center = sample.Position - sample.Normal * (kit.deckThickness * 0.75f) +
                             sample.Tangent * outward * length * 0.35f;
            AddWorldBox(context, "Bridge abutment", center, sample.Rotation,
                new Vector3(deckWidth + 1.1f, Mathf.Max(1f, kit.deckThickness * 1.8f), length), kit.concreteMaterial, false, kit.abutmentPrefab);
        }

        private static void AddBearingLine(BuildContext context, float station, float deckWidth, RoadBridgeKit kit)
        {
            RoadPathSample sample = context.Road.EvaluatePath(station);
            float bearingHeight = Mathf.Max(0.08f, kit.bearingHeight);
            int count = Mathf.Clamp(Mathf.CeilToInt(deckWidth / 3f), 2, 8);
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Lerp(-deckWidth * 0.4f, deckWidth * 0.4f, count <= 1 ? 0.5f : i / (float)(count - 1));
                Vector3 center = sample.Position + sample.Lateral * x - sample.Normal * (kit.deckThickness + bearingHeight * 0.5f);
                AddWorldBox(context, "Elastomeric bearing", center, sample.Rotation,
                    new Vector3(0.48f, bearingHeight, 0.7f), kit.jointMaterial != null ? kit.jointMaterial : kit.steelMaterial, false, kit.bearingPrefab, false);
            }
        }

        public static List<float> GetBridgeSupportStations(float start, float end, float automaticSpacing,
            RoadBridgeSupportSettings settings)
        {
            var stations = new List<float>();
            if (!IsFinite(start) || !IsFinite(end) || end - start <= 0.2f)
                return stations;
            if (settings != null && settings.manualStations != null && settings.manualStations.Count > 0)
            {
                for (int i = 0; i < settings.manualStations.Count; i++)
                {
                    float station = settings.manualStations[i];
                    if (!IsFinite(station) || station <= start + 0.1f || station >= end - 0.1f)
                        continue;
                    bool duplicate = false;
                    for (int j = 0; j < stations.Count; j++)
                    {
                        if (Mathf.Abs(stations[j] - station) <= 0.1f) { duplicate = true; break; }
                    }
                    if (!duplicate) stations.Add(station);
                }
                stations.Sort();
                return stations;
            }

            float spacing = Mathf.Clamp(automaticSpacing, 6f, 100f);
            for (float station = start + spacing * 0.5f; station < end - spacing * 0.25f; station += spacing)
            {
                if (stations.Count >= 2048)
                    throw new InvalidOperationException("Bridge support count exceeded the safe build limit.");
                stations.Add(station);
            }
            return stations;
        }

        public static bool IsBridgeSupportExcluded(Vector3 worldPosition, RoadBridgeSupportSettings settings)
        {
            if (settings == null || settings.worldExclusionZones == null)
                return false;
            for (int i = 0; i < settings.worldExclusionZones.Count; i++)
            {
                if (settings.worldExclusionZones[i].Contains(worldPosition))
                    return true;
            }
            return false;
        }

        private static void AddPiers(BuildContext context, float start, float end, float deckWidth, RoadBridgeKit kit)
        {
            RoadBridgeSupportSettings settings = context.Span.BridgeSupportSettings;
            List<float> stations = GetBridgeSupportStations(start, end, kit.supportSpacing, settings);
            RoadSection[] otherRoads = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            for (int i = 0; i < stations.Count; i++)
            {
                float station = stations[i];
                RoadPathSample sample = context.Road.EvaluatePath(station);
                if (IsBridgeSupportExcluded(sample.Position, settings))
                    continue;

                float ground;
                bool hasMeasuredBase = TryGetBaseSurfaceHeight(sample.Position, settings, out ground);
                if (!hasMeasuredBase)
                    ground = settings != null ? settings.fallbackBaseElevation : 0f;
                Vector3 horizontalTangent = Vector3.ProjectOnPlane(sample.Tangent, Vector3.up).normalized;
                if (horizontalTangent.sqrMagnitude < 0.5f) horizontalTangent = Vector3.forward;
                Vector3 horizontalLateral = Vector3.Cross(Vector3.up, horizontalTangent).normalized;
                Quaternion rotation = Quaternion.LookRotation(horizontalTangent, Vector3.up);
                float capHeight = 0.65f;
                float bearingHeight = Mathf.Max(0.08f, kit.bearingHeight);
                float capTopY = sample.Position.y - kit.deckThickness - bearingHeight - 0.08f;
                float capBottomY = capTopY - capHeight;
                float drop = capBottomY - ground;
                if (drop < Mathf.Max(0.5f, kit.minimumPierLength))
                    continue;
                drop = Mathf.Min(drop, 100f);
                Vector3 capCenter = new Vector3(sample.Position.x, capTopY - capHeight * 0.5f, sample.Position.z);
                int columns = deckWidth > 14f ? 2 : 1;
                var safeOffsets = new List<float>(columns);
                for (int column = 0; column < columns; column++)
                {
                    float lateral = columns == 1 ? 0f : (column == 0 ? -deckWidth * 0.22f : deckWidth * 0.22f);
                    Vector3 basePoint = new Vector3(sample.Position.x, ground, sample.Position.z) + horizontalLateral * lateral;
                    if (IsBridgeSupportExcluded(basePoint, settings))
                    {
                        Debug.LogWarning("Omitted bridge pier at station " + station.ToString("0.0") +
                            " m because its base falls inside an exclusion zone. Move the manual station or edit the world exclusion bounds.", context.Span);
                        continue;
                    }
                    if (TryFindRoadPierConflict(basePoint, capBottomY, otherRoads, context.Road,
                            Mathf.Max(kit.pierWidth, kit.pierDepth) * 0.5f, out string conflictingRoad))
                    {
                        Debug.LogWarning("Omitted bridge pier at station " + station.ToString("0.0") +
                            " m because it intersects road '" + conflictingRoad + "'. Add an exclusion zone or move the manual support station.", context.Span);
                        continue;
                    }
                    safeOffsets.Add(lateral);
                }
                if (safeOffsets.Count == 0)
                {
                    Debug.LogWarning("No safe pier column remains at station " + station.ToString("0.0") +
                        " m, so this support was omitted. Move the support station or edit its exclusion zones.", context.Span);
                    continue;
                }

                AddWorldBox(context, "Pier cap", capCenter, rotation,
                    new Vector3(deckWidth * 0.58f, capHeight, Mathf.Max(1.4f, kit.pierDepth * 1.3f)), kit.concreteMaterial, false, kit.pierCapPrefab);
                for (int column = 0; column < safeOffsets.Count; column++)
                {
                    float lateral = safeOffsets[column];
                    Vector3 center = new Vector3(sample.Position.x, capBottomY - drop * 0.5f, sample.Position.z) + horizontalLateral * lateral;
                    AddWorldBox(context, "Bridge pier", center, rotation,
                        new Vector3(kit.pierWidth, drop, kit.pierDepth), kit.concreteMaterial, false, kit.pierPrefab);
                }
            }
        }

        private static void ValidateBridgeClearance(BuildContext context, float start, float end,
            float deckWidth, RoadBridgeKit kit)
        {
            RoadBridgeSupportSettings settings = context.Span.BridgeSupportSettings;
            float minimumClearance = settings != null ? Mathf.Max(0f, settings.minimumClearance) : 5.5f;
            if (minimumClearance <= 0f) return;
            RoadSection[] roads = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            List<float> bridgeStations = GetClearanceStations(context.Road, start, end);
            List<float> supportStations = GetBridgeSupportStations(start, end, kit.supportSpacing, settings);
            List<float> capStations = GetGeneratedPierCapStations(context.Road, start, end,
                deckWidth, kit, settings, roads, supportStations);
            // Clearance sampling is capped at one metre, but generated caps can sit between
            // those samples. Measure their exact stations so the warning follows the built envelope.
            for (int i = 0; i < capStations.Count; i++)
                bridgeStations.Add(capStations[i]);
            bridgeStations.Sort();
            for (int i = bridgeStations.Count - 1; i > 0; i--)
                if (Mathf.Abs(bridgeStations[i] - bridgeStations[i - 1]) <= 0.001f)
                    bridgeStations.RemoveAt(i);

            for (int roadIndex = 0; roadIndex < roads.Length; roadIndex++)
            {
                RoadSection other = roads[roadIndex];
                if (other == null || other == context.Road || other.PathLength <= 0.1f) continue;
                List<float> otherStations = GetClearanceStations(other, 0f, other.PathLength);
                float combinedHalfWidth = (deckWidth + other.RoadWidth +
                    other.EffectiveLeftSidewalkWidth + other.EffectiveRightSidewalkWidth +
                    Mathf.Max(0f, kit.abutmentLength)) * 0.5f;
                float minimumMeasuredClearance = float.PositiveInfinity;
                float minimumAtStation = start;
                for (int bridgeIndex = 0; bridgeIndex < bridgeStations.Count; bridgeIndex++)
                {
                    float bridgeStation = bridgeStations[bridgeIndex];
                    RoadPathSample bridgeSample = context.Road.EvaluatePath(bridgeStation);
                    bool hasPierCap = IsStationInList(capStations, bridgeStation);
                    float structuralSoffitY = GetBridgeStructuralSoffitY(
                        bridgeSample, bridgeStation, start, end, kit, hasPierCap);
                    for (int otherIndex = 0; otherIndex < otherStations.Count; otherIndex++)
                    {
                        RoadPathSample otherSample = other.EvaluatePath(otherStations[otherIndex]);
                        float dx = bridgeSample.Position.x - otherSample.Position.x;
                        float dz = bridgeSample.Position.z - otherSample.Position.z;
                        if (dx * dx + dz * dz > combinedHalfWidth * combinedHalfWidth)
                            continue;
                        float clearance = structuralSoffitY - otherSample.Position.y;
                        if (clearance < minimumMeasuredClearance)
                        {
                            minimumMeasuredClearance = clearance;
                            minimumAtStation = bridgeStation;
                        }
                    }
                }
                if (minimumMeasuredClearance < minimumClearance)
                    Debug.LogWarning("Bridge span has " + minimumMeasuredClearance.ToString("0.0") +
                        " m estimated structural soffit clearance above road '" + other.name + "' near station " +
                        minimumAtStation.ToString("0.0") + " m; advisory warning threshold is " +
                        minimumClearance.ToString("0.0") + " m. This estimate includes the deck, girders, bearings, " +
                        "abutments, and generated pier caps; it is diagnostic only and does not certify structural " +
                        "adequacy or code clearance. Raise the bridge profile or lower/realign the crossing road.", context.Span);
            }
        }

        private static List<float> GetClearanceStations(RoadSection road, float start, float end)
        {
            var stations = new List<float>();
            if (road == null || !IsFinite(start) || !IsFinite(end) || end < start)
                return stations;

            for (float station = start; station < end;)
            {
                stations.Add(station);
                float next = Mathf.Min(end, station + 1f);
                if (next <= station) break;
                station = next;
            }
            stations.Add(end);

            if (road.verticalProfile != null && road.verticalProfile.keys != null)
            {
                for (int i = 0; i < road.verticalProfile.keys.Count; i++)
                {
                    RoadVerticalKey key = road.verticalProfile.keys[i];
                    if (key != null && IsFinite(key.station) && key.station > start && key.station < end)
                        stations.Add(key.station);
                }
            }

            stations.Sort();
            for (int i = stations.Count - 1; i > 0; i--)
                if (Mathf.Abs(stations[i] - stations[i - 1]) <= 0.001f)
                    stations.RemoveAt(i);
            return stations;
        }

        private static float GetBridgeStructuralSoffitY(RoadPathSample sample, float station,
            float start, float end, RoadBridgeKit kit, bool hasPierCap)
        {
            float deckThickness = Mathf.Max(0.2f, kit.deckThickness);
            float lowestY = sample.Position.y + sample.Normal.y * (-deckThickness - 0.02f);
            if (kit.style == RoadBridgeStyle.PrecastGirder || kit.style == RoadBridgeStyle.Viaduct ||
                kit.style == RoadBridgeStyle.SteelThrough)
            {
                // The generated girders are 0.7 m deep and their centers sit 0.35 m below the deck.
                lowestY = Mathf.Min(lowestY,
                    sample.Position.y + sample.Normal.y * (-kit.deckThickness - 0.7f));
            }

            float bearingHeight = Mathf.Max(0.08f, kit.bearingHeight);
            bool atStart = Mathf.Abs(station - start) <= 0.001f;
            bool atEnd = Mathf.Abs(station - end) <= 0.001f;
            if (atStart || atEnd)
            {
                lowestY = Mathf.Min(lowestY,
                    sample.Position.y + sample.Normal.y * (-kit.deckThickness - bearingHeight));
                float abutmentHeight = Mathf.Max(1f, kit.deckThickness * 1.8f);
                lowestY = Mathf.Min(lowestY,
                    sample.Position.y + sample.Normal.y * (-kit.deckThickness * 0.75f - abutmentHeight * 0.5f));
            }

            if (hasPierCap)
                lowestY = Mathf.Min(lowestY,
                    sample.Position.y - kit.deckThickness - bearingHeight - 0.08f - 0.65f);
            return lowestY;
        }

        private static List<float> GetGeneratedPierCapStations(RoadSection road, float start, float end,
            float deckWidth, RoadBridgeKit kit, RoadBridgeSupportSettings settings, RoadSection[] roads,
            List<float> candidateStations)
        {
            var capStations = new List<float>();
            if (road == null || candidateStations == null) return capStations;
            float bearingHeight = Mathf.Max(0.08f, kit.bearingHeight);
            for (int i = 0; i < candidateStations.Count; i++)
            {
                float station = candidateStations[i];
                RoadPathSample sample = road.EvaluatePath(station);
                if (IsBridgeSupportExcluded(sample.Position, settings)) continue;

                float ground;
                if (!TryGetBaseSurfaceHeight(sample.Position, settings, out ground))
                    ground = settings != null ? settings.fallbackBaseElevation : 0f;
                float capBottomY = sample.Position.y - kit.deckThickness - bearingHeight - 0.08f - 0.65f;
                if (capBottomY - ground < Mathf.Max(0.5f, kit.minimumPierLength)) continue;

                Vector3 horizontalTangent = Vector3.ProjectOnPlane(sample.Tangent, Vector3.up).normalized;
                if (horizontalTangent.sqrMagnitude < 0.5f) horizontalTangent = Vector3.forward;
                Vector3 horizontalLateral = Vector3.Cross(Vector3.up, horizontalTangent).normalized;
                int columns = deckWidth > 14f ? 2 : 1;
                bool hasSafeColumn = false;
                for (int column = 0; column < columns; column++)
                {
                    float lateral = columns == 1 ? 0f : (column == 0 ? -deckWidth * 0.22f : deckWidth * 0.22f);
                    Vector3 basePoint = new Vector3(sample.Position.x, ground, sample.Position.z) + horizontalLateral * lateral;
                    if (IsBridgeSupportExcluded(basePoint, settings)) continue;
                    if (TryFindRoadPierConflict(basePoint, capBottomY, roads, road,
                            Mathf.Max(kit.pierWidth, kit.pierDepth) * 0.5f, out _)) continue;
                    hasSafeColumn = true;
                    break;
                }
                if (hasSafeColumn) capStations.Add(station);
            }
            return capStations;
        }

        private static bool IsStationInList(List<float> stations, float station)
        {
            if (stations == null) return false;
            for (int i = 0; i < stations.Count; i++)
                if (Mathf.Abs(stations[i] - station) <= 0.001f) return true;
            return false;
        }

        private static bool TryFindRoadPierConflict(Vector3 basePoint, float pierTopY, RoadSection[] roads,
            RoadSection currentRoad, float pierHalfWidth, out string roadName)
        {
            for (int roadIndex = 0; roadIndex < roads.Length; roadIndex++)
            {
                RoadSection other = roads[roadIndex];
                if (other == null || other == currentRoad || other.PathLength <= 0.1f) continue;
                float step = Mathf.Clamp(other.PathLength / 256f, 1f, 8f);
                float halfWidth = pierHalfWidth + (other.RoadWidth + other.EffectiveLeftSidewalkWidth +
                    other.EffectiveRightSidewalkWidth) * 0.5f + 0.1f;
                float halfWidthSquared = halfWidth * halfWidth;
                for (float station = 0f; station <= other.PathLength; station += step)
                {
                    RoadPathSample sample = other.EvaluatePath(Mathf.Min(station, other.PathLength));
                    float dx = sample.Position.x - basePoint.x;
                    float dz = sample.Position.z - basePoint.z;
                    if (dx * dx + dz * dz > halfWidthSquared)
                        continue;
                    if (sample.Position.y < basePoint.y - 0.25f || sample.Position.y > pierTopY + 0.25f)
                        continue;
                    roadName = other.name;
                    return true;
                }
            }
            roadName = null;
            return false;
        }

        private static bool TryGetBaseSurfaceHeight(Vector3 worldPosition,
            RoadBridgeSupportSettings settings, out float baseElevation)
        {
            if (settings != null && settings.baseSurface != null)
            {
                var ray = new Ray(worldPosition + Vector3.up * 1000f, Vector3.down);
                if (settings.baseSurface.Raycast(ray, out RaycastHit hit, 2000f))
                {
                    baseElevation = hit.point.y;
                    return true;
                }
            }
            if (TryGetTerrainHeight(worldPosition, out baseElevation))
                return true;
            baseElevation = 0f;
            return false;
        }

        private static void AddBridgeJoints(BuildContext context, float start, float end, float width, RoadBridgeKit kit)
        {
            float spacing = Mathf.Clamp(kit.expansionJointSpacing, 4f, 100f);
            for (float station = start + spacing; station < end - 0.5f; station += spacing)
                AddPathBox(context, "Expansion joint", station, 0f, 0.055f,
                    width, 0.035f, 0.12f, kit.jointMaterial, false, kit.expansionJointPrefab, false);
        }

        private static void AddBridgeDrains(BuildContext context, float start, float end, float width, RoadBridgeKit kit)
        {
            float spacing = Mathf.Clamp(kit.drainSpacing, 3f, 60f);
            for (float station = start + spacing * 0.5f; station < end; station += spacing)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    AddPathBox(context, "Deck scupper", station, side * (width * 0.46f), -0.06f,
                        0.18f, 0.08f, 0.3f, kit.drainMaterial != null ? kit.drainMaterial : kit.steelMaterial, false, null, false);
                    AddPathBox(context, "Drain downpipe", station, side * (width * 0.46f),
                        -kit.deckThickness - 0.48f, 0.09f, 0.9f, 0.09f,
                        kit.drainMaterial != null ? kit.drainMaterial : kit.steelMaterial, false, null, false);
                }
            }
        }

        private static void AddSteelTrussBay(BuildContext context, float start, float end, float deckWidth, RoadBridgeKit kit)
        {
            RoadPathSample a = context.Road.EvaluatePath(start);
            RoadPathSample b = context.Road.EvaluatePath(end);
            float height = Mathf.Max(kit.barrierHeight + 2.8f, 4f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 aBase = a.Position + a.Lateral * side * (deckWidth * 0.43f) + a.Normal * 0.1f;
                Vector3 bBase = b.Position + b.Lateral * side * (deckWidth * 0.43f) + b.Normal * 0.1f;
                Vector3 aTop = aBase + a.Normal * height;
                Vector3 bTop = bBase + b.Normal * height;
                AddBeamBetween(context, "Truss top chord", aTop, bTop, 0.24f, kit.steelMaterial, false, false);
                AddBeamBetween(context, "Truss vertical", aBase, aTop, 0.18f, kit.steelMaterial, false, false);
                AddBeamBetween(context, "Truss diagonal", aBase, bTop, 0.16f, kit.steelMaterial, false, false);
            }
        }

        private static void BuildTunnel(BuildContext context, float start, float end, RoadTunnelKit kit)
        {
            RoadSection road = context.Road;
            float interiorWidth = road.RoadWidth + Mathf.Max(0f, kit.sideClearance) * 2f;
            float shell = Mathf.Max(0.25f, kit.shellThickness);
            float moduleLength = Mathf.Clamp(kit.moduleLength, 1f, 50f);
            float clearHeight = Mathf.Max(2f, kit.clearHeight);
            float wallHeight = kit.style == RoadTunnelStyle.Arched
                ? Mathf.Max(0.8f, clearHeight - interiorWidth * 0.5f)
                : clearHeight;
            GameObject modulePrefab = kit.style == RoadTunnelStyle.Arched ? kit.archedModulePrefab :
                kit.style == RoadTunnelStyle.CutAndCover ? kit.cutCoverModulePrefab : kit.boxModulePrefab;
            WarnForRigidModuleCurve(context, start, end, moduleLength,
                modulePrefab != null || (kit.buildServiceWalks && kit.serviceWalkPrefab != null));

            for (float station = start; station < end - 0.001f;)
            {
                float next = Mathf.Min(end, station + moduleLength);
                float wallCenterY = wallHeight * 0.5f;
                if (modulePrefab != null)
                {
                    AddPathSegmentBox(context, "Tunnel shell module", station, next, 0f,
                        (clearHeight + shell) * 0.5f, interiorWidth + shell * 2f, clearHeight + shell, 0.08f,
                        kit.concreteMaterial, false, modulePrefab, false);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        AddPathSegmentColliderBox(context, "Tunnel shell collision wall", station, next,
                            side * (interiorWidth * 0.5f + shell * 0.5f), wallCenterY,
                            shell, wallHeight + shell, 0.08f);
                    }
                    AddPathSegmentColliderBox(context, "Tunnel shell collision roof", station, next, 0f,
                        clearHeight + shell * 0.5f, interiorWidth + shell * 2f, shell, 0.08f);
                }
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        AddPathSegmentBox(context, "Tunnel shell wall", station, next,
                            side * (interiorWidth * 0.5f + shell * 0.5f), wallCenterY,
                            shell, wallHeight + shell, 0.08f, kit.concreteMaterial, false);
                    }
                    if (kit.style == RoadTunnelStyle.Arched)
                        AddArchedRoofModule(context, station, next, interiorWidth, wallHeight, shell, kit);
                    else
                        AddPathSegmentBox(context, kit.style == RoadTunnelStyle.CutAndCover ? "Cut-and-cover roof slab" : "Tunnel roof slab",
                            station, next, 0f, clearHeight + shell * 0.5f,
                            interiorWidth + shell * 2f, shell, 0.08f, kit.concreteMaterial, false);
                }

                if (kit.buildServiceWalks)
                {
                    for (int side = -1; side <= 1; side += 2)
                        AddPathSegmentBox(context, "Tunnel service walk", station, next,
                            side * (interiorWidth * 0.5f - kit.serviceWalkWidth * 0.5f),
                            Mathf.Max(0.1f, kit.serviceWalkHeight) * 0.5f,
                            kit.serviceWalkWidth, Mathf.Max(0.1f, kit.serviceWalkHeight), 0.06f,
                            kit.liningMaterial != null ? kit.liningMaterial : kit.concreteMaterial, false, kit.serviceWalkPrefab);
                }
                station = next;
            }

            if (kit.buildPortalFrames)
            {
                AddTunnelPortal(context, start, interiorWidth, clearHeight, shell, kit);
                AddTunnelPortal(context, end, interiorWidth, clearHeight, shell, kit);
            }
            if (kit.buildLightHousings)
            {
                float spacing = Mathf.Clamp(kit.lightSpacing, 2f, 80f);
                for (float station = start + spacing * 0.5f; station < end; station += spacing)
                {
                    AddPathBox(context, "Tunnel light housing", station, 0f,
                        clearHeight - shell - 0.08f, kit.lightHousingWidth, 0.12f, 0.8f,
                        kit.lightMaterial, false, kit.lightHousingPrefab, false);
                }
            }

            if (kit.buildVentHousings)
            {
                float spacing = Mathf.Clamp(kit.ventSpacing, 2f, 100f);
                float ventWidth = Mathf.Max(0.1f, kit.ventHousingWidth);
                float ventHeight = Mathf.Max(0.1f, kit.ventHousingHeight);
                float ventDepth = Mathf.Max(0.1f, kit.ventHousingDepth);
                float availableHeadroom = clearHeight - ventHeight;
                if (availableHeadroom + 0.001f < Mathf.Max(0f, kit.ventMinimumHeadroom))
                {
                    Debug.LogWarning("Tunnel ventilation housings were skipped because they would reduce clear headroom to " +
                                     availableHeadroom.ToString("0.##") + " m, below the kit minimum of " +
                                     kit.ventMinimumHeadroom.ToString("0.##") + " m.", context.Span);
                }
                else
                {
                    for (float station = start + spacing * 0.5f; station < end; station += spacing)
                    {
                        AddPathBox(context, "Tunnel ventilation housing", station, 0f,
                            clearHeight - ventHeight * 0.5f - 0.02f, ventWidth, ventHeight, ventDepth,
                            kit.liningMaterial != null ? kit.liningMaterial : kit.concreteMaterial,
                            false, kit.ventHousingPrefab, false);
                    }
                }
            }

            if (kit.buildTechnicalExits)
                BuildTunnelTechnicalExits(context, start, end, interiorWidth, wallHeight, shell, kit);

            float proxySpacing = Mathf.Min(Mathf.Max(16f, (end - start) * 0.5f), 40f);
            for (float station = start; station < end - 0.001f;)
            {
                float next = Mathf.Min(end, station + proxySpacing);
                next = GetCurveLimitedSegmentEnd(road, station, next);
                if (kit.style == RoadTunnelStyle.Arched)
                    AddArchedRoofModule(context, station, next, interiorWidth, wallHeight, shell, kit, true, 5);
                else
                    AddPathSegmentBox(context, "Tunnel LOD roof proxy", station, next, 0f,
                        clearHeight + shell * 0.5f, interiorWidth + shell * 2f, shell,
                        0.12f, kit.concreteMaterial, true);
                AddPathSegmentBox(context, "Tunnel LOD left wall proxy", station, next,
                    -(interiorWidth * 0.5f + shell * 0.5f), wallHeight * 0.5f,
                    shell, wallHeight + shell, 0.12f, kit.concreteMaterial, true);
                AddPathSegmentBox(context, "Tunnel LOD right wall proxy", station, next,
                    interiorWidth * 0.5f + shell * 0.5f, wallHeight * 0.5f,
                    shell, wallHeight + shell, 0.12f, kit.concreteMaterial, true);
                station = next;
            }
        }

        private static void AddArchedRoofModule(BuildContext context, float startStation, float endStation,
            float interiorWidth, float wallHeight, float shell, RoadTunnelKit kit, bool proxy = false, int arcSegments = 8)
        {
            arcSegments = Mathf.Clamp(arcSegments, 3, 12);
            float radius = interiorWidth * 0.5f;
            float outerRadius = radius + shell * 0.5f;
            float angleStep = Mathf.PI / arcSegments;
            if (!TryGetStructureSegmentFrame(context.Road, startStation, endStation, 0.12f,
                    out StructureSegmentFrame frame))
                return;
            RoadPathSample middle = context.Road.EvaluatePath((startStation + endStation) * 0.5f);
            for (int segment = 0; segment < arcSegments; segment++)
            {
                float angle = -Mathf.PI * 0.5f + (segment + 0.5f) * angleStep;
                float x = outerRadius * Mathf.Sin(angle);
                float y = wallHeight + outerRadius * Mathf.Cos(angle);
                Vector3 center = frame.center + middle.Lateral * x + middle.Normal * y;
                Quaternion rotation = frame.rotation * Quaternion.AngleAxis(-angle * Mathf.Rad2Deg, Vector3.forward);
                float arcWidth = outerRadius * angleStep + 0.05f;
                AddWorldBox(context, proxy ? "Tunnel LOD arched roof proxy segment" : "Arched tunnel shell",
                    center, rotation, new Vector3(arcWidth, shell, frame.length), kit.concreteMaterial, proxy, null, !proxy);
            }
        }

        private static void BuildTunnelTechnicalExits(BuildContext context, float start, float end,
            float interiorWidth, float wallHeight, float shell, RoadTunnelKit kit)
        {
            float spacing = Mathf.Clamp(kit.technicalExitSpacing, 2f, 100f);
            float requestedWidth = Mathf.Max(0.2f, kit.technicalExitWidth);
            float doorWidth = Mathf.Min(requestedWidth, spacing * 0.8f);
            if (doorWidth + 0.001f < requestedWidth)
            {
                Debug.LogWarning("Tunnel technical-exit width was reduced to keep adjacent doors separated. " +
                                 "Increase spacing or reduce the configured width.", context.Span);
            }

            float availableWallHeight = Mathf.Max(0.2f, wallHeight);
            float doorHeight = Mathf.Min(Mathf.Max(0.2f, kit.technicalExitHeight), availableWallHeight);
            if (doorHeight + 0.001f < kit.technicalExitHeight)
            {
                Debug.LogWarning("Tunnel technical-exit doors were shortened to fit the side wall and preserve road clearance.",
                    context.Span);
            }

            float doorDepth = Mathf.Min(Mathf.Max(0.04f, kit.technicalExitDepth), shell);
            float frameWidth = Mathf.Min(Mathf.Max(0.04f, kit.technicalExitFrameWidth),
                Mathf.Min(doorWidth * 0.25f, doorHeight * 0.25f));
            int builtDoors = 0;
            for (float station = start + spacing * 0.5f; station < end - doorWidth * 0.5f; station += spacing)
            {
                if (kit.technicalExitSide == RoadTunnelTechnicalExitSide.Left ||
                    kit.technicalExitSide == RoadTunnelTechnicalExitSide.Both)
                {
                    AddTunnelTechnicalExit(context, station, -1f, interiorWidth, doorWidth, doorHeight,
                        doorDepth, frameWidth, shell, kit);
                    builtDoors++;
                }

                if (kit.technicalExitSide == RoadTunnelTechnicalExitSide.Right ||
                    kit.technicalExitSide == RoadTunnelTechnicalExitSide.Both)
                {
                    AddTunnelTechnicalExit(context, station, 1f, interiorWidth, doorWidth, doorHeight,
                        doorDepth, frameWidth, shell, kit);
                    builtDoors++;
                }

                if (builtDoors >= 2048)
                {
                    Debug.LogWarning("Tunnel technical-exit generation reached the 2048-door safety limit; " +
                                     "increase spacing or shorten the structure span.", context.Span);
                    break;
                }
            }
        }

        private static void AddTunnelTechnicalExit(BuildContext context, float station, float side,
            float interiorWidth, float doorWidth, float doorHeight, float doorDepth, float frameWidth,
            float shell, RoadTunnelKit kit)
        {
            string sideName = side < 0f ? "Left" : "Right";
            float wallCenterLateral = interiorWidth * 0.5f + shell * 0.5f;
            // A small visual overlap keeps the door visible on the wall face. Door pieces are
            // deliberately non-collidable and do not cut the continuous tunnel shell.
            float centerLateral = side * (wallCenterLateral - (shell * 0.5f - doorDepth * 0.5f + 0.01f));
            Material frameMaterial = kit.portalMaterial != null ? kit.portalMaterial : kit.concreteMaterial;
            Material panelMaterial = kit.liningMaterial != null ? kit.liningMaterial : kit.concreteMaterial;

            if (kit.technicalExitPrefab != null)
            {
                AddPathBox(context, "Tunnel technical exit " + sideName, station, centerLateral,
                    doorHeight * 0.5f, doorDepth, doorHeight, doorWidth, frameMaterial,
                    false, kit.technicalExitPrefab, false);
                return;
            }

            float jambStationOffset = doorWidth * 0.5f - frameWidth * 0.5f;
            AddPathBox(context, "Tunnel technical exit " + sideName + " left frame", station - jambStationOffset,
                centerLateral, doorHeight * 0.5f, doorDepth, doorHeight, frameWidth, frameMaterial, false, null, false);
            AddPathBox(context, "Tunnel technical exit " + sideName + " right frame", station + jambStationOffset,
                centerLateral, doorHeight * 0.5f, doorDepth, doorHeight, frameWidth, frameMaterial, false, null, false);
            AddPathBox(context, "Tunnel technical exit " + sideName + " header", station,
                centerLateral, doorHeight - frameWidth * 0.5f, doorDepth, frameWidth, doorWidth, frameMaterial, false, null, false);
            AddPathBox(context, "Tunnel technical exit " + sideName + " sill", station,
                centerLateral, frameWidth * 0.5f, doorDepth, frameWidth, doorWidth, frameMaterial, false, null, false);

            float panelDepth = Mathf.Min(shell * 0.65f, doorDepth * 0.65f);
            float panelLateral = side * (wallCenterLateral - (shell * 0.5f - panelDepth * 0.5f + 0.01f));
            float panelWidth = Mathf.Max(0.04f, doorWidth - frameWidth * 2f);
            float panelHeight = Mathf.Max(0.04f, doorHeight - frameWidth * 2f);
            AddPathBox(context, "Tunnel technical exit " + sideName + " panel", station,
                panelLateral, doorHeight * 0.5f, panelDepth, panelHeight, panelWidth,
                panelMaterial, false, null, false);

            float handleDepth = Mathf.Min(0.06f, doorDepth * 0.2f);
            float handleLateral = side * (interiorWidth * 0.5f - 0.01f + handleDepth * 0.5f);
            AddPathBox(context, "Tunnel technical exit " + sideName + " handle",
                station + doorWidth * 0.25f, handleLateral, doorHeight * 0.52f,
                handleDepth, 0.16f, 0.05f,
                kit.lightMaterial != null ? kit.lightMaterial : frameMaterial, false, null, false);
        }

        private static void AddTunnelPortal(BuildContext context, float station, float interiorWidth,
            float clearHeight, float shell, RoadTunnelKit kit)
        {
            RoadPathSample sample = context.Road.EvaluatePath(station);
            float frameDepth = Mathf.Max(0.3f, kit.portalFrameDepth);
            Material material = kit.portalMaterial != null ? kit.portalMaterial : kit.concreteMaterial;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 center = sample.Position + sample.Lateral * side * (interiorWidth * 0.5f + shell * 0.5f) +
                                 sample.Normal * (clearHeight * 0.5f);
                AddWorldBox(context, "Tunnel portal jamb", center, sample.Rotation,
                    new Vector3(shell * 1.6f, clearHeight + shell, frameDepth), material, false);
            }
            Vector3 lintelCenter = sample.Position + sample.Normal * (clearHeight + shell * 0.5f);
            AddWorldBox(context, "Tunnel portal lintel", lintelCenter, sample.Rotation,
                new Vector3(interiorWidth + shell * 3.2f, shell * 1.6f, frameDepth), material, false);
        }

        private static void AddLodGroup(BuildContext context, float start, float end)
        {
            if (context.Detailed.Count == 0 || context.Proxy.Count == 0)
                return;
            LODGroup group = Undo.AddComponent<LODGroup>(context.Root.gameObject);
            float detailToProxyTransition = context.Span.Kind == RoadStructureKind.Bridge
                ? Mathf.Clamp(context.Span.BridgeKit.lod1ScreenRelativeHeight, 0.01f, 0.8f)
                : Mathf.Clamp(context.Span.TunnelKit.lod1ScreenRelativeHeight, 0.01f, 0.8f);
            LOD[] lods =
            {
                new LOD(detailToProxyTransition, context.Detailed.ToArray()),
                // The last LOD stays visible at every screen size. The renderer still performs
                // frustum culling; a positive threshold here would cull the structure entirely.
                new LOD(0f, context.Proxy.ToArray())
            };
            group.SetLODs(lods);
            group.size = Mathf.Max(5f, end - start);
            group.RecalculateBounds();
        }

        private static void WarnForRigidModuleCurve(BuildContext context, float start, float end,
            float moduleLength, bool hasRigidPrefab)
        {
            if (!hasRigidPrefab || !RigidModulesNeedCurveWarning(context.Road, start, end, moduleLength,
                    out float maximumTurnDegrees))
                return;
            Debug.LogWarning("Rigid structure modules turn up to " + maximumTurnDegrees.ToString("0.#") +
                             " degrees per module. Use shorter modules or procedural geometry to reduce gaps on this curve.",
                context.Span);
        }

        private static void AddPathSegmentBox(BuildContext context, string name, float startStation, float endStation,
            float lateralOffset, float normalOffset, float width, float height, float seamOverlap,
            Material material, bool proxy, GameObject prefab = null, bool collidable = true, float localRollDegrees = 0f)
        {
            if (!TryGetStructureSegmentFrame(context.Road, startStation, endStation, seamOverlap,
                    out StructureSegmentFrame frame))
                return;
            RoadPathSample middle = context.Road.EvaluatePath((startStation + endStation) * 0.5f);
            Vector3 center = frame.center + middle.Lateral * lateralOffset + middle.Normal * normalOffset;
            Quaternion rotation = frame.rotation * Quaternion.AngleAxis(localRollDegrees, Vector3.forward);
            AddWorldBox(context, name, center, rotation,
                new Vector3(Mathf.Max(0.04f, width), Mathf.Max(0.04f, height), Mathf.Max(0.04f, frame.length)),
                material, proxy, prefab, collidable);
        }

        private static void AddPathBox(BuildContext context, string name, float station, float lateralOffset,
            float normalOffset, float width, float height, float length, Material material, bool proxy,
            GameObject prefab = null, bool collidable = true)
        {
            RoadPathSample sample = context.Road.EvaluatePath(station);
            Vector3 center = sample.Position + sample.Lateral * lateralOffset + sample.Normal * normalOffset;
            AddWorldBox(context, name, center, sample.Rotation,
                new Vector3(Mathf.Max(0.04f, width), Mathf.Max(0.04f, height), Mathf.Max(0.04f, length)), material, proxy, prefab, collidable);
        }

        private static void AddPathSegmentColliderBox(BuildContext context, string name, float startStation,
            float endStation, float lateralOffset, float normalOffset, float width, float height, float seamOverlap)
        {
            if (!TryGetStructureSegmentFrame(context.Road, startStation, endStation, seamOverlap,
                    out StructureSegmentFrame frame))
                return;
            RoadPathSample middle = context.Road.EvaluatePath((startStation + endStation) * 0.5f);
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(context.Root, false);
            part.transform.localPosition = context.Span.transform.InverseTransformPoint(
                frame.center + middle.Lateral * lateralOffset + middle.Normal * normalOffset);
            part.transform.localRotation = Quaternion.Inverse(context.Span.transform.rotation) * frame.rotation;
            part.transform.localScale = new Vector3(Mathf.Max(0.04f, width), Mathf.Max(0.04f, height),
                Mathf.Max(0.04f, frame.length));
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.enabled = false;
            Undo.RegisterCreatedObjectUndo(part, context.UndoName);
        }

        private static void AddWorldBox(BuildContext context, string name, Vector3 worldCenter,
            Quaternion worldRotation, Vector3 size, Material material, bool proxy, GameObject prefab = null,
            bool collidable = true)
        {
            if (prefab != null && !proxy)
            {
                AddPrefab(context, name, prefab, worldCenter, worldRotation, size, material, collidable);
                return;
            }
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(context.Root, false);
            part.transform.localPosition = context.Span.transform.InverseTransformPoint(worldCenter);
            part.transform.localRotation = Quaternion.Inverse(context.Span.transform.rotation) * worldRotation;
            part.transform.localScale = size;
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (proxy)
            {
                Collider collider = part.GetComponent<Collider>();
                if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
                context.Proxy.Add(renderer);
            }
            else
            {
                context.Detailed.Add(renderer);
            }
            if (!collidable)
            {
                Collider collider = part.GetComponent<Collider>();
                if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
            }
            Undo.RegisterCreatedObjectUndo(part, context.UndoName);
        }

        private static void AddPrefab(BuildContext context, string name, GameObject prefab,
            Vector3 worldCenter, Quaternion worldRotation, Vector3 targetSize, Material material, bool collidable)
        {
            GameObject instance = PrefabUtility.IsPartOfPrefabAsset(prefab)
                ? PrefabUtility.InstantiatePrefab(prefab) as GameObject
                : null;
            if (instance == null) instance = UnityEngine.Object.Instantiate(prefab);
            instance.name = name + " (" + prefab.name + ")";
            instance.transform.SetParent(context.Root, false);
            instance.transform.SetPositionAndRotation(worldCenter, worldRotation);
            instance.transform.localScale = Vector3.one;

            Bounds localBounds = CalculatePrefabLocalBounds(instance.transform);
            Vector3 sourceSize = localBounds.size;
            Vector3 fittedScale = new Vector3(
                sourceSize.x > 0.001f ? targetSize.x / sourceSize.x : 1f,
                sourceSize.y > 0.001f ? targetSize.y / sourceSize.y : 1f,
                sourceSize.z > 0.001f ? targetSize.z / sourceSize.z : 1f);
            instance.transform.localScale = fittedScale;
            instance.transform.position = CalculatePrefabRootPosition(worldCenter, worldRotation, localBounds, fittedScale);

            MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (material != null) renderers[i].sharedMaterial = material;
                context.Detailed.Add(renderers[i]);
            }
            Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
            if (!collidable)
            {
                for (int i = 0; i < colliders.Length; i++) UnityEngine.Object.DestroyImmediate(colliders[i]);
            }
            else if (colliders.Length == 0)
            {
                BoxCollider collider = instance.AddComponent<BoxCollider>();
                collider.center = localBounds.center;
                collider.size = sourceSize;
            }
            Undo.RegisterCreatedObjectUndo(instance, context.UndoName);
        }

        public static Bounds CalculatePrefabLocalBounds(Transform root)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            SkinnedMeshRenderer[] skinnedRenderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool hasBounds = false;
            Bounds aggregate = default;
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter.sharedMesh == null) continue;
                EncapsulateLocalBounds(root, filter.transform, filter.sharedMesh.bounds, ref aggregate, ref hasBounds);
            }
            for (int i = 0; i < skinnedRenderers.Length; i++)
                EncapsulateLocalBounds(root, skinnedRenderers[i].transform, skinnedRenderers[i].localBounds,
                    ref aggregate, ref hasBounds);
            return hasBounds ? aggregate : new Bounds(Vector3.zero, Vector3.one);
        }

        public static Vector3 CalculatePrefabRootPosition(Vector3 desiredWorldCenter, Quaternion worldRotation,
            Bounds prefabLocalBounds, Vector3 fittedScale)
        {
            return desiredWorldCenter - worldRotation * Vector3.Scale(prefabLocalBounds.center, fittedScale);
        }

        private static void EncapsulateLocalBounds(Transform root, Transform sourceTransform, Bounds sourceBounds,
            ref Bounds aggregate, ref bool hasBounds)
        {
            Vector3 min = sourceBounds.min;
            Vector3 max = sourceBounds.max;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 sourceLocal = new Vector3(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z);
                Vector3 world = sourceTransform.TransformPoint(sourceLocal);
                Vector3 local = root.InverseTransformPoint(world);
                if (!hasBounds) { aggregate = new Bounds(local, Vector3.zero); hasBounds = true; }
                else aggregate.Encapsulate(local);
            }
        }

        private static void AddBeamBetween(BuildContext context, string name, Vector3 start, Vector3 end,
            float thickness, Material material, bool proxy, bool collidable = true)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            if (length < 0.05f) return;
            Quaternion rotation = Quaternion.LookRotation(direction / length, Vector3.up);
            AddWorldBox(context, name, (start + end) * 0.5f, rotation,
                new Vector3(thickness, thickness, length), material, proxy, null, collidable);
        }

        private static bool TryGetTerrainHeight(Vector3 world, out float height)
        {
            Terrain[] terrains = Terrain.activeTerrains;
            for (int i = 0; i < terrains.Length; i++)
            {
                Terrain terrain = terrains[i];
                if (terrain == null || terrain.terrainData == null) continue;
                Vector3 local = world - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (local.x >= 0f && local.z >= 0f && local.x <= size.x && local.z <= size.z)
                {
                    height = terrain.SampleHeight(world) + terrain.transform.position.y;
                    return true;
                }
            }
            height = 0f;
            return false;
        }

        private static bool HasUnitScale(Transform transform)
        {
            Vector3 scale = transform.lossyScale;
            return IsFinite(scale.x) && IsFinite(scale.y) && IsFinite(scale.z) &&
                   Mathf.Abs(scale.x - 1f) <= 0.001f && Mathf.Abs(scale.y - 1f) <= 0.001f && Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static bool TryValidateBuildInputs(RoadStructureSpan span, RoadSection road, out string reason)
        {
            if (road == null)
            {
                reason = "A road section is required to build this structure.";
                return false;
            }
            if (!IsFiniteVector(span.transform.position) || !IsFiniteQuaternion(span.transform.rotation))
            {
                reason = "The structure transform contains a non-finite position or rotation value.";
                return false;
            }
            if (!IsFiniteVector(road.transform.position) || !IsFiniteQuaternion(road.transform.rotation))
            {
                reason = "The road section transform contains a non-finite position or rotation value.";
                return false;
            }

            if (span.Kind == RoadStructureKind.Bridge)
            {
                RoadBridgeKit kit = span.BridgeKit;
                if (kit == null || !Enum.IsDefined(typeof(RoadBridgeStyle), kit.style))
                {
                    reason = "Assign a bridge kit with a valid bridge style before building.";
                    return false;
                }
                if (!TryValidateFiniteFields("RoadBridgeKit", new[]
                    {
                        "deckThickness", "deckOverhang", "moduleLength", "expansionJointSpacing",
                        "barrierHeight", "barrierWidth", "supportSpacing", "pierWidth", "pierDepth",
                        "bearingHeight", "abutmentLength", "drainSpacing", "minimumPierLength",
                        "lod1ScreenRelativeHeight"
                    }, new[]
                    {
                        kit.deckThickness, kit.deckOverhang, kit.moduleLength, kit.expansionJointSpacing,
                        kit.barrierHeight, kit.barrierWidth, kit.supportSpacing, kit.pierWidth, kit.pierDepth,
                        kit.bearingHeight, kit.abutmentLength, kit.drainSpacing, kit.minimumPierLength,
                        kit.lod1ScreenRelativeHeight
                    }, out reason))
                    return false;

                RoadBridgeSupportSettings support = span.BridgeSupportSettings;
                if (!TryValidateFiniteFields("Bridge support settings", new[]
                    {
                        "fallbackBaseElevation", "minimumClearance"
                    }, new[] { support.fallbackBaseElevation, support.minimumClearance }, out reason))
                    return false;
                if (support.manualStations != null)
                {
                    for (int i = 0; i < support.manualStations.Count; i++)
                    {
                        if (!IsFinite(support.manualStations[i]))
                        {
                            reason = "Bridge support manualStations contains a non-finite value at index " + i + ".";
                            return false;
                        }
                    }
                }
                if (support.baseSurface != null && !IsValidBounds(support.baseSurface.bounds))
                {
                    reason = "Bridge support baseSurface must have finite world bounds with non-negative dimensions.";
                    return false;
                }
                if (support.worldExclusionZones != null)
                {
                    for (int i = 0; i < support.worldExclusionZones.Count; i++)
                    {
                        if (!IsValidBounds(support.worldExclusionZones[i]))
                        {
                            reason = "Bridge support exclusion zone " + i + " must have a finite center and non-negative finite size.";
                            return false;
                        }
                    }
                }
            }
            else if (span.Kind == RoadStructureKind.Tunnel)
            {
                RoadTunnelKit kit = span.TunnelKit;
                if (kit == null || !Enum.IsDefined(typeof(RoadTunnelStyle), kit.style))
                {
                    reason = "Assign a tunnel kit with a valid tunnel style before building.";
                    return false;
                }
                if (!TryValidateFiniteFields("RoadTunnelKit", new[]
                    {
                        "shellThickness", "clearHeight", "sideClearance", "serviceWalkWidth",
                        "serviceWalkHeight", "moduleLength", "portalFrameDepth", "lightSpacing",
                        "lightHousingWidth", "ventSpacing", "ventHousingWidth", "ventHousingHeight",
                        "ventHousingDepth", "ventMinimumHeadroom", "technicalExitSpacing",
                        "technicalExitWidth", "technicalExitHeight", "technicalExitDepth",
                        "technicalExitFrameWidth", "lod1ScreenRelativeHeight"
                    }, new[]
                    {
                        kit.shellThickness, kit.clearHeight, kit.sideClearance, kit.serviceWalkWidth,
                        kit.serviceWalkHeight, kit.moduleLength, kit.portalFrameDepth, kit.lightSpacing,
                        kit.lightHousingWidth, kit.ventSpacing, kit.ventHousingWidth, kit.ventHousingHeight,
                        kit.ventHousingDepth, kit.ventMinimumHeadroom, kit.technicalExitSpacing,
                        kit.technicalExitWidth, kit.technicalExitHeight, kit.technicalExitDepth,
                        kit.technicalExitFrameWidth, kit.lod1ScreenRelativeHeight
                    }, out reason))
                    return false;
                if (kit.buildTechnicalExits &&
                    !Enum.IsDefined(typeof(RoadTunnelTechnicalExitSide), kit.technicalExitSide))
                {
                    reason = "Select a valid tunnel technical-exit side before building.";
                    return false;
                }
            }
            else
            {
                reason = "Select a valid bridge or tunnel structure kind.";
                return false;
            }

            RoadTerrainExcavationSettings excavation = span.Excavation;
            if (excavation != null && excavation.enabled &&
                !TryValidateFiniteFields("Terrain excavation settings", new[]
                {
                    "clearanceWidth", "pathSampleSpacing", "excavationDepth", "accessRampLength",
                    "portalExcavationLength"
                }, new[]
                {
                    excavation.clearanceWidth, excavation.pathSampleSpacing, excavation.excavationDepth,
                    excavation.accessRampLength, excavation.portalExcavationLength
                }, out reason))
                return false;

            if (!IsFinite(road.PathLength) || road.PathLength <= 0.001f)
            {
                reason = "The structure road path must have a finite, positive length.";
                return false;
            }

            reason = null;
            return true;
        }

        private static bool TryValidateFiniteFields(string owner, string[] fieldNames, float[] values,
            out string reason)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (IsFinite(values[i]))
                    continue;
                reason = owner + "." + fieldNames[i] + " must be finite before building.";
                return false;
            }
            reason = null;
            return true;
        }

        private static bool IsFiniteVector(Vector3 value) =>
            IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        private static bool IsFiniteQuaternion(Quaternion value) =>
            IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);

        private static bool IsValidBounds(Bounds bounds)
        {
            Vector3 size = bounds.size;
            return IsFiniteVector(bounds.center) && IsFiniteVector(size) &&
                   size.x >= 0f && size.y >= 0f && size.z >= 0f;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
