using System;
using System.Collections.Generic;
using System.Linq;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    public enum RoadConnectionCreationType
    {
        Straight,
        CurveLeft,
        CurveRight,
        TeeLeft,
        TeeRight,
        Cross,
        Bridge,
        Tunnel,
        EndCap
    }

    public enum RoadConnectionVerticalPreset
    {
        Level,
        Elevation,
        Depression
    }

    /// <summary>Creates a connected road or junction from one free RoadSection connector.</summary>
    public static class RoadConnectionCreationUtility
    {
        private const float ConnectorTolerance = 0.001f;
        private const string KitFolder = "Assets/TramaRoadsUser/Kits";

        private sealed class CreationState
        {
            public readonly List<GameObject> Roots = new List<GameObject>();
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public string NewKitAssetPath;
            public bool UndoOwnsRoots;
            public string UndoName;
            /// <summary>Parent of every created object: the source road's parent or a network folder.</summary>
            public Transform Parent;
        }

        public static bool TryValidateSource(RoadSection source, RoadConnectorEnd end, out string reason)
        {
            reason = null;
            if (source == null)
            {
                reason = "Selecciona un tramo de calle.";
                return false;
            }
            if (end != RoadConnectorEnd.Start && end != RoadConnectorEnd.End)
            {
                reason = "Selecciona un inicio o final válido.";
                return false;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                reason = "La creación de calles solo está disponible en modo edición.";
                return false;
            }
            Scene scene = source.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene) ||
                PrefabUtility.IsPartOfPrefabAsset(source.gameObject) || EditorUtility.IsPersistent(source))
            {
                reason = "Selecciona un tramo de una escena normal. La etapa de Prefab y las escenas de vista previa no admiten esta operación.";
                return false;
            }
            if (!HasUnitWorldScale(source.transform))
            {
                reason = "El tramo necesita escala mundial unitaria para conservar las medidas en metros.";
                return false;
            }
            if (IsPortOccupied(source, end, out reason))
                return false;
            if (!source.TryValidateForRebuild(out string validationError, out _))
            {
                reason = "El tramo seleccionado no se puede extender: " + validationError;
                return false;
            }
            return true;
        }

        public static bool TryCreate(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, out GameObject created, out string reason,
            RoadBridgeStyle bridgeStyle = RoadBridgeStyle.Slab,
            RoadTunnelStyle tunnelStyle = RoadTunnelStyle.Box)
        {
            return TryCreate(source, end, creationType, out created, out reason,
                bridgeStyle, tunnelStyle, RoadConnectionVerticalPreset.Level);
        }

        public static bool TryCreate(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, out GameObject created, out string reason,
            RoadConnectionVerticalPreset verticalPreset)
        {
            return TryCreate(source, end, creationType, out created, out reason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, verticalPreset);
        }

        /// <summary>End-cap convenience: creates a cap of the requested kind at an open connector.</summary>
        public static bool TryCreate(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, out GameObject created, out string reason,
            RoadEndCapKind capKind)
        {
            return TryCreate(source, end, creationType, out created, out reason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, RoadConnectionVerticalPreset.Level,
                false, capKind);
        }

        public static bool TryCreate(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, out GameObject created, out string reason,
            RoadBridgeStyle bridgeStyle, RoadTunnelStyle tunnelStyle, bool bridgeCut)
        {
            return TryCreate(source, end, creationType, out created, out reason,
                bridgeStyle, tunnelStyle, RoadConnectionVerticalPreset.Level, bridgeCut);
        }

        public static bool TryCreate(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, out GameObject created, out string reason,
            RoadBridgeStyle bridgeStyle, RoadTunnelStyle tunnelStyle,
            RoadConnectionVerticalPreset verticalPreset, bool bridgeCut = false,
            RoadEndCapKind capKind = RoadEndCapKind.CurbBar, RoadCreationSettings settings = null)
        {
            created = null;
            reason = null;
            settings = settings != null ? settings.Clone() : RoadCreationSettings.Default;
            settings.Sanitize();
            if (!Enum.IsDefined(typeof(RoadConnectionCreationType), creationType))
            {
                reason = "El tipo de conexión no es válido.";
                return false;
            }
            if ((creationType == RoadConnectionCreationType.Bridge && !Enum.IsDefined(typeof(RoadBridgeStyle), bridgeStyle)) ||
                (creationType == RoadConnectionCreationType.Tunnel && !Enum.IsDefined(typeof(RoadTunnelStyle), tunnelStyle)))
            {
                reason = "El preset de estructura no es válido.";
                return false;
            }
            if (bridgeCut && creationType != RoadConnectionCreationType.Bridge)
            {
                reason = "El corte de puente solo aplica a la creación de puentes.";
                return false;
            }
            if (!Enum.IsDefined(typeof(RoadEndCapKind), capKind))
            {
                reason = "La variante del final de calle no es válida.";
                return false;
            }
            if (capKind != RoadEndCapKind.CurbBar && creationType != RoadConnectionCreationType.EndCap)
            {
                reason = "La variante del final de calle solo aplica a la creación de finales de calle.";
                return false;
            }
            if (!Enum.IsDefined(typeof(RoadConnectionVerticalPreset), verticalPreset))
            {
                reason = "El preset de perfil vertical no es válido.";
                return false;
            }
            if (verticalPreset != RoadConnectionVerticalPreset.Level &&
                (creationType == RoadConnectionCreationType.EndCap ||
                 creationType == RoadConnectionCreationType.TeeLeft ||
                 creationType == RoadConnectionCreationType.TeeRight ||
                 creationType == RoadConnectionCreationType.Cross))
            {
                reason = "Los presets verticales solo se aplican a tramos continuos, no a cruces ni tapas.";
                return false;
            }
            if (!TryValidateSource(source, end, out reason))
                return false;

            if ((creationType == RoadConnectionCreationType.Bridge ||
                 creationType == RoadConnectionCreationType.Tunnel) &&
                !TryLoadCompatibleKitAtPath(GetKitAssetPath(creationType, bridgeStyle, tunnelStyle),
                    creationType, bridgeStyle, tunnelStyle, out _, out reason))
                return false;

            if (creationType == RoadConnectionCreationType.EndCap)
                _ = source.StableId;

            string undoName = GetUndoName(creationType, bridgeStyle, tunnelStyle, verticalPreset);
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            var state = new CreationState { UndoName = undoName };
            RoadNetwork[] existingNetworks = GetSceneNetworks(source.gameObject.scene);
            RecordSceneGraphForUndo(source.gameObject.scene, source, existingNetworks, undoName);

            try
            {
                // Recheck after recording source IDs and graph state so a stale menu cannot create a duplicate.
                if (!TryValidateSource(source, end, out reason))
                    throw new InvalidOperationException(reason);

                bool isEndCap = creationType == RoadConnectionCreationType.EndCap;
                // A start extension stores its link on the existing source component. Ensure a
                // missing graph host is part of the same creation transaction before the new
                // hierarchy is registered, so Undo can restore the complete graph on redo.
                if (!isEndCap && GetSceneNetworks(source.gameObject.scene).Length == 0)
                    CreateNetworkHost(source.gameObject.scene, state);
                // New pieces join the source road's parent so a street and everything grown from it
                // stay together. An end cap adds no topology, so it never creates a network for this.
                state.Parent = RoadHierarchyUtility.ResolveParent(source.gameObject.scene,
                    isEndCap ? RoadHierarchyKind.EndCaps : RoadHierarchyKind.Roads, source, undoName,
                    allowCreateNetwork: !isEndCap);

                bool isJunction = creationType == RoadConnectionCreationType.TeeLeft ||
                                  creationType == RoadConnectionCreationType.TeeRight ||
                                  creationType == RoadConnectionCreationType.Cross;
                if (isEndCap)
                {
                    if (!TryCreateEndCap(source, end, undoName, capKind, state, out created, out reason))
                        throw new InvalidOperationException(reason);
                }
                else if (isJunction)
                {
                    if (!TryCreateJunction(source, end, creationType, settings, state, out created, out reason))
                        throw new InvalidOperationException(reason);
                }
                else if (!TryCreateSection(source, end, creationType, bridgeStyle, tunnelStyle, verticalPreset,
                             bridgeCut, settings, state, out created, out reason))
                {
                    throw new InvalidOperationException(reason);
                }

                if (!isEndCap)
                {
                    if (GetSceneNetworks(source.gameObject.scene).Length == 0)
                        CreateNetworkHost(source.gameObject.scene, state);
                    RoadNetwork[] networks = GetSceneNetworks(source.gameObject.scene);
                    foreach (RoadNetwork network in networks)
                    {
                        if (network == null)
                            continue;
                        // Register after any created hierarchy has flushed earlier records. This
                        // preserves both the pre-sync graph for Undo and the populated graph for Redo.
                        Undo.RegisterCompleteObjectUndo(network, undoName);
                        network.SynchronizeFromLegacyConnections();
                        if(!network.TryRebuildLaneGraph(out string graphError))throw new InvalidOperationException(graphError);
                        Undo.FlushUndoRecordObjects();
                        EditorUtility.SetDirty(network);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(network);
                    }

                    if (!state.UndoOwnsRoots)
                    {
                        RegisterCreatedHierarchyUndo(state, undoName);
                        state.UndoOwnsRoots = true;
                    }
                }
                RecordPrefabOverrides(source);
                EditorUtility.SetDirty(source);
                EditorSceneManager.MarkSceneDirty(source.gameObject.scene);
                Selection.activeGameObject = created;
                SceneView.RepaintAll();
                if (creationType == RoadConnectionCreationType.Bridge || creationType == RoadConnectionCreationType.Tunnel)
                    SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(
                        RoadText.T("menu.structureCreated")), 3f);
                return true;
            }
            catch (Exception exception)
            {
                if (!state.UndoOwnsRoots)
                    DestroyStagedRoots(state);
                if (!string.IsNullOrEmpty(state.NewKitAssetPath))
                    AssetDatabase.DeleteAsset(state.NewKitAssetPath);
                Undo.RevertAllDownToGroup(undoGroup);
                reason = exception.Message;
                created = null;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        public static void ShowCreationMenu(RoadSection source, RoadConnectorEnd end, Rect? screenRect = null)
        {
            var menu = new GenericMenu();
            if (!TryValidateSource(source, end, out string disabledReason))
            {
                menu.AddDisabledItem(new GUIContent(RoadText.T("common.unavailable", disabledReason)));
                Show(menu, screenRect);
                return;
            }

            RoadCreationSettings settings = RoadCreationSettings.Active.Clone();
            string height = settings.gradeRampHeight.ToString("0.##");
            string rampLength = settings.gradeRampLength.ToString("0.#");
            Add(menu, RoadText.T("menu.straight"), source, end, RoadConnectionCreationType.Straight, settings);
            Add(menu, RoadText.T("menu.elevation", height, rampLength), source, end, RoadConnectionCreationType.Straight,
                settings, verticalPreset: RoadConnectionVerticalPreset.Elevation);
            Add(menu, RoadText.T("menu.depression", height, rampLength), source, end, RoadConnectionCreationType.Straight,
                settings, verticalPreset: RoadConnectionVerticalPreset.Depression);
            Add(menu, RoadText.T("menu.curveLeft"), source, end, RoadConnectionCreationType.CurveLeft, settings);
            Add(menu, RoadText.T("menu.curveRight"), source, end, RoadConnectionCreationType.CurveRight, settings);
            menu.AddSeparator(string.Empty);
            Add(menu, RoadText.T("menu.capClosed"), source, end, RoadConnectionCreationType.EndCap, settings);
            Add(menu, RoadText.T("menu.capRubble"), source, end, RoadConnectionCreationType.EndCap, settings,
                capKind: RoadEndCapKind.RubbleBerm);
            Add(menu, RoadText.T("menu.capCulDeSac"), source, end, RoadConnectionCreationType.EndCap, settings,
                capKind: RoadEndCapKind.CulDeSac);
            menu.AddSeparator(string.Empty);
            Add(menu, RoadText.T("menu.teeLeft"), source, end, RoadConnectionCreationType.TeeLeft, settings);
            Add(menu, RoadText.T("menu.teeRight"), source, end, RoadConnectionCreationType.TeeRight, settings);
            Add(menu, RoadText.T("menu.cross"), source, end, RoadConnectionCreationType.Cross, settings);
            menu.AddSeparator(string.Empty);
            Add(menu, RoadText.T("menu.tunnelBox"), source, end, RoadConnectionCreationType.Tunnel, settings,
                tunnelStyle: RoadTunnelStyle.Box);
            Add(menu, RoadText.T("menu.tunnelCut"), source, end, RoadConnectionCreationType.Tunnel, settings,
                tunnelStyle: RoadTunnelStyle.CutAndCover);
            Add(menu, RoadText.T("menu.tunnelArched"), source, end, RoadConnectionCreationType.Tunnel, settings,
                tunnelStyle: RoadTunnelStyle.Arched);
            menu.AddSeparator(string.Empty);
            Add(menu, RoadText.T("menu.bridgeSlab"), source, end, RoadConnectionCreationType.Bridge, settings,
                RoadBridgeStyle.Slab);
            Add(menu, RoadText.T("menu.bridgeGirder"), source, end, RoadConnectionCreationType.Bridge, settings,
                RoadBridgeStyle.PrecastGirder);
            Add(menu, RoadText.T("menu.bridgeSteel"), source, end, RoadConnectionCreationType.Bridge, settings,
                RoadBridgeStyle.SteelThrough);
            Add(menu, RoadText.T("menu.bridgeViaduct"), source, end, RoadConnectionCreationType.Bridge, settings,
                RoadBridgeStyle.Viaduct);
            Add(menu, RoadText.T("menu.bridgeCut"), source, end, RoadConnectionCreationType.Bridge, settings,
                RoadBridgeStyle.Slab, bridgeCut: true);
            Show(menu, screenRect);
        }

        public static string GetPortStatus(RoadSection source, RoadConnectorEnd end)
        {
            return TryValidateSource(source, end, out string reason) ? RoadText.T("common.free") : reason;
        }

        public static bool TryGetHandleFrame(RoadSection section, RoadConnectorEnd end,
            out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (section == null || (end != RoadConnectorEnd.Start && end != RoadConnectorEnd.End))
                return false;
            float station = end == RoadConnectorEnd.Start ? 0f : section.PathLength;
            RoadPathSample sample = section.EvaluatePath(station);
            Vector3 outward = end == RoadConnectorEnd.Start ? -sample.Tangent : sample.Tangent;
            if (outward.sqrMagnitude < 0.000001f)
                return false;
            position = sample.Position;
            rotation = Quaternion.LookRotation(outward.normalized, sample.Normal);
            return true;
        }

        private static void Add(GenericMenu menu, string label, RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, RoadCreationSettings settings,
            RoadBridgeStyle bridgeStyle = RoadBridgeStyle.Slab,
            RoadTunnelStyle tunnelStyle = RoadTunnelStyle.Box,
            RoadConnectionVerticalPreset verticalPreset = RoadConnectionVerticalPreset.Level,
            bool bridgeCut = false,
            RoadEndCapKind capKind = RoadEndCapKind.CurbBar)
        {
            menu.AddItem(new GUIContent(label), false, () =>
            {
                if (!TryCreate(source, end, creationType, out _, out string reason,
                        bridgeStyle, tunnelStyle, verticalPreset, bridgeCut, capKind, settings))
                    RoadEditorFeedback.Warning(RoadText.T("menu.addFailed", reason), source);
            });
        }

        private static void Show(GenericMenu menu, Rect? screenRect)
        {
            if (screenRect.HasValue)
                menu.DropDown(screenRect.Value);
            else
                menu.ShowAsContext();
        }

        private static bool IsPortOccupied(RoadSection source, RoadConnectorEnd end, out string reason)
        {
            reason = null;
            if (end == RoadConnectorEnd.Start && source.ConnectedFrom != null)
            {
                reason = "El inicio ya está conectado desde “" + source.ConnectedFrom.name + "”.";
                return true;
            }

            RoadSection[] sections = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(item => item != null && item.gameObject.scene == source.gameObject.scene).ToArray();
            if (end == RoadConnectorEnd.End)
            {
                RoadSection downstream = sections.FirstOrDefault(item => item != source && item.ConnectedFrom == source);
                if (downstream != null)
                {
                    reason = "El final ya alimenta el tramo “" + downstream.name + "”.";
                    return true;
                }
            }

            RoadJunction[] junctions = UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(item => item != null && item.gameObject.scene == source.gameObject.scene).ToArray();
            foreach (RoadJunction junction in junctions)
            {
                if (junction.accesses == null)
                    continue;
                for (int i = 0; i < junction.accesses.Count; i++)
                {
                    RoadJunctionAccess access = junction.accesses[i];
                    if (access == null || access.section != source || access.end != end)
                        continue;
                    reason = "El puerto ya pertenece al cruce “" + junction.name + "”.";
                    return true;
                }
            }

            RoadEndCap[] endCaps = UnityEngine.Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include)
                .Where(cap => cap != null && cap.gameObject.scene == source.gameObject.scene).ToArray();
            foreach (RoadEndCap cap in endCaps)
            {
                if (cap.Section != source || cap.End != end || !HasGeneratedEndCapGeometry(cap))
                    continue;
                reason = "El puerto está cerrado por el final de calle “" + cap.name + "”. Límpialo para volver a conectarlo.";
                return true;
            }

            string portId = GetSerializedPortId(source, end);
            if (string.IsNullOrEmpty(portId))
                return false;
            foreach (RoadNetwork network in GetSceneNetworks(source.gameObject.scene))
            {
                if (network == null)
                    continue;
                RoadNodePort port = network.FindPort(portId);
                if (port != null && !string.IsNullOrEmpty(port.ConnectedPortId))
                {
                    reason = "El puerto ya figura conectado en la red “" + network.name + "”.";
                    return true;
                }
                foreach (RoadNetwork.Connection connection in network.Connections)
                {
                    if (connection != null &&
                        (connection.FromPortId == portId || connection.ToPortId == portId))
                    {
                        reason = "El puerto ya figura conectado en la red “" + network.name + "”.";
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool HasGeneratedEndCapGeometry(RoadEndCap cap)
        {
            return cap != null && cap.GeneratedRoot != null &&
                   cap.GetGeneratedMeshesSnapshot().Length > 0;
        }

        private static bool TryCreateEndCap(RoadSection source, RoadConnectorEnd end, string undoName,
            RoadEndCapKind capKind, CreationState state, out GameObject created, out string reason)
        {
            created = null;
            reason = null;
            Scene scene = source.gameObject.scene;
            if (!TryGetHandleFrame(source, end, out Vector3 capPosition, out Quaternion capRotation))
            {
                reason = "No se pudo calcular el marco del conector para crear el final de calle.";
                return false;
            }
            RoadEndCap reusableCap = UnityEngine.Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include)
                .Where(cap => cap != null && cap.Section == source && cap.End == end &&
                              cap.gameObject.scene == scene && !HasGeneratedEndCapGeometry(cap))
                .FirstOrDefault();

            RoadEndCap cap;
            if (reusableCap != null)
            {
                cap = reusableCap;
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { cap, cap.transform }, undoName);
                if (cap.transform != source.transform)
                {
                    cap.transform.SetPositionAndRotation(capPosition, capRotation);
                    cap.transform.localScale = Vector3.one;
                }
                cap.Section = source;
                cap.End = end;
                cap.CapKind = capKind;
                EditorUtility.SetDirty(cap);
                PrefabUtility.RecordPrefabInstancePropertyModifications(cap);
                PrefabUtility.RecordPrefabInstancePropertyModifications(cap.transform);
            }
            else
            {
                var capObject = new GameObject("Road End Cap");
                SceneManager.MoveGameObjectToScene(capObject, scene);
                RoadHierarchyUtility.Place(capObject, state.Parent);
                state.Roots.Add(capObject);
                capObject.transform.SetPositionAndRotation(capPosition, capRotation);
                RoadEndCap newCap = capObject.AddComponent<RoadEndCap>();
                newCap.Section = source;
                newCap.End = end;
                newCap.CapKind = capKind;
                Undo.RegisterCreatedObjectUndo(capObject, undoName);
                state.UndoOwnsRoots = true;
                cap = newCap;
            }

            if (!cap.TryRebuildWithUndo(out reason))
                return false;

            EditorUtility.SetDirty(cap);
            EditorSceneManager.MarkSceneDirty(scene);
            created = cap.gameObject;
            return true;
        }

        private static bool TryCreateSection(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, RoadBridgeStyle bridgeStyle,
            RoadTunnelStyle tunnelStyle, RoadConnectionVerticalPreset verticalPreset,
            bool bridgeCut, RoadCreationSettings settings, CreationState state, out GameObject created, out string reason)
        {
            created = null;
            reason = null;
            RoadConnector connector = source.GetConnector(end);
            bool preconnect = end == RoadConnectorEnd.Start;
            float curveAngle = settings.curveAngleDegrees;
            float signedCurve = creationType == RoadConnectionCreationType.CurveLeft ? -curveAngle :
                creationType == RoadConnectionCreationType.CurveRight ? curveAngle : 0f;
            // Left/right labels follow growth outward from the selected connector. At Start,
            // the new section's increasing station points back toward the source, so reverse
            // only the new curve's sign to keep the visible turn on the requested side.
            if (preconnect)
                signedCurve = -signedCurve;
            var roadObject = new GameObject(creationType == RoadConnectionCreationType.Bridge
                ? "Road Bridge Section"
                : creationType == RoadConnectionCreationType.Tunnel
                    ? "Road Tunnel Section"
                    : "Road Section");
            SceneManager.MoveGameObjectToScene(roadObject, source.gameObject.scene);
            RoadHierarchyUtility.Place(roadObject, state.Parent);
            state.Roots.Add(roadObject);
            RoadSection road = roadObject.AddComponent<RoadSection>();
            CopyRoadProfile(source, road, end);
            road.shape = Mathf.Abs(signedCurve) > 0.01f ? RoadSectionShape.CircularCurve : RoadSectionShape.Straight;
            road.length = verticalPreset == RoadConnectionVerticalPreset.Level
                ? settings.straightLength : settings.gradeRampLength;
            road.curveRadius = settings.ResolveCurveRadius(road.RoadWidth);
            road.curveAngleDegrees = signedCurve;
            ConfigureContinuationFrame(source, connector, end, preconnect, road, verticalPreset,
                settings.gradeRampHeight);

            RoadStructureSpan span = null;
            ScriptableObject kit = null;
            if (creationType == RoadConnectionCreationType.Bridge || creationType == RoadConnectionCreationType.Tunnel)
            {
                if (!TryGetPersistentKit(creationType, bridgeStyle, tunnelStyle, state,
                        source, out kit, out reason))
                    return false;
                span = roadObject.AddComponent<RoadStructureSpan>();
                span.Section = road;
                span.StartStation = 0f;
                span.EndStation = road.PathLength;
                span.Excavation.enabled = false;
                if (creationType == RoadConnectionCreationType.Bridge)
                {
                    span.Kind = RoadStructureKind.Bridge;
                    span.BridgeKit = (RoadBridgeKit)kit;
                    if (bridgeCut)
                    {
                        // The cut belongs at the free end of the new stretch: the end that
                        // points away from the source (End normally, Start on preconnect).
                        span.BridgeCutEnds = preconnect ? RoadBridgeCutEnds.Start : RoadBridgeCutEnds.End;
                    }
                }
                else
                {
                    span.Kind = RoadStructureKind.Tunnel;
                    span.TunnelKit = (RoadTunnelKit)kit;
                }
            }

            if (!TryPlaceAtConnector(source, connector, end, road, out reason))
                return false;

            if (preconnect)
            {
                if (!source.CanConnectStartTo(road, out reason))
                    return false;
                if (Vector3.Distance(source.StartConnector.Position, road.EndConnector.Position) > ConnectorTolerance ||
                    Vector3.Angle(source.StartConnector.Tangent, road.EndConnector.Tangent) > 0.5f)
                {
                    reason = "El perfil de pendiente del inicio no admite una unión recta; hace falta un tramo de transición vertical.";
                    return false;
                }
                if (!road.TryRebuild(out reason))
                    return false;

                // The new road must be registered before the existing source records a reference
                // to it. Unity flushes prior Undo records when a created object is registered;
                // record the source again afterward so Redo restores the object reference in order.
                if (!state.UndoOwnsRoots)
                {
                    RegisterCreatedHierarchyUndo(state,
                        GetUndoName(creationType, bridgeStyle, tunnelStyle, verticalPreset));
                    state.UndoOwnsRoots = true;
                }
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { source, source.transform },
                    GetUndoName(creationType, bridgeStyle, tunnelStyle, verticalPreset));
                Vector3 sourceBefore = source.transform.position;
                if (!source.TryConnectStartTo(road, out reason))
                    return false;
                Undo.FlushUndoRecordObjects();
                if (Vector3.Distance(sourceBefore, source.transform.position) > ConnectorTolerance)
                {
                    reason = "La unión movería el tramo existente más de 1 mm. Revisa la continuidad antes de agregarla.";
                    return false;
                }
            }
            else
            {
                if (!road.CanConnectStartTo(source, out reason))
                    return false;
                if (Vector3.Distance(road.StartConnector.Position, source.EndConnector.Position) > ConnectorTolerance ||
                    Vector3.Angle(road.StartConnector.Tangent, source.EndConnector.Tangent) > 0.5f)
                {
                    reason = "El perfil de pendiente del final no admite una unión recta; hace falta un tramo de transición vertical.";
                    return false;
                }
                if (!road.TryConnectStartTo(source, out reason))
                    return false;
                if (!road.TryRebuild(out reason))
                    return false;
            }

            if (span != null)
            {
                CreateNetworkHost(source.gameObject.scene, state);
                // Save the road and its road meshes first. The explicit structure builder then
                // contributes its generated hierarchy to the same outer Undo operation.
                if (!state.UndoOwnsRoots)
                {
                    RegisterCreatedHierarchyUndo(state,
                        GetUndoName(creationType, bridgeStyle, tunnelStyle, verticalPreset));
                    state.UndoOwnsRoots = true;
                }
                if (!RoadStructureBuildUtility.TryBuild(span, out reason))
                    return false;
            }

            if (span != null)
                EditorUtility.SetDirty(span);
            EditorUtility.SetDirty(road);
            created = roadObject;
            return true;
        }

        private static bool TryCreateJunction(RoadSection source, RoadConnectorEnd end,
            RoadConnectionCreationType creationType, RoadCreationSettings settings, CreationState state,
            out GameObject created, out string reason)
        {
            float cornerRadius = settings.junctionCornerRadius;
            created = null;
            reason = null;
            RoadConnector sourceConnector = source.GetConnector(end);
            float station = end == RoadConnectorEnd.Start ? 0f : source.PathLength;
            float sourceResidualGrade = 0f;
            if (source.verticalProfile != null)
                source.verticalProfile.Evaluate(station, source.PathLength, out _, out sourceResidualGrade);
            if (Mathf.Abs(sourceResidualGrade) > 0.01f)
            {
                reason = "El cruce necesita pendiente residual cero en la boca. Crea una transición vertical antes de conectar un tramo con " +
                         sourceResidualGrade.ToString("0.###") + "% de pendiente residual.";
                return false;
            }
            Vector3 planeNormal = source.referencePlaneNormal.normalized;
            Vector3 outward = sourceConnector.OutwardDirection.normalized;
            if (Vector3.Angle(sourceConnector.Rotation * Vector3.up, planeNormal) > 0.5f)
            {
                reason = "El marco de la boca no coincide con el plano de referencia compartido del cruce.";
                return false;
            }

            float mouthDistance = source.RoadWidth * 0.5f + cornerRadius;
            Vector3 centre = sourceConnector.Position + outward * mouthDistance;
            Quaternion junctionRotation = Quaternion.LookRotation(outward, planeNormal);
            var junctionObject = new GameObject(creationType == RoadConnectionCreationType.Cross
                ? "Cross Junction"
                : "T Junction");
            SceneManager.MoveGameObjectToScene(junctionObject, source.gameObject.scene);
            RoadHierarchyUtility.Place(junctionObject, state.Parent);
            state.Roots.Add(junctionObject);
            junctionObject.transform.SetPositionAndRotation(centre, junctionRotation);
            RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
            junction.shape = creationType == RoadConnectionCreationType.Cross
                ? RoadJunctionShape.Cross
                : RoadJunctionShape.Tee;
            junction.cornerRadius = cornerRadius;
            junction.sidewalkCornerRadius = -1f;
            CopyJunctionAppearance(source, junction);

            RoadJunctionDirection sourceDirection = RoadJunctionDirection.South;
            junction.accesses.Add(new RoadJunctionAccess
            {
                section = source,
                end = end,
                direction = sourceDirection
            });

            var branchDirections = new List<RoadJunctionDirection>();
            if (creationType == RoadConnectionCreationType.Cross)
            {
                branchDirections.Add(RoadJunctionDirection.North);
                branchDirections.Add(RoadJunctionDirection.East);
                branchDirections.Add(RoadJunctionDirection.West);
            }
            else
            {
                branchDirections.Add(RoadJunctionDirection.North);
                branchDirections.Add(creationType == RoadConnectionCreationType.TeeLeft
                    ? RoadJunctionDirection.West
                    : RoadJunctionDirection.East);
            }

            foreach (RoadJunctionDirection direction in branchDirections)
            {
                Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
                Vector3 mouth = junction.transform.TransformPoint(
                    new Vector3(axis.x * mouthDistance, 0f, axis.y * mouthDistance));
                Vector3 branchForward = junctionRotation * new Vector3(axis.x, 0f, axis.y);
                var branchObject = new GameObject("Road Section — " + direction);
                SceneManager.MoveGameObjectToScene(branchObject, source.gameObject.scene);
                RoadHierarchyUtility.Place(branchObject, state.Parent);
                state.Roots.Add(branchObject);
                RoadSection branch = branchObject.AddComponent<RoadSection>();
                CopyRoadProfile(source, branch, end);
                branch.shape = RoadSectionShape.Straight;
                branch.length = settings.junctionBranchLength;
                branch.verticalProfile = new RoadVerticalProfile();
                branch.referencePlaneNormal = planeNormal;
                branchObject.transform.SetPositionAndRotation(mouth,
                    Quaternion.LookRotation(new Vector3(branchForward.x, 0f, branchForward.z), Vector3.up));
                junction.accesses.Add(new RoadJunctionAccess
                {
                    section = branch,
                    end = RoadConnectorEnd.Start,
                    direction = direction
                });
                if (!branch.TryRebuild(out reason))
                    return false;
                EditorUtility.SetDirty(branch);
            }

            if (!junction.TryBuildGeometry(out _, out reason))
                return false;
            if (!junction.TryRebuild(out reason))
                return false;
            EditorUtility.SetDirty(junction);
            created = junctionObject;
            return true;
        }

        private static void ConfigureContinuationFrame(RoadSection source, RoadConnector sourceConnector,
            RoadConnectorEnd end, bool preconnect, RoadSection created,
            RoadConnectionVerticalPreset verticalPreset, float presetOffsetMeters)
        {
            float residualGrade = 0f;
            if (source.verticalProfile != null)
                source.verticalProfile.Evaluate(end == RoadConnectorEnd.Start ? 0f : source.PathLength,
                    source.PathLength, out _, out residualGrade);
            created.referencePlaneNormal = source.referencePlaneNormal;
            created.verticalProfile = new RoadVerticalProfile();
            if (verticalPreset == RoadConnectionVerticalPreset.Level)
            {
                if (Mathf.Abs(residualGrade) > 0.0001f)
                {
                    created.verticalProfile.keys.Add(new RoadVerticalKey
                    {
                        station = 0f,
                        elevation = 0f,
                        tangentMode = RoadVerticalTangentMode.Manual,
                        gradePercent = residualGrade
                    });
                }
            }
            else
            {
                // The connected end stays at relative elevation zero. The preset offset is
                // placed at the free end, reversing key order when extending from Start because
                // that new road's increasing station runs back toward the source.
                float offset = verticalPreset == RoadConnectionVerticalPreset.Elevation
                    ? presetOffsetMeters
                    : -presetOffsetMeters;
                created.verticalProfile.keys.Add(new RoadVerticalKey
                {
                    station = 0f,
                    elevation = preconnect ? offset : 0f,
                    tangentMode = RoadVerticalTangentMode.Manual,
                    gradePercent = preconnect ? 0f : residualGrade
                });
                created.verticalProfile.keys.Add(new RoadVerticalKey
                {
                    station = created.PathLength,
                    elevation = preconnect ? 0f : offset,
                    tangentMode = RoadVerticalTangentMode.Manual,
                    gradePercent = preconnect ? residualGrade : 0f
                });
            }

            Vector3 increasingTangent = sourceConnector.Tangent;
            Vector3 horizontalForward = new Vector3(increasingTangent.x, 0f, increasingTangent.z).normalized;
            float angle = created.shape == RoadSectionShape.CircularCurve ? created.curveAngleDegrees : 0f;
            float startYaw = Mathf.Atan2(horizontalForward.x, horizontalForward.z) * Mathf.Rad2Deg -
                             (preconnect ? angle : 0f);
            created.transform.rotation = Quaternion.Euler(0f, startYaw, 0f);
            created.transform.position = Vector3.zero;
        }

        private static bool TryPlaceAtConnector(RoadSection source, RoadConnector connector,
            RoadConnectorEnd end, RoadSection created, out string reason)
        {
            bool preconnect = end == RoadConnectorEnd.Start;
            float station = preconnect ? created.PathLength : 0f;
            RoadPathSample sampleAtZeroRoot = created.EvaluatePath(station);
            Vector3 pathOffset = sampleAtZeroRoot.Position - created.transform.position;
            created.transform.position = connector.Position - pathOffset;
            RoadConnector candidate = created.GetConnector(preconnect ? RoadConnectorEnd.End : RoadConnectorEnd.Start);
            if (Vector3.Distance(candidate.Position, connector.Position) > ConnectorTolerance)
            {
                reason = "No se pudo colocar la nueva calle en la boca dentro de 1 mm.";
                return false;
            }
            if (Vector3.Angle(candidate.Tangent, connector.Tangent) > 0.5f)
            {
                reason = "La nueva calle no conserva la orientación del tramo existente.";
                return false;
            }
            reason = null;
            return true;
        }

        internal static void CopyRoadProfile(RoadSection source, RoadSection destination, RoadConnectorEnd sourceEnd = RoadConnectorEnd.End)
        {
            var profile=source.EvaluateCrossSection(sourceEnd==RoadConnectorEnd.Start?0f:source.PathLength);
            destination.laneCount = source.laneCount;
            destination.laneWidth = profile.LaneWidth;
            destination.crossSection=new RoadCrossSectionProfile();
            if(source.crossSection!=null)
            {
                if(source.crossSection.directions!=null)destination.crossSection.directions.AddRange(source.crossSection.directions);
                if(source.crossSection.HasKeys)destination.crossSection.keys.Add(new RoadCrossSectionKey{station=0f,laneWidth=profile.LaneWidth,
                    leftShoulder=profile.LeftShoulder,rightShoulder=profile.RightShoulder,bankDegrees=profile.BankDegrees});
            }
            destination.leftSidewalkWidth = source.leftSidewalkWidth;
            destination.rightSidewalkWidth = source.rightSidewalkWidth;
            destination.centerLine = source.centerLine;
            destination.centerLineColor = source.centerLineColor;
            destination.laneDividerLines = source.laneDividerLines;
            destination.edgeLines = source.edgeLines;
            destination.wetness = source.wetness;
            destination.dirtAmount = source.dirtAmount;
            destination.puddleCoverage = source.puddleCoverage;
            destination.surfaceProfile = source.surfaceProfile;
            destination.asphaltMaterial = source.asphaltMaterial;
            destination.sidewalkMaterial = source.sidewalkMaterial;
            destination.leftSidewalkMaterial = source.leftSidewalkMaterial;
            destination.rightSidewalkMaterial = source.rightSidewalkMaterial;
            destination.curbMaterial = source.curbMaterial;
            destination.whiteMarkingMaterial = source.whiteMarkingMaterial;
            destination.yellowMarkingMaterial = source.yellowMarkingMaterial;
            destination.signBorderMaterial = source.signBorderMaterial;
            destination.signTextMaterial = source.signTextMaterial;
            destination.verticalProfile = new RoadVerticalProfile();

            // Every newly created road should be ready for static physics immediately after its
            // first rebuild. Keep the source physics material and cooking options when present,
            // while enabling each generated road surface on the new component.
            RoadColliderSettings sourceColliders = source.GetComponent<RoadColliderSettings>();
            RoadColliderSettings destinationColliders = destination.GetComponent<RoadColliderSettings>();
            if (destinationColliders == null)
                destinationColliders = destination.gameObject.AddComponent<RoadColliderSettings>();
            destinationColliders.includeRoadSurface = true;
            destinationColliders.includeSidewalks = true;
            destinationColliders.includeCurbs = true;
            if (sourceColliders != null)
            {
                destinationColliders.physicsMaterial = sourceColliders.physicsMaterial;
                destinationColliders.cookingOptions = sourceColliders.cookingOptions;
            }
        }

        internal static void CopyJunctionAppearance(RoadSection source, RoadJunction destination)
        {
            destination.wetness = source.wetness;
            destination.dirtAmount = source.dirtAmount;
            destination.puddleCoverage = source.puddleCoverage;
            destination.surfaceProfile = source.surfaceProfile;
            destination.asphaltMaterial = source.asphaltMaterial;
            destination.sidewalkMaterial = source.sidewalkMaterial;
            destination.curbMaterial = source.curbMaterial;
            destination.whiteMarkingMaterial = source.whiteMarkingMaterial;
            destination.yellowMarkingMaterial = source.yellowMarkingMaterial;
        }

        private static bool TryGetPersistentKit(RoadConnectionCreationType type, RoadBridgeStyle bridgeStyle,
            RoadTunnelStyle tunnelStyle, CreationState state, RoadSection source,
            out ScriptableObject kit, out string reason)
        {
            kit = null;
            reason = null;
            if (!AssetDatabase.IsValidFolder("Assets"))
            {
                reason = "No se encontró la carpeta Assets del proyecto para guardar el kit.";
                return false;
            }
            EnsureAssetFolder("Assets/TramaRoadsUser");
            EnsureAssetFolder(KitFolder);

            string path = GetKitAssetPath(type, bridgeStyle, tunnelStyle);
            if (!TryLoadCompatibleKitAtPath(path, type, bridgeStyle, tunnelStyle,
                    out ScriptableObject existingKit, out reason))
            {
                return false;
            }
            if (existingKit != null)
            {
                kit = existingKit;
                return true;
            }

            ScriptableObject createdKit = type == RoadConnectionCreationType.Bridge
                ? RoadStructurePresets.CreateBridge(bridgeStyle)
                : RoadStructurePresets.CreateTunnel(tunnelStyle);
            if (createdKit is RoadBridgeKit bridgeKit)
            {
                bridgeKit.concreteMaterial = source.curbMaterial != null
                    ? source.curbMaterial : source.asphaltMaterial;
                bridgeKit.deckMaterial = source.asphaltMaterial != null
                    ? source.asphaltMaterial : bridgeKit.concreteMaterial;
                bridgeKit.steelMaterial = source.signBorderMaterial != null
                    ? source.signBorderMaterial : bridgeKit.concreteMaterial;
                bridgeKit.jointMaterial = bridgeKit.steelMaterial;
                bridgeKit.drainMaterial = source.signTextMaterial != null
                    ? source.signTextMaterial : bridgeKit.steelMaterial;
            }
            else if (createdKit is RoadTunnelKit tunnelKit)
            {
                tunnelKit.concreteMaterial = source.curbMaterial != null
                    ? source.curbMaterial : source.asphaltMaterial;
                tunnelKit.liningMaterial = source.sidewalkMaterial != null
                    ? source.sidewalkMaterial : source.asphaltMaterial;
                tunnelKit.portalMaterial = tunnelKit.concreteMaterial;
                tunnelKit.lightMaterial = source.whiteMarkingMaterial != null
                    ? source.whiteMarkingMaterial : source.asphaltMaterial;
            }
            AssetDatabase.CreateAsset(createdKit, path);
            AssetDatabase.SaveAssetIfDirty(createdKit);
            kit = createdKit;
            state.NewKitAssetPath = path;
            return true;
        }

        private static string GetKitAssetPath(RoadConnectionCreationType type,
            RoadBridgeStyle bridgeStyle, RoadTunnelStyle tunnelStyle)
        {
            string fileName = type == RoadConnectionCreationType.Bridge
                ? "RoadBridgeKit_" + bridgeStyle + ".asset"
                : "RoadTunnelKit_" + tunnelStyle + ".asset";
            return KitFolder + "/" + fileName;
        }

        private static bool TryLoadCompatibleKitAtPath(string path,
            RoadConnectionCreationType type, RoadBridgeStyle bridgeStyle, RoadTunnelStyle tunnelStyle,
            out ScriptableObject kit, out string reason)
        {
            kit = null;
            reason = null;
            UnityEngine.Object existingAsset = AssetDatabase.LoadMainAssetAtPath(path);
            if (existingAsset == null)
                return true;

            if (type == RoadConnectionCreationType.Bridge)
            {
                RoadBridgeKit bridgeKit = existingAsset as RoadBridgeKit;
                if (bridgeKit == null)
                {
                    reason = "Ya existe un archivo incompatible en " + path + "; se esperaba un kit de puente.";
                    return false;
                }
                kit = bridgeKit;
                if (bridgeKit.style != bridgeStyle)
                {
                    reason = "El kit de puente en " + path + " debía tener estilo " + bridgeStyle +
                             ", pero su estilo actual es " + bridgeKit.style + ". No se modificó el asset.";
                    return false;
                }
                return true;
            }

            if (type == RoadConnectionCreationType.Tunnel)
            {
                RoadTunnelKit tunnelKit = existingAsset as RoadTunnelKit;
                if (tunnelKit == null)
                {
                    reason = "Ya existe un archivo incompatible en " + path + "; se esperaba un kit de túnel.";
                    return false;
                }
                kit = tunnelKit;
                if (tunnelKit.style != tunnelStyle)
                {
                    reason = "El kit de túnel en " + path + " debía tener estilo " + tunnelStyle +
                             ", pero su estilo actual es " + tunnelKit.style + ". No se modificó el asset.";
                    return false;
                }
                return true;
            }

            reason = "El tipo de estructura no es válido para el kit en " + path + ".";
            return false;
        }

        private static void EnsureAssetFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = folder.Substring(0, folder.LastIndexOf('/'));
            string name = folder.Substring(folder.LastIndexOf('/') + 1);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void RecordSceneGraphForUndo(Scene scene, RoadSection source,
            IReadOnlyList<RoadNetwork> networks, string undoName)
        {
            Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { source, source.transform }, undoName);
            foreach (RoadNetwork network in networks)
                if (network != null)
                    Undo.RegisterCompleteObjectUndo(network, undoName);

            // Synchronization may initialize or rekey stable IDs, so include every graph node owner.
            foreach (RoadSection section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                if (section != null && section.gameObject.scene == scene && section != source)
                    Undo.RegisterCompleteObjectUndo(section, undoName);
            foreach (RoadJunction junction in UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                if (junction != null && junction.gameObject.scene == scene)
                    Undo.RegisterCompleteObjectUndo(junction, undoName);
            foreach (RoadStructureSpan span in UnityEngine.Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
                if (span != null && span.gameObject.scene == scene)
                    Undo.RegisterCompleteObjectUndo(span, undoName);
        }

        private static void RegisterCreatedHierarchyUndo(CreationState state, string undoName)
        {
            var uniqueMeshes = new HashSet<Mesh>();
            foreach (GameObject root in state.Roots)
            {
                if (root == null)
                    continue;
                foreach (RoadSection section in root.GetComponentsInChildren<RoadSection>(true))
                    foreach (Mesh mesh in section.GetGeneratedMeshesSnapshot())
                        if (mesh != null && uniqueMeshes.Add(mesh))
                            state.Meshes.Add(mesh);
                foreach (RoadJunction junction in root.GetComponentsInChildren<RoadJunction>(true))
                    foreach (Mesh mesh in junction.GetGeneratedMeshesSnapshot())
                        if (mesh != null && uniqueMeshes.Add(mesh))
                            state.Meshes.Add(mesh);
            }
            foreach (Mesh mesh in state.Meshes)
                Undo.RegisterCreatedObjectUndo(mesh, undoName);
            foreach (GameObject root in state.Roots)
                if (root != null)
                    Undo.RegisterCreatedObjectUndo(root, undoName);
        }

        private static void RecordPrefabOverrides(RoadSection source)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(source);
            PrefabUtility.RecordPrefabInstancePropertyModifications(source.transform);
        }

        private static void DestroyStagedRoots(CreationState state)
        {
            for (int i = state.Roots.Count - 1; i >= 0; i--)
            {
                GameObject root = state.Roots[i];
                if (root != null)
                    UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static RoadNetwork[] GetSceneNetworks(Scene scene)
        {
            return UnityEngine.Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene)
                .ToArray();
        }

        private static void CreateNetworkHost(Scene scene, CreationState state)
        {
            if (GetSceneNetworks(scene).Length != 0)
                return;
            // Registered right away: the folders created under it belong to the same transaction.
            RoadHierarchyUtility.FindOrCreateNetwork(scene, state.UndoName);
        }

        private static bool HasUnitWorldScale(Transform target)
        {
            Vector3 scale = target.lossyScale;
            return Mathf.Abs(scale.x - 1f) <= 0.001f &&
                   Mathf.Abs(scale.y - 1f) <= 0.001f &&
                   Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static string GetSerializedPortId(RoadSection section, RoadConnectorEnd end)
        {
            var serializedSection = new SerializedObject(section);
            SerializedProperty id = serializedSection.FindProperty("stableId");
            if (id == null || string.IsNullOrEmpty(id.stringValue))
                return null;
            return id.stringValue + (end == RoadConnectorEnd.Start ? ":start" : ":end");
        }

        private static string GetUndoName(RoadConnectionCreationType type, RoadBridgeStyle bridgeStyle,
            RoadTunnelStyle tunnelStyle, RoadConnectionVerticalPreset verticalPreset)
        {
            string baseName;
            switch (type)
            {
                case RoadConnectionCreationType.Straight: baseName = "Agregar calle recta"; break;
                case RoadConnectionCreationType.CurveLeft: baseName = "Agregar curva izquierda"; break;
                case RoadConnectionCreationType.CurveRight: baseName = "Agregar curva derecha"; break;
                case RoadConnectionCreationType.TeeLeft: baseName = "Agregar cruce T a la izquierda"; break;
                case RoadConnectionCreationType.TeeRight: baseName = "Agregar cruce T a la derecha"; break;
                case RoadConnectionCreationType.Cross: baseName = "Agregar cruce X"; break;
                case RoadConnectionCreationType.Bridge: baseName = "Agregar puente " + bridgeStyle; break;
                case RoadConnectionCreationType.Tunnel: baseName = "Agregar túnel " + tunnelStyle; break;
                case RoadConnectionCreationType.EndCap: baseName = "Cerrar final de calle"; break;
                default: baseName = "Agregar conexión vial"; break;
            }

            if (verticalPreset == RoadConnectionVerticalPreset.Elevation)
                return baseName + " con elevación";
            if (verticalPreset == RoadConnectionVerticalPreset.Depression)
                return baseName + " con depresión";
            return baseName;
        }
    }
}
