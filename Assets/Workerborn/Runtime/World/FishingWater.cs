using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed class FishingWater : HarvestableCrop
    {
        [SerializeField, Tooltip("Matches the visible water. Use a MeshCollider for an irregular shoreline.")]
        private Collider surface;

        internal void BindShore(CropDefinition fishing, Collider water)
        {
            surface = water;
            AssignPersistentId(Settlement.FishingId);
            Initialize(fishing, null, null);
        }

        protected override float DefaultDistance => 7f;
        public override bool CanInteract => surface != null && surface.enabled && base.CanInteract;
        internal override InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Fish;

        public void CastFromPointer(HarvestWorker worker, Ray pointerRay)
        {
            if (TryGetCastPoint(pointerRay, out var point) && BeginInteraction(worker))
                worker.CommandFish(this, point);
        }

        internal override void RequestInteraction(HarvestWorker worker, Ray pointerRay) => CastFromPointer(worker, pointerRay);

        protected override void Interact(HarvestWorker worker)
        {
            var camera = worker.Village?.WorldCamera;
            if (WorkerbornInput.TryGetPointerPosition(out var cursor) && WorkerbornInput.IsInView(camera, cursor) &&
                TryGetCastPoint(camera.ScreenPointToRay(cursor), out var point))
                worker.CommandFish(this, point);
        }

        internal override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions, Ray pointerRay)
        {
            if (TryGetCastPoint(pointerRay, out var point))
                actions.Add(new WorldContextAction(InteractionVerb, () =>
                {
                    if (BeginInteraction(village.Worker))
                        village.Worker.CommandFish(this, point);
                }, blockedReason: () => village.HarvestObstacle(this)));
        }

        private bool TryGetCastPoint(Ray ray, out Vector3 point)
        {
            point = default;
            if (surface == null || !surface.Raycast(ray, out var hit, Mathf.Infinity))
                return false;
            point = hit.point;
            return true;
        }

        internal bool TryLuckyCastPoint(Vector3 near, out Vector3 point)
        {
            point = default;
            if (surface == null || !surface.enabled)
                return false;
            // Use the authored water collider, never assume that a bounding
            // box corner lies on the actual shore.
            Bounds bounds = surface.bounds;
            float best = float.PositiveInfinity;
            const int samples = 6;
            for (int z = 0; z <= samples; z++)
                for (int x = 0; x <= samples; x++)
                {
                    var probe = new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, x / (float)samples),
                        bounds.max.y + .1f, Mathf.Lerp(bounds.min.z, bounds.max.z, z / (float)samples));
                    if (!surface.Raycast(new Ray(probe, Vector3.down), out var hit, bounds.size.y + .2f))
                        continue;
                    float distance = (hit.point - near).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        point = hit.point;
                    }
                }
            return float.IsFinite(best);
        }

        internal bool CoversGround(Vector3 point) => TrySurfaceHeight(point, out _);

        internal bool TrySurfaceHeight(Vector3 point, out float height)
        {
            height = 0f;
            if (surface == null || !surface.enabled) return false;
            Bounds bounds = surface.bounds;
            float aboveWater = bounds.max.y + .06f;
            if (point.y > aboveWater || point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z || point.z > bounds.max.z)
                return false;
            var ray = new Ray(new Vector3(point.x, aboveWater, point.z), Vector3.down);
            if (!surface.Raycast(ray, out var hit, bounds.size.y + .12f)) return false;
            height = hit.point.y;
            return point.y <= height + .06f;
        }
    }
}
