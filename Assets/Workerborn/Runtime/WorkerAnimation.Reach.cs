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
            radius = 0;
            if (!TryShoulders(out var left, out var right)) return false;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            var a = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var b = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            if (head == null || a == null || b == null) return false;
            var feet = (a.position + b.position) * .5f;
            var axis = Vector3.ProjectOnPlane(head.position - feet, Vector3.up);
            if (axis.sqrMagnitude < .25f) return false;
            nearest = feet + axis * Mathf.Clamp01(Vector3.Dot(neighbor - feet, axis) / axis.sqrMagnitude);
            nearest.y = transform.position.y;
            radius = Mathf.Max(.21f, Vector3.Distance(left.position, right.position) * .5f + .055f);
            return true;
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
        private Vector3 reachPoint;

        internal void ReachWhileSeated(float seconds, Transform anchor, Vector3 point)
        {
            reachStarted = Time.time;
            reachUntil = reachStarted + seconds;
            reachAnchor = anchor;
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
            Transform Bone(HumanBodyBones id) => rig.GetBoneTransform(id);
            var spine = Bone(HumanBodyBones.Spine);
            var head = Bone(HumanBodyBones.Head);
            var arm = Bone(HumanBodyBones.RightUpperArm);
            var elbow = Bone(HumanBodyBones.RightLowerArm);
            var hand = Bone(HumanBodyBones.RightHand);
            if (spine == null || head == null || arm == null || elbow == null || hand == null) return;
            float elapsed = Time.time - reachStarted;
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed, reachUntil - Time.time) * 2f);
            var contact = reachAnchor != null ? reachAnchor.position : reachPoint;
            var forward = Vector3.ProjectOnPlane(contact - transform.position, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            float stroke = Mathf.Sin(elapsed * 2.7f);
            float lean = Mathf.Clamp(Vector3.Angle(Vector3.up, contact - spine.position) - 57f, 15f, 48f);
            spine.rotation = Quaternion.AngleAxis((lean + stroke * 2) * blend, right) * spine.rotation;
            head.rotation = Quaternion.AngleAxis(12f * blend, right) * head.rotation;

            // Aim the palm at the near shoulder and ease the wrist back by
            // the length of this avatar's hand. Never scale the arm to reach.
            var finger = Bone(HumanBodyBones.RightMiddleProximal);
            float palm = finger != null ? Vector3.Distance(hand.position, finger.position) : .08f;
            contact += right * (.045f * stroke) + Vector3.up * (.095f + .025f * Mathf.Cos(elapsed * 2.7f));
            var wrist = contact - forward * palm;
            ReachLimb(arm, elbow, hand, Vector3.Lerp(hand.position, wrist, blend), right - Vector3.up * .4f);
            if (finger != null)
            {
                var turn = Quaternion.FromToRotation(finger.position - hand.position, forward - Vector3.up * .15f);
                hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, blend) * hand.rotation;
            }
        }
    }
}
