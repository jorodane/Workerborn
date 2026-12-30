using UnityEngine;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private Transform rideHip, rideLeft, rideRight, rideHead, rideChest, passengerVisual;
        private Pose passengerVisualBase;
        private Pose? seatOnBack;
        private Vector3 ShoulderCenter => (rideLeft.position + rideRight.position) * .5f;
        private bool HasRideBones => humanoid && rideHip != null && rideLeft != null && rideRight != null && rideHead != null;
        private bool limpPassenger;

        private void BindRideBones()
        {
            if (!humanoid) return;
            rideHip = rig.GetBoneTransform(HumanBodyBones.Hips);
            rideHead = rig.GetBoneTransform(HumanBodyBones.Head);
            rideChest = rig.GetBoneTransform(HumanBodyBones.UpperChest) ?? rig.GetBoneTransform(HumanBodyBones.Chest)
                ?? rig.GetBoneTransform(HumanBodyBones.Spine);
            // Use the collarbone roots. Reaching around the other person's neck
            // moves the upper arms forward without moving the ribcage.
            rideLeft = rig.GetBoneTransform(HumanBodyBones.LeftShoulder) ?? rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rideRight = rig.GetBoneTransform(HumanBodyBones.RightShoulder) ?? rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
        }

        private void ResetRideVisual()
        {
            RestoreRideVisual();
            passengerVisual = null;
            seatOnBack = null;
        }

        private void RestoreRideVisual()
        {
            if (passengerVisual != null)
                passengerVisual.SetLocalPositionAndRotation(passengerVisualBase.position, passengerVisualBase.rotation);
        }

        // Called after both graphs have evaluated and the gameplay roots have
        // turned. Keep the correction off navigation, networking and landing.
        internal void AlignRideVisual(float phase)
        {
            RestoreRideVisual();
            // The passenger follows the bent back in the paired take. Apply
            // the upright riding offset only after the first return step.
            float weight = limpPassenger
                ? MotionKeys.Ramp(MotionKeys.LeftFootDown, MotionKeys.BothFeetDown, phase)
                : MotionKeys.Ramp(.50f, .65f, phase);
            if (weight <= 0f || back == null || !HasRideBones || !back.HasRideBones) return;
            if (passengerVisual == null)
            {
                var visual = character != null ? character.VisualRoot : deformation?.transform;
                if (visual == null || visual == transform || !visual.IsChildOf(transform)) return;
                passengerVisual = visual;
                passengerVisualBase = new Pose(visual.localPosition, visual.localRotation);
                seatOnBack = null;
            }

            // Once both grips are loaded, follow the animated back as a single
            // attachment. Never write to the passenger's spine, head or legs.
            var chest = back.rideChest;
            if (chest != null && phase > MotionKeys.CarryBlendStart(limpPassenger) && seatOnBack is Pose mount)
            {
                passengerVisual.rotation = chest.rotation * mount.rotation;
                passengerVisual.position += chest.TransformPoint(mount.position) - rideHip.position;
                return;
            }

            // P09's hip-to-collar span is 31 cm. Measure both actors in metres
            // so differences in stature and Humanoid root baking cancel out.
            var facing = back.transform.rotation;
            var local = Quaternion.Inverse(facing);
            var hip = local * (back.rideHip.position - rideHip.position);
            var shoulders = local * (back.ShoulderCenter - ShoulderCenter);
            float scale = (Vector3.Distance(back.rideHip.position, back.ShoulderCenter) +
                Vector3.Distance(rideHip.position, ShoulderCenter)) / (.31f * 2f);
            var seat = limpPassenger ? new Vector3(0f, .116f, -.217f) : new Vector3(0f, .135f, -.20f);
            var shift = Vector3.Lerp(hip, shoulders, .65f) + seat * scale;
            shift.x = hip.x; // Preserve the sideways lean of the resting head.
            shift.z = Mathf.Min(shift.z, Mathf.Min(hip.z - .17f * scale, shoulders.z - .165f * scale));

            var head = local * (rideHead.position - back.rideHead.position) + shift;
            float gap = .235f * scale;
            float depth = Mathf.Sqrt(Mathf.Max(0f, gap * gap - head.x * head.x - head.y * head.y));
            shift.z -= Mathf.Max(0f, head.z + depth);
            passengerVisual.position += facing * (shift * weight);
            if (chest != null)
                seatOnBack = new Pose(chest.InverseTransformPoint(rideHip.position),
                    Quaternion.Inverse(chest.rotation) * passengerVisual.rotation);
        }
    }
}
