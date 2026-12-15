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
        private bool appearanceFocusZoom;
        private float focusElapsed, focusDistanceFrom, focusDistanceTo, focusPitchFrom;
        private bool EditingAppearance => profileEditor != null || game?.IsAppearanceEditing == true;
        private CharacterActor AppearanceActor => profileEditor != null ? profileEditor.AppearanceActor : game?.PlayerActor;

        internal Vector3 AppearanceHeadFocus
        {
            get
            {
                var actor = AppearanceActor;
                var rig = actor?.Animator;
                var head = rig != null && rig.isHuman && rig.avatar != null && rig.avatar.isValid ? rig.GetBoneTransform(HumanBodyBones.Head) : null;
                float height = actor?.VisualHeight ?? 1.7f;
                return head != null ? head.position + Vector3.up * height * .04f :
                    target.position + Vector3.up * height * .9f;
            }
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

            // Accumulate fast wheel events even while the previous step is blending.
            float start = appearanceFocusZoom ? focusDistanceTo : distance;
            ZoomAppearanceTo(OrbitZoom.Apply(start, scroll, OrbitZoom.FaceDistance, maximumDistance, zoomSensitivity));
        }

        private void ZoomAppearanceTo(float destination)
        {
            if (appearanceFocusZoom && Mathf.Approximately(focusDistanceTo, destination))
                return;
            focusDistanceTo = destination;
            focusElapsed = 0f;
            focusDistanceFrom = distance;
            focusPitchFrom = pitch;
            appearanceFocusZoom = true;
        }

        internal void ReturnAppearanceFocus() => appearanceFocusZoom = false;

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
            target != null ? target.eulerAngles.y + 180f : yaw, Mathf.Clamp(profileEditor != null ? 13f : 8f, pitchLimits.x, pitchLimits.y),
            OrbitZoom.AppearanceDistance);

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
                    appearanceFocusZoom = false;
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
                focusElapsed += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(focusElapsed / .28f);
                float blend = Mathf.SmoothStep(0f, 1f, progress);
                distance = Mathf.Lerp(focusDistanceFrom, focusDistanceTo, blend);
                float targetPitch = Mathf.Lerp(AppearanceFrontOrbit.Pitch, 1f, OrbitZoom.HeadBlend(focusDistanceTo));
                pitch = Mathf.Lerp(focusPitchFrom, Mathf.Clamp(targetPitch, pitchLimits.x, pitchLimits.y), blend);
                appearanceFocusZoom = progress < 1f;
            }
            UpdatePose();
        }

        private void UpdatePose()
        {
            Vector3 anchor = target.position;
            focus = anchor + Vector3.up * pivotHeight;
            if (EditingAppearance && AppearanceActor is { } actor)
            {
                float heightScale = profileEditor == null ? actor.Deformation?.HeightFactor ?? 1f : 1f;
                var bodyFocus = anchor + Vector3.up * pivotHeight * heightScale;
                focus = Vector3.Lerp(bodyFocus, AppearanceHeadFocus, OrbitZoom.HeadBlend(distance));
            }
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
