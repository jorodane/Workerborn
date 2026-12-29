#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class CharacterDeformation
    {
        private CarryContacts carryContacts;

        // Both rigs must finish retargeting, proportions and snow settlement
        // before either reaches for the other. Keep a single constraint set.
        internal void PairCarry(CharacterDeformation helper, Vector3 groundHip = default)
        {
            carryContacts?.Detach();
            if (helper == null || helper.hips == null || hips == null) return;
            helper.carryContacts?.Detach();
            ResetFooting(); // The next step after release starts a new ground contact.
            helper.carryContacts = carryContacts = new CarryContacts(helper, this, groundHip);
        }

        private sealed class CarryContacts
        {
            private readonly CharacterDeformation helper, rider;
            private readonly Vector3 groundHip;
            private readonly Transform chest, neck;
            private readonly Support left, right;
            private int helperFrame = -1, riderFrame = -1;

            internal CarryContacts(CharacterDeformation helper, CharacterDeformation rider, Vector3 groundHip)
            {
                this.helper = helper;
                this.rider = rider;
                this.groundHip = groundHip;
                chest = rider.HumanBone(HumanBodyBones.UpperChest) ?? rider.chest;
                neck = rider.HumanBone(HumanBodyBones.Neck) ?? rider.head;
                left = new Support(helper, rider, true);
                right = new Support(helper, rider, false);
            }

            internal void Detach()
            {
                if (helper != null) helper.carryContacts = null;
                if (rider != null) rider.carryContacts = null;
            }

            internal void AfterPose(CharacterDeformation actor)
            {
                if (actor == helper) helperFrame = Time.frameCount;
                else riderFrame = Time.frameCount;
                if (helperFrame != riderFrame) return;
                var worker = helper.footingWorker;
                if (worker == null || worker.Passenger == null || worker.Passenger != rider.footingWorker) return;
                float phase = worker.CarryPhase;
                bool limp = worker.Passenger.CarriedUnconscious;
                if (limp && phase < .735f)
                {
                    // The mat and the approach can be at different distances
                    // from the navigation pivot. Step the helper to the actual
                    // pelvis and keep it planted while rolling up the torso.
                    var pivot = worker.GroundHip(groundHip, out var hipOffset);
                    var seat = new MotionKeys.Passenger(phase, true).Seat;
                    var approach = pivot + worker.RescueForward * .46f - worker.transform.position;
                    var move = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(approach, Vector3.up), .55f);
                    helper.OffsetPelvis(move * (MotionKeys.Ramp(.01f, .21f, phase) * (1f - seat)));
                    var drift = Vector3.ProjectOnPlane(pivot - rider.hips.position, Vector3.up);
                    // Match the saved fall's offset until the seated clip
                    // takes over, then transfer that offset with the helper.
                    rider.OffsetPelvis(Vector3.Lerp(drift, hipOffset * (1f - seat),
                        MotionKeys.Ramp(.36f, .44f, phase)));

                    float grip = MotionKeys.BackSupport(phase);
                    if (grip > 0f && chest != null && neck != null)
                    {
                        right.Cradle(helper, Vector3.Lerp(chest.position, neck.position, .38f) +
                            worker.RescueForward * .06f - Vector3.up * .066f, grip);
                        left.GatherArm(helper, worker.RescueForward, grip);
                    }
                }

                float elbow = MotionKeys.ShoulderContact(phase, limp);
                float palm = MotionKeys.ThighContact(phase, limp);
                left.Hold(helper, rider, elbow, palm, limp);
                right.Hold(helper, rider, elbow, palm, limp);
                // The kneeling helper may have stepped off the navigation
                // pivot to reach the patient. Stamp only the final boot pose.
                helper.SampleSoles();
            }
        }

        private sealed class Support
        {
            private readonly bool left;
            private readonly Transform shoulder, arm, forearm, hand, palm;
            private readonly Transform collar, upper, elbow, thigh, knee;
            private bool onShoulder, underLeg;
            private Vector3 shoulderPoint, thighPoint;
            private Quaternion handRotation;

            internal Support(CharacterDeformation helper, CharacterDeformation rider, bool left)
            {
                this.left = left;
                arm = helper.HumanBone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                shoulder = helper.HumanBone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder) ?? arm?.parent;
                forearm = helper.HumanBone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                hand = helper.HumanBone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                palm = helper.HumanBone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) ?? hand;
                collar = rider.HumanBone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                upper = rider.HumanBone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                elbow = rider.HumanBone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                thigh = rider.HumanBone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                knee = rider.HumanBone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            }

            internal void GatherArm(CharacterDeformation helper, Vector3 forward, float weight)
            {
                if (upper != null && elbow != null)
                    Cradle(helper, Vector3.Lerp(upper.position, elbow.position, .35f) +
                        forward * .025f - Vector3.up * .021f, weight);
            }

            internal void Cradle(CharacterDeformation helper, Vector3 target, float weight)
            {
                if (hand != null) helper.Reach(arm, forearm, hand, target, hand.rotation, weight);
            }

            internal void Hold(CharacterDeformation helper, CharacterDeformation rider, float shoulderWeight,
                float palmWeight, bool limp)
            {
                if (shoulderWeight <= 0f) onShoulder = false;
                else if (arm != null && shoulder != null && elbow != null)
                {
                    if (!onShoulder)
                    {
                        // Cache the pad in the carrier's clavicle frame. The
                        // supported forearm and wrist retain the clip's sway.
                        var pad = new Vector3(left ? -.044f : .044f,
                            left ? (limp ? .107f : .093f) : .062f, .014f);
                        var offset = helper.footingWorker.transform.rotation * (pad * helper.HeightFactor);
                        shoulderPoint = shoulder.InverseTransformPoint(arm.position + offset);
                        onShoulder = true;
                    }
                    rider.Reach(collar, upper, elbow, shoulder.TransformPoint(shoulderPoint),
                        elbow.rotation, shoulderWeight);
                }

                if (palmWeight <= 0f) underLeg = false;
                else if (hand != null && palm != null && thigh != null && knee != null)
                {
                    if (!underLeg)
                    {
                        // Lock the palm surface to the thigh, not the wrist
                        // pivot. The hand turns with the leg after contact.
                        var support = Vector3.Lerp(thigh.position, knee.position, .53f) -
                            Vector3.up * (.055f * rider.HeightFactor);
                        thighPoint = thigh.InverseTransformPoint(support);
                        handRotation = Quaternion.Inverse(thigh.rotation) * hand.rotation;
                        underLeg = true;
                    }
                    var orientation = thigh.rotation * handRotation;
                    var offset = orientation * Quaternion.Inverse(hand.rotation) * (palm.position - hand.position);
                    helper.Reach(arm, forearm, hand, thigh.TransformPoint(thighPoint) - offset, orientation, palmWeight);
                }
            }
        }

        private void OffsetPelvis(Vector3 displacement) =>
            Change(hips, hips.parent.InverseTransformVector(displacement), Vector3.one);

        // Solve in metres using the posed bend plane. Only rotations are
        // changed, so different limb lengths cannot stretch a joint.
        private void Reach(Transform root, Transform middle, Transform end, Vector3 target,
            Quaternion orientation, float weight)
        {
            if (root == null || middle == null || end == null || weight <= 0f) return;
            var first = middle.position - root.position;
            float a = first.magnitude, b = Vector3.Distance(middle.position, end.position);
            var delta = Vector3.Lerp(end.position, target, weight) - root.position;
            if (a < .001f || b < .001f || delta.sqrMagnitude < 1e-8f) return;
            var axis = delta.normalized;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            float along = (a * a + d * d - b * b) / (2f * d);
            var bend = Vector3.ProjectOnPlane(first, axis);
            if (bend.sqrMagnitude < 1e-8f)
                bend = Vector3.Cross(axis, Mathf.Abs(axis.y) < .95f ? Vector3.up : Vector3.forward);
            var joint = axis * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            var finish = Quaternion.Slerp(end.rotation, orientation, weight);
            RotateJoint(root, Quaternion.FromToRotation(first, joint) * root.rotation);
            RotateJoint(middle, Quaternion.FromToRotation(end.position - middle.position,
                root.position + axis * d - middle.position) * middle.rotation);
            RotateJoint(end, finish);
        }

        private void RotateJoint(Transform bone, Quaternion worldRotation) =>
            Change(bone, Vector3.zero, Vector3.one, Quaternion.Inverse(bone.parent.rotation) * worldRotation);
    }
}
#endif
