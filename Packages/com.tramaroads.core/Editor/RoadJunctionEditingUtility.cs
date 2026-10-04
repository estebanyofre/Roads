using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Road-wide profile values requested from one junction access.</summary>
    public readonly struct RoadJunctionRoadProfile
    {
        public readonly int LaneCount;
        public readonly float LaneWidth;
        public readonly float LeftSidewalkWidth;
        public readonly float RightSidewalkWidth;

        public RoadJunctionRoadProfile(int laneCount, float laneWidth, float leftSidewalkWidth,
            float rightSidewalkWidth)
        {
            LaneCount = laneCount;
            LaneWidth = laneWidth;
            LeftSidewalkWidth = leftSidewalkWidth;
            RightSidewalkWidth = rightSidewalkWidth;
        }

        public static RoadJunctionRoadProfile From(RoadSection section)
        {
            return new RoadJunctionRoadProfile(section.laneCount, section.laneWidth,
                section.leftSidewalkWidth, section.rightSidewalkWidth);
        }

        public bool Matches(RoadSection section)
        {
            return section != null && LaneCount == section.laneCount &&
                   Mathf.Abs(LaneWidth - section.laneWidth) <= 0.00001f &&
                   Mathf.Abs(LeftSidewalkWidth - section.leftSidewalkWidth) <= 0.00001f &&
                   Mathf.Abs(RightSidewalkWidth - section.rightSidewalkWidth) <= 0.00001f;
        }
    }

    /// <summary>
    /// Applies road-wide lane/sidewalk profiles to the selected junction's accesses, then
    /// realigns the connected component of T/X junctions and straight, horizontal road sections.
    /// Unsupported dependencies are rejected before any object or generated hierarchy is changed.
    /// </summary>
    public static class RoadJunctionEditingUtility
    {
        private const float PositionTolerance = RoadJunctionGeometry.ConnectorPositionTolerance;
        private const float AngleTolerance = 0.5f;
        private const string UndoName = "Aplicar perfiles y realinear cruces";

        private sealed class SectionPlan
        {
            public RoadSection Section;
            public RoadJunctionRoadProfile Profile;
            public Vector3 Position;
            public float Length;
            public bool HasStartAccess;
            public bool HasEndAccess;
            public Vector3 StartTarget;
            public Vector3 EndTarget;
            public Vector3 OriginalPosition;
            public Quaternion OriginalRotation;
            public float OriginalLength;
            public int OriginalLaneCount;
            public float OriginalLaneWidth;
            public float OriginalLeftSidewalkWidth;
            public float OriginalRightSidewalkWidth;
        }

        private sealed class StagedJunction
        {
            public RoadJunction Junction;
            public GameObject Root;
            public Mesh[] Meshes;
        }

        private sealed class NetworkIdentitySnapshot
        {
            public HashSet<string> NodeIds;
            public HashSet<string> ConnectionIds;
            public HashSet<string> StructureIds;
        }

        private sealed class NetworkConnectionIdentity
        {
            public string FromNodeId;
            public string FromPortId;
            public string ToNodeId;
            public string ToPortId;
        }

        /// <summary>
        /// Applies requested road profiles and recomputes every mouth in the connected junction
        /// component. Only straight, flat roads with no legacy section chain or structures qualify.
        /// </summary>
        public static bool TryApplyProfilesAndRealign(RoadJunction selectedJunction,
            IReadOnlyDictionary<RoadSection, RoadJunctionRoadProfile> requestedProfiles, out string reason)
        {
            reason = null;
            if (Application.isPlaying)
            {
                reason = "La aplicación de perfiles solo está disponible en modo edición.";
                return false;
            }
            if (selectedJunction == null || !selectedJunction.gameObject.scene.IsValid())
            {
                reason = "Seleccione un cruce guardado en una escena válida.";
                return false;
            }
            if (requestedProfiles == null || requestedProfiles.Count == 0)
            {
                reason = "No hay cambios de perfil para aplicar.";
                return false;
            }

            UnityEngine.SceneManagement.Scene scene = selectedJunction.gameObject.scene;
            RoadSection[] sceneSections = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == scene).ToArray();
            RoadJunction[] sceneJunctions = UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == scene).ToArray();
            RoadStructureSpan[] sceneStructures = UnityEngine.Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(span => span != null && span.gameObject.scene == scene).ToArray();

            if (!TryCollectComponent(selectedJunction, sceneSections, sceneJunctions,
                    out HashSet<RoadJunction> componentJunctionSet,
                    out HashSet<RoadSection> componentSectionSet,
                    out RoadJunction[] componentJunctions,
                    out string collectReason))
            {
                reason = collectReason;
                return false;
            }

            foreach (RoadSection requestedSection in requestedProfiles.Keys)
            {
                if (requestedSection == null || !componentSectionSet.Contains(requestedSection))
                {
                    reason = "El perfil solicitado debe pertenecer a una salida del componente conectado al cruce seleccionado.";
                    return false;
                }
                if (!selectedJunction.accesses.Any(access => access != null && access.section == requestedSection))
                {
                    reason = "Solo se pueden editar perfiles de salidas visibles en el cruce seleccionado.";
                    return false;
                }
            }

            if (!TryValidateStableIds(scene, sceneSections, sceneJunctions, sceneStructures,
                    componentSectionSet, componentJunctionSet, out reason))
                return false;

            if (!TryValidateSupportedComponent(componentSectionSet, componentJunctions,
                    sceneSections, sceneStructures, out reason))
                return false;

            RoadNetwork[] sceneNetworks = UnityEngine.Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene).ToArray();
            if (sceneNetworks.Length > 1)
            {
                reason = "La escena contiene más de un RoadNetwork; no se puede sincronizar el grafo sin ambigüedad.";
                return false;
            }
            RoadNetwork network = sceneNetworks.Length == 1 ? sceneNetworks[0] : null;
            if (network != null)
            {
                if (!TryValidateNetworkIdentity(network, out reason))
                    return false;
                if (!network.TryValidateTopology(out reason))
                {
                    reason = "La topología del RoadNetwork no es válida: " + reason;
                    return false;
                }
                if (!TryValidateNetworkHasNoOrphans(network, sceneSections, sceneJunctions,
                        sceneStructures, out reason))
                    return false;
            }

            var sectionPlans = new Dictionary<RoadSection, SectionPlan>();
            foreach (RoadSection section in componentSectionSet)
            {
                RoadJunctionRoadProfile currentProfile = RoadJunctionRoadProfile.From(section);
                RoadJunctionRoadProfile requestedProfile = requestedProfiles.TryGetValue(section, out RoadJunctionRoadProfile requested)
                    ? requested : currentProfile;
                if (!TryValidateProfile(requestedProfile, section.name, out reason))
                    return false;

                sectionPlans.Add(section, new SectionPlan
                {
                    Section = section,
                    Profile = requestedProfile,
                    Position = section.transform.position,
                    Length = section.length,
                    OriginalPosition = section.transform.position,
                    OriginalRotation = section.transform.rotation,
                    OriginalLength = section.length,
                    OriginalLaneCount = section.laneCount,
                    OriginalLaneWidth = section.laneWidth,
                    OriginalLeftSidewalkWidth = section.leftSidewalkWidth,
                    OriginalRightSidewalkWidth = section.rightSidewalkWidth
                });
            }

            if (!TryBuildMouthTargets(componentJunctions, sectionPlans, out reason))
                return false;
            if (!TryBuildSectionAlignmentPlans(sectionPlans, out reason))
                return false;

            bool hasProfileChanges = requestedProfiles.Any(pair => !pair.Value.Matches(pair.Key));
            bool hasAlignmentChanges = sectionPlans.Values.Any(plan =>
                Vector3.Distance(plan.Position, plan.OriginalPosition) > PositionTolerance ||
                Mathf.Abs(plan.Length - plan.OriginalLength) > PositionTolerance);
            if (!hasProfileChanges && !hasAlignmentChanges)
            {
                reason = "Los perfiles y las bocas ya coinciden; no hay cambios para aplicar.";
                return false;
            }

            if (!TryValidateStationFeatures(sectionPlans.Values, out reason))
                return false;

            var stagedJunctions = new List<StagedJunction>(componentJunctions.Length);
            if (!TryPreflightAndStage(sectionPlans.Values.ToArray(), componentJunctions,
                    network, stagedJunctions, out reason))
            {
                DestroyStaged(stagedJunctions);
                return false;
            }

            return CommitTransaction(sectionPlans.Values.ToArray(), componentJunctions,
                network, stagedJunctions, scene, out reason);
        }

        private static bool TryCollectComponent(RoadJunction selectedJunction,
            RoadSection[] sceneSections, RoadJunction[] sceneJunctions,
            out HashSet<RoadJunction> componentJunctionSet,
            out HashSet<RoadSection> componentSectionSet,
            out RoadJunction[] componentJunctions,
            out string reason)
        {
            componentJunctionSet = new HashSet<RoadJunction>();
            componentSectionSet = new HashSet<RoadSection>();
            componentJunctions = Array.Empty<RoadJunction>();
            reason = null;

            var junctionsBySection = new Dictionary<RoadSection, List<RoadJunction>>();
            foreach (RoadJunction junction in sceneJunctions)
            {
                if (junction.accesses == null)
                    continue;
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access == null || access.section == null)
                        continue;
                    if (!junctionsBySection.TryGetValue(access.section, out List<RoadJunction> owners))
                    {
                        owners = new List<RoadJunction>();
                        junctionsBySection.Add(access.section, owners);
                    }
                    owners.Add(junction);
                }
            }

            var pending = new Queue<RoadJunction>();
            pending.Enqueue(selectedJunction);
            while (pending.Count > 0)
            {
                RoadJunction junction = pending.Dequeue();
                if (junction == null || !componentJunctionSet.Add(junction))
                    continue;
                if (!sceneJunctions.Contains(junction))
                {
                    reason = "El componente contiene un cruce fuera de la escena seleccionada.";
                    return false;
                }
                if (junction.accesses == null || junction.accesses.Count < 3 || junction.accesses.Count > 4)
                {
                    reason = "El cruce " + junction.name + " necesita tres o cuatro salidas completas.";
                    return false;
                }

                for (int i = 0; i < junction.accesses.Count; i++)
                {
                    RoadJunctionAccess access = junction.accesses[i];
                    if (access == null || access.section == null)
                    {
                        reason = "La salida " + (i + 1) + " de " + junction.name + " no tiene una calle asignada.";
                        return false;
                    }
                    if (!sceneSections.Contains(access.section))
                    {
                        reason = "La salida " + (i + 1) + " de " + junction.name + " apunta a una calle de otra escena.";
                        return false;
                    }

                    componentSectionSet.Add(access.section);
                    if (junctionsBySection.TryGetValue(access.section, out List<RoadJunction> sharedJunctions))
                    {
                        foreach (RoadJunction connectedJunction in sharedJunctions)
                            if (!componentJunctionSet.Contains(connectedJunction))
                                pending.Enqueue(connectedJunction);
                    }
                }
            }

            componentJunctions = componentJunctionSet.ToArray();
            return true;
        }

        private static bool TryValidateSupportedComponent(HashSet<RoadSection> componentSections,
            RoadJunction[] componentJunctions, RoadSection[] sceneSections,
            RoadStructureSpan[] sceneStructures, out string reason)
        {
            reason = null;
            foreach (RoadJunction junction in componentJunctions)
            {
                if (junction.shape != RoadJunctionShape.Tee && junction.shape != RoadJunctionShape.Cross)
                {
                    reason = "Solo se admiten cruces T y X en este ajuste.";
                    return false;
                }
                if (!HasUnitWorldScale(junction.transform) ||
                    Vector3.Angle(junction.transform.up, Vector3.up) > AngleTolerance)
                {
                    reason = "El cruce " + junction.name + " debe tener escala unitaria y estar horizontal.";
                    return false;
                }
            }

            foreach (RoadSection section in componentSections)
            {
                if (section.shape != RoadSectionShape.Straight)
                {
                    reason = "La calle " + section.name + " no es recta; el ajuste inicial no cambia curvas.";
                    return false;
                }
                if (!HasUnitWorldScale(section.transform) ||
                    Vector3.Angle(section.transform.up, Vector3.up) > AngleTolerance ||
                    Vector3.Angle(section.referencePlaneNormal.normalized, Vector3.up) > AngleTolerance)
                {
                    reason = "La calle " + section.name + " debe tener escala unitaria, normal vertical y transform horizontal.";
                    return false;
                }
                if (section.ConnectedFrom != null)
                {
                    reason = "La calle " + section.name + " pertenece a una cadena ConnectedFrom; se rechaza para no alterar dependencias.";
                    return false;
                }
                if (section.verticalProfile != null && section.verticalProfile.keys != null &&
                    section.verticalProfile.keys.Count > 0)
                {
                    reason = "La calle " + section.name + " tiene claves de perfil vertical; este ajuste solo admite calles planas.";
                    return false;
                }
                if (sceneSections.Any(candidate => candidate != section && candidate.ConnectedFrom == section))
                {
                    reason = "La calle " + section.name + " tiene secciones ConnectedFrom dependientes.";
                    return false;
                }
                if (sceneStructures.Any(span => span != null && span.EffectiveSection == section))
                {
                    reason = "La calle " + section.name + " tiene estructuras asociadas; el ajuste no las reconstruye.";
                    return false;
                }
                if (!TryValidateProfile(RoadJunctionRoadProfile.From(section), section.name, out reason))
                    return false;
            }

            var occupiedPorts = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadSection section in componentSections)
            {
                string startPort = section.StartConnector.Id;
                string endPort = section.EndConnector.Id;
                // Connector IDs are unique section-end identities. The access scan below rejects
                // repeated consumers of either endpoint, while ConnectedFrom is rejected above.
                if (!occupiedPorts.Add(startPort) || !occupiedPorts.Add(endPort))
                {
                    reason = "Hay puertos de calle duplicados en el componente conectado.";
                    return false;
                }
            }

            var usedAccessPorts = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadJunction junction in componentJunctions)
            {
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access.end != RoadConnectorEnd.Start && access.end != RoadConnectorEnd.End)
                    {
                        reason = "El extremo de una salida de " + junction.name + " no es válido.";
                        return false;
                    }
                    string portId = access.section.GetConnector(access.end).Id;
                    if (!usedAccessPorts.Add(portId))
                    {
                        reason = "El mismo puerto de una calle está conectado a más de una salida.";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool TryBuildMouthTargets(RoadJunction[] componentJunctions,
            Dictionary<RoadSection, SectionPlan> sectionPlans, out string reason)
        {
            reason = null;
            foreach (RoadJunction junction in componentJunctions)
            {
                int expectedAccessCount = junction.shape == RoadJunctionShape.Tee ? 3 : 4;
                if (junction.accesses.Count != expectedAccessCount)
                {
                    reason = junction.shape == RoadJunctionShape.Tee
                        ? "El cruce T " + junction.name + " debe tener exactamente tres salidas."
                        : "El cruce X " + junction.name + " debe tener exactamente cuatro salidas.";
                    return false;
                }

                var profiles = new List<RoadJunctionAccessProfile>(junction.accesses.Count);
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    SectionPlan sectionPlan = sectionPlans[access.section];
                    RoadJunctionRoadProfile roadProfile = sectionPlan.Profile;
                    float leftSidewalkWidth = roadProfile.LeftSidewalkWidth;
                    float rightSidewalkWidth = roadProfile.RightSidewalkWidth;
                    if (access.end == RoadConnectorEnd.End)
                    {
                        float swap = leftSidewalkWidth;
                        leftSidewalkWidth = rightSidewalkWidth;
                        rightSidewalkWidth = swap;
                    }

                    profiles.Add(new RoadJunctionAccessProfile(
                        access.direction,
                        roadProfile.LaneCount,
                        roadProfile.LaneWidth,
                        leftSidewalkWidth,
                        rightSidewalkWidth,
                        access.cornerRadiusOverride,
                        float.NaN,
                        access.crosswalkEnabled,
                        access.crosswalkOffsetFromMouth,
                        access.crosswalkDepth,
                        access.crosswalkStripeDepth,
                        access.crosswalkGap,
                        access.stopLineEnabled,
                        access.stopLineDistanceFromMouth,
                        access.stopLineDepth,
                        access.sidewalkCornerRadiusOverride));
                }

                if (!RoadJunctionGeometry.TryBuild(junction.shape, profiles, junction.cornerRadius,
                        junction.sidewalkCornerRadius, out RoadJunctionGeometryData geometry, out reason))
                {
                    reason = "No se pueden calcular las bocas de " + junction.name + ": " + reason;
                    return false;
                }

                for (int i = 0; i < junction.accesses.Count; i++)
                {
                    RoadJunctionAccess access = junction.accesses[i];
                    SectionPlan plan = sectionPlans[access.section];
                    Vector3 target = junction.transform.TransformPoint(geometry.Accesses[i].MouthLocalPosition);
                    if (access.end == RoadConnectorEnd.Start)
                    {
                        if (plan.HasStartAccess)
                        {
                            reason = "El inicio de la calle " + access.section.name + " aparece en más de una boca.";
                            return false;
                        }
                        plan.HasStartAccess = true;
                        plan.StartTarget = target;
                    }
                    else
                    {
                        if (plan.HasEndAccess)
                        {
                            reason = "El final de la calle " + access.section.name + " aparece en más de una boca.";
                            return false;
                        }
                        plan.HasEndAccess = true;
                        plan.EndTarget = target;
                    }

                    Vector2 localAxis = RoadJunctionGeometry.DirectionVector(access.direction);
                    Vector3 axis = junction.transform.TransformDirection(new Vector3(localAxis.x, 0f, localAxis.y)).normalized;
                    Vector3 requiredOutward = -axis;
                    Vector3 currentOutward = access.section.GetConnector(access.end).OutwardDirection.normalized;
                    if (Vector3.Angle(currentOutward, requiredOutward) > AngleTolerance)
                    {
                        reason = "La calle " + access.section.name + " tendría que girar para mirar hacia " +
                                 access.direction + "; el ajuste conserva el rumbo y rechaza giros.";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool TryBuildSectionAlignmentPlans(Dictionary<RoadSection, SectionPlan> plans,
            out string reason)
        {
            reason = null;
            foreach (SectionPlan plan in plans.Values)
            {
                RoadSection section = plan.Section;
                Vector3 originalStart = section.StartConnector.Position;
                Vector3 originalEnd = section.EndConnector.Position;
                Vector3 forward = section.transform.forward.normalized;
                Vector3 start = plan.HasStartAccess ? plan.StartTarget : originalStart;
                Vector3 end = plan.HasEndAccess ? plan.EndTarget : originalEnd;

                if (!plan.HasStartAccess && !plan.HasEndAccess)
                {
                    reason = "La calle " + section.name + " no llega a ninguna boca del componente.";
                    return false;
                }

                Vector3 span = end - start;
                float newLength = Vector3.Dot(span, forward);
                if (!IsFinite(newLength) || newLength < 1f)
                {
                    reason = "Las bocas de " + section.name + " dejarían una longitud menor que 1 m.";
                    return false;
                }
                Vector3 lateralOrVerticalError = span - forward * newLength;
                if (lateralOrVerticalError.magnitude > PositionTolerance)
                {
                    reason = "Las nuevas bocas de " + section.name + " no quedan colineales con su rumbo actual; " +
                             "el ajuste no cambia la dirección de la calle.";
                    return false;
                }

                plan.Position = start;
                plan.Length = newLength;
            }
            return true;
        }

        private static bool TryValidateStationFeatures(IEnumerable<SectionPlan> plans, out string reason)
        {
            reason = null;
            foreach (SectionPlan plan in plans)
            {
                RoadSection section = plan.Section;
                foreach (CrosswalkFeature crossing in section.crosswalks ?? new List<CrosswalkFeature>())
                {
                    if (crossing == null || !crossing.enabled)
                        continue;
                    float depth = Mathf.Max(0.5f, crossing.depth);
                    if (!IsFinite(crossing.distance) || !IsFinite(depth) || crossing.distance < 0f ||
                        crossing.distance + depth > plan.Length)
                    {
                        reason = "El nuevo largo de " + section.name +
                                 " dejaría fuera de la calle un paso peatonal activo. Ajuste su estación o rechace este perfil.";
                        return false;
                    }
                }
                foreach (SpeedLimitFeature speedLimit in section.speedLimits ?? new List<SpeedLimitFeature>())
                {
                    if (speedLimit == null || !speedLimit.enabled)
                        continue;
                    if (!IsFinite(speedLimit.distance) || speedLimit.distance < 0f ||
                        speedLimit.distance > plan.Length)
                    {
                        reason = "El nuevo largo de " + section.name +
                                 " dejaría fuera de la calle una señal de velocidad activa. Ajuste su estación o rechace este perfil.";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool TryPreflightAndStage(SectionPlan[] sectionPlans,
            RoadJunction[] componentJunctions, RoadNetwork network,
            List<StagedJunction> stagedJunctions, out string reason)
        {
            reason = null;
            try
            {
                ApplyPlannedState(sectionPlans);
                foreach (SectionPlan plan in sectionPlans)
                {
                    if (plan.Section.TryValidateForRebuild(out string sectionReason, out _))
                        continue;
                    reason = "La calle " + plan.Section.name + " no pasa la validación previa: " + sectionReason;
                    return false;
                }

                foreach (RoadJunction junction in componentJunctions)
                {
                    if (!junction.TryValidateLaneMovements(out string movementReason))
                    {
                        reason = "El perfil propuesto invalida movimientos de carril existentes en " +
                                 junction.name + ": " + movementReason;
                        return false;
                    }
                    if (!junction.TryBuildGeometry(out RoadJunctionGeometryData data, out string junctionReason))
                    {
                        reason = "El cruce " + junction.name + " no pasa la validación previa: " + junctionReason;
                        return false;
                    }
                    if (!junction.TryCreateStagedHierarchy(data, out GameObject root, out Mesh[] meshes,
                            out junctionReason))
                    {
                        reason = "No se pudieron preparar las mallas del cruce " + junction.name + ": " + junctionReason;
                        return false;
                    }
                    stagedJunctions.Add(new StagedJunction { Junction = junction, Root = root, Meshes = meshes });
                }

                if (network != null && !network.TryValidateTopology(out string topologyReason))
                {
                    reason = "La topología del RoadNetwork dejó de ser válida en el preflight: " + topologyReason;
                    return false;
                }
                return true;
            }
            catch (Exception exception)
            {
                reason = "Falló el preflight sin aplicar cambios: " + exception.Message;
                return false;
            }
            finally
            {
                RestorePlannedState(sectionPlans);
            }
        }

        private static bool CommitTransaction(SectionPlan[] sectionPlans,
            RoadJunction[] componentJunctions, RoadNetwork network,
            List<StagedJunction> stagedJunctions,
            UnityEngine.SceneManagement.Scene scene, out string reason)
        {
            reason = null;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            bool committed = false;
            bool rollbackSucceeded = true;
            NetworkIdentitySnapshot networkSnapshot = null;
            try
            {
                if (network != null)
                    networkSnapshot = CaptureNetworkIdentity(network);

                var objectsToRecord = new List<UnityEngine.Object>();
                foreach (SectionPlan plan in sectionPlans)
                {
                    objectsToRecord.Add(plan.Section);
                    objectsToRecord.Add(plan.Section.transform);
                }
                objectsToRecord.AddRange(componentJunctions);
                if (network != null)
                    objectsToRecord.Add(network);
                Undo.RegisterCompleteObjectUndo(objectsToRecord.ToArray(), UndoName);

                ApplyPlannedState(sectionPlans);
                if (!RoadSectionEditor.TryRebuildWithUndo(out string sectionReason,
                        sectionPlans.Select(plan => plan.Section).ToArray()))
                    throw new InvalidOperationException(sectionReason);

                foreach (RoadJunction junction in componentJunctions)
                {
                    if (!junction.TryBuildGeometry(out _, out string junctionReason))
                        throw new InvalidOperationException("El cruce " + junction.name + " cambió tras el preflight: " + junctionReason);
                }

                foreach (StagedJunction staged in stagedJunctions)
                    CommitStagedJunction(staged);

                if (network != null)
                {
                    if (!network.TryValidateTopology(out string topologyReason))
                        throw new InvalidOperationException("La topología del RoadNetwork dejó de ser válida: " + topologyReason);
                    network.SynchronizeFromLegacyConnections();
                    if (!TryValidateNetworkSnapshotPreserved(network, networkSnapshot, out string snapshotReason))
                        throw new InvalidOperationException(snapshotReason);
                    EditorUtility.SetDirty(network);
                    if (PrefabUtility.IsPartOfPrefabInstance(network))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(network);
                }

                foreach (SectionPlan plan in sectionPlans)
                {
                    EditorUtility.SetDirty(plan.Section);
                    EditorUtility.SetDirty(plan.Section.transform);
                    if (PrefabUtility.IsPartOfPrefabInstance(plan.Section))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(plan.Section);
                    if (PrefabUtility.IsPartOfPrefabInstance(plan.Section.transform))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(plan.Section.transform);
                }
                foreach (RoadJunction junction in componentJunctions)
                {
                    EditorUtility.SetDirty(junction);
                    if (PrefabUtility.IsPartOfPrefabInstance(junction))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(junction);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                SceneView.RepaintAll();
                committed = true;
                return true;
            }
            catch (Exception exception)
            {
                string rollbackFailure = null;
                try
                {
                    Undo.RevertAllDownToGroup(undoGroup);
                }
                catch (Exception rollbackException)
                {
                    rollbackSucceeded = false;
                    rollbackFailure = rollbackException.Message;
                    Debug.LogError("Trama Roads no pudo completar el rollback del ajuste de cruces: " +
                                   rollbackException.Message, componentJunctions.FirstOrDefault());
                }
                reason = string.IsNullOrEmpty(rollbackFailure)
                    ? "El ajuste falló y se restauró el estado anterior: " + exception.Message
                    : "El ajuste falló: " + exception.Message + ". También falló el rollback: " + rollbackFailure;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
                // After a successful revert, any staged objects already registered with Undo
                // are destroyed. Clean only still-unregistered staging objects; if Undo itself
                // failed, avoid deleting a hierarchy that may still be live and referenced.
                if (!committed && rollbackSucceeded)
                    DestroyStaged(stagedJunctions);
            }
        }

        private static void CommitStagedJunction(StagedJunction staged)
        {
            RoadJunction junction = staged.Junction;
            Transform oldRoot = junction.transform.Find("__TramaJunctionGenerated");
            Mesh[] oldMeshes = junction.GetGeneratedMeshesSnapshot();
            junction.ClearGeneratedMeshOwnershipForEditorTransaction();
            staged.Root.name = "__TramaJunctionGenerated";
            Undo.RegisterCreatedObjectUndo(staged.Root, UndoName);
            foreach (Mesh mesh in staged.Meshes)
                if (mesh != null)
                    Undo.RegisterCreatedObjectUndo(mesh, UndoName);
            if (oldRoot != null)
                Undo.DestroyObjectImmediate(oldRoot.gameObject);
            foreach (Mesh mesh in oldMeshes)
                if (mesh != null)
                    Undo.DestroyObjectImmediate(mesh);

            junction.CommitStagedHierarchy(staged.Root, staged.Meshes);
        }

        private static void ApplyPlannedState(IEnumerable<SectionPlan> plans)
        {
            foreach (SectionPlan plan in plans)
            {
                RoadSection section = plan.Section;
                section.laneCount = plan.Profile.LaneCount;
                section.laneWidth = plan.Profile.LaneWidth;
                section.leftSidewalkWidth = plan.Profile.LeftSidewalkWidth;
                section.rightSidewalkWidth = plan.Profile.RightSidewalkWidth;
                section.transform.position = plan.Position;
                section.length = plan.Length;
            }
        }

        private static void RestorePlannedState(IEnumerable<SectionPlan> plans)
        {
            foreach (SectionPlan plan in plans)
            {
                RoadSection section = plan.Section;
                // The plan's position and length have been overwritten with targets; snapshots are
                // stored separately in the component so restoration never depends on the plan.
                section.transform.position = plan.OriginalPosition;
                section.transform.rotation = plan.OriginalRotation;
                section.length = plan.OriginalLength;
                section.laneCount = plan.OriginalLaneCount;
                section.laneWidth = plan.OriginalLaneWidth;
                section.leftSidewalkWidth = plan.OriginalLeftSidewalkWidth;
                section.rightSidewalkWidth = plan.OriginalRightSidewalkWidth;
            }
        }

        private static bool TryValidateProfile(RoadJunctionRoadProfile profile, string sectionName,
            out string reason)
        {
            reason = null;
            if (profile.LaneCount < 1 || profile.LaneCount > 12)
            {
                reason = "La calle " + sectionName + " debe tener entre 1 y 12 carriles.";
                return false;
            }
            if (!IsFinite(profile.LaneWidth) || profile.LaneWidth < 2f)
            {
                reason = "El ancho de carril de " + sectionName + " debe ser finito y de al menos 2 m.";
                return false;
            }
            if (!IsFinite(profile.LeftSidewalkWidth) || profile.LeftSidewalkWidth < 0f ||
                !IsFinite(profile.RightSidewalkWidth) || profile.RightSidewalkWidth < 0f)
            {
                reason = "Las veredas de " + sectionName + " deben tener anchos finitos y no negativos.";
                return false;
            }
            return true;
        }

        private static bool TryValidateStableIds(UnityEngine.SceneManagement.Scene scene,
            RoadSection[] sceneSections,
            RoadJunction[] sceneJunctions, RoadStructureSpan[] sceneStructures,
            HashSet<RoadSection> componentSections, HashSet<RoadJunction> componentJunctions,
            out string reason)
        {
            reason = null;
            RoadNetwork[] networks = UnityEngine.Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(network => network != null && network.gameObject.scene == scene)
                .ToArray();
            bool syncWillRun = networks.Length == 1;
            var sceneIds = new HashSet<string>(StringComparer.Ordinal);
            IEnumerable<RoadSection> sectionsToValidate = syncWillRun
                ? (IEnumerable<RoadSection>)sceneSections : componentSections;
            IEnumerable<RoadJunction> junctionsToValidate = syncWillRun
                ? (IEnumerable<RoadJunction>)sceneJunctions : componentJunctions;

            foreach (RoadSection section in sectionsToValidate)
            {
                string id = ReadStableId(section);
                if (string.IsNullOrWhiteSpace(id) || !sceneIds.Add(id))
                {
                    reason = "La calle " + section.name + " tiene un ID estable vacío o duplicado; se rechaza para preservar la identidad del grafo.";
                    return false;
                }
            }
            foreach (RoadJunction junction in junctionsToValidate)
            {
                string id = ReadStableId(junction);
                if (string.IsNullOrWhiteSpace(id) || !sceneIds.Add(id))
                {
                    reason = "El cruce " + junction.name + " tiene un ID estable vacío o duplicado; se rechaza para preservar la identidad del grafo.";
                    return false;
                }
                SerializedProperty accesses = new SerializedObject(junction).FindProperty("accesses");
                var accessIds = new HashSet<string>(StringComparer.Ordinal);
                if (accesses == null || !accesses.isArray)
                    continue;
                for (int i = 0; i < accesses.arraySize; i++)
                {
                    string accessId = accesses.GetArrayElementAtIndex(i).FindPropertyRelative("stableId").stringValue;
                    if (string.IsNullOrWhiteSpace(accessId) || !accessIds.Add(accessId))
                    {
                        reason = "El cruce " + junction.name + " tiene un ID de salida vacío o duplicado.";
                        return false;
                    }
                }
            }
            if (syncWillRun)
            {
                foreach (RoadStructureSpan structure in sceneStructures)
                {
                    string id = ReadStableId(structure);
                    if (string.IsNullOrWhiteSpace(id) || !sceneIds.Add(id))
                    {
                        reason = "La estructura " + structure.name + " tiene un ID estable vacío o duplicado.";
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Synchronization imports the scene model and drops graph entries with no source object.
        /// Reject those entries before staging; missing derived entries are safe to add.
        /// </summary>
        private static bool TryValidateNetworkHasNoOrphans(RoadNetwork network,
            RoadSection[] sceneSections, RoadJunction[] sceneJunctions,
            RoadStructureSpan[] sceneStructures, out string reason)
        {
            reason = null;
            var sectionsById = new Dictionary<string, RoadSection>(StringComparer.Ordinal);
            foreach (RoadSection section in sceneSections)
                sectionsById.Add(ReadStableId(section), section);
            var junctionsById = new Dictionary<string, RoadJunction>(StringComparer.Ordinal);
            foreach (RoadJunction junction in sceneJunctions)
                junctionsById.Add(ReadStableId(junction), junction);
            var existingConnectedPortIds = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (RoadNode node in network.Nodes ?? Array.Empty<RoadNode>())
            {
                if (node == null)
                {
                    reason = "El RoadNetwork contiene un nodo vacío que la sincronización eliminaría.";
                    return false;
                }

                HashSet<string> expectedPortIds;
                if (sectionsById.TryGetValue(node.Id, out RoadSection section))
                {
                    if (node.Kind != RoadNodeKind.Section || node.Section != section || node.Junction != null)
                    {
                        reason = "El nodo " + node.Id + " no representa la calle que le corresponde; sincronizar lo reemplazaría.";
                        return false;
                    }
                    expectedPortIds = new HashSet<string>(StringComparer.Ordinal)
                    {
                        section.StartConnector.Id,
                        section.EndConnector.Id
                    };
                }
                else if (junctionsById.TryGetValue(node.Id, out RoadJunction junction))
                {
                    if (node.Kind != RoadNodeKind.Junction || node.Junction != junction || node.Section != null)
                    {
                        reason = "El nodo " + node.Id + " no representa el cruce que le corresponde; sincronizar lo reemplazaría.";
                        return false;
                    }
                    expectedPortIds = new HashSet<string>(StringComparer.Ordinal);
                    foreach (RoadJunctionAccess access in junction.accesses ?? new List<RoadJunctionAccess>())
                    {
                        if (access != null)
                            expectedPortIds.Add(junction.StableId + ":" + access.StableId);
                    }
                }
                else
                {
                    reason = "El nodo " + node.Id + " no corresponde a una calle o cruce de la escena; sincronizar lo eliminaría.";
                    return false;
                }

                foreach (RoadNodePort port in node.Ports ?? Array.Empty<RoadNodePort>())
                {
                    if (port == null || string.IsNullOrWhiteSpace(port.Id) || !expectedPortIds.Contains(port.Id))
                    {
                        reason = "El nodo " + node.Id + " contiene un puerto que la escena no representa; sincronizarlo lo eliminaría.";
                        return false;
                    }
                    if (sectionsById.TryGetValue(node.Id, out section))
                    {
                        RoadConnectorEnd expectedEnd = port.Id == section.StartConnector.Id
                            ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                        if (port.IsJunctionPort || port.Section != section || port.SectionEnd != expectedEnd ||
                            port.Junction != null)
                        {
                            reason = "El puerto " + port.Id + " no conserva su calle y extremo; sincronizarlo lo reescribiría.";
                            return false;
                        }
                    }
                    else if (junctionsById.TryGetValue(node.Id, out RoadJunction portJunction))
                    {
                        RoadJunctionAccess expectedAccess = portJunction.accesses.FirstOrDefault(access =>
                            access != null && port.Id == portJunction.StableId + ":" + access.StableId);
                        if (!port.IsJunctionPort || port.Junction != portJunction || expectedAccess == null ||
                            port.Access != expectedAccess || port.Section != expectedAccess.section)
                        {
                            reason = "El puerto " + port.Id + " no conserva su salida; sincronizarlo lo reescribiría.";
                            return false;
                        }
                    }
                    if (existingConnectedPortIds.ContainsKey(port.Id))
                    {
                        reason = "El RoadNetwork contiene IDs de puerto duplicados.";
                        return false;
                    }
                    existingConnectedPortIds.Add(port.Id, port.ConnectedPortId);
                }
            }

            var expectedConnections = new Dictionary<string, NetworkConnectionIdentity>(StringComparer.Ordinal);
            foreach (RoadSection next in sceneSections)
            {
                RoadSection previous = next.ConnectedFrom;
                if (previous == null)
                    continue;
                string fromPortId = previous.EndConnector.Id;
                string toPortId = next.StartConnector.Id;
                string id = fromPortId + "->" + toPortId;
                if (!TryRegisterExpectedConnection(expectedConnections, id, previous.StableId,
                        fromPortId, next.StableId, toPortId, out reason))
                    return false;
            }
            foreach (RoadJunction junction in sceneJunctions)
            {
                foreach (RoadJunctionAccess access in junction.accesses ?? new List<RoadJunctionAccess>())
                {
                    if (access == null || access.section == null)
                        continue;
                    string fromPortId = access.section.GetConnector(access.end).Id;
                    string toPortId = junction.StableId + ":" + access.StableId;
                    string id = fromPortId + "<->" + toPortId;
                    if (!TryRegisterExpectedConnection(expectedConnections, id, access.section.StableId,
                            fromPortId, junction.StableId, toPortId, out reason))
                        return false;
                }
            }

            var expectedConnectedPortIds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, NetworkConnectionIdentity> pair in expectedConnections)
            {
                expectedConnectedPortIds[pair.Value.FromPortId] = pair.Value.ToPortId;
                expectedConnectedPortIds[pair.Value.ToPortId] = pair.Value.FromPortId;
            }
            foreach (KeyValuePair<string, string> pair in existingConnectedPortIds)
            {
                if (string.IsNullOrEmpty(pair.Value))
                    continue; // A missing legacy-derived link can be added during synchronization.
                if (!expectedConnectedPortIds.TryGetValue(pair.Key, out string expectedConnectedId) ||
                    pair.Value != expectedConnectedId)
                {
                    reason = "El puerto " + pair.Key + " tiene una conexión que la escena no representa; sincronizarla la reescribiría.";
                    return false;
                }
            }

            foreach (RoadNetwork.Connection connection in network.Connections ?? Array.Empty<RoadNetwork.Connection>())
            {
                if (connection == null || !expectedConnections.TryGetValue(connection.Id, out NetworkConnectionIdentity expected))
                {
                    reason = "El RoadNetwork contiene una conexión que no corresponde a la escena; sincronizarla eliminaría.";
                    return false;
                }
                if (connection.FromNodeId != expected.FromNodeId || connection.FromPortId != expected.FromPortId ||
                    connection.ToNodeId != expected.ToNodeId || connection.ToPortId != expected.ToPortId)
                {
                    reason = "La conexión " + connection.Id + " no coincide con sus extremos de escena; se rechaza para preservar el grafo.";
                    return false;
                }
            }

            var sceneStructureSet = new HashSet<RoadStructureSpan>(sceneStructures);
            var seenStructureIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadStructureSpan structure in network.Structures ?? Array.Empty<RoadStructureSpan>())
            {
                if (structure == null || !sceneStructureSet.Contains(structure) ||
                    !seenStructureIds.Add(ReadStableId(structure)))
                {
                    reason = "El RoadNetwork contiene una estructura vacía, duplicada o fuera de la escena que sincronizar eliminaría.";
                    return false;
                }
            }
            return true;
        }

        private static bool TryRegisterExpectedConnection(
            Dictionary<string, NetworkConnectionIdentity> expectedConnections, string id,
            string fromNodeId, string fromPortId, string toNodeId, string toPortId, out string reason)
        {
            if (expectedConnections.ContainsKey(id))
            {
                reason = "La escena deriva conexiones duplicadas para el puerto " + fromPortId + ".";
                return false;
            }
            expectedConnections.Add(id, new NetworkConnectionIdentity
            {
                FromNodeId = fromNodeId,
                FromPortId = fromPortId,
                ToNodeId = toNodeId,
                ToPortId = toPortId
            });
            reason = null;
            return true;
        }

        private static NetworkIdentitySnapshot CaptureNetworkIdentity(RoadNetwork network)
        {
            return new NetworkIdentitySnapshot
            {
                NodeIds = new HashSet<string>((network.Nodes ?? Array.Empty<RoadNode>())
                    .Where(node => node != null).Select(node => node.Id), StringComparer.Ordinal),
                ConnectionIds = new HashSet<string>((network.Connections ?? Array.Empty<RoadNetwork.Connection>())
                    .Where(connection => connection != null).Select(connection => connection.Id), StringComparer.Ordinal),
                StructureIds = new HashSet<string>((network.Structures ?? Array.Empty<RoadStructureSpan>())
                    .Where(structure => structure != null).Select(ReadStableId), StringComparer.Ordinal)
            };
        }

        private static bool TryValidateNetworkSnapshotPreserved(RoadNetwork network,
            NetworkIdentitySnapshot snapshot, out string reason)
        {
            reason = null;
            if (snapshot == null)
                return true;
            var current = CaptureNetworkIdentity(network);
            if (snapshot.NodeIds.Except(current.NodeIds).Any())
            {
                reason = "La sincronización habría eliminado un ID de nodo existente; se revierte toda la operación.";
                return false;
            }
            if (snapshot.ConnectionIds.Except(current.ConnectionIds).Any())
            {
                reason = "La sincronización habría eliminado un ID de conexión existente; se revierte toda la operación.";
                return false;
            }
            if (snapshot.StructureIds.Except(current.StructureIds).Any())
            {
                reason = "La sincronización habría eliminado un ID de estructura existente; se revierte toda la operación.";
                return false;
            }
            return true;
        }

        private static bool TryValidateNetworkIdentity(RoadNetwork network, out string reason)
        {
            reason = null;
            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadNode node in network.Nodes ?? Array.Empty<RoadNode>())
            {
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || !nodeIds.Add(node.Id))
                {
                    reason = "El RoadNetwork contiene nodos con IDs vacíos o duplicados.";
                    return false;
                }
            }
            var connectionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadNetwork.Connection connection in network.Connections ?? Array.Empty<RoadNetwork.Connection>())
            {
                if (connection == null || string.IsNullOrWhiteSpace(connection.Id) || !connectionIds.Add(connection.Id))
                {
                    reason = "El RoadNetwork contiene conexiones con IDs vacíos o duplicados.";
                    return false;
                }
            }
            return true;
        }

        private static string ReadStableId(UnityEngine.Object target)
        {
            return target == null ? string.Empty :
                new SerializedObject(target).FindProperty("stableId")?.stringValue ?? string.Empty;
        }

        private static bool HasUnitWorldScale(Transform target)
        {
            Vector3 scale = target.lossyScale;
            return Mathf.Abs(scale.x - 1f) <= 0.001f &&
                   Mathf.Abs(scale.y - 1f) <= 0.001f &&
                   Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void DestroyStaged(IEnumerable<StagedJunction> stagedJunctions)
        {
            foreach (StagedJunction staged in stagedJunctions)
            {
                if (staged == null || staged.Junction == null)
                    continue;
                staged.Junction.DestroyStagedHierarchy(staged.Root, staged.Meshes);
            }
        }
    }
}
