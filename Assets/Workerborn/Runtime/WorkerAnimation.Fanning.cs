using UnityEngine;
using Joint = UnityEngine.HumanBodyBones;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private FanStroke fan;

        internal void SetFanningReady(bool ready) => fan.Ready = ready;
        internal void FanEmbers() => fan.Tap();

        private void PoseFanningHand()
        {
            if (!humanoid || rig == null || target != (int)WorkerMotion.GroundSit || Time.time < reachUntil)
            {
                fan = default;
                return;
            }
            if (sitInput >= 0) return;
            fan.Advance(Time.unscaledDeltaTime);
            if (fan.Weight <= 0) return;
            var arm = new ArmChain(rig, false);
            if (!arm.Valid) return;
            var key = MotionKeys.Fan(fan.Phase);
            float w = MotionKeys.Ramp(0, 1, fan.Weight);
            SettleBoots(w);
            var side = transform.right;
            var forward = transform.forward;
            var up = Vector3.up;
            // Keep the breathing and the bracing hand of the seated clip.
            // Turn the palm into the air, then return with the hand edge first.
            var wrist = arm.Upper.position + (forward * key.reach + up * key.height + side * .075f) * arm.Length;
            arm.Reach(wrist, side * .65f - up * .76f - forward * .31f, w);
            var frame = transform.rotation * Quaternion.Euler(key.pitch, -9, key.roll);
            arm.OrientHand(frame * Vector3.forward, frame * Vector3.up, w);
        }

        // The P09 foot-to-toe bone slopes toward the floor in the bind pose.
        // Keep that angle when the shin lies across the opposite leg.
        private void SettleBoots(float fanWeight)
        {
            if (!humanoid || rig == null || deformation == null || !deformation.UsesMeshShapes ||
                riding || back != null || RestPose != WorkerRestPose.None || !graph.IsValid()) return;
            float w = weights[(int)WorkerMotion.GroundSit] * fanWeight;
            if (w <= 0) return;
            var library = P09AppearanceLibrary.Shared;
            foreach (bool left in BothSides)
            {
                var knee = rig.GetBoneTransform(left ? Joint.LeftLowerLeg : Joint.RightLowerLeg);
                var boot = rig.GetBoneTransform(left ? Joint.LeftFoot : Joint.RightFoot);
                if (knee == null || boot == null || !library.TryRestBone(boot.name, out var neutral)) continue;
                var shin = (boot.position - knee.position).normalized;
                float sign = left ? -1 : 1;
                float across = -Vector3.Dot(shin, transform.right) * sign;
                float amount = w * MotionKeys.Ramp(.44f, .75f, across);
                if (amount <= 0) continue;
                var forward = transform.forward - transform.right * (sign * .58f);
                var ankle = Quaternion.LookRotation(forward, -shin);
                boot.rotation = Quaternion.Slerp(boot.rotation, ankle * neutral.rotation, amount);
                var toe = rig.GetBoneTransform(left ? Joint.LeftToes : Joint.RightToes);
                if (toe == null) toe = deformation.Bone(left ? "Toes_L" : "Toes_R");
                if (toe != null && library.TryRestBone(toe.name, out var toeRest))
                    toe.rotation = Quaternion.Slerp(toe.rotation, ankle * toeRest.rotation, amount);
            }
        }
    }
}
