using UnityEngine;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        // Once the fall has settled, use the long axis of the posed body.
        // The conservative circle remains in force during the transition.
        internal bool TryLyingFootprint(Vector3 neighbor, out Vector3 nearest, out float radius)
        {
            nearest = default;
            if (!TryLyingAxis(out var head, out var feet, out radius)) return false;
            var axis = Vector3.ProjectOnPlane(head - feet, Vector3.up);
            nearest = feet + axis * Mathf.Clamp01(Vector3.Dot(neighbor - feet, axis) / axis.sqrMagnitude);
            nearest.y = transform.position.y;
            return true;
        }

        internal bool TryLyingAxis(out Vector3 head, out Vector3 feet, out float radius)
        {
            head = feet = default;
            radius = 0;
            if (!TryShoulders(out var left, out var right)) return false;
            var skull = rig.GetBoneTransform(HumanBodyBones.Head);
            var a = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var b = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            if (skull == null || a == null || b == null) return false;
            head = skull.position;
            feet = (a.position + b.position) * .5f;
            radius = Mathf.Max(.21f, Vector3.Distance(left.position, right.position) * .5f + .055f);
            return Vector3.ProjectOnPlane(head - feet, Vector3.up).sqrMagnitude >= .25f;
        }

        internal bool TryShoulders(out Transform left, out Transform right)
        {
            left = right = null;
            if (!humanoid || rig == null || RestProgress < 1f) return false;
            left = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            right = rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            return left != null && right != null;
        }

        private float reachStarted, reachUntil;
        private Transform reachAnchor;
        private bool? reachLeft;
        private Vector3 reachPoint;
        private Transform bentSpine;
        private Vector3 seatedSpinePosition;

        // A humanoid clip may only key spine rotation. Undo the previous
        // pivot offset before evaluating the next clip, including stand-up.
        private void RestoreSeatedSpine()
        {
            if (bentSpine != null) bentSpine.localPosition = seatedSpinePosition;
            bentSpine = null;
        }

        internal void ReachWhileSeated(float seconds, Transform anchor, Vector3 point)
        {
            reachStarted = Time.time;
            reachUntil = reachStarted + seconds;
            reachAnchor = anchor;
            reachLeft = null;
            reachPoint = point;
        }

        internal void StopSeatedReach()
        {
            reachUntil = 0;
            reachAnchor = null;
        }

        private void PoseSeatedReach()
        {
            if (Time.time >= reachUntil || target != (int)WorkerMotion.GroundSit || !humanoid || rig == null) return;
            if (IsSittingDown)
            {
                reachStarted = Time.time;
                return;
            }

            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            var left = new ArmChain(rig, true);
            var right = new ArmChain(rig, false);
            if (hips == null || spine == null || head == null || !left.Valid || !right.Valid) return;

            var contact = reachAnchor != null ? reachAnchor.position : reachPoint;
            // Commit to one hand for the entire gesture. Breathing and the
            // small strokes must never switch sides in the middle of a touch.
            reachLeft ??= (left.Upper.position - contact).sqrMagnitude < (right.Upper.position - contact).sqrMagnitude;
            var active = reachLeft.Value ? left : right;
            var support = reachLeft.Value ? right : left;
            var rest = support.Hand.position;
            var restingRotation = support.Hand.rotation;
            var forward = Vector3.ProjectOnPlane(contact - hips.position, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) return;
            var across = Vector3.Cross(Vector3.up, forward);
            float elapsed = Time.time - reachStarted;
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed, reachUntil - Time.time) / .6f);
            float phase = elapsed * 2.9f;
            var palmDirection = (forward - Vector3.up * .16f).normalized;
            // The anchor is inside the shoulder. Follow the clothed surface,
            // easing the palm up a little between pats.
            if (reachAnchor != null)
                contact += Vector3.up * (.068f + .012f * Mathf.Cos(phase)) - forward * .024f
                    + across * (.018f * Mathf.Sin(phase));
            else
                contact += Vector3.up * .095f + across * (.045f * Mathf.Sin(phase));
            var wrist = contact - palmDirection * active.PalmLength;

            // Pivot at the hips. Solve the absolute pitch from this avatar's
            // seated torso and arm lengths, including the clip's existing lean.
            var torso = (left.Upper.position + right.Upper.position) * .5f - hips.position;
            var upright = Quaternion.FromToRotation(torso, Vector3.up);
            float pitch = SeatedPitch(upright * (active.Upper.position - hips.position),
                wrist - hips.position, across, active.Length);
            var bend = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(pitch, across) * upright, blend);
            bentSpine = spine;
            seatedSpinePosition = spine.localPosition;
            spine.SetPositionAndRotation(hips.position + bend * (spine.position - hips.position), bend * spine.rotation);
            head.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(bend), .35f) * head.rotation;

            // A little shoulder protraction keeps the elbow soft. Leave the
            // other hand resting on the knee as the chest moves forward.
            if (active.Shoulder != null)
            {
                var reach = Quaternion.FromToRotation(active.Upper.position - active.Shoulder.position,
                    wrist - active.Shoulder.position);
                active.Shoulder.rotation = Quaternion.RotateTowards(Quaternion.identity, reach, 24f * blend)
                    * active.Shoulder.rotation;
            }
            active.Place(wrist, across, blend);
            active.FacePalmDown(palmDirection, blend);
            support.Place(rest, across, blend);
            support.Hand.rotation = Quaternion.Slerp(support.Hand.rotation, restingRotation, blend);
        }

        internal static float SeatedPitch(Vector3 shoulder, Vector3 wrist, Vector3 across, float length)
        {
            // In the plane of the bend the shoulder describes a circle around
            // the hips. Intersect it with the wrist's reachable sphere.
            float lateral = Vector3.Dot(wrist - shoulder, across);
            var radius = Vector3.ProjectOnPlane(shoulder, across);
            var goal = Vector3.ProjectOnPlane(wrist, across);
            float denominator = 2 * radius.magnitude * goal.magnitude;
            if (denominator < .0001f) return 0;
            float cosine = (radius.sqrMagnitude + goal.sqrMagnitude + lateral * lateral - length * length) / denominator;
            float angle = Vector3.SignedAngle(radius, goal, across) - Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
            return Mathf.Clamp(angle, 18f, 56f);
        }

        private readonly struct ArmChain
        {
            public readonly Transform Shoulder, Upper, Hand;
            private readonly Transform lower, finger, index, little;
            private readonly float side;
            public bool Valid => Upper != null && lower != null && Hand != null;
            public float PalmLength => finger != null ? Vector3.Distance(Hand.position, finger.position) : .07f;
            public float Length => Vector3.Distance(Upper.position, lower.position) + Vector3.Distance(lower.position, Hand.position);

            public ArmChain(Animator animator, bool left)
            {
                side = left ? -1f : 1f;
                Shoulder = animator.GetBoneTransform(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                Upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                finger = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            }

            public void Place(Vector3 goal, Vector3 across, float weight) =>
                Reach(goal, across * side - Vector3.up * .65f, weight);

            public void Reach(Vector3 goal, Vector3 pole, float weight)
            {
                var upperRest = Upper.localRotation;
                var lowerRest = lower.localRotation;
                ReachLimb(Upper, lower, Hand, goal, pole);
                Upper.localRotation = Quaternion.Slerp(upperRest, Upper.localRotation, weight);
                lower.localRotation = Quaternion.Slerp(lowerRest, lower.localRotation, weight);
            }

            public void FacePalmDown(Vector3 direction, float weight) => OrientHand(direction, Vector3.up, weight);

            public void OrientHand(Vector3 direction, Vector3 backOfHand, float weight)
            {
                if (finger == null) return;
                var along = finger.position - Hand.position;
                var turn = Quaternion.FromToRotation(along, direction);
                if (index != null && little != null)
                {
                    var back = Vector3.Cross(along, (little.position - index.position) * side);
                    if (back.sqrMagnitude > .0000001f)
                        turn = Quaternion.LookRotation(direction, backOfHand) * Quaternion.Inverse(Quaternion.LookRotation(along, back));
                }
                Hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * Hand.rotation;
            }
        }
    }
}
