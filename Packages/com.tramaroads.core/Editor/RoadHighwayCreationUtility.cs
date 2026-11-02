using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>
    /// One-click highway pieces: dual carriageways, exit and entrance ramps, 270° loops and collector
    /// roads (a parallel one-way road that leaves through an exit and rejoins through an entrance).
    /// Every command is a single Undo step and keeps the new pieces with their carriageway.
    /// </summary>
    public static class RoadHighwayCreationUtility
    {
        public const string Highway2Id = "highway2";
        public const string Highway3Id = "highway3";
        private const float ConnectionTolerance = 0.01f;

        /// <summary>Two one-way carriageways separated by a median, starting at <paramref name="start"/>.</summary>
        public static bool TryCreateHighway(Scene scene, Vector3 start, float yawDegrees, float length, int lanes,
            float medianWidth, out List<RoadSection> carriageways, out string message)
        {
            RoadTypePreset preset = RoadTypePresetLibrary.GetBuiltIn(lanes >= 3 ? Highway3Id : Highway2Id);
            Vector3 forward = Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.forward;
            var points = new List<Vector3> { start, start + forward * Mathf.Max(20f, length) };
            // Drawn as a dual carriageway, so both go to the Highways folder in one Undo step.
            return RoadPathUtility.TryCreateRoad(scene, points, null, null, preset, 0f, 0f, false, true,
                Mathf.Max(0.5f, medianWidth), out carriageways, out message);
        }

        /// <summary>
        /// Travel direction served by a ramp on <paramref name="side"/>, read from the carriageway's outer lane.
        /// </summary>
        public static bool TryGetTravelDirection(RoadSection carriageway, RoadSectionSide side,
            out RoadTravelDirection direction, out string message)
        {
            direction = RoadTravelDirection.IncreasingStation;
            message = null;
            if (carriageway == null)
            {
                message = RoadText.T("highway.selectCarriageway");
                return false;
            }
            List<RoadLaneDirection> directions = carriageway.crossSection?.directions;
            int outer = side == RoadSectionSide.Right ? carriageway.EffectiveLaneCount - 1 : 0;
            if (directions == null || directions.Count != carriageway.EffectiveLaneCount ||
                directions[outer] == RoadLaneDirection.Unspecified)
            {
                message = RoadText.T("highway.needOneWay");
                return false;
            }
            direction = directions[outer] == RoadLaneDirection.DecreasingStation
                ? RoadTravelDirection.DecreasingStation : RoadTravelDirection.IncreasingStation;
            return true;
        }

        /// <summary>Ramp length along the carriageway (taper plus separation) with default ramp settings.</summary>
        public static float RampFootprint
        {
            get
            {
                var probe = new GameObject("__TramaRampProbe") { hideFlags = HideFlags.HideAndDontSave };
                try { RoadRamp ramp = probe.AddComponent<RoadRamp>(); return ramp.taperLength + ramp.separationLength; }
                finally { Object.DestroyImmediate(probe); }
            }
        }

        /// <summary>
        /// Exit or entrance ramp. A negative <paramref name="station"/> searches the first free station from the
        /// middle of the carriageway outward. With <paramref name="loop"/> a 270° loop is attached to its free end.
        /// </summary>
        public static bool TryCreateRamp(RoadSection carriageway, RoadRampKind kind, RoadSectionSide side, int lanes,
            float station, HighwayLoop loop, out RoadRamp ramp, out string message)
        {
            ramp = null;
            if (!TryGetTravelDirection(carriageway, side, out RoadTravelDirection direction, out message))
                return false;
            string undoName = RoadText.T(loop == HighwayLoop.None ? "highway.undoRamp" : "highway.undoLoop");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            try
            {
                RoadNetwork network = RoadHierarchyUtility.FindOrCreateNetwork(carriageway.gameObject.scene, undoName);
                float footprint = RampFootprint;
                IEnumerable<float> stations = station >= 0f ? new[] { station } : CandidateStations(carriageway, footprint);
                string lastError = RoadText.T("highway.noRoom");
                foreach (float candidate in stations)
                {
                    ramp = RoadAdvancedEditingUtility.CreateRampObject(carriageway, candidate, kind, side, direction,
                        Mathf.Clamp(lanes, 1, 2), undoName);
                    if (!ramp.TryValidate(out lastError))
                    {
                        Undo.DestroyObjectImmediate(ramp.gameObject);
                        ramp = null;
                        continue;
                    }
                    break;
                }
                if (ramp == null)
                    throw new InvalidOperationException(lastError);
                RoadSection loopRoad = loop == HighwayLoop.None ? null
                    : RoadAdvancedEditingUtility.CreateLoopObject(ramp, loop == HighwayLoop.Left, undoName);
                if (!RoadNetworkEditor.TryRebuildWithUndo(network, false, out string error))
                    throw new InvalidOperationException(error);
                Selection.activeGameObject = loopRoad != null ? loopRoad.gameObject : ramp.gameObject;
                EditorSceneManager.MarkSceneDirty(carriageway.gameObject.scene);
                message = RoadText.T(loop == HighwayLoop.None ? "highway.rampDone" : "highway.loopDone", ramp.station);
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                ramp = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>
        /// Collector road on <paramref name="side"/>: an exit, a one-way road of <paramref name="length"/> metres
        /// parallel to the carriageway and an entrance back onto it. The collector is a normal street, so T/X
        /// junctions can be inserted in its middle. Needs a straight, level stretch of carriageway.
        /// </summary>
        public static bool TryCreateCollector(RoadSection carriageway, RoadSectionSide side, int lanes, float length,
            float station, out RoadSection collector, out string message)
        {
            collector = null;
            if (!TryGetTravelDirection(carriageway, side, out RoadTravelDirection direction, out message))
                return false;
            length = Mathf.Max(10f, length);
            string undoName = RoadText.T("highway.undoCollector");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            try
            {
                RoadNetwork network = RoadHierarchyUtility.FindOrCreateNetwork(carriageway.gameObject.scene, undoName);
                float footprint = RampFootprint;
                float total = footprint * 2f + length;
                IEnumerable<float> stations = station >= 0f ? new[] { station } : CandidateStations(carriageway, total);
                string lastError = RoadText.T("highway.noRoom");
                foreach (float start in stations)
                {
                    if (TryPlaceCollector(carriageway, side, direction, lanes, length, start, footprint, undoName,
                            out collector, out lastError))
                        break;
                }
                if (collector == null)
                    throw new InvalidOperationException(lastError);
                if (!RoadNetworkEditor.TryRebuildWithUndo(network, false, out string error))
                    throw new InvalidOperationException(error);
                Selection.activeGameObject = collector.gameObject;
                EditorSceneManager.MarkSceneDirty(carriageway.gameObject.scene);
                message = RoadText.T("highway.collectorDone", collector.PathLength);
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                collector = null;
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        private static bool TryPlaceCollector(RoadSection carriageway, RoadSectionSide side, RoadTravelDirection direction,
            int lanes, float length, float start, float footprint, string undoName, out RoadSection collector, out string error)
        {
            collector = null;
            // In travel order the exit comes first and the entrance after the collector.
            bool increasing = direction == RoadTravelDirection.IncreasingStation;
            float exitStation = increasing ? start : start + footprint + length;
            float entranceStation = increasing ? start + footprint + length : start;
            lanes = Mathf.Clamp(lanes, 1, 2);
            var created = new List<GameObject>();
            RoadRamp exit = RoadAdvancedEditingUtility.CreateRampObject(carriageway, exitStation, RoadRampKind.Exit, side,
                direction, lanes, undoName);
            created.Add(exit.gameObject);
            RoadRamp entrance = RoadAdvancedEditingUtility.CreateRampObject(carriageway, entranceStation, RoadRampKind.Entrance,
                side, direction, lanes, undoName);
            created.Add(entrance.gameObject);
            if (!exit.TryValidate(out error) || !entrance.TryValidate(out error))
            {
                Discard(created);
                return false;
            }
            RoadConnector from = exit.GetPortConnector(exit.BranchPortId);
            RoadConnector to = entrance.GetPortConnector(entrance.BranchPortId);
            Vector3 gap = to.Position - from.Position;
            float straightLength = new Vector3(gap.x, 0f, gap.z).magnitude;

            var go = new GameObject(RoadText.T("highway.collectorName"));
            SceneManager.MoveGameObjectToScene(go, carriageway.gameObject.scene);
            RoadHierarchyUtility.Place(go, exit.transform.parent);
            // RoadColliderSettings requires a RoadSection; adding the section first avoids a second, default one.
            collector = go.AddComponent<RoadSection>();
            go.AddComponent<RoadColliderSettings>();
            collector.shape = RoadSectionShape.Straight;
            collector.length = Mathf.Max(1f, straightLength);
            collector.crosswalks = new List<CrosswalkFeature>();
            collector.speedLimits = new List<SpeedLimitFeature>();
            RoadAdvancedEditingUtility.ConfigureBranchRoad(collector, exit);
            collector.edgeLines = true;
            Undo.RegisterCreatedObjectUndo(go, undoName);
            created.Add(go);
            RoadAdvancedEditingUtility.AlignRoadPort(collector, RoadConnectorEnd.Start, from);
            if (Vector3.Distance(collector.EndConnector.Position, to.Position) > ConnectionTolerance ||
                Vector3.Angle(collector.EndConnector.Tangent, to.Tangent) > 0.5f)
            {
                error = RoadText.T("highway.collectorStraight");
                Discard(created);
                collector = null;
                return false;
            }
            Undo.RecordObject(exit, undoName);
            exit.branchSection = collector;
            exit.branchEnd = RoadConnectorEnd.Start;
            Undo.RecordObject(entrance, undoName);
            entrance.branchSection = collector;
            entrance.branchEnd = RoadConnectorEnd.End;
            if (!exit.TryValidate(out error) || !entrance.TryValidate(out error))
            {
                Discard(created);
                collector = null;
                return false;
            }
            return true;
        }

        private static void Discard(List<GameObject> created)
        {
            for (int i = created.Count - 1; i >= 0; i--)
                if (created[i] != null)
                    Undo.DestroyObjectImmediate(created[i]);
            created.Clear();
        }

        /// <summary>Stations for an interval of <paramref name="footprint"/> metres, from the middle outward.</summary>
        public static IEnumerable<float> CandidateStations(RoadSection carriageway, float footprint)
        {
            float free = carriageway.PathLength - footprint;
            if (free < 0f)
                yield break;
            float[] fractions = { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f, 0.05f, 0.95f };
            foreach (float fraction in fractions)
                yield return free * fraction;
        }

        /// <summary>
        /// A one-way carriageway selected in the hierarchy, or null. Two-way streets are not carriageways.
        /// </summary>
        public static RoadSection SelectedCarriageway()
        {
            RoadSection section = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<RoadSection>() : null;
            if (section == null)
                return null;
            List<RoadLaneDirection> directions = section.crossSection?.directions;
            if (directions == null || directions.Count == 0 || directions.Any(item => item == RoadLaneDirection.Unspecified))
                return null;
            return section;
        }

        /// <summary>True when <paramref name="section"/> is the road attached to a ramp's free end.</summary>
        public static bool IsRampBranch(RoadSection section) =>
            section != null && Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Any(ramp => ramp.branchSection == section);
    }

    public enum HighwayLoop
    {
        None,
        Left,
        Right
    }
}
