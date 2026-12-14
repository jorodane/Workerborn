using UnityEngine;

namespace Workerborn
{
    // All three stations share one clearing and a single perspective camera.
    // Only the character models use the assembler. No village or save is opened.
    [DefaultExecutionOrder(150)]
    public sealed class TitleForest : MonoBehaviour
    {
        internal enum Shot { Hearth, Workshop, Camp }

        [SerializeField] private Camera view;
        [SerializeField] private Transform hearth;
        [SerializeField] private Transform workshop;
        [SerializeField] private Transform camp;
        [SerializeField] private CharacterDefinition cook;
        [SerializeField] private WorkerAnimation cookPose;
        [SerializeField] private Transform broth;
        [SerializeField] private Transform ladle;
        [SerializeField] private Light flame;
        [SerializeField] private Transform workshopMark;
        [SerializeField] private Transform campMark;
        [SerializeField] private Light campFlame;

        private VillageSettings settings;
        private Transform target;
        private Quaternion from;
        private float startedAt, firePower, campPower;
        private Arm cookArm;
        private Transform guestMark;
        private WorkerAnimation guest;
        private float arrivalDelay, turnAngle;
        private PortableCharacter shown, requested;
        private bool departing;
        private Vector3 ExitPoint => guestMark.position +
            guestMark.parent.right * (1.04f + .82f * view.aspect) - guestMark.parent.forward * .54f;

        internal WorkerAnimation Guest => guest;

        private void Awake()
        {
            if (VillageSession.BootDedicated)
            {
                gameObject.SetActive(false);
                return;
            }
            settings = VillageStartup.Load().PlayerSettings;
            var cooking = Bind(cookPose, cook, cook.DefaultLook, settings.SeatSit);
            cookArm = new Arm(cooking, true);
            firePower = flame.intensity;
            campPower = campFlame.intensity;
            LookAt(Shot.Hearth);
            Frame(1f);
        }

        private Animator Bind(WorkerAnimation motion, CharacterDefinition character, CharacterLook look, AnimationClip idle = null)
        {
            var model = CharacterAssembler.Build(character, motion.transform, look);
            var animator = model.GetComponentInChildren<Animator>(true);
            motion.UseDefaultGestures(settings);
            motion.Initialize(animator, idle != null ? idle : character.Idle, character.Run, character.Work, character.Walk);
            return animator;
        }

        internal void LookAt(Shot shot)
        {
            var station = shot == Shot.Hearth ? hearth : shot == Shot.Workshop ? workshop : camp;
            if (station == target)
                return;
            from = target == null ? station.rotation : view.transform.rotation * Quaternion.Euler(-9f, 0f, 0f);
            startedAt = target == null ? Time.unscaledTime - 1f : Time.unscaledTime;
            target = station;
        }

        private void Frame(float progress)
        {
            Quaternion yaw = Quaternion.Slerp(from, target.rotation, Mathf.SmoothStep(0f, 1f, progress));
            float dolly = .34f * Mathf.Sin(progress * Mathf.PI);
            // Preserve the right-hand composition on narrow or ultrawide displays.
            float offset = 1.04f - .585f * view.aspect;
            view.transform.SetPositionAndRotation(transform.position + yaw * new Vector3(offset, 1.46f + dolly * .35f, -1.15f - dolly),
                yaw * Quaternion.Euler(9f, 0f, 0f));
        }

        internal void ShowGuest(PortableCharacter selected)
        {
            // Only the last request survives a rapid series of selections.
            // The current traveler keeps their own mark until off camera.
            requested = selected;
            if (guest == null)
            {
                if (requested != null)
                    Enter();
                return;
            }
            if (departing || selected == shown && guestMark == (target == camp ? campMark : workshopMark))
                return;

            departing = true;
            guest.ClearGaze();
            // Idle starts the matching rise clip, including reversing a
            // partially played sit-down if the selection changes mid-motion.
            guest.SetAction((int)WorkerMotion.Idle);
            turnAngle = Vector3.SignedAngle(guest.transform.forward, ExitPoint - guest.transform.position, Vector3.up);
        }

        private void Enter()
        {
            shown = requested;
            departing = false;
            var root = new GameObject("Arriving traveler").transform;
            bool seated = target == camp;
            guestMark = seated ? campMark : workshopMark;
            root.SetParent(guestMark.parent, false);
            Vector3 end = guestMark.position;
            // Begin outside the right edge of the final shot, also on ultrawide displays.
            var approach = ExitPoint;
            root.SetPositionAndRotation(approach, Quaternion.LookRotation(end - approach));
            guest = root.gameObject.AddComponent<WorkerAnimation>();
            Bind(guest, settings.Player, shown.look);
            guest.SetAction((int)WorkerMotion.Walk);
            arrivalDelay = Mathf.Max(0f, startedAt + .78f - Time.unscaledTime);
        }

        private void UpdateGuest(float dt)
        {
            if (guest == null)
                return;
            Transform actor = guest.transform;
            if (departing)
            {
                if (guest.IsStandingUp)
                    return;
                Vector3 exit = ExitPoint;
                if ((exit - actor.position).sqrMagnitude > .0001f)
                {
                    var direction = Quaternion.LookRotation(exit - actor.position);
                    actor.rotation = Quaternion.RotateTowards(actor.rotation, direction, dt * 320f);
                    float remaining = Quaternion.Angle(actor.rotation, direction);
                    if (remaining > 1f)
                    {
                        guest.SampleStandingTurn(turnAngle, 1f - remaining / Mathf.Max(1f, Mathf.Abs(turnAngle)));
                        return;
                    }
                    guest.StopStandingTurn();
                    guest.SetAction((int)WorkerMotion.Walk);
                    actor.position = Vector3.MoveTowards(actor.position, exit, 1.65f * dt);
                    return;
                }

                guest.gameObject.SetActive(false);
                Destroy(guest.gameObject);
                guest = null;
                shown = null;
                departing = false;
                if (requested != null)
                    Enter();
                return;
            }
            if ((arrivalDelay -= dt) > 0f)
                return;
            Quaternion facing = guestMark.rotation;
            Vector3 end = guestMark.position;
            actor.position = Vector3.MoveTowards(actor.position, end, 1.52f * dt);
            if ((actor.position - end).sqrMagnitude > .18f)
                return;
            actor.rotation = Quaternion.RotateTowards(actor.rotation, facing, dt * 260f);
            if (actor.position == end && Quaternion.Angle(actor.rotation, facing) < 1f)
            {
                guest.SetAction((int)(guestMark == campMark ? WorkerMotion.GroundSit : WorkerMotion.Idle));
                guest.SetGazeTarget(view.transform.position, .53f);
            }
        }

        private void LateUpdate()
        {
            // Keep the studio visible during confirmations and fades, even
            // while orbit input is temporarily blocked.
            bool editing = CharacterCreationFlow.ShowingProfileStage;
            view.enabled = !editing;
            if (editing)
                return;
            float time = Time.unscaledTime;
            Frame(TitleSettingsView.ReducedMotion ? 1f : Mathf.Clamp01((time - startedAt) / .92f));
            UpdateGuest(Time.unscaledDeltaTime);

            flame.intensity = firePower * (1f + .075f * Mathf.Sin(time * 9.1f) + .048f * Mathf.Sin(time * 17f));
            campFlame.intensity = campPower * (1f + .09f * Mathf.Sin(time * 7.3f) + .06f * Mathf.Sin(time * 15f));
            float stir = time * 2.1f;
            Vector3 bowl = broth.TransformPoint(.114f * Mathf.Cos(stir), -.025f + .017f * Mathf.Sin(stir * 2f), .114f * Mathf.Sin(stir));
            Vector3 grip = bowl + hearth.TransformDirection(new Vector3(.116f, .333f, .119f));
            cookPose.SetGazeTarget(bowl);
            Vector3 hand = cookArm.Reach(grip, cookPose.transform.right - Vector3.up);
            ladle.SetPositionAndRotation(hand, Quaternion.LookRotation(bowl - hand));
        }

        // Pose the animated arms against the authored props without stretching bones.
        private readonly struct Arm
        {
            private readonly Transform upper, elbow, wrist;

            internal Arm(Animator pose, bool right)
            {
                if (pose == null || !pose.isHuman || pose.avatar == null || !pose.avatar.isValid)
                {
                    upper = elbow = wrist = null;
                    return;
                }
                upper = pose.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                elbow = pose.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                wrist = pose.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            }

            internal Vector3 Reach(Vector3 target, Vector3 bend)
            {
                if (upper == null || elbow == null || wrist == null)
                    return target;
                Vector3 a = upper.position, direction = (target - a).normalized;
                float u = Vector3.Distance(a, elbow.position), v = Vector3.Distance(elbow.position, wrist.position);
                float length = Mathf.Clamp(Vector3.Distance(a, target), Mathf.Abs(u - v) + .001f, u + v - .001f);
                float along = (u * u - v * v + length * length) / (2f * length);
                Vector3 away = Vector3.ProjectOnPlane(bend, direction).normalized;
                Vector3 joint = direction * along + away * Mathf.Sqrt(Mathf.Max(0f, u * u - along * along));
                upper.rotation = Quaternion.FromToRotation(elbow.position - a, joint) * upper.rotation;
                elbow.rotation = Quaternion.FromToRotation(wrist.position - elbow.position, a + direction * length - elbow.position) * elbow.rotation;
                return wrist.position;
            }
        }
    }
}
