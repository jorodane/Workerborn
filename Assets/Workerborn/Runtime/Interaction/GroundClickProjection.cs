using UnityEngine;

namespace Workerborn
{
    internal static class GroundClickProjection
    {
        // Rectangular maps have a walkable top, not four walkable box walls.
        // In the clouds the visual cloud bank is wider than its NavMesh, and
        // the editor deliberately renders no floor at all. Let such a click
        // lead to the boundary *in the clicked direction*, never to a random
        // nearest side or an unreachable point outside that area.
        internal static bool TryFlatPoint(Ray ray, Bounds floor, Vector3 standing, bool clampToEdge,
            float maxDistance, out Vector3 point, out float distance)
        {
            point = default;
            distance = 0f;
            if (ray.direction.y >= -1e-5f)
                return false;
            distance = (floor.max.y - ray.origin.y) / ray.direction.y;
            if (!float.IsFinite(distance) || distance < 0f || distance > maxDistance)
                return false;
            point = ray.GetPoint(distance);
            point.y = floor.max.y;
            Vector3 low = floor.min, high = floor.max;
            if (point.x >= low.x && point.x <= high.x && point.z >= low.z && point.z <= high.z)
                return true;
            if (!clampToEdge)
                return false;

            var start = new Vector3(Mathf.Clamp(standing.x, low.x, high.x), high.y, Mathf.Clamp(standing.z, low.z, high.z));
            Vector3 offset = point - start;
            float fraction = 1f;
            if (point.x < low.x)
                fraction = Mathf.Min(fraction, (low.x - start.x) / offset.x);
            else if (point.x > high.x)
                fraction = Mathf.Min(fraction, (high.x - start.x) / offset.x);
            if (point.z < low.z)
                fraction = Mathf.Min(fraction, (low.z - start.z) / offset.z);
            else if (point.z > high.z)
                fraction = Mathf.Min(fraction, (high.z - start.z) / offset.z);
            point = start + offset * Mathf.Clamp01(fraction);
            point.x = Mathf.Clamp(point.x, low.x, high.x);
            point.z = Mathf.Clamp(point.z, low.z, high.z);
            return true;
        }
    }
}
