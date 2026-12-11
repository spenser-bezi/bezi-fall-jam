using System.Collections.Generic;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>
    /// Fills a definition's validator volumes from its prefab's colliders, so new hazards work with the safe-path
    /// check without hand-entering sizes. Rotating parts (windmill blades) become the full disc they sweep, and
    /// drifting obstacles copy their drift amplitude.
    /// </summary>
    public static class SpawnableVolumeTools
    {
        private const string MenuPath = "CONTEXT/SpawnableDefinition/Refresh Volumes From Prefab";
        private const string BladesPivotProperty = "bladesPivot";
        private const string LateralAmplitudeProperty = "lateralAmplitude";
        private const string VerticalAmplitudeProperty = "verticalAmplitude";

        [MenuItem(MenuPath)]
        private static void RefreshFromContext(MenuCommand command)
        {
            var definition = (SpawnableDefinition)command.context;
            Undo.RecordObject(definition, "Refresh Volumes From Prefab");
            if (Refresh(definition))
            {
                EditorUtility.SetDirty(definition);
            }
        }

        /// <summary>Recomputes volumes (and drift) from the prefab. Returns false when there is no prefab or collider.</summary>
        public static bool Refresh(SpawnableDefinition definition)
        {
            if (definition == null || definition.prefab == null)
            {
                return false;
            }
            GameObject root = definition.prefab;
            Matrix4x4 rootInverse = root.transform.worldToLocalMatrix;
            Transform bladesPivot = FindBladesPivot(root);
            var volumes = new List<Bounds>();
            var bladeCorners = new List<Vector3>();

            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                Matrix4x4 toRoot = rootInverse * collider.transform.localToWorldMatrix;
                List<Vector3> corners = GetCorners(collider);
                if (corners == null)
                {
                    continue;
                }
                bool isBlade = bladesPivot != null && collider.transform.IsChildOf(bladesPivot);
                for (int i = 0; i < corners.Count; i++)
                {
                    corners[i] = toRoot.MultiplyPoint3x4(corners[i]);
                }
                if (isBlade)
                {
                    bladeCorners.AddRange(corners);
                    continue;
                }
                volumes.Add(Encapsulate(corners));
            }

            if (bladeCorners.Count > 0)
            {
                Vector3 pivot = (rootInverse * bladesPivot.localToWorldMatrix).MultiplyPoint3x4(Vector3.zero);
                Vector3 axis = (rootInverse * bladesPivot.localToWorldMatrix).MultiplyVector(Vector3.forward).normalized;
                float radius = 0f;
                foreach (Vector3 corner in bladeCorners)
                {
                    Vector3 offset = corner - pivot;
                    radius = Mathf.Max(radius, Vector3.ProjectOnPlane(offset, axis).magnitude);
                }
                Bounds blades = Encapsulate(bladeCorners);
                blades.Encapsulate(new Bounds(pivot, new Vector3(radius * 2f, radius * 2f, blades.size.z)));
                volumes.Add(blades);
            }

            if (volumes.Count == 0)
            {
                return false;
            }
            definition.volumes = volumes;

            DriftingObstacle drifting = root.GetComponentInChildren<DriftingObstacle>(true);
            if (drifting != null)
            {
                var serialized = new SerializedObject(drifting);
                definition.driftExtents = new Vector2(
                    serialized.FindProperty(LateralAmplitudeProperty).floatValue,
                    serialized.FindProperty(VerticalAmplitudeProperty).floatValue);
            }
            return true;
        }

        private static Transform FindBladesPivot(GameObject root)
        {
            RotatingObstacle rotating = root.GetComponentInChildren<RotatingObstacle>(true);
            if (rotating == null)
            {
                return null;
            }
            SerializedProperty property = new SerializedObject(rotating).FindProperty(BladesPivotProperty);
            return property != null ? property.objectReferenceValue as Transform : null;
        }

        private static List<Vector3> GetCorners(Collider collider)
        {
            switch (collider)
            {
                case BoxCollider box:
                    return BoxCorners(box.center, box.size * 0.5f);
                case SphereCollider sphere:
                    return BoxCorners(sphere.center, Vector3.one * sphere.radius);
                case CapsuleCollider capsule:
                {
                    Vector3 extents = Vector3.one * capsule.radius;
                    extents[capsule.direction] = Mathf.Max(capsule.radius, capsule.height * 0.5f);
                    return BoxCorners(capsule.center, extents);
                }
                default:
                    return BoxCorners(collider.bounds.center, collider.bounds.extents);
            }
        }

        private static List<Vector3> BoxCorners(Vector3 center, Vector3 extents)
        {
            var corners = new List<Vector3>(8);
            for (int i = 0; i < 8; i++)
            {
                corners.Add(center + new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z));
            }
            return corners;
        }

        private static Bounds Encapsulate(List<Vector3> points)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            for (int i = 1; i < points.Count; i++)
            {
                bounds.Encapsulate(points[i]);
            }
            return bounds;
        }
    }
}
