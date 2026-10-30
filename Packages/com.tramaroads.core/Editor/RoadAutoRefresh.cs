using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Debounced editor preview. OnValidate never constructs meshes or edits Terrain.</summary>
    [InitializeOnLoad]
    public static class RoadAutoRefresh
    {
        private const string PreferenceKey = "TramaRoads.AutomaticRefresh";
        private const double DebounceSeconds = 0.2;
        private static readonly ConcurrentQueue<Object> notifications = new ConcurrentQueue<Object>();
        private static readonly Dictionary<Object, State> observed = new Dictionary<Object, State>();
        private static readonly Dictionary<Object, RequestState> pending = new Dictionary<Object, RequestState>();
        private static readonly Dictionary<Object, string> diagnostics = new Dictionary<Object, string>();
        private static bool processing;
        private static double suppressUntil;

        private readonly struct State
        {
            public readonly string Full;
            public readonly string Geometry;
            public State(string full, string geometry) { Full = full; Geometry = geometry; }
        }
        private readonly struct RequestState
        {
            public readonly double Due;
            public readonly int InputUndoGroup;
            public RequestState(double due, int inputUndoGroup) { Due = due; InputUndoGroup = inputUndoGroup; }
        }

        static RoadAutoRefresh()
        {
            RoadEditorChangeNotifications.Changed = NotifyFromValidation;
            EditorApplication.update += Update;
            Undo.undoRedoPerformed += HandleUndoRedo;
            EditorApplication.playModeStateChanged += _ => ResetSession();
            EditorSceneManager.sceneClosed += _ => ResetSession();
            ObjectChangeEvents.changesPublished += HandleObjectChanges;
        }

        // Moving a road piece with the Transform tools publishes property changes on its Transform.
        // The pose is part of the observed state, so connected pieces refresh after a move.
        private static void HandleObjectChanges(ref ObjectChangeEventStream stream)
        {
            if (Application.isBatchMode || !Enabled || processing)
                return;
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.ChangeGameObjectOrComponentProperties)
                    continue;
                stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var data);
                Object changed = EditorUtility.EntityIdToObject(data.entityId);
                GameObject owner = changed is Component component ? component.gameObject : changed as GameObject;
                if (owner == null || !(changed is Transform || changed is GameObject))
                    continue;
                Component piece = (Component)owner.GetComponent<RoadSection>() ?? (Component)owner.GetComponent<RoadJunction>() ??
                                  owner.GetComponent<RoadNetworkPiece>();
                if (piece != null && observed.ContainsKey(piece))
                    Request(piece);
            }
        }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PreferenceKey, true);
            set { EditorPrefs.SetBool(PreferenceKey, value); if (!value) pending.Clear(); }
        }

        // This callback can be invoked by Unity's loading thread. Do not inspect Unity objects here.
        private static void NotifyFromValidation(Object target)
        {
            if (!processing) notifications.Enqueue(target);
        }

        public static void Observe(Object target)
        {
            if (IsEligible(target) && !observed.ContainsKey(target)) observed[target] = Capture(target);
        }

        public static void Request(Object target)
        {
            if (!Enabled || processing || !IsEligible(target)) return;
            suppressUntil = 0;
            pending[target] = new RequestState(EditorApplication.timeSinceStartup + DebounceSeconds, Undo.GetCurrentGroup());
        }

        public static void DrawControls(Object[] targets)
        {
            bool enabled = EditorGUILayout.ToggleLeft(RoadText.C("common.autoRefresh", "prefs.autoRefresh.tip"), Enabled);
            if (enabled != Enabled) Enabled = enabled;
            foreach (Object target in targets)
            {
                Observe(target);
                if (target != null && diagnostics.TryGetValue(target, out string message) && !string.IsNullOrEmpty(message))
                    EditorGUILayout.HelpBox(message, MessageType.Warning);
            }
        }

        public static string GetDiagnostic(Object target) =>
            target != null && diagnostics.TryGetValue(target, out string value) ? value : null;

        private static bool IsEligible(Object target)
        {
            if (target == null) return false;
            if (target is RoadSurfaceProfile || target is RoadBridgeKit || target is RoadTunnelKit) return true;
            if (!(target is Component component) || EditorUtility.IsPersistent(component)) return false;
            if (!(target is RoadSection || target is RoadJunction || target is RoadColliderSettings || target is RoadStructureSpan || target is RoadEndCap || target is RoadNetworkPiece)) return false;
            var scene = component.gameObject.scene;
            return scene.IsValid() && scene.isLoaded && !EditorSceneManager.IsPreviewScene(scene) &&
                   PrefabStageUtility.GetPrefabStage(component.gameObject) == null;
        }

        private static State Capture(Object target)
        {
            using (var serialized = new SerializedObject(target))
            {
                var full = new StringBuilder();
                var geometry = new StringBuilder();
                SerializedProperty property = serialized.GetIterator();
                bool enterChildren = true;
                while (property.NextVisible(enterChildren))
                {
                    enterChildren = false;
                    if (property.name == "m_Script") continue;
                    string value = property.propertyPath + ":" + property.contentHash + ";";
                    full.Append(value);
                    bool surface = property.name == "wetness" || property.name == "dirtAmount" ||
                                   property.name == "puddleCoverage" || property.name == "surfaceProfile";
                    if (!surface) geometry.Append(value);
                }
                if (target is Component owner && owner != null && !(target is RoadColliderSettings))
                {
                    Transform pose = owner.transform;
                    string transformState = "pose:" + pose.position.ToString("F4") + pose.rotation.ToString("F5") + ";";
                    full.Append(transformState);
                    geometry.Append(transformState);
                }
                return new State(full.ToString(), geometry.ToString());
            }
        }

        private static void Update()
        {
            if (Application.isBatchMode || EditorApplication.isCompiling || EditorApplication.isUpdating || processing) return;
            ProcessPending(false);
        }

        /// <summary>Runs the same deferred work synchronously in isolated EditMode acceptance tests.</summary>
        public static void FlushPendingForTests() => ProcessPending(true);

        private static void ProcessPending(bool force)
        {
            if (processing) return;
            if (!Enabled) { while (notifications.TryDequeue(out _)) { } pending.Clear(); return; }
            while (notifications.TryDequeue(out Object target))
            {
                if (!IsEligible(target)) continue;
                if (!observed.TryGetValue(target, out State before)) { observed[target] = Capture(target); continue; }
                if (EditorApplication.timeSinceStartup < suppressUntil) { observed[target] = Capture(target); continue; }
                if (Capture(target).Full != before.Full && !pending.ContainsKey(target))
                    pending[target] = new RequestState(EditorApplication.timeSinceStartup + DebounceSeconds, -1);
            }
            if (!force && EditorApplication.timeSinceStartup < suppressUntil) return;
            Object[] ready = pending.Where(item => force || item.Value.Due <= EditorApplication.timeSinceStartup)
                .Select(item => item.Key).ToArray();
            if (ready.Length == 0) return;
            processing = true;
            var rebuiltNetworks = new Dictionary<RoadNetwork, (bool Succeeded, string Reason)>();
            try
            {
                foreach (Object target in ready)
                {
                    RequestState request = pending[target];
                    pending.Remove(target);
                    if (!IsEligible(target)) { observed.Remove(target); diagnostics.Remove(target); continue; }
                    State after = Capture(target);
                    if (observed.TryGetValue(target, out State before) && after.Full == before.Full) continue;
                    bool surfaceOnly = target is RoadSurfaceProfile ||
                                       (observed.TryGetValue(target, out before) && after.Geometry == before.Geometry);
                    int groupBefore = Undo.GetCurrentGroup();
                    RoadNetwork sharedNetwork = !surfaceOnly && !(target is RoadEndCap) && target is Component component
                        ? SingleNetworkInScene(component) : null;
                    bool succeeded;
                    string reason;
                    if (sharedNetwork != null && rebuiltNetworks.TryGetValue(sharedNetwork, out var result))
                    { succeeded = result.Succeeded; reason = result.Reason; }
                    else
                    {
                        succeeded = TryRefresh(target, surfaceOnly, out reason);
                        if (sharedNetwork != null) rebuiltNetworks[sharedNetwork] = (succeeded, reason);
                    }
                    diagnostics[target] = succeeded ? null : "Vista anterior conservada. " + reason;
                    if (succeeded && request.InputUndoGroup >= 0 && request.InputUndoGroup == groupBefore)
                        Undo.CollapseUndoOperations(request.InputUndoGroup);
                    observed[target] = Capture(target);
                }
                // Rebuild can update downstream data. Do not schedule the generated changes again.
                foreach (Object item in observed.Keys.ToArray())
                    if (!IsEligible(item)) observed.Remove(item);
                    else if (!pending.ContainsKey(item)) observed[item] = Capture(item);
            }
            finally { processing = false; }
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static bool TryRefresh(Object target, bool surfaceOnly, out string reason)
        {
            reason = null;
            if (target is RoadSurfaceProfile profile)
            {
                if (!profile.TryValidate(out reason)) return false;
                foreach (RoadSection road in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    if (road.surfaceProfile == profile && IsEligible(road)) road.RefreshSurfacePreview();
                foreach (RoadJunction junction in Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                    if (junction.surfaceProfile == profile && IsEligible(junction)) junction.RefreshSurfacePreview();
                return true;
            }
            if (surfaceOnly && target is RoadSection surfaceRoad)
            {
                if (!surfaceRoad.TryValidateForRebuild(out reason, out _)) return false;
                if (surfaceRoad.surfaceProfile != null && !surfaceRoad.surfaceProfile.TryValidate(out reason)) return false;
                surfaceRoad.RefreshSurfacePreview(); return true;
            }
            if (surfaceOnly && target is RoadJunction surfaceJunction)
            {
                if (!IsFinite(surfaceJunction.wetness) || !IsFinite(surfaceJunction.dirtAmount) || !IsFinite(surfaceJunction.puddleCoverage))
                { reason = "Los valores de superficie deben ser finitos."; return false; }
                if (surfaceJunction.surfaceProfile != null && !surfaceJunction.surfaceProfile.TryValidate(out reason)) return false;
                surfaceJunction.RefreshSurfacePreview(); return true;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            { reason = "La geometría se actualiza en modo edición; las superficies sí admiten vista previa en Play."; return false; }
            if (target is RoadEndCap cap) return cap.TryRefreshActiveWithUndo(out reason);
            if (target is RoadBridgeKit || target is RoadTunnelKit)
            {
                RoadStructureSpan[] spans = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                    .Where(span => IsEligible(span) && (span.BridgeKit == target || span.TunnelKit == target)).ToArray();
                if (spans.Any(RequiresExplicitTerrainBuild))
                { reason = TerrainMessage; return false; }
                Undo.IncrementCurrentGroup();
                int kitGroup = Undo.GetCurrentGroup();
                try
                {
                    foreach (RoadStructureSpan span in spans)
                        if (!RoadStructureBuildUtility.TryBuild(span, out reason))
                        { Undo.RevertAllDownToGroup(kitGroup); return false; }
                    return true;
                }
                catch (Exception exception) { Undo.RevertAllDownToGroup(kitGroup); reason = exception.Message; return false; }
                finally { Undo.CollapseUndoOperations(kitGroup); }
            }
            var component = target as Component;
            RoadNetwork[] networks = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network.gameObject.scene == component.gameObject.scene).ToArray();
            if (networks.Length > 1) { reason = "Hay varias redes en esta escena; seleccione la red que desea reconstruir."; return false; }
            if (networks.Length == 1)
                return RoadNetworkEditor.TryRebuildWithUndo(networks[0], false, out reason);
            if(target is RoadNetworkPiece piece)return RoadAdvancedEditingUtility.TryRebuild(piece,out reason);
            if (target is RoadJunction crossing) return RoadJunctionEditor.RebuildWithUndo(crossing, out reason);
            if (target is RoadStructureSpan structure)
            {
                if (RequiresExplicitTerrainBuild(structure)) { reason = TerrainMessage; return false; }
                return RoadStructureBuildUtility.TryBuild(structure, out reason);
            }
            RoadSection section = target as RoadSection ?? component.GetComponent<RoadSection>();
            RoadStructureSpan[] associated = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(span => span.EffectiveSection != null && span.gameObject.scene == component.gameObject.scene &&
                               (span.EffectiveSection == section || HasAncestor(span.EffectiveSection, section))).ToArray();
            if (associated.Any(RequiresExplicitTerrainBuild)) { reason = TerrainMessage; return false; }
            Undo.IncrementCurrentGroup();
            int transaction = Undo.GetCurrentGroup();
            try
            {
                if (!RoadSectionEditor.TryRebuildWithUndo(out reason, section)) return false;
                foreach (RoadStructureSpan span in associated)
                    if (!RoadStructureBuildUtility.TryBuild(span, out reason))
                    { Undo.RevertAllDownToGroup(transaction); return false; }
                return true;
            }
            catch (Exception exception) { Undo.RevertAllDownToGroup(transaction); reason = exception.Message; return false; }
            finally { Undo.CollapseUndoOperations(transaction); }
        }

        private const string TerrainMessage = "Esta red tiene excavación activa o un respaldo de Terrain. Ejecute Build/Update explícitamente para conservar su restauración reversible.";
        private static RoadNetwork SingleNetworkInScene(Component component)
        {
            RoadNetwork[] networks = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network.gameObject.scene == component.gameObject.scene).Take(2).ToArray();
            return networks.Length == 1 ? networks[0] : null;
        }
        public static bool RequiresExplicitTerrainBuild(RoadStructureSpan span) => span != null &&
            (span.Excavation.enabled || (span.ExcavationSnapshot != null && span.ExcavationSnapshot.TerrainCount > 0 &&
                                        !span.ExcavationSnapshot.IsRestored));

        private static bool HasAncestor(RoadSection section, RoadSection ancestor)
        {
            var visited = new HashSet<RoadSection>();
            while (section != null && visited.Add(section))
            { if (section == ancestor) return true; section = section.ConnectedFrom; }
            return false;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void HandleUndoRedo()
        {
            pending.Clear();
            while (notifications.TryDequeue(out _)) { }
            suppressUntil = EditorApplication.timeSinceStartup + DebounceSeconds;
            foreach (Object target in observed.Keys.ToArray())
                if (IsEligible(target)) observed[target] = Capture(target); else observed.Remove(target);
            diagnostics.Clear();
        }

        public static void ResetSession()
        {
            pending.Clear(); observed.Clear(); diagnostics.Clear();
            while (notifications.TryDequeue(out _)) { }
            suppressUntil = 0;
            RoadEditorChangeNotifications.Changed = NotifyFromValidation;
        }
    }
}
