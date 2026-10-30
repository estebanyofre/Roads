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
    public enum RoadFeatureKind
    {
        Driveway,
        DamagePatch,
        Crosswalk,
        SpeedLimit
    }

    /// <summary>One problem found by <see cref="RoadBuilderActions.ValidateScene"/>.</summary>
    public readonly struct RoadNetworkIssue
    {
        public readonly Object Context;
        public readonly string Message;
        public RoadNetworkIssue(Object context, string message) { Context = context; Message = message; }
    }

    /// <summary>Commands behind the Road Builder window, usable from scripts and tests.</summary>
    public static class RoadBuilderActions
    {
        /// <summary>Adds a feature at the first free station near the middle of the section, as one Undo step.</summary>
        public static bool TryAddFeature(RoadSection section, RoadFeatureKind kind, out string message)
        {
            message = null;
            if (section == null)
            {
                message = RoadText.T("builder.noSelection");
                return false;
            }
            float length = section.PathLength;
            float[] candidates = { 0.5f, 0.3f, 0.7f, 0.15f, 0.85f };
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            string undoName = "Add road " + kind;
            Undo.SetCurrentGroupName(undoName);
            try
            {
                string lastError = null;
                foreach (float fraction in candidates)
                {
                    Undo.RecordObject(section, undoName);
                    float station = length * fraction;
                    object added = AddFeature(section, kind, station);
                    if (section.TryValidateForRebuild(out lastError, out _))
                    {
                        if (!RoadSectionEditor.TryRebuildWithUndo(out string rebuildError, section))
                            throw new InvalidOperationException(rebuildError);
                        EditorUtility.SetDirty(section);
                        message = RoadText.T("builder.featureAdded", kind, station);
                        return true;
                    }
                    RemoveFeature(section, kind, added);
                }
                throw new InvalidOperationException(lastError ?? "No free station for the feature.");
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                message = exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        public static List<RoadNetworkIssue> ValidateScene(Scene scene)
        {
            var issues = new List<RoadNetworkIssue>();
            RoadNetwork[] networks = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network.gameObject.scene == scene).ToArray();
            if (networks.Length > 1)
                issues.Add(new RoadNetworkIssue(networks[1], "The scene has " + networks.Length + " road networks; keep one per scene."));
            foreach (RoadNetwork network in networks)
                if (!network.TryValidateTopology(out string error))
                    issues.Add(new RoadNetworkIssue(network, error));
            foreach (RoadSection section in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
            {
                if (section.gameObject.scene != scene) continue;
                if (!section.TryValidateForRebuild(out string error, out string warning))
                    issues.Add(new RoadNetworkIssue(section, error));
                else if (!string.IsNullOrEmpty(warning))
                    issues.Add(new RoadNetworkIssue(section, warning));
            }
            foreach (RoadJunction junction in Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                if (junction.gameObject.scene == scene && !junction.TryBuildGeometry(out _, out string error))
                    issues.Add(new RoadNetworkIssue(junction, error));
            foreach (RoadNetworkPiece piece in Object.FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
                if (piece.gameObject.scene == scene && !piece.TryValidate(out string error))
                    issues.Add(new RoadNetworkIssue(piece, error));
            foreach (RoadEndCap cap in Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include))
                if (cap.gameObject.scene == scene && cap.GeneratedRoot != null && !cap.TryValidate(out string error))
                    issues.Add(new RoadNetworkIssue(cap, error));
            return issues;
        }

        public static RoadNetwork FindSceneNetwork(Scene scene)
        {
            RoadNetwork[] networks = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network.gameObject.scene == scene).ToArray();
            return networks.Length == 1 ? networks[0] : null;
        }

        /// <summary>Adds missing manifest scenes to Build Settings after confirmation (always confirmed in batch mode).</summary>
        public static bool TryIncludeInBuild(RoadBakeManifest manifest, bool askUser, out string message)
        {
            message = null;
            if (manifest == null)
            {
                message = RoadText.T("builder.selectManifest");
                return false;
            }
            var existing = new HashSet<string>(EditorBuildSettings.scenes.Select(scene => scene.path));
            List<string> missing = manifest.chunks.Where(chunk => chunk != null && !existing.Contains(chunk.scenePath))
                .Select(chunk => chunk.scenePath).Distinct().ToList();
            if (missing.Count == 0)
            {
                message = RoadText.T("builder.buildNone");
                return true;
            }
            if (askUser && !Application.isBatchMode && !EditorUtility.DisplayDialog(RoadText.T("builder.confirmBuildTitle"),
                    RoadText.T("builder.confirmBuild", missing.Count, string.Join("\n", missing.Take(12)) + (missing.Count > 12 ? "\n…" : string.Empty)),
                    RoadText.T("common.ok"), RoadText.T("common.cancel")))
                return false;
            RoadWorldBakeUtility.IncludeInBuild(manifest);
            message = RoadText.T("builder.buildAdded", missing.Count);
            return true;
        }

        private static object AddFeature(RoadSection section, RoadFeatureKind kind, float station)
        {
            switch (kind)
            {
                case RoadFeatureKind.Driveway:
                    RoadSectionSide side = section.EffectiveRightSidewalkWidth > 0f ? RoadSectionSide.Right : RoadSectionSide.Left;
                    var driveway = new RoadDrivewayFeature { side = side, station = station };
                    section.driveways.Add(driveway);
                    return driveway;
                case RoadFeatureKind.DamagePatch:
                    float width = Mathf.Min(2.5f, section.RoadWidth * 0.8f);
                    var patch = new RoadDamagePatchFeature
                    {
                        station = station,
                        width = width,
                        lateralOffset = Mathf.Clamp(section.RoadWidth * 0.25f, 0f,
                            Mathf.Max(0f, section.RoadWidth * 0.5f - width * 0.5f - 0.05f))
                    };
                    section.damagePatches.Add(patch);
                    return patch;
                case RoadFeatureKind.Crosswalk:
                    var crossing = new CrosswalkFeature { distance = Mathf.Max(0f, station - 1.25f) };
                    section.crosswalks.Add(crossing);
                    return crossing;
                default:
                    var speed = new SpeedLimitFeature { distance = station, kilometersPerHour = 40 };
                    section.speedLimits.Add(speed);
                    return speed;
            }
        }

        private static void RemoveFeature(RoadSection section, RoadFeatureKind kind, object feature)
        {
            switch (kind)
            {
                case RoadFeatureKind.Driveway: section.driveways.Remove((RoadDrivewayFeature)feature); break;
                case RoadFeatureKind.DamagePatch: section.damagePatches.Remove((RoadDamagePatchFeature)feature); break;
                case RoadFeatureKind.Crosswalk: section.crosswalks.Remove((CrosswalkFeature)feature); break;
                default: section.speedLimits.Remove((SpeedLimitFeature)feature); break;
            }
        }
    }
}
