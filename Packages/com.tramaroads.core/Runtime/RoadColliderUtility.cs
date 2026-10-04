using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Builds static, non-convex collision from RoadSection's generated surface meshes.
    /// Markings, signs and other visual details are intentionally excluded.
    /// </summary>
    public static class RoadColliderUtility
    {
        private const string GeneratedRootName = "__TramaGenerated";

        private enum SurfaceKind
        {
            None,
            Road,
            Sidewalk,
            Curb
        }

        /// <summary>
        /// Reconciles colliders owned by this utility with the current generated road meshes.
        /// Existing unowned MeshColliders are preserved and reported instead of duplicated.
        /// </summary>
        public static bool TryRebuild(RoadColliderSettings settings, out int generatedCount, out string message)
        {
            generatedCount = 0;
            message = null;
            if (settings == null)
            {
                message = "RoadColliderSettings is required.";
                return false;
            }

            RoadSection section = settings.GetComponent<RoadSection>();
            if (section == null)
            {
                message = "Add RoadColliderSettings beside a RoadSection component.";
                return false;
            }

            Transform generatedRoot = FindGeneratedRoot(section.transform);
            if (generatedRoot == null)
            {
                message = "No generated road mesh hierarchy was found. Rebuild the RoadSection first.";
                return false;
            }

            MeshFilter[] filters = generatedRoot.GetComponentsInChildren<MeshFilter>(true);
            var retainedTargets = new HashSet<GameObject>();
            int supportedSurfaceCount = 0;
            int skippedCount = 0;
            foreach (MeshFilter filter in filters)
            {
                if (filter == null)
                    continue;

                SurfaceKind kind = GetSurfaceKind(filter.gameObject.name);
                if (kind == SurfaceKind.None)
                    continue;

                supportedSurfaceCount++;
                if (!IsEnabled(settings, kind))
                    continue;
                if (filter.sharedMesh == null)
                {
                    skippedCount++;
                    continue;
                }

                if (!TryEnsureCollider(filter, settings, out string colliderWarning))
                {
                    skippedCount++;
                    if (!string.IsNullOrEmpty(colliderWarning))
                        Debug.LogWarning("Trama Roads: " + colliderWarning, filter);
                    continue;
                }

                retainedTargets.Add(filter.gameObject);
                generatedCount++;
            }

            // Remove colliders from surfaces disabled in settings and from stale/renamed meshes.
            RoadGeneratedColliderTag[] existingTags = generatedRoot.GetComponentsInChildren<RoadGeneratedColliderTag>(true);
            foreach (RoadGeneratedColliderTag tag in existingTags)
            {
                if (tag != null && !retainedTargets.Contains(tag.gameObject))
                    RemoveOwnedCollider(tag);
            }

            if (supportedSurfaceCount == 0)
            {
                message = "The generated hierarchy contains no supported road, sidewalk or curb meshes.";
                return false;
            }

            if (skippedCount > 0)
                message = skippedCount + " supported surface(s) were skipped because their mesh was missing or they already had an unowned MeshCollider.";
            return true;
        }

        /// <summary>Removes only MeshColliders tagged as owned by this utility.</summary>
        public static int Clear(RoadColliderSettings settings)
        {
            if (settings == null)
                return 0;

            RoadSection section = settings.GetComponent<RoadSection>();
            if (section == null)
                return 0;

            Transform generatedRoot = FindGeneratedRoot(section.transform);
            if (generatedRoot == null)
                return 0;

            int removedCount = 0;
            RoadGeneratedColliderTag[] tags = generatedRoot.GetComponentsInChildren<RoadGeneratedColliderTag>(true);
            foreach (RoadGeneratedColliderTag tag in tags)
            {
                if (tag == null)
                    continue;
                if (!tag.PendingRemoval && tag.GeneratedCollider != null)
                    removedCount++;
                RemoveOwnedCollider(tag);
            }
            return removedCount;
        }

        private static bool TryEnsureCollider(MeshFilter filter, RoadColliderSettings settings, out string warning)
        {
            warning = null;
            RoadGeneratedColliderTag[] tags = filter.GetComponents<RoadGeneratedColliderTag>();
            RoadGeneratedColliderTag owner = null;
            foreach (RoadGeneratedColliderTag tag in tags)
            {
                if (tag != null && !tag.PendingRemoval && tag.GeneratedCollider != null)
                {
                    owner = tag;
                    break;
                }
            }

            if (owner == null)
            {
                foreach (RoadGeneratedColliderTag tag in tags)
                {
                    if (tag != null && !tag.PendingRemoval)
                    {
                        owner = tag;
                        break;
                    }
                }
            }

            if (owner == null)
            {
                if (HasUnownedCollider(filter, tags))
                {
                    warning = "Mesh '" + filter.name + "' already has an unowned MeshCollider; it was preserved.";
                    return false;
                }

                MeshCollider created = filter.gameObject.AddComponent<MeshCollider>();
                owner = filter.gameObject.AddComponent<RoadGeneratedColliderTag>();
                owner.hideFlags = HideFlags.HideInInspector;
                owner.GeneratedCollider = created;
            }

            MeshCollider collider = owner.GeneratedCollider;
            if (collider == null)
            {
                if (HasUnownedCollider(filter, tags))
                {
                    warning = "Mesh '" + filter.name + "' has an unowned MeshCollider; it was preserved.";
                    return false;
                }

                collider = filter.gameObject.AddComponent<MeshCollider>();
                owner.GeneratedCollider = collider;
                owner.hideFlags = HideFlags.HideInInspector;
            }

            // Collapse duplicate utility markers without touching unrelated colliders.
            foreach (RoadGeneratedColliderTag duplicate in tags)
            {
                if (duplicate != null && duplicate != owner && !duplicate.PendingRemoval)
                    RemoveOwnedCollider(duplicate, collider);
            }

            collider.enabled = true;
            collider.convex = false;
            collider.isTrigger = false;
            collider.sharedMaterial = settings.physicsMaterial;
            collider.cookingOptions = settings.cookingOptions;
            if (collider.sharedMesh != filter.sharedMesh)
            {
                collider.sharedMesh = null;
                collider.sharedMesh = filter.sharedMesh;
            }
            return true;
        }

        private static bool HasUnownedCollider(MeshFilter filter, RoadGeneratedColliderTag[] tags)
        {
            MeshCollider[] colliders = filter.GetComponents<MeshCollider>();
            foreach (MeshCollider collider in colliders)
            {
                bool owned = false;
                foreach (RoadGeneratedColliderTag tag in tags)
                {
                    if (tag != null && tag.GeneratedCollider == collider)
                    {
                        owned = true;
                        break;
                    }
                }
                if (!owned)
                    return true;
            }
            return false;
        }

        private static SurfaceKind GetSurfaceKind(string objectName)
        {
            switch (objectName)
            {
                case "Asphalt":
                    return SurfaceKind.Road;
                case "Left sidewalk":
                case "Right sidewalk":
                    return SurfaceKind.Sidewalk;
                case "Left curb":
                case "Right curb":
                    return SurfaceKind.Curb;
                default:
                    return SurfaceKind.None;
            }
        }

        private static bool IsEnabled(RoadColliderSettings settings, SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Road: return settings.includeRoadSurface;
                case SurfaceKind.Sidewalk: return settings.includeSidewalks;
                case SurfaceKind.Curb: return settings.includeCurbs;
                default: return false;
            }
        }

        private static Transform FindGeneratedRoot(Transform sectionTransform)
        {
            Transform result = null;
            for (int i = 0; i < sectionTransform.childCount; i++)
            {
                Transform child = sectionTransform.GetChild(i);
                if (child.name == GeneratedRootName)
                    result = child;
            }
            return result;
        }

        private static void RemoveOwnedCollider(RoadGeneratedColliderTag tag, MeshCollider preserve = null)
        {
            if (tag == null || tag.PendingRemoval)
                return;

            MeshCollider collider = tag.GeneratedCollider;
            if (Application.isPlaying)
            {
                if (collider != null && collider != preserve)
                {
                    collider.enabled = false;
                    collider.sharedMesh = null;
                    Object.Destroy(collider);
                }
                tag.MarkPendingRemoval();
                Object.Destroy(tag);
                return;
            }

            if (collider != null && collider != preserve)
                Object.DestroyImmediate(collider);
            tag.GeneratedCollider = null;
            Object.DestroyImmediate(tag);
        }
    }
}
