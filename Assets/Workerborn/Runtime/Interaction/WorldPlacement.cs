using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // A placement owns only the cursor, rotation and preview. The caller resolves
    // sockets/ground, validates the footprint and commits the actual world action.
    internal readonly struct PlacementPose
    {
        internal readonly Vector3 Position;
        internal readonly float Yaw;
        internal readonly string Obstacle;
        internal readonly bool Socket;

        internal PlacementPose(Vector3 position, float yaw, string obstacle = null, bool socket = false)
        {
            Position = position;
            Yaw = yaw;
            Obstacle = obstacle;
            Socket = socket;
        }
    }

    public sealed partial class VillagePrototype
    {
        private WorldPlacement placement;
        private int placementInputFrame = -1;
        internal bool PlacementInput => placement != null || placementInputFrame == Time.frameCount;
        internal bool WorldToolInput => PlacementInput || IgnitionInput;
        internal bool CanMoveDuringTool => placement != null || ignition == IgnitionStep.Choose;

        internal void BeginPlacement(GameObject prefab, float scale,
            Func<Vector3, VillageFacility, float, PlacementPose> resolve, Func<PlacementPose, bool> confirm,
            Action cancel, Action<PlacementPose?> display)
        {
            CancelPlacement();
            placement = new WorldPlacement(GroundGuideRoot, prefab, scale, resolve, confirm, cancel, display);
        }

        internal bool CancelPlacement(bool notify = true)
        {
            if (placement == null) return false;
            var previous = placement;
            placement = null;
            placementInputFrame = Time.frameCount;
            previous.Close(notify);
            return true;
        }

        private void UpdatePlacement()
        {
            if (placement == null) return;
            if (cameraRig.RightClickThisFrame || IsWorldTransitioning || hud.IsDialogueOpen || worker.IsResting)
                CancelPlacement();
            else if (placement.Tick(targeting))
                CancelPlacement(false);
        }
    }

    internal sealed class WorldPlacement
    {
        private readonly Func<Vector3, VillageFacility, float, PlacementPose> resolve;
        private readonly Func<PlacementPose, bool> confirm;
        private readonly Action cancel;
        private readonly Action<PlacementPose?> display;
        private readonly Transform ghost;
        private readonly MeshRenderer[] parts;
        private readonly int opened = Time.frameCount;
        private PlacementRotation rotation;
        private bool? valid;

        internal WorldPlacement(Transform parent, GameObject prefab, float scale,
            Func<Vector3, VillageFacility, float, PlacementPose> resolve, Func<PlacementPose, bool> confirm,
            Action cancel, Action<PlacementPose?> display)
        {
            this.resolve = resolve;
            this.confirm = confirm;
            this.cancel = cancel;
            this.display = display;
            ghost = new GameObject("Placement preview").transform;
            ghost.SetParent(parent, false);
            ghost.localScale = Vector3.one * scale;
            ghost.gameObject.SetActive(false);
            if (prefab != null) CopyGeometry(prefab.transform, ghost, true);
            parts = ghost.GetComponentsInChildren<MeshRenderer>(true);
        }

        // Copy render data only. Instantiating the prefab would run Awake on
        // interactables and add physics, navigation obstacles and particles.
        private static void CopyGeometry(Transform source, Transform parent, bool root)
        {
            if (!root && (!source.gameObject.activeSelf || source.TryGetComponent<ParticleSystem>(out _))) return;
            var node = new GameObject(source.name).transform;
            node.SetParent(parent, false);
            node.localScale = source.localScale;
            if (!root) node.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            if (source.TryGetComponent<MeshFilter>(out var mesh) && source.TryGetComponent<MeshRenderer>(out var original) && original.enabled)
            {
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var renderer = node.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = original.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (Transform child in source) CopyGeometry(child, node, false);
        }

        internal bool Tick(PointerTargeting targeting)
        {
            const string left = "Gameplay/PlacementLeft", right = "Gameplay/PlacementRight";
            rotation.Update(Time.unscaledTimeAsDouble, WorkerbornInput.Pressed(left), WorkerbornInput.Pressed(right),
                WorkerbornInput.Held(left), WorkerbornInput.Held(right));
            if (!WorkerbornInput.TryGetPointerPosition(out var cursor) ||
                !targeting.TryPlacementPoint(cursor, out var point, out var socket))
            {
                ghost.gameObject.SetActive(false);
                display?.Invoke(null);
                return false;
            }
            var pose = resolve(point, socket, rotation.Yaw);
            ghost.gameObject.SetActive(!pose.Socket);
            ghost.SetPositionAndRotation(pose.Position, Quaternion.Euler(0, pose.Yaw, 0));
            bool allowed = pose.Obstacle == null;
            if (valid != allowed)
            {
                valid = allowed;
                var block = new MaterialPropertyBlock();
                Color color = allowed ? new Color(.55f, 1f, .8f) : new Color(1f, .18f, .12f);
                block.SetColor("_BaseColor", color);
                block.SetColor("_Color", color);
                foreach (var renderer in parts) renderer.SetPropertyBlock(block);
            }
            display?.Invoke(pose);
            return allowed && opened != Time.frameCount && WorkerbornInput.Pressed("Gameplay/Interact") && confirm(pose);
        }

        internal void Close(bool notify)
        {
            ghost.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(ghost.gameObject);
            if (notify) cancel?.Invoke();
        }
    }
}
