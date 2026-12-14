using UnityEngine;

namespace Workerborn
{
    // All three stations share one clearing and a single perspective camera.
    // Only the character models use the assembler. No village or save is opened.
    [DefaultExecutionOrder(150)]
    public sealed class TitleForest : MonoBehaviour
    {
        internal enum Shot { Hearth, Tannery, Chair }

        [SerializeField] private Camera view;
        [SerializeField] private Transform hearth;
        [SerializeField] private Transform tannery;
        [SerializeField] private Transform chair;
        [SerializeField] private CharacterDefinition cook;
        [SerializeField] private CharacterDefinition tanner;
        [SerializeField] private WorkerAnimation cookPose;
        [SerializeField] private WorkerAnimation tannerPose;
        [SerializeField] private Transform broth;
        [SerializeField] private Transform ladle;
        [SerializeField] private Light flame;
        [SerializeField] private Transform hide;
        [SerializeField] private Transform scraper;
        [SerializeField] private SeatSlot guestSeat;

        private VillageSettings settings;
        private Transform target;
        private Quaternion from;
        private float startedAt, firePower;
        private Arm cookArm, scrapeArm, braceArm;
        private WorkerAnimation guest;
        private float arrivalDelay;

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
            var tanning = Bind(tannerPose, tanner, tanner.DefaultLook);
            cookArm = new Arm(cooking, true);
            scrapeArm = new Arm(tanning, true);
            braceArm = new Arm(tanning, false);
            firePower = flame.intensity;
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
            var station = shot == Shot.Hearth ? hearth : shot == Shot.Tannery ? tannery : chair;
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
            if (guest != null)
            {
                guest.gameObject.SetActive(false);
                Destroy(guest.gameObject);
                guest = null;
            }
            if (selected == null)
                return;

            var root = new GameObject("Arriving traveler").transform;
            root.SetParent(chair, false);
            var seat = guestSeat.AnimationRoot(guestSeat.Facing);
            // Begin outside the right edge of the final shot, also on ultrawide displays.
            var approach = seat + chair.right * (1.04f + .82f * view.aspect) - chair.forward * .54f;
            root.SetPositionAndRotation(approach, Quaternion.LookRotation(seat - approach));
            guest = root.gameObject.AddComponent<WorkerAnimation>();
            Bind(guest, settings.Player, selected.look);
            guest.SetAction((int)WorkerMotion.Walk);
            arrivalDelay = Mathf.Max(0f, startedAt + .78f - Time.unscaledTime);
        }

        private void UpdateGuest(float dt)
        {
            if (guest == null || (arrivalDelay -= dt) > 0f)
                return;
            Transform actor = guest.transform;
            Quaternion facing = guestSeat.Facing;
            Vector3 end = guestSeat.AnimationRoot(facing);
            actor.position = Vector3.MoveTowards(actor.position, end, 1.52f * dt);
            if ((actor.position - end).sqrMagnitude > .18f)
                return;
            actor.rotation = Quaternion.RotateTowards(actor.rotation, facing, dt * 260f);
            if (actor.position == end && Quaternion.Angle(actor.rotation, facing) < 1f)
            {
                guest.SetAction((int)WorkerMotion.SeatSit);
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
            float stir = time * 2.1f;
            Vector3 bowl = broth.TransformPoint(.114f * Mathf.Cos(stir), -.025f + .017f * Mathf.Sin(stir * 2f), .114f * Mathf.Sin(stir));
            Vector3 grip = bowl + hearth.TransformDirection(new Vector3(.116f, .333f, .119f));
            cookPose.SetGazeTarget(bowl);
            Vector3 hand = cookArm.Reach(grip, cookPose.transform.right - Vector3.up);
            ladle.SetPositionAndRotation(hand, Quaternion.LookRotation(bowl - hand));

            // Scrape down under pressure and lift the tool clear on the return.
            float stroke = time * 3.3f;
            float lift = Mathf.Max(0f, -Mathf.Sin(stroke));
            Vector3 contact = hide.TransformPoint(.19f + .045f * Mathf.Sin(time), .105f + .168f * Mathf.Cos(stroke), -.07f - .079f * lift);
            tannerPose.SetGazeTarget(contact);
            braceArm.Reach(hide.TransformPoint(.345f, .352f, -.05f), -tannerPose.transform.right - Vector3.up);
            Vector3 gripPoint = scrapeArm.Reach(contact, tannerPose.transform.right - Vector3.up);
            scraper.SetPositionAndRotation(gripPoint, hide.rotation * Quaternion.Euler(12f + lift * 23f, 0, -14f));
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
