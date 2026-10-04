using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Checks cooked colliders at the seams and curved returns in the shared demo.</summary>
    public static class RoadGeometryAcceptance
    {
        public static void ValidateAndWrite(string pipeline, string folder)
        {
            Physics.SyncTransforms();
            int probes = 0;
            RoadJunction[] junctions = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include);
            foreach (RoadJunction junction in junctions)
            {
                if (!junction.TryBuildGeometry(out RoadJunctionGeometryData data, out string error))
                    throw new InvalidOperationException(error);
                MeshCollider[] junctionColliders = junction.GetComponentsInChildren<MeshCollider>();
                for (int i = 0; i < junction.accesses.Count; i++)
                {
                    RoadJunctionAccess access = junction.accesses[i];
                    RoadConnector connector = access.section.GetConnector(access.end);
                    Vector2 axis = RoadJunctionGeometry.DirectionVector(access.direction);
                    Vector3 outward = new Vector3(axis.x, 0, axis.y);
                    Vector3 lateral = new Vector3(axis.y, 0, -axis.x);
                    Vector3 mouth = data.Accesses[i].MouthLocalPosition;
                    MeshCollider[] roadColliders = access.section.GetComponentsInChildren<MeshCollider>();
                    foreach (float side in new[] { -1f, 1f })
                    {
                        // Section left/right look along its heading, rather than out from the junction.
                        bool sectionLeft = (side < 0f) == (access.end == RoadConnectorEnd.Start);
                        float width = sectionLeft ? connector.LeftSidewalkWidth : connector.RightSidewalkWidth;
                        float halfRoad = connector.RoadWidth * 0.5f;
                        ProbeSeam(junction, junctionColliders, roadColliders, mouth, outward,
                            lateral * (side * (halfRoad - 0.05f)), 0f, "Asphalt", "Asphalt", ref probes);
                        if (width <= 0f) continue;
                        float curbWidth = Mathf.Min(0.16f, width);
                        ProbeSeam(junction, junctionColliders, roadColliders, mouth, outward,
                            lateral * (side * (halfRoad + curbWidth * 0.5f)), 0.12f,
                            "Curbs", sectionLeft ? "Left curb" : "Right curb", ref probes);
                        if (width > curbWidth + 0.01f)
                            ProbeSeam(junction, junctionColliders, roadColliders, mouth, outward,
                                lateral * (side * (halfRoad + (curbWidth + width) * 0.5f)), 0.12f,
                                "Sidewalks", sectionLeft ? "Left sidewalk" : "Right sidewalk", ref probes);
                    }
                }

                // Both demo junctions have N/E arms. Avoid exact tessellation vertices in these probes.
                RoadJunctionAccess north = junction.accesses.Single(a => a.direction == RoadJunctionDirection.North);
                RoadJunctionAccess east = junction.accesses.Single(a => a.direction == RoadJunctionDirection.East);
                double radius = data.EffectiveCornerRadius;
                double centreX = north.section.RoadWidth * 0.5 + radius;
                double centreZ = east.section.RoadWidth * 0.5 + radius;
                for (int sample = 0; sample < 12; sample++)
                {
                    double angle = (187.3 + sample * 6.7) * Math.PI / 180;
                    foreach (var band in new[] { (offset: -0.06, height: 0f, name: "Asphalt"),
                        (offset: 0.08, height: 0.12f, name: "Curbs"),
                        (offset: 0.45, height: 0.12f, name: "Sidewalks") })
                    {
                        double r = radius - band.offset;
                        Vector3 local = new Vector3((float)(centreX + Math.Cos(angle) * r), 0,
                            (float)(centreZ + Math.Sin(angle) * r));
                        Probe(junction.transform, junctionColliders, local, band.height, band.name);
                        probes++;
                    }
                }
            }
            File.WriteAllText(Path.Combine(folder, "geometry-colliders-" + pipeline + ".md"),
                "# Colisiones de cordones y cruces — " + pipeline.ToUpperInvariant() + "\n\nPASS: " +
                probes.ToString(CultureInfo.InvariantCulture) + " sondas sobre colliders cocinados.\n\n" +
                "Bocas de calzada, cordón y vereda a ambos lados de cada conexión; retorno curvo N/E de T y X. " +
                "Cada sonda encuentra una sola superficie semántica, altura dentro de 1 mm y normal ascendente. " +
                "No certifica navegación completa, accesibilidad ni ausencia de solapes en cada triángulo; " +
                "las pruebas geométricas y capturas se registran por separado.\n");
        }

        private static void ProbeSeam(RoadJunction junction, MeshCollider[] junctionColliders,
            MeshCollider[] roadColliders, Vector3 mouth, Vector3 outward, Vector3 offset,
            float height, string junctionName, string roadName, ref int probes)
        {
            Probe(junction.transform, junctionColliders, mouth - outward * 0.05f + offset, height, junctionName);
            Probe(junction.transform, roadColliders, mouth + outward * 0.05f + offset, height, roadName);
            probes += 2;
        }

        private static void Probe(Transform frame, MeshCollider[] colliders, Vector3 local,
            float height, string surfaceName)
        {
            Vector3 expected = frame.TransformPoint(local + Vector3.up * height);
            Vector3 normal = frame.up;
            var ray = new Ray(expected + normal * 2f, -normal);
            int hits = 0;
            string actualName = null;
            foreach (MeshCollider collider in colliders)
            {
                if (!collider.Raycast(ray, out RaycastHit hit, 3f)) continue;
                hits++;
                actualName = collider.name;
                if (Vector3.Distance(expected, hit.point) > 0.001f || Vector3.Dot(hit.normal, normal) < 0.99f)
                    throw new InvalidOperationException(frame.name + " invalid collider height/normal at " + local + " (" + collider.name + ").");
            }
            if (hits != 1 || actualName != surfaceName)
                throw new InvalidOperationException(frame.name + " expected one " + surfaceName + " collider at " + local +
                    ", got " + hits + " (" + actualName + ").");
        }
    }
}
