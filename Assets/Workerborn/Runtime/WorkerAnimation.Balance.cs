using UnityEngine;
using UnityEngine.Playables;
using Joint = UnityEngine.HumanBodyBones;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private Vector3? pickPoint;
        private FanStroke fan;
        private VillageMount saddle;
        private Transform shiftedHip;
        private Transform posedSpine;
        private Quaternion neutralSpine;
        private Vector3 unshiftedHip;

        // The animator does not necessarily key the hip translation. Undo
        // overrides in reverse application order before evaluating a new pose.
        private void RestorePose()
        {
            hands?.Restore();
            RestoreCarryHips();
            RestoreSeatedSpine();
            if (posedSpine != null) posedSpine.localRotation = neutralSpine;
            posedSpine = null;
            if (shiftedHip != null) shiftedHip.localPosition = unshiftedHip;
            shiftedHip = null;
        }

        private void SaveBalance(Transform hip)
        {
            if (shiftedHip != null) return;
            shiftedHip = hip;
            unshiftedHip = hip.localPosition;
        }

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
        private void SettleBoots()
        {
            if (!humanoid || rig == null || deformation == null || !deformation.UsesMeshShapes ||
                riding || back != null || RestPose != WorkerRestPose.None || !graph.IsValid()) return;
            float w = weights[(int)WorkerMotion.GroundSit];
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

        // Use the animated feet as constraints, including whichever foot is
        // already in the air. Never snap both soles to the ground during a step.
        private void ShiftWeight(Transform hips, Transform left, Transform right, Vector3 offset, float yaw, float knees)
        {
            if (offset.sqrMagnitude < .0000001f && Mathf.Abs(yaw) < .001f) return;
            var l = left.position;
            var r = right.position;
            var lr = left.rotation;
            var rr = right.rotation;
            var axis = transform.forward;
            var side = transform.right;
            var lt = rig.GetBoneTransform(Joint.LeftUpperLeg);
            var rt = rig.GetBoneTransform(Joint.RightUpperLeg);
            var lk = rig.GetBoneTransform(Joint.LeftLowerLeg);
            var rk = rig.GetBoneTransform(Joint.RightLowerLeg);
            if (lt == null || rt == null || lk == null || rk == null) return;
            Vector3 Pole(Transform knee, Transform thigh, Vector3 ankle, float sign)
            {
                var bend = Vector3.ProjectOnPlane(knee.position - thigh.position, ankle - thigh.position);
                var ahead = axis + side * (sign * knees);
                return bend.sqrMagnitude < .0001f ? ahead : bend.normalized + ahead * (.2f + knees);
            }
            var a = Pole(lk, lt, l, -1);
            var b = Pole(rk, rt, r, 1);
            SaveBalance(hips);
            hips.SetPositionAndRotation(hips.position + offset, Quaternion.AngleAxis(yaw, Vector3.up) * hips.rotation);
            ReachLimb(lt, lk, left, l, a);
            ReachLimb(rt, rk, right, r, b);
            left.rotation = lr;
            right.rotation = rr;
        }

        private void PosePick(Transform hips, Transform spine, Transform left, Transform right, float phase, float scale)
        {
            var forward = transform.forward;
            var side = transform.right;
            var point = pickPoint.Value;
            float low = 1 - MotionKeys.Ramp(.15f, 1.03f, (point.y - transform.position.y) / scale);
            float squat = MotionKeys.Beat(phase, .018f, .35f, .55f, .94f);
            float lean = MotionKeys.Beat(phase, .081f, .39f, .535f, .83f);
            float pick = MotionKeys.Beat(phase, .138f, .423f, .525f, .85f);
            float pull = MotionKeys.Beat(phase, .52f, .666f, .695f, .856f);
            float sign = Vector3.Dot(point - hips.position, side) < -.06f * scale ? -1 : 1;
            var arm = new ArmChain(rig, sign < 0);
            var brace = new ArmChain(rig, sign > 0);
            if (!arm.Valid || !brace.Valid) return;
            float lateral = Mathf.Clamp(Vector3.Dot(point - hips.position, side) / scale, -.055f, .055f);
            var shift = side * lateral + forward * (.105f - .036f * low)
                - Vector3.up * (.064f + .434f * low);
            ShiftWeight(hips, left, right, shift * (scale * squat), -9 * sign * squat, .53f * squat);
            var head = rig.GetBoneTransform(Joint.Head);
            float pitch = (9 + 41 * low) * lean;
            spine.rotation = Quaternion.AngleAxis(pitch, side) * spine.rotation;
            if (head != null)
                head.rotation = Quaternion.AngleAxis(14 * squat - .45f * pitch, side) * head.rotation;
            var palm = (forward - Vector3.up * (.4f + low)).normalized;
            var goal = point - palm * arm.PalmLength + Vector3.up * (.026f * scale);
            if (arm.Shoulder != null)
            {
                var guide = Quaternion.FromToRotation(arm.Upper.position - arm.Shoulder.position,
                    goal - arm.Shoulder.position);
                arm.Shoulder.rotation = Quaternion.RotateTowards(Quaternion.identity, guide, 23 * pick)
                    * arm.Shoulder.rotation;
            }
            goal += (Vector3.up * .146f - forward * .107f) * (scale * pull);
            arm.Place(goal, side, pick);
            arm.FacePalmDown(palm, pick);
            var knee = rig.GetBoneTransform(sign > 0 ? Joint.LeftLowerLeg : Joint.RightLowerLeg);
            if (knee == null) return;
            var rest = knee.position + (Vector3.up * .074f - forward * .063f) * scale;
            brace.Place(rest, side, squat * low);
            brace.FacePalmDown(forward, squat * low);
        }

        private void PoseBalance()
        {
            if (!humanoid || rig == null || !graph.IsValid() || RestPose != WorkerRestPose.None || back != null ||
                footingWorker != null && footingWorker.Passenger != null ||
                sitInput >= 0 || (target == Work && workGrip != ToolGrip.None) || vesselProp != null) return;
            var spine = rig.GetBoneTransform(Joint.Spine);
            if (spine == null) return;
            var side = transform.right;
            var forward = transform.forward;
            if (riding)
            {
                if (saddle != null)
                {
                    saddle.RiderBalance(out float pitch, out float roll);
                    spine.rotation = Quaternion.AngleAxis(pitch, side) * Quaternion.AngleAxis(roll, forward) * spine.rotation;
                }
                return;
            }
            var hip = rig.GetBoneTransform(Joint.Hips);
            var left = rig.GetBoneTransform(Joint.LeftFoot);
            var right = rig.GetBoneTransform(Joint.RightFoot);
            if (hip == null || left == null || right == null) return;
            float scale = Mathf.Max(.1f, Mathf.Abs(hip.lossyScale.y));
            float press = Mathf.Clamp((left.position.y - right.position.y) / (.068f * scale), -1, 1);
            float speed = weights[(int)WorkerMotion.Walk] + weights[(int)WorkerMotion.Run];
            float gait = press * speed;
            float rollWeight = weights[(int)WorkerMotion.Run];
            float breath = Mathf.Sin(Time.time * 1.74f);
            float x = gait * (.016f + .007f * rollWeight);
            float drop = Mathf.Abs(gait) * (.009f + .007f * rollWeight);
            float z = 0, twist = 3.5f * gait, knee = .12f;
            float lean = (1 - speed) * .87f * breath + rollWeight * 3;
            float counter = -twist * 1.65f;
            float t = gestureClock;
            if (target >= (int)WorkerMotion.GroundSit)
            {
                if (Time.time < reachUntil) return;
                x = z = drop = twist = 0;
            }
            if (StandingTurnAngle != 0 && target == (int)WorkerMotion.Idle)
            {
                float shift = MotionKeys.Beat(StandingTurnProgress, 0, .23f, .33f, .69f) -
                    .65f * MotionKeys.Beat(StandingTurnProgress, .47f, .75f, .83f, 1);
                x = -.026f * Mathf.Sign(StandingTurnAngle) * shift;
                drop = .019f * Mathf.Abs(shift);
                counter = Mathf.Clamp(StandingTurnAngle, -80, 80) * shift * .075f;
            }
            if (target == Work && workGrip == ToolGrip.None)
            {
                float phase = timedWork ? strikePhase : Mathf.Repeat((float)clips[Work].GetTime() / lengths[Work], 1);
                if (pickPoint.HasValue && timedWork)
                {
                    PosePick(hip, spine, left, right, phase, scale);
                    return;
                }
                float squat = MotionKeys.Beat(phase, .03f, .32f, .58f, .91f);
                float pull = MotionKeys.Beat(phase, .49f, .65f, .72f, .96f);
                x = .034f * squat - .015f * pull;
                drop = .056f * squat;
                z = -.028f * squat;
                knee = .45f * squat;
                twist = -6 * squat;
                lean = 5 * squat - 6 * pull;
                counter = -4 * squat + 8 * pull;
            }
            if (emote.id != 0)
            {
                float stress = MotionKeys.Beat(EmotePhase, 0, .17f, .33f, .9f);
                switch ((ConversationGesture)emote.gesture)
                {
                    case ConversationGesture.Wave: counter += 5 * stress; lean -= 3 * stress; break;
                    case ConversationGesture.Nod: lean += 2 * stress; break;
                    case ConversationGesture.Talk: lean += 3 * stress; counter -= 4 * stress; break;
                    case ConversationGesture.Point:
                        // The pointing job already aimed the wrist and elbow.
                        return;
                }
            }
            switch (Gesture)
            {
                case WorkerGesture.Jump:
                    float tuck = MotionKeys.Beat(t, .18f, .37f, .57f, .76f);
                    float land = MotionKeys.Beat(t, .68f, .8f, .84f, 1);
                    float spring = MotionKeys.Beat(t, 0, .09f, .12f, .24f);
                    x = z = twist = counter = 0;
                    drop = .033f * spring + .058f * land;
                    lean = 7 * spring - 4 * tuck + 10 * land;
                    knee = .38f * (spring + land);
                    break;
                case WorkerGesture.GatherSuccess:
                    drop += .041f * MotionKeys.Beat(t, 0, .18f, .22f, .4f);
                    lean -= 6 * MotionKeys.Beat(t, .2f, .47f, .61f, 1);
                    break;
                case WorkerGesture.GatherFailure:
                    float sag = MotionKeys.Beat(t, .28f, .58f, .74f, 1);
                    lean += 9 * sag;
                    drop += .028f * sag;
                    break;
                case WorkerGesture.TimberToss:
                    float load = MotionKeys.Beat(t, 0, .19f, .26f, .44f);
                    float follow = MotionKeys.Beat(t, .33f, .53f, .58f, .94f);
                    drop += .068f * load + .035f * follow;
                    z += .047f * follow - .035f * load;
                    lean += 12 * follow - 7 * load;
                    knee += .35f * load;
                    break;
                case WorkerGesture.Eat:
                    lean += 4 * MotionKeys.Beat(t, .145f, .36f, .67f, .83f);
                    break;
            }
            bool support = carrying && Gesture == WorkerGesture.None;
            if (support)
            {
                drop += .021f + .012f * Mathf.Abs(gait);
                lean -= 3.5f;
                counter *= .53f;
            }
            var a = support ? new ArmChain(rig, true) : default;
            var b = support ? new ArmChain(rig, false) : default;
            var la = a.Valid ? a.Hand.position : default;
            var rb = b.Valid ? b.Hand.position : default;
            ShiftWeight(hip, left, right, (side * x + forward * z - Vector3.up * drop) * scale, twist, knee);
            spine.rotation = Quaternion.AngleAxis(lean, side) * Quaternion.AngleAxis(counter, Vector3.up) * spine.rotation;
            if (a.Valid && b.Valid)
            {
                a.Reach(la, -side - Vector3.up, 1);
                b.Reach(rb, side - Vector3.up, 1);
            }
        }
    }
}
