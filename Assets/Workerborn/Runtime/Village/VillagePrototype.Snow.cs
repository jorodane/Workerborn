#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private SnowFootprints snowFootprints;
        internal bool HasSnowCover => State?.Rules.Calendar.DateAt(State.Day).Season == VillageSeason.Samhain &&
            GroundTerrain != null;

        internal bool TryTerrainFooting(Vector3 point, out float height)
        {
            height = 0f;
            if (!IsOutdoorGround(point.x, point.z))
                return false;
            var terrain = GroundTerrain;
            height = terrain.SampleHeight(point) + terrain.transform.position.y;
            return true;
        }

        internal void LeaveSnowFootprint(Vector3 center, Vector3 forward, float scale)
        {
            if (snowFootprints == null)
            {
                var shader = Resources.Load<Shader>("VillageSnowFootprint");
                if (shader == null || !shader.isSupported)
                    return;
                var root = new GameObject("Snow footprints");
                root.transform.SetParent(transform, false);
                snowFootprints = root.AddComponent<SnowFootprints>();
                snowFootprints.Bind(this, shader);
            }
            snowFootprints.Add(center, forward, scale);
        }
    }
}
#endif
