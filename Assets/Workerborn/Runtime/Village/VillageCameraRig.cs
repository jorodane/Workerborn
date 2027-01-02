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
        private const float DragThresholdSquared = 25f;
        private bool rightPressed;
        private bool rightDragged;
        private bool rightViewMoved;
        private bool rightClickAllowed;
        private bool middlePressed;
        private bool leftPressed, leftDragged;
        private Vector2 pressPoint;
        private Vector2 leftPressPoint;
        private float walkShot, walkPitchOffset;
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

        internal void RotateBy(Vector2 delta)
        {
            ReturnAppearanceFocus();
            float oldPitch = pitch;
            yaw += delta.x * orbitSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, pitchLimits.x, pitchLimits.y);
            if (game != null && !EditingAppearance)
                game.ObserveOrbit(new Vector2(delta.x * orbitSensitivity, pitch - oldPitch).magnitude);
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
            walkShot = 0f;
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
            if (KitchenFocus != null)
            {
                ResetOrbit();
                return;
            }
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
            // The action bubble owns left clicks only. A drag may start here,
            // but releasing it just outside the button must not click the world.
            bool orbitSurface = !overUi || ui != null && ui.GetComponentInParent<SkillBalloonView>() != null;
            if (WorkerbornInput.Pressed("Camera/OrbitRight") && (canOrbit || game?.Hud.AllowsGroundItems == true) && orbitSurface)
            {
                rightPressed = true;
                rightDragged = false;
                rightViewMoved = false;
                rightClickAllowed = !transitioning && !editing && !overUi;
                pressPoint = position;
            }

            if (WorkerbornInput.Pressed("Camera/OrbitMiddle") && canOrbit && orbitSurface)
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
            if (leftPressed && (position - leftPressPoint).sqrMagnitude > DragThresholdSquared)
                leftDragged = true;
            // Include the release sample even if there was no intervening frame.
            if (rightPressed && (position - pressPoint).sqrMagnitude > DragThresholdSquared)
                rightDragged = true;
            float previousYaw = yaw, previousPitch = pitch, previousDistance = distance;
            if ((rightPressed && WorkerbornInput.Held("Camera/OrbitRight")) ||
                (middlePressed && WorkerbornInput.Held("Camera/OrbitMiddle")) ||
                (leftPressed && WorkerbornInput.Held("Camera/OrbitLeft")))
            {
                if ((rightPressed && rightDragged || middlePressed || leftPressed && leftDragged) && canOrbit)
                {
                    IsOrbiting = true;
                    Vector2 delta = WorkerbornInput.Look * TitleSettingsView.CameraSpeed;
                    if (TitleSettingsView.InvertX)
                        delta.x = -delta.x;
                    if (TitleSettingsView.InvertY)
                        delta.y = -delta.y;
                    RotateBy(delta);
                }
            }

            if (!transitioning && canAdjustView && !overUi)
                ZoomBy(WorkerbornInput.Scroll);
            if (rightPressed && (yaw != previousYaw || pitch != previousPitch || distance != previousDistance))
                rightViewMoved = true;

            if (WorkerbornInput.Released("Camera/OrbitRight"))
            {
                // Dragging against the pitch limit may leave the view unchanged.
                RightClickThisFrame = rightPressed && rightClickAllowed && !rightDragged && !rightViewMoved &&
                    (!blocked || game?.Hud.AllowsGroundItems == true) && !overUi;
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

        internal Transform StoryShot;

        private void LateUpdate()
        {
            if (StoryShot != null)
            {
                ResetOrbit();
                transform.SetPositionAndRotation(StoryShot.position, StoryShot.rotation);
                return;
            }
            if (target == null)
                return;
            if (appearanceFocusZoom)
            {
                // Preserve the fraction of available tilt when the zoom changes.
                float baseline = Mathf.Lerp(BodyPitch, FacePitch, OrbitZoom.HeadBlend(distance));
                float limit = pitch < baseline ? pitchLimits.x : pitchLimits.y;
                float tilt = Mathf.InverseLerp(baseline, limit, pitch);
                distance = Mathf.SmoothDamp(distance, focusDistanceTo, ref zoomVelocity, .105f,
                    Mathf.Infinity, Time.unscaledDeltaTime);
                if (Mathf.Abs(distance - focusDistanceTo) < .0001f)
                {
                    distance = focusDistanceTo;
                    ReturnAppearanceFocus();
                }
                pitch = Mathf.Lerp(Mathf.Lerp(BodyPitch, FacePitch, OrbitZoom.HeadBlend(distance)), limit, tilt);
            }
            // Keep the user's orbit intact while a walk frames the party.
            if (game != null && game.PresentedWalk is { } walk && !TitleSettingsView.ReducedMotion)
            {
                walkShot = 1f;
                walkPitchOffset = walk.CameraPitchOffset;
            }
            else
                walkShot = Mathf.MoveTowards(walkShot, 0f, Time.unscaledDeltaTime * .55f);
            UpdatePose();
        }

        internal Transform ChoppingBoard;
        internal CampfireView KitchenFocus { get; private set; }
        private float kitchenApproach, drinkLift;

        internal void SetKitchenShot(CampfireView station, float approach = 0, float lift = 0)
        {
            KitchenFocus = station;
            kitchenApproach = approach;
            drinkLift = lift;
            if (target != null) UpdatePose();
        }

        // Keep the character's side of the hearth, independent of orbit yaw,
        // the stand's placement rotation and the cook's animated head bob.
        private void FrameKitchen()
        {
            focus = KitchenFocus.Rim;
            var eye = AppearanceHeadFocus;
            var heading = Vector3.ProjectOnPlane(focus - eye, Vector3.up);
            var forward = heading.sqrMagnitude > .001f ? heading.normalized : target.forward;
            float scale = KitchenFocus.transform.lossyScale.x;
            var from = eye + forward * .23f;
            var lean = focus + (Vector3.up * .69f - forward * .44f) * scale;
            var position = Vector3.Lerp(from, lean, Mathf.Lerp(.35f, 1f, kitchenApproach));
            // Centre the opening between the arc of actions and the lower readouts.
            float offset = Mathf.Atan(-.055f * Mathf.Tan(cameraComponent.fieldOfView * .5f * Mathf.Deg2Rad));
            float down = (Mathf.Atan2(.69f, .44f) + offset) * Mathf.Rad2Deg * Mathf.Lerp(.5f, 1f, kitchenApproach);
            position = Vector3.Lerp(position, eye + forward * .12f, drinkLift);
            down = Mathf.Lerp(down, 21f, drinkLift);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward) * Quaternion.Euler(down, 0, 0));
        }

        private void UpdatePose()
        {
            if (ChoppingBoard != null)
            {
                var point = ChoppingBoard.TransformPoint(0,.95f,0);
                var boardAngle = ChoppingBoard.rotation * Quaternion.Euler(72,0,0);
                float boardRange = 1.16f * Mathf.Max(1,1.3f / cameraComponent.aspect);
                transform.SetPositionAndRotation(point - boardAngle * Vector3.forward * boardRange, boardAngle);
                return;
            }
            if (KitchenFocus != null)
            {
                FrameKitchen();
                return;
            }
            Vector3 anchor = target.position;
            if (EditingAppearance && AppearanceActor is { } actor)
            {
                float heightScale = profileEditor == null ? actor.Deformation?.HeightFactor ?? 1f : 1f;
                var orbit = OrbitZoom.AppearanceOrbit(distance, pivotHeight * heightScale,
                    AppearanceHeadFocus.y - anchor.y, BodyPitch, FacePitch);
                focus = anchor + Vector3.up * orbit.Height;
                var orientation = Quaternion.Euler(pitch, yaw, 0f);
                transform.SetPositionAndRotation(focus + orientation * Vector3.back * orbit.Radius, orientation);
                return;
            }
            focus = anchor + Vector3.up * pivotHeight;
            float shot = Mathf.SmoothStep(0f, 1f, walkShot);
            float angle = Mathf.Clamp(pitch + walkPitchOffset * shot, pitchLimits.x, pitchLimits.y);
            Quaternion rotation = Quaternion.Euler(angle, yaw, 0f);
            Vector3 position = focus + rotation * Vector3.back * distance;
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
