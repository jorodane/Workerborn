using System;
using System.Collections.Generic;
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
            Action cancel, Action<PlacementPose?> display, Action<WorldPlacement> buildPreview = null,
            Vector3? initialPoint = null)
        {
            CancelPlacement();
            placement = new WorldPlacement(GroundGuideRoot, prefab, scale, resolve, confirm, cancel, display, buildPreview);
            if (initialPoint.HasValue) placement.StartAt(initialPoint.Value);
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
            if (cameraRig.RightClickThisFrame || IsWorldTransitioning || DialogueBlocksInput || worker.IsResting)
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
        private readonly List<Mesh> baked = new();
        private readonly int opened = Time.frameCount;
        private PlacementRotation rotation;
        private bool? valid;

        internal WorldPlacement(Transform parent, GameObject prefab, float scale,
            Func<Vector3, VillageFacility, float, PlacementPose> resolve, Func<PlacementPose, bool> confirm,
            Action cancel, Action<PlacementPose?> display, Action<WorldPlacement> buildPreview = null)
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
            buildPreview?.Invoke(this);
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

        // Freeze the evaluated skin once, without cloning a live actor, its
        // animator, cloth simulation, collision or gameplay scripts.
        internal void CopyPosedGeometry(Transform origin, Animator animator)
        {
            var model = origin.TryGetComponent<CharacterActor>(out var actor) && actor.VisualRoot != null
                ? actor.VisualRoot : animator.transform;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.sharedMesh == null) continue;
                var mesh = new Mesh();
                baked.Add(mesh);
                skin.BakeMesh(mesh);
                AddPart(skin, mesh);
            }
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
                if (part.enabled && part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                    AddPart(part, filter.sharedMesh);

            void AddPart(Renderer source, Mesh mesh)
            {
                var node = new GameObject(source.name).transform;
                node.SetParent(ghost, false);
                var inverse = Quaternion.Inverse(origin.rotation);
                node.SetLocalPositionAndRotation(inverse * (source.transform.position - origin.position),
                    inverse * source.transform.rotation);
                node.localScale = source.transform.lossyScale;
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private Vector3? initialGround;
        private Vector2 selectionCursor;

        // Choosing a menu row moves the pointer away from the original click.
        // Keep that spot through rotation until the user moves the pointer again.
        internal void StartAt(Vector3 ground)
        {
            if (WorkerbornInput.TryGetPointerPosition(out selectionCursor)) initialGround = ground;
            Present(ground, null, false);
        }

        internal bool Tick(PointerTargeting targeting)
        {
            const string left = "Gameplay/PlacementLeft", right = "Gameplay/PlacementRight";
            rotation.Update(Time.unscaledTimeAsDouble, WorkerbornInput.Pressed(left), WorkerbornInput.Pressed(right),
                WorkerbornInput.Held(left), WorkerbornInput.Held(right));
            bool hasPointer = WorkerbornInput.TryGetPointerPosition(out var cursor);
            bool submit = opened != Time.frameCount && WorkerbornInput.Pressed("Gameplay/Interact");
            if (initialGround.HasValue && hasPointer && (cursor - selectionCursor).sqrMagnitude <= 9f)
                return Present(initialGround.Value, null, submit && !targeting.OverUi(cursor));

            initialGround = null;
            if (!hasPointer || !targeting.TryPlacementPoint(cursor, out var point, out var socket))
            {
                ghost.gameObject.SetActive(false);
                display?.Invoke(null);
                return false;
            }
            return Present(point, socket, submit);
        }

        private bool Present(Vector3 point, VillageFacility socket, bool submit)
        {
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
            return allowed && submit && confirm(pose);
        }

        internal void Close(bool notify)
        {
            ghost.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(ghost.gameObject);
            foreach (var mesh in baked) UnityEngine.Object.Destroy(mesh);
            if (notify) cancel?.Invoke();
        }
    }
}
