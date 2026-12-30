#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class CharacterDeformation
    {
        private CarryContacts carryContacts;

        // Both rigs must finish retargeting, proportions and snow settlement
        // before either reaches for the other. Keep a single constraint set.
        internal void PairCarry(CharacterDeformation helper)
        {
            carryContacts?.Detach();
            if (helper == null || helper.hips == null || hips == null) return;
            helper.carryContacts?.Detach();
            ResetFooting(); // The next step after release starts a new ground contact.
            helper.carryContacts = carryContacts = new CarryContacts(helper, this);
        }

        private sealed class CarryContacts
        {
            private readonly CharacterDeformation helper, rider;
            private readonly Support left, right;
            private int helperFrame = -1, riderFrame = -1;

            internal CarryContacts(CharacterDeformation helper, CharacterDeformation rider)
            {
                this.helper = helper;
                this.rider = rider;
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
                if (limp && phase < 1f)
                {
                    // Use the saved hip, not the centre of the mat. The distance
                    // can exceed arm reach even for a valid nearby landing.
                    var pivot = worker.GroundHip(out var hipOffset);
                    var approach = pivot + worker.RescueForward * MotionKeys.RescueSpacing - worker.transform.position;
                    var stance = new MotionKeys.RescueStance(phase);
                    // The rescuer can stand on bare ground next to a snow-covered
                    // mat, or vice versa. Step between the two soil heights, but
                    // match the upper body to the surface bearing the passenger.
                    float here = worker.Village.BootSinkAt(worker.StandingPosition);
                    float there = worker.Village.BootSinkAt(worker.RescueGround);
                    var soilStep = approach - Vector3.up * (there - here);
                    var bodyStep = Vector3.Lerp(approach, soilStep, helper.snowLoad);
                    StepToPatient(worker, stance, bodyStep, soilStep, here, there, phase);

                    // The gameplay roots merge before the last two footfalls.
                    // Keep the same remaining step on both bodies so the sitter
                    // cannot slide away while the hands are still underneath.
                    var drift = Vector3.ProjectOnPlane(pivot - rider.hips.position, Vector3.up);
                    var carried = hipOffset * (1f - stance.Seat) + bodyStep * stance.SharedStep;
                    rider.OffsetPelvis(Vector3.Lerp(drift, carried, MotionKeys.Sling(34, 48, phase)));
                }

                left.Hold(helper, rider, phase, limp);
                right.Hold(helper, rider, phase, limp);
                // The kneeling helper may have stepped off the navigation
                // pivot to reach the patient. Stamp only the final boot pose.
                helper.SampleSoles();
            }

            private void StepToPatient(HarvestWorker worker, MotionKeys.RescueStance stance, Vector3 bodyStep,
                Vector3 soilStep, float here, float there, float phase)
            {
                var shift = bodyStep * stance.Shift;
                var reach = Vector3.down * stance.LegReach(here, there, helper.snowLoad);
                var rightAxis = Vector3.Cross(Vector3.up, worker.RescueForward);
                bool entering = phase < 25f / MotionKeys.RescueFrames;
                // The clip already moves the hips onto the patient's left.
                // Include that travel only in the stride between the boots.
                var stride = entering ? soilStep + rightAxis * MotionKeys.EntrySide : soilStep;
                var split = Vector3.ClampMagnitude(stride * stance.Split, .22f);
                var lateral = entering ? worker.transform.right : rightAxis;
                if (Vector3.Dot(split, lateral) > 0f)
                    split = Vector3.Reflect(split, lateral);
                var leftStep = reach * MotionKeys.OutsideBootLoad(phase) + split;
                var rightStep = reach - split;
                if (entering)
                {
                    // Round the left flank from the head, or pass beyond the
                    // heels when approaching from the opposite side.
                    float across = Vector3.Dot(soilStep, rightAxis);
                    float behind = Vector3.Dot(soilStep, worker.RescueForward) - MotionKeys.RescueSpacing;
                    float side = Mathf.Clamp01((behind + .1f) / .45f);
                    float arc = 4f * stance.Shift * (1f - stance.Shift);
                    float opposite = Mathf.Clamp01(-across / .45f);
                    shift -= rightAxis * (.43f * side * (1f - opposite) * arc);
                    shift += worker.RescueForward * (.56f * opposite * arc);
                    float step = Mathf.Clamp01(Mathf.Abs(across) / .45f + side);
                    float lead = Vector3.Dot(stride, lateral) > 0f ? -stance.Split : stance.Split;
                    Vector3 Clearance(float foot) => Vector3.up * (.15f * step * 4f * foot * (1f - foot));
                    leftStep += Clearance(stance.Shift + lead);
                    rightStep += Clearance(stance.Shift - lead);
                }
                helper.OffsetPelvis(shift);
                helper.MoveFoot(true, leftStep);
                helper.MoveFoot(false, rightStep);
            }
        }

        private sealed class Support
        {
            private readonly bool left;
            private readonly Transform shoulder, arm, forearm, hand, palm;
            private readonly Transform collar, upper, elbow, riderHand, thigh, knee;
            private bool onShoulder, underLeg;
            private Vector3 shoulderPoint, thighPoint;
            private Quaternion handRotation;
            private (Vector3 elbow, Quaternion arm, Quaternion forearm)? loadedGrip;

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
                riderHand = rider.HumanBone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                thigh = rider.HumanBone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                knee = rider.HumanBone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            }

            internal void Hold(CharacterDeformation helper, CharacterDeformation rider, float phase, bool limp)
            {
                var elbowMode = limp ? ReachMode.RestElbow : ReachMode.FixedEnd;
                if (phase > MotionKeys.CarryBlendStart(limp) && loadedGrip is { } hold)
                {
                    // Follow the shoulder socket, not the arm swing about it.
                    var pad = shoulder.position + shoulder.parent.TransformVector(hold.elbow);
                    rider.Reach(collar, upper, elbow, pad, elbow.rotation, 1f, elbowMode);

                    // Solve to the palm so the wrist and fingers keep their
                    // animated local rotations. Use the loaded elbow bend as
                    // a pole, even when the stride clip straightens the arm.
                    helper.Reach(arm, forearm, palm, thigh.TransformPoint(thighPoint), palm.rotation,
                        1f, ReachMode.Palm, (thigh.rotation * hold.arm, thigh.rotation * hold.forearm));
                    return;
                }

                float shoulderWeight = MotionKeys.ShoulderContact(phase, limp, left);
                float palmWeight = MotionKeys.ThighContact(phase, limp, left);
                float grip = limp ? MotionKeys.ForearmGrip(phase, left) : 0f;
                var facing = helper.footingWorker.transform.rotation;
                float side = left ? -1f : 1f;
                bool seated = !limp || phase >= MotionKeys.Seated;
                if (shoulderWeight <= 0f) onShoulder = false;
                else if (arm != null && shoulder != null && elbow != null)
                {
                    if (!onShoulder || !seated)
                    {
                        // Cache the pad in the carrier's clavicle frame. The
                        // supported forearm and wrist retain the clip's sway.
                        var pad = limp ? new Vector3(side * .054f, left ? .114f : .098f, .016f) :
                            new Vector3(side * .044f, left ? .093f : .062f, .014f);
                        var offset = facing * (pad * helper.HeightFactor);
                        shoulderPoint = shoulder.InverseTransformPoint(arm.position + offset);
                        onShoulder = seated;
                    }
                    var padPosition = shoulder.TransformPoint(shoulderPoint);
                    if (limp)
                    {
                        var roll = new Vector3(side * .008f, left ? .014f : .017f, .035f)
                            * (1f - MotionKeys.Sling(103, 121, phase));
                        if (!left)
                        {
                            // The elbow first rests low on the rear of the shoulder.
                            // Let it roll over the top as the hips leave the mat.
                            roll.y += .042f * (1f - MotionKeys.Sling(76, 82, phase));
                            roll.z += .047f * (1f - MotionKeys.Sling(82, 90, phase));
                        }
                        padPosition -= facing * (roll * helper.HeightFactor);
                    }
                    rider.Reach(collar, upper, elbow, padPosition, elbow.rotation, shoulderWeight, elbowMode);
                }

                if (grip > 0f && arm != null && hand != null && palm != null && elbow != null && riderHand != null)
                {
                    // Wrist pads are authored in the patient's frame. Using
                    // the turning helper here would wind up the forearm.
                    Vector3 pad;
                    if (left)
                    {
                        // By this point the pivot is complete. Catch a wrist
                        // that has swung ahead, never pull the shoulder back
                        // to chase one still behind the helper.
                        float forward = Vector3.Dot(riderHand.position - arm.position, facing * Vector3.forward);
                        grip *= MotionKeys.IncomingWrist(forward / helper.HeightFactor);
                        pad = Vector3.Lerp(new Vector3(-.038f, -.052f, .02f),
                            new Vector3(-.043f, -.037f, .039f), MotionKeys.Sling(86, 98, phase));
                    }
                    else
                    {
                        // Meet the resting wrist from the side before turning the palm under it.
                        pad = Vector3.Lerp(new Vector3(-.071f, .003f, -.018f),
                            new Vector3(-.061f, -.016f, -.032f), MotionKeys.Sling(34, 41, phase));
                        pad = Vector3.Lerp(pad, new Vector3(-.042f, -.052f, -.024f), MotionKeys.Sling(41, 53, phase));
                        pad = Vector3.Lerp(pad, new Vector3(.04f, -.063f, .011f), MotionKeys.Sling(53, 63, phase));
                        pad = Vector3.Lerp(pad, new Vector3(.058f, -.031f, .026f), MotionKeys.Sling(65, 80, phase));
                    }
                    var contact = riderHand.position + Quaternion.LookRotation(helper.footingWorker.RescueForward)
                        * pad * rider.HeightFactor;
                    helper.Reach(arm, forearm, hand, contact - (palm.position - hand.position), hand.rotation,
                        grip, ReachMode.BentArm);
                }

                if (palmWeight <= 0f) underLeg = false;
                else if (hand != null && palm != null && thigh != null && knee != null)
                {
                    if (!underLeg || !seated)
                    {
                        // Lock the palm surface to the thigh, not the wrist
                        // pivot. The hand turns with the leg after contact.
                        // Cup the lower outside of the thigh. Reaching all the
                        // way under its centre would turn the upper arm over.
                        var pad = limp ? new Vector3(side * .084f, -.071f, -.036f) : Vector3.down * .055f;
                        var support = Vector3.Lerp(thigh.position, knee.position, limp ? .57f : .53f) +
                            facing * pad * rider.HeightFactor;
                        thighPoint = thigh.InverseTransformPoint(support);
                        handRotation = Quaternion.Inverse(thigh.rotation) * hand.rotation;
                        underLeg = seated;
                    }
                    var orientation = thigh.rotation * handRotation;
                    var offset = orientation * Quaternion.Inverse(hand.rotation) * (palm.position - hand.position);
                    helper.Reach(arm, forearm, hand, thigh.TransformPoint(thighPoint) - offset, orientation,
                        palmWeight, limp ? ReachMode.BentArm : ReachMode.FixedEnd);

                    // Keep the last fully supported pose in the two contact
                    // frames. No gait phase or previous stride enters the solve.
                    if (palmWeight >= 1f && shoulder != null && elbow != null && arm != null && forearm != null)
                    {
                        var local = Quaternion.Inverse(thigh.rotation);
                        loadedGrip = (shoulder.parent.InverseTransformVector(elbow.position - shoulder.position),
                            local * arm.rotation, local * forearm.rotation);
                    }
                }
            }
        }

        private void OffsetPelvis(Vector3 displacement) =>
            Change(hips, hips.parent.InverseTransformVector(displacement), Vector3.one);

        private enum ReachMode { FixedEnd, BentArm, RestElbow, RescueLeg, Palm }

        // Solve in metres using the posed bend plane. Only rotations are
        // changed, so different limb lengths cannot stretch a joint.
        private void Reach(Transform root, Transform middle, Transform end, Vector3 target,
            Quaternion orientation, float weight, ReachMode mode = ReachMode.FixedEnd,
            (Quaternion root, Quaternion middle)? hint = null)
        {
            if (root == null || middle == null || end == null || weight <= 0f) return;
            var first = middle.position - root.position;
            if (hint.HasValue)
                first = hint.Value.root * Quaternion.Inverse(root.rotation) * first;
            float a = first.magnitude, b = Vector3.Distance(middle.position, end.position);
            var delta = Vector3.Lerp(end.position, target, weight) - root.position;
            if (a < .001f || b < .001f || delta.sqrMagnitude < 1e-8f) return;
            var axis = delta.normalized;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            if (mode == ReachMode.BentArm || mode == ReachMode.RescueLeg)
            {
                // Leave enough flexion to retain the authored bend direction,
                // even on a much shorter limb or at an uneven landing.
                float ReachAt(float degrees) =>
                    Mathf.Sqrt(a * a + b * b + 2f * a * b * Mathf.Cos(degrees * Mathf.Deg2Rad));
                d = Mathf.Clamp(d, ReachAt(mode == ReachMode.RescueLeg ? 140f : 135f), ReachAt(5f));
            }
            float along = (a * a + d * d - b * b) / (2f * d);
            // Swing the whole arm to aim at the wrist first. Projecting
            // the old elbow directly onto a new target plane can flip the
            // bend when the hand passes over the shoulder.
            var swing = mode != ReachMode.FixedEnd && mode != ReachMode.Palm
                ? Quaternion.FromToRotation(end.position - root.position, axis)
                : Quaternion.identity;
            var swung = swing * first;
            var bend = Vector3.ProjectOnPlane(swung, axis);
            if (bend.sqrMagnitude < 1e-8f)
                bend = Vector3.Cross(axis, Mathf.Abs(axis.y) < .95f ? Vector3.up : Vector3.forward);
            var joint = axis * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            var finish = Quaternion.Slerp(end.rotation, orientation, weight);
            var rootGoal = Quaternion.FromToRotation(swung, joint) * swing * (hint?.root ?? root.rotation);
            if (mode == ReachMode.RestElbow)
                rootGoal = Quaternion.RotateTowards(root.rotation, rootGoal, 12f);
            RotateJoint(root, rootGoal);
            var second = end.position - middle.position;
            if (hint.HasValue)
                second = hint.Value.middle * Quaternion.Inverse(middle.rotation) * second;
            RotateJoint(middle, Quaternion.FromToRotation(second,
                root.position + axis * d - middle.position) * (hint?.middle ?? middle.rotation));
            // These anchors constrain position only. Leave the local angle
            // of the passenger's forearm or carrier's fingers to the clip.
            if (mode == ReachMode.RestElbow || mode == ReachMode.Palm) return;
            // end.rotation now includes both parent corrections. Limit the
            // extra counter-rotation at the wrist or ankle in this new frame.
            if (mode != ReachMode.FixedEnd)
                finish = Quaternion.RotateTowards(end.rotation, finish, mode == ReachMode.BentArm ? 6f : 12f);
            RotateJoint(end, finish);
        }

        private void RotateJoint(Transform bone, Quaternion worldRotation) =>
            Change(bone, Vector3.zero, Vector3.one, Quaternion.Inverse(bone.parent.rotation) * worldRotation);
    }
}
#endif
