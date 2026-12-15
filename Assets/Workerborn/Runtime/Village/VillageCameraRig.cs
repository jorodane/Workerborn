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
        private CharacterCreationView profileEditor;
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
        private bool leftPressed, leftDragged;
        private Vector2 pressPoint;
        private Vector2 leftPressPoint;
        private float openingShot;
        private bool appearanceFocusZoom;
        private float focusDistanceTo, zoomVelocity;
        private bool EditingAppearance => profileEditor != null || game?.IsAppearanceEditing == true;
        private CharacterActor AppearanceActor => profileEditor != null ? profileEditor.AppearanceActor : game?.PlayerActor;

        internal Vector3 AppearanceHeadFocus
        {
            get
            {
                var actor = AppearanceActor;
                float eyes = actor?.Deformation?.StandingEyeHeight ?? 0f;
                return target.position + Vector3.up * (eyes > 0f ? eyes : (actor?.VisualHeight ?? 1.7f) * .84f);
            }
        }
        private float BodyPitch => Mathf.Clamp(profileEditor != null ? 13f : 8f, pitchLimits.x, pitchLimits.y);
        private float FacePitch => Mathf.Clamp(1f, pitchLimits.x, pitchLimits.y);

        private void AppearanceAngles(out float body, out float face)
        {
            // Express the player's drag as a fraction of the available tilt.
            // Both endpoints then stay in bounds without clipping midway.
            float baseline = Mathf.Lerp(BodyPitch, FacePitch, OrbitZoom.HeadBlend(distance));
            float limit = pitch < baseline ? pitchLimits.x : pitchLimits.y;
            float tilt = Mathf.InverseLerp(baseline, limit, pitch);
            body = Mathf.Lerp(BodyPitch, limit, tilt);
            face = Mathf.Lerp(FacePitch, limit, tilt);
        }

        internal void FocusAppearance(bool face)
        {
            if (EditingAppearance)
                ZoomAppearanceTo(face ? OrbitZoom.FaceDistance : OrbitZoom.AppearanceDistance);
        }

        internal void ZoomBy(float scroll)
        {
            if (Mathf.Approximately(scroll, 0f))
                return;
            if (!EditingAppearance)
            {
                distance = OrbitZoom.Apply(distance, scroll, minimumDistance, maximumDistance, zoomSensitivity);
                return;
            }

            // Stack wheel ticks going the same way. Reverse from the visible pose.
            bool continuing = appearanceFocusZoom && (focusDistanceTo - distance) * scroll < 0f;
            float start = continuing ? focusDistanceTo : distance;
            ZoomAppearanceTo(OrbitZoom.Apply(start, scroll, OrbitZoom.FaceDistance, OrbitZoom.AppearanceDistance, zoomSensitivity));
        }

        private void ZoomAppearanceTo(float destination)
        {
            if (appearanceFocusZoom && Mathf.Approximately(focusDistanceTo, destination))
                return;
            // Keep velocity across wheel ticks, but never drift in the
            // previous direction after the player reverses the zoom.
            if ((destination - distance) * zoomVelocity <= 0f)
                zoomVelocity = 0f;
            focusDistanceTo = destination;
            appearanceFocusZoom = true;
        }

        internal void ReturnAppearanceFocus()
        {
            appearanceFocusZoom = false;
            zoomVelocity = 0f;
        }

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
            target != null ? target.eulerAngles.y + 180f : yaw, BodyPitch, OrbitZoom.AppearanceDistance);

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
            ReturnAppearanceFocus();
            openingShot = 0f;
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

        internal void InitializeAppearance(CharacterCreationView editor)
        {
            profileEditor = editor;
            Initialize(editor.AppearanceActor.transform);
            var front = AppearanceFrontOrbit;
            BlendOrbit(front, front, 1f);
        }

        private void Update()
        {
            RightClickThisFrame = false;
            IsOrbiting = false;
            bool editing = EditingAppearance;
            if (editing && !(profileEditor != null ? profileEditor.AllowsEditorInput : game.AppearanceCameraAllowed))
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
            bool canAdjustView = editing || !blocked || game.Hud?.IsDialogueOpen == true && !game.AwaitingWorldCommand;
            bool canOrbit = transitioning || canAdjustView;
            if (transitioning)
                rightClickAllowed = false;
            var ui = transitioning ? null : game?.Targeting?.UiAt(position);
            bool overUi = profileEditor != null ? profileEditor.PointerOverEditor(position) :
                ui != null && ui.GetComponentInParent<WorldNameplateView>() == null;
            if (WorkerbornInput.Pressed("Camera/OrbitRight") && (canOrbit || game?.Hud.AllowsGroundItems == true) && !overUi)
            {
                rightPressed = true;
                rightDragged = false;
                rightViewMoved = false;
                rightClickAllowed = !transitioning && !editing;
                pressPoint = position;
            }

            if (WorkerbornInput.Pressed("Camera/OrbitMiddle") && canOrbit && !overUi)
                middlePressed = true;
            if (WorkerbornInput.Released("Camera/OrbitMiddle"))
                middlePressed = false;
            if (editing && canOrbit && !overUi && WorkerbornInput.Pressed("Camera/OrbitLeft"))
            {
                leftPressed = true;
                leftDragged = false;
                leftPressPoint = position;
            }
            if (!editing || WorkerbornInput.Released("Camera/OrbitLeft"))
                leftPressed = leftDragged = false;
            if (leftPressed && (position - leftPressPoint).sqrMagnitude > 25f)
                leftDragged = true;
            float previousYaw = yaw, previousPitch = pitch, previousDistance = distance;
            if ((rightPressed && WorkerbornInput.Held("Camera/OrbitRight")) ||
                (middlePressed && WorkerbornInput.Held("Camera/OrbitMiddle")) ||
                (leftPressed && WorkerbornInput.Held("Camera/OrbitLeft")))
            {
                if (rightPressed && (position - pressPoint).sqrMagnitude > 25f)
                    rightDragged = true;
                if ((rightPressed && rightDragged || middlePressed || leftPressed && leftDragged) && canOrbit)
                {
                    IsOrbiting = true;
                    ReturnAppearanceFocus();
                    Vector2 delta = WorkerbornInput.Look * TitleSettingsView.CameraSpeed;
                    if (TitleSettingsView.InvertX)
                        delta.x = -delta.x;
                    if (TitleSettingsView.InvertY)
                        delta.y = -delta.y;
                    yaw += delta.x * orbitSensitivity;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, pitchLimits.x, pitchLimits.y);
                }
            }

            if (!transitioning && canAdjustView && !overUi)
                ZoomBy(WorkerbornInput.Scroll);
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

        private void ResetOrbit() => rightPressed = rightDragged = middlePressed = leftPressed = leftDragged = rightClickAllowed = IsOrbiting = false;

        private void LateUpdate()
        {
            if (target == null)
                return;
            if (appearanceFocusZoom)
            {
                AppearanceAngles(out float bodyPitch, out float facePitch);
                distance = Mathf.SmoothDamp(distance, focusDistanceTo, ref zoomVelocity, .105f,
                    Mathf.Infinity, Time.unscaledDeltaTime);
                if (Mathf.Abs(distance - focusDistanceTo) < .0001f)
                {
                    distance = focusDistanceTo;
                    ReturnAppearanceFocus();
                }
                pitch = Mathf.Lerp(bodyPitch, facePitch, OrbitZoom.HeadBlend(distance));
            }
            // The party is already in motion behind the black reveal.
            // Ease back out to the player's own orbit as control returns.
            openingShot = game != null && game.InOpeningStorm && !TitleSettingsView.ReducedMotion
                ? 1f : Mathf.MoveTowards(openingShot, 0f, Time.unscaledDeltaTime * .55f);
            UpdatePose();
        }

        private void UpdatePose()
        {
            Vector3 anchor = target.position;
            focus = anchor + Vector3.up * pivotHeight;
            float shot = Mathf.SmoothStep(0f, 1f, openingShot);
            float angle = Mathf.Max(pitchLimits.x, pitch - 9f * shot);
            Quaternion rotation = Quaternion.Euler(angle, yaw, 0f);
            float arm = Mathf.Lerp(distance, Mathf.Min(distance, 5.65f), shot);
            Vector3 position = focus + rotation * Vector3.back * arm;
            if (EditingAppearance && AppearanceActor is { } actor)
            {
                float heightScale = profileEditor == null ? actor.Deformation?.HeightFactor ?? 1f : 1f;
                var bodyFocus = anchor + Vector3.up * pivotHeight * heightScale;
                // Interpolate actual camera offsets, including the height
                // from each orbit angle. Rotating a shrinking arm would dip
                // partway through the shot. Drag rotates both endpoints.
                AppearanceAngles(out float bodyPitch, out float facePitch);
                var body = Quaternion.Euler(bodyPitch, yaw, 0f);
                var face = Quaternion.Euler(facePitch, yaw, 0f);
                var from = bodyFocus + body * Vector3.back * Mathf.Max(distance, OrbitZoom.AppearanceDistance);
                var to = AppearanceHeadFocus + face * Vector3.back * OrbitZoom.FaceDistance;
                position = Vector3.Lerp(from, to, OrbitZoom.HeadBlend(distance));
                focus = position + rotation * Vector3.forward * distance;
            }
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
