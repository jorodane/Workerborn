using UnityEngine;

namespace Workerborn
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(Camera))]
    public sealed class VillageCameraRig : MonoBehaviour
    {
        [SerializeField, Range(25f, 85f)]
        private float fieldOfView = 50f;
        [SerializeField, Min(0.2f)]
        private float pivotHeight = 1.1f;
        [SerializeField, Min(1f)]
        private float initialDistance = 7.5f;
        [SerializeField, Min(0.5f)]
        private float minimumDistance = 1.8f;
        [SerializeField, Min(2f)]
        private float maximumDistance = 22f;
        [SerializeField]
        private float initialYaw;
        [SerializeField, Range(-10f, 80f)]
        private float initialPitch = 18f;
        [SerializeField]
        private Vector2 pitchLimits = new Vector2(-5f, 75f);
        [SerializeField, Range(0.02f, 1f)]
        private float orbitSensitivity = 0.18f;
        [SerializeField, Range(0.05f, 0.5f)]
        private float zoomSensitivity = 0.18f;
        private Transform target;
        private VillagePrototype game;
        private Camera cameraComponent;
        private Vector3 focus;
        private float yaw;
        private float pitch;
        private float distance;
        private bool rightPressed;
        private bool rightDragged;
        private bool rightViewMoved;
        private bool rightClickAllowed;
        private bool middlePressed;
        private Vector2 pressPoint;
        public bool RightClickThisFrame { get; private set; }
        internal bool IsOrbiting { get; private set; }
        public float Distance => distance;

        internal readonly struct OrbitPose
        {
            internal readonly float Yaw, Pitch, Distance;
            internal OrbitPose(float yaw, float pitch, float distance)
            {
                Yaw = yaw;
                Pitch = pitch;
                Distance = distance;
            }
        }

        internal OrbitPose CaptureOrbit() => new OrbitPose(yaw, pitch, distance);
        internal OrbitPose AppearanceFrontOrbit => new OrbitPose(
            target != null ? target.eulerAngles.y + 180f : yaw, Mathf.Clamp(8f, pitchLimits.x, pitchLimits.y),
            Mathf.Clamp(3.4f, minimumDistance, maximumDistance));

        internal void BlendOrbit(OrbitPose from, OrbitPose to, float progress)
        {
            ResetOrbit();
            yaw = Mathf.LerpAngle(from.Yaw, to.Yaw, progress);
            pitch = Mathf.Lerp(from.Pitch, to.Pitch, progress);
            distance = Mathf.Lerp(from.Distance, to.Distance, progress);
            if (target != null)
                UpdatePose();
        }

        internal void SnapToTarget()
        {
            if (game?.IsWorldTransitioning != true)
                ResetOrbit();
            if (target != null)
                UpdatePose();
        }

        public void Initialize(Transform follow, VillagePrototype owner = null)
        {
            target = follow;
            game = owner;
            cameraComponent = GetComponent<Camera>();
            cameraComponent.orthographic = false;
            cameraComponent.fieldOfView = fieldOfView;
            cameraComponent.nearClipPlane = 0.04f;
            cameraComponent.farClipPlane = 180f;
            yaw = initialYaw;
            pitch = initialPitch;
            distance = Mathf.Clamp(initialDistance, minimumDistance, maximumDistance);
            focus = target.position + Vector3.up * pivotHeight;
            UpdatePose();
        }

        private void Update()
        {
            RightClickThisFrame = false;
            IsOrbiting = false;
            if (game?.IsAppearanceEditing == true && !game.AppearanceNavigationAllowed)
            {
                ResetOrbit();
                return;
            }
            if (target == null || !WorkerbornInput.TryGetPointerPosition(out var position))
            {
                ResetOrbit();
                return;
            }
            bool transitioning = game?.IsWorldTransitioning == true;
            bool blocked = game != null && game.ControlsBlocked;
            bool canAdjustView = !blocked || game.Hud?.IsDialogueOpen == true && !game.AwaitingWorldCommand;
            bool canOrbit = transitioning || canAdjustView;
            if (transitioning)
                rightClickAllowed = false;
            var ui = transitioning ? null : game?.Targeting?.UiAt(position);
            bool overUi = ui != null && ui.GetComponentInParent<WorldNameplateView>() == null;
            if (WorkerbornInput.Pressed("Camera/OrbitRight") && (canOrbit || game?.Hud.AllowsGroundItems == true) && !overUi)
            {
                rightPressed = true;
                rightDragged = false;
                rightViewMoved = false;
                rightClickAllowed = !transitioning;
                pressPoint = position;
            }

            if (WorkerbornInput.Pressed("Camera/OrbitMiddle") && canOrbit && !overUi)
                middlePressed = true;
            if (WorkerbornInput.Released("Camera/OrbitMiddle"))
                middlePressed = false;
            float previousYaw = yaw, previousPitch = pitch, previousDistance = distance;
            if ((rightPressed && WorkerbornInput.Held("Camera/OrbitRight")) || (middlePressed && WorkerbornInput.Held("Camera/OrbitMiddle")))
            {
                if (rightPressed && (position - pressPoint).sqrMagnitude > 25f)
                    rightDragged = true;
                if ((rightDragged || middlePressed) && canOrbit)
                {
                    IsOrbiting = true;
                    Vector2 delta = WorkerbornInput.Look;
                    yaw += delta.x * orbitSensitivity;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, pitchLimits.x, pitchLimits.y);
                }
            }

            if (!transitioning && canAdjustView && !overUi)
                distance = OrbitZoom.Apply(distance, WorkerbornInput.Scroll, minimumDistance, maximumDistance, zoomSensitivity);
            if (rightPressed && (yaw != previousYaw || pitch != previousPitch || distance != previousDistance))
                rightViewMoved = true;

            if (WorkerbornInput.Released("Camera/OrbitRight"))
            {
                RightClickThisFrame = rightPressed && rightClickAllowed && !rightViewMoved &&
                    (!blocked || !rightDragged && game?.Hud.AllowsGroundItems == true) && !overUi;
                rightPressed = false;
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ResetOrbit();
        }

        private void OnDisable() => ResetOrbit();

        private void ResetOrbit() => rightPressed = middlePressed = rightClickAllowed = IsOrbiting = false;

        private void LateUpdate()
        {
            if (target != null)
                UpdatePose();
        }

        private void UpdatePose()
        {
            Vector3 anchor = target.position;
            focus = anchor + Vector3.up * pivotHeight;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 direction = rotation * Vector3.back;
            Vector3 position = focus + direction * distance;
            float floor = anchor.y + .2f;
            if (game?.CurrentInterior != null)
                floor = game.CurrentInterior.Area.max.y + cameraComponent.nearClipPlane + .2f;
            else if (game != null && !game.InRebirthZone && game.GroundTerrain != null)
                floor = game.SurfacePosition(position.x, position.z).y + cameraComponent.nearClipPlane + .2f;
            position.y = Mathf.Max(position.y, floor);
            if (target.TryGetComponent<CapsuleCollider>(out var capsule) &&
                CameraVisibility.Contains(capsule, position, cameraComponent.nearClipPlane + .18f))
            {
                // Edits to the player capsule must keep even the nearest orbit outside the player.
                Vector3 away = (position - focus).normalized;
                for (int step = 0; step < 24 && CameraVisibility.Contains(capsule, position, cameraComponent.nearClipPlane + .18f); step++)
                    position += away * .15f;
                position.y = Mathf.Max(position.y, floor);
            }
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
        }
    }
}
