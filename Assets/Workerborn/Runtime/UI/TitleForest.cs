using System.Collections.Generic;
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
        [SerializeField] private Transform spoon;
        [SerializeField] private Light flame;
        [SerializeField] private Transform workshopMark;
        [SerializeField] private Transform campMark;
        [SerializeField] private Light campFlame;

        private VillageSettings settings;
        private Transform target;
        private Quaternion from;
        private float startedAt, firePower, campPower;
        private Arm cookArm;
        private sealed class Traveler
        {
            internal PortableCharacter Profile;
            internal WorkerAnimation Motion;
            internal Transform Mark;
            internal float Delay;
            internal bool Leaving, Passing;
        }

        private readonly List<Traveler> travelers = new List<Traveler>(2);
        private PortableCharacter requested;
        private Transform GuestMark => target == camp ? campMark : workshopMark;
        private Vector3 Edge(Transform mark, float depth) => mark.position +
            mark.parent.right * (1.04f + .82f * view.aspect) + mark.parent.forward * depth;

        internal WorkerAnimation Guest => travelers.Find(t => !t.Leaving)?.Motion ?? travelers.Find(t => t.Leaving)?.Motion;
        internal int TravelerCount => travelers.Count;

        private void Awake()
        {
            if (VillageSession.BootDedicated)
            {
                gameObject.SetActive(false);
                return;
            }
            settings = VillageStartup.Load().PlayerSettings;
            var cooking = Bind(cookPose, cook, cook.DefaultLook, settings.SeatSit);
            cookArm = new Arm(cooking);
            cookPose.SetLadleGrip(true);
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
            requested = selected;
            foreach (var traveler in travelers)
            {
                bool leaving = selected == null || traveler.Mark != GuestMark ||
                    traveler.Profile.id != selected.id || !traveler.Profile.look.Equals(selected.look);
                if (traveler.Leaving == leaving)
                    continue;

                // Reverse from the current position, including an unfinished exit.
                traveler.Leaving = leaving;
                traveler.Delay = 0f;
                traveler.Motion.ClearGaze();
                traveler.Motion.StopStandingTurn();
                traveler.Motion.SetAction((int)WorkerMotion.Idle);
                var mark = traveler.Mark;
                var local = mark.parent.InverseTransformDirection(traveler.Motion.transform.position - mark.position);
                traveler.Passing = leaving && local.x < .78f;
            }
            TryEnter();
        }

        private void TryEnter()
        {
            // Keep at most two live rigs. Rapid clicks replace the pending
            // selection, and either visible traveler can still turn back.
            if (requested == null || travelers.Count >= 2 || travelers.Exists(t => !t.Leaving))
                return;

            var root = new GameObject("Arriving traveler").transform;
            var mark = GuestMark;
            root.SetParent(mark.parent, false);
            Vector3 approach = Edge(mark, .12f);
            root.SetPositionAndRotation(approach, Quaternion.LookRotation(mark.position - approach));
            var motion = root.gameObject.AddComponent<WorkerAnimation>();
            Bind(motion, settings.Player, requested.look);
            motion.SetAction((int)WorkerMotion.Walk);
            travelers.Add(new Traveler
            {
                Profile = requested, Mark = mark, Motion = motion,
                Delay = TitleSettingsView.ReducedMotion ? 0f : Mathf.Max(0f, startedAt + .62f - Time.unscaledTime)
            });
        }

        private void UpdateGuests(float dt)
        {
            for (int i = travelers.Count - 1; i >= 0; i--)
            {
                var traveler = travelers[i];
                var motion = traveler.Motion;
                if ((traveler.Delay -= dt) > 0f || motion.IsStandingUp)
                    continue;
                var actor = motion.transform;
                var mark = traveler.Mark;
                // Leave on the near side of the shot so the two walkers
                // pass shoulder to shoulder instead of crossing at the mark.
                Vector3 end = !traveler.Leaving ? mark.position : traveler.Passing ?
                    mark.position + mark.parent.right * .78f - mark.parent.forward * .68f : Edge(mark, -.74f);
                Vector3 delta = end - actor.position;
                if (delta.sqrMagnitude > .0001f)
                {
                    var heading = Quaternion.LookRotation(delta);
                    actor.rotation = Quaternion.RotateTowards(actor.rotation, heading, dt * 540f);
                    if (Quaternion.Angle(actor.rotation, heading) > 48f)
                        continue;
                    // Let the seated traveler finish standing before occupying the spot.
                    var other = travelers.Count == 2 ? travelers[1 - i] : null;
                    if (!traveler.Leaving && delta.sqrMagnitude < .67f && other != null &&
                        other.Mark == mark && (other.Motion.transform.position - mark.position).sqrMagnitude < .36f)
                    {
                        motion.SetAction((int)WorkerMotion.Idle);
                        continue;
                    }
                    float speed = traveler.Leaving ? 2.28f : 2.08f;
                    motion.SetWalkPace(speed / 1.65f);
                    motion.SetAction((int)WorkerMotion.Walk);
                    actor.position = Vector3.MoveTowards(actor.position, end, dt * speed);
                    continue;
                }
                if (traveler.Passing)
                {
                    traveler.Passing = false;
                    continue;
                }
                if (traveler.Leaving)
                {
                    motion.gameObject.SetActive(false);
                    Destroy(motion.gameObject);
                    travelers.RemoveAt(i);
                    continue;
                }
                actor.rotation = Quaternion.RotateTowards(actor.rotation, mark.rotation, 480f * dt);
                if (Quaternion.Angle(actor.rotation, mark.rotation) < 1f)
                {
                    motion.SetAction((int)(mark == campMark ? WorkerMotion.GroundSit : WorkerMotion.Idle));
                    motion.SetGazeTarget(view.transform.position, .53f);
                }
            }
            TryEnter();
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
            UpdateGuests(Time.unscaledDeltaTime);

            flame.intensity = firePower * (1f + .075f * Mathf.Sin(time * 9.1f) + .048f * Mathf.Sin(time * 17f));
            campFlame.intensity = campPower * (1f + .09f * Mathf.Sin(time * 7.3f) + .06f * Mathf.Sin(time * 15f));
            float stir = time * 2.1f;
            // Stir on the near side of the pot, within reach even at the far edge.
            Vector3 bowl = broth.TransformPoint(.05f + .075f * Mathf.Cos(stir), -.021f + .011f * Mathf.Sin(stir * 2f),
                .035f + .075f * Mathf.Sin(stir));
            cookPose.SetGazeTarget(bowl);
            var hand = Quaternion.LookRotation(hearth.TransformDirection(new Vector3(.135f, .325f, .13f)), cookPose.transform.forward);
            Vector3 grip = cookArm.Stir(bowl, spoon.localPosition.z, hand, cookPose.transform.right - Vector3.up);
            ladle.SetPositionAndRotation(grip, Quaternion.LookRotation(bowl - grip));
        }

        // Pose the animated arms against the authored props without stretching bones.
        private readonly struct Arm
        {
            private readonly Transform upper, elbow, wrist;

            internal Arm(Animator pose)
            {
                if (pose == null || !pose.isHuman || pose.avatar == null || !pose.avatar.isValid)
                {
                    upper = elbow = wrist = null;
                    return;
                }
                upper = pose.GetBoneTransform(HumanBodyBones.RightUpperArm);
                elbow = pose.GetBoneTransform(HumanBodyBones.RightLowerArm);
                wrist = pose.GetBoneTransform(HumanBodyBones.RightHand);
            }

            internal Vector3 Stir(Vector3 bowl, float shaft, Quaternion hand, Vector3 bend)
            {
                if (upper == null || elbow == null || wrist == null)
                    return bowl + hand * Vector3.forward * shaft;
                Vector3 a = upper.position;
                float u = Vector3.Distance(a, elbow.position), v = Vector3.Distance(elbow.position, wrist.position);
                Vector3 palm = Vector3.Scale(WorkerAnimation.LadlePalm, wrist.lossyScale);
                Vector3 offset = hand * (Vector3.forward * shaft - palm);
                // Tilt the shaft towards the shoulder when the preferred grip is
                // out of reach. The spoon remains in the stew and keeps its length.
                Vector3 shoulder = a - bowl;
                float reach = u + v - .001f;
                if ((offset - shoulder).sqrMagnitude > reach * reach)
                {
                    float alongShaft = (offset.sqrMagnitude + shoulder.sqrMagnitude - reach * reach) /
                        (2f * shoulder.magnitude);
                    Vector3 axis = shoulder.normalized;
                    Vector3 across = Vector3.ProjectOnPlane(offset, axis).normalized;
                    Vector3 adjusted = axis * alongShaft + across * Mathf.Sqrt(Mathf.Max(0f, offset.sqrMagnitude - alongShaft * alongShaft));
                    var tilt = Quaternion.FromToRotation(offset, adjusted);
                    hand = tilt * hand;
                    offset = tilt * offset;
                }
                Vector3 target = bowl + offset, direction = (target - a).normalized;
                float length = Mathf.Clamp(Vector3.Distance(a, target), Mathf.Abs(u - v) + .001f, u + v - .001f);
                float along = (u * u - v * v + length * length) / (2f * length);
                Vector3 away = Vector3.ProjectOnPlane(bend, direction).normalized;
                Vector3 joint = direction * along + away * Mathf.Sqrt(Mathf.Max(0f, u * u - along * along));
                upper.rotation = Quaternion.FromToRotation(elbow.position - a, joint) * upper.rotation;
                elbow.rotation = Quaternion.FromToRotation(wrist.position - elbow.position, a + direction * length - elbow.position) * elbow.rotation;
                wrist.rotation = hand;
                return wrist.TransformPoint(WorkerAnimation.LadlePalm);
            }
        }
    }
}
