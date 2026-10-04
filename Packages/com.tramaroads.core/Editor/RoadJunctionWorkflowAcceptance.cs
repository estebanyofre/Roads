using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Exercises profile editing on the actual two-consumer demo, with their real materials.</summary>
    public static class RoadJunctionWorkflowAcceptance
    {
        public static void ValidateAndWrite(string pipeline, string folder)
        {
            RoadJunction tee = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Single(junction => junction.shape == RoadJunctionShape.Tee);
            RoadSection shared = tee.accesses.Single(access => access.direction == RoadJunctionDirection.East).section;
            RoadNetwork network = Object.FindAnyObjectByType<RoadNetwork>();
            RoadSection[] sections = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            RoadJunction[] junctions = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include);
            var positions = sections.ToDictionary(section => section, section => section.transform.position);
            var lengths = sections.ToDictionary(section => section, section => section.length);
            var asphaltMaterials = sections.ToDictionary(section => section, section => section.asphaltMaterial);
            string[] sectionIds = sections.Select(section => section.StableId).ToArray();
            string[] connectionIds = network.Connections.Select(connection => connection.Id).ToArray();
            Require(shared.laneCount == 2, "The shared T/X fixture must initially have two lanes.");

            var profiles = new Dictionary<RoadSection, RoadJunctionRoadProfile> {
                [shared] = new RoadJunctionRoadProfile(4, shared.laneWidth, shared.leftSidewalkWidth, shared.rightSidewalkWidth)
            };
            Require(RoadJunctionEditingUtility.TryApplyProfilesAndRealign(tee, profiles, out string reason), reason);
            ValidateChangedState(shared, junctions, network);
            RoadGeometryAcceptance.ValidateAndWrite(pipeline + "-profile", folder);
            Require(sections.All(section => section.asphaltMaterial == asphaltMaterials[section]), "Profile application changed an asphalt material.");
            Require(sections.Select(section => section.StableId).SequenceEqual(sectionIds), "Section identities changed.");
            Require(network.Connections.Select(connection => connection.Id).SequenceEqual(connectionIds), "Connection identities changed.");

            Undo.PerformUndo();
            ValidateRestoredState(shared, junctions, network, positions, lengths);
            RoadGeometryAcceptance.ValidateAndWrite(pipeline + "-profile-undo", folder);
            Undo.PerformRedo();
            ValidateChangedState(shared, junctions, network);
            RoadGeometryAcceptance.ValidateAndWrite(pipeline + "-profile-redo", folder);
            Undo.PerformUndo();
            ValidateRestoredState(shared, junctions, network, positions, lengths);
            Require(network.Connections.Select(connection => connection.Id).SequenceEqual(connectionIds), "Undo changed connection identities.");
            File.WriteAllText(Path.Combine(folder, "junction-profile-workflow-" + pipeline + ".md"),
                "# Edición de perfiles — " + pipeline.ToUpperInvariant() + "\n\nPASS: la calle compartida T/X cambia de 2 a 4 carriles. " +
                "Ambos cruces se realinean y reconstruyen, conservando materiales e IDs. Colisiones verificadas durante el perfil ampliado, tras Undo y tras Redo. " +
                "Una operación Undo restaura perfiles, posiciones y longitudes de todas las calles; Redo reaplica el ajuste y Undo restaura el barrio para la captura. " +
                "Sin materiales ni shaders de error. La ventana del inspector no se captura automáticamente.\n");
        }

        private static void ValidateChangedState(RoadSection shared, RoadJunction[] junctions, RoadNetwork network)
        {
            Require(shared.laneCount == 4, "Profile edit/Redo did not widen the shared road.");
            foreach (RoadJunction junction in junctions)
                Require(junction.TryBuildGeometry(out _, out string reason), junction.name + ": " + reason);
            Require(network.TryValidateTopology(out string error), error);
            Require(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).All(renderer =>
                renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null &&
                renderer.sharedMaterial.shader.name != "Hidden/InternalErrorShader"), "Profile editing produced an error material.");
        }

        private static void ValidateRestoredState(RoadSection shared, RoadJunction[] junctions, RoadNetwork network,
            Dictionary<RoadSection, Vector3> positions, Dictionary<RoadSection, float> lengths)
        {
            Require(shared.laneCount == 2, "Profile Undo did not restore the shared road.");
            foreach (RoadSection section in positions.Keys)
            {
                Require(Vector3.Distance(section.transform.position, positions[section]) <= 0.001f, "Undo moved " + section.name);
                Require(Mathf.Abs(section.length - lengths[section]) <= 0.001f, "Undo changed length of " + section.name);
                Require(section.GetGeneratedMeshesSnapshot().Length > 0, "Undo removed road meshes.");
            }
            foreach (RoadJunction junction in junctions)
                Require(junction.TryBuildGeometry(out _, out string reason), junction.name + ": " + reason);
            Require(network.TryValidateTopology(out string error), error);
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }
    }
}
