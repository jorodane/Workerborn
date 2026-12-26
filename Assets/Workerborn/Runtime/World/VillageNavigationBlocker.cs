using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class VillageNavigationBlocker : MonoBehaviour
    {
        internal const int Layer = 8;
        [SerializeField] private bool carvesAtRuntime;
        internal bool CarvesAtRuntime => carvesAtRuntime;
        public BoxCollider Volume => GetComponent<BoxCollider>();

        // Older resident prefabs also have a camera collision box. Baking it
        // cuts a permanent hole at the actor's spawn, even after they leave.
        internal static IEnumerable<VillageNavigationBlocker> WorldObstacles(Transform root, bool includeInactive = true)
        {
            foreach (var marker in root.GetComponentsInChildren<VillageNavigationBlocker>(includeInactive))
                if (marker.GetComponentInParent<CharacterActor>(true) == null)
                    yield return marker;
        }

        internal void EnableCarving()
        {
            carvesAtRuntime = true;
            var volume = Volume;
            if (!TryGetComponent<NavMeshObstacle>(out var obstacle))
                obstacle = gameObject.AddComponent<NavMeshObstacle>();

            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = volume.center;
            obstacle.size = volume.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;
            obstacle.enabled = volume.enabled;
        }

        private void Reset() { gameObject.layer = Layer; GetComponent<BoxCollider>().isTrigger = false; }
    }
}
