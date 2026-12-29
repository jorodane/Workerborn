using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private CharacterEmote emote;
        private float emoteStartedAt;
        private int nextEmoteId, shownRemoteEmoteId;
        private bool hasPointingArm;
        private Vector3 pointTarget;
        private float pointWeight;

        internal bool CanPlayEmote => graph.IsValid() && humanoid && !carrying && !riding && !IsStandingUp &&
            RestPose == WorkerRestPose.None && Gesture == WorkerGesture.None;
        internal Vector3? PointingTarget => emote.gesture == (int)ConversationGesture.Point ? pointTarget : (Vector3?)null;

        internal CharacterEmote CurrentEmote
        {
            get
            {
                var pose = emote;
                pose.elapsed = Time.time - emoteStartedAt;
                return pose.Validated();
            }
        }

        internal int PlayEmote(ConversationGesture gesture, AnimationClip clip, float seconds, Vector3 point)
        {
            nextEmoteId = nextEmoteId == int.MaxValue ? 1 : nextEmoteId + 1;
            var pose = new CharacterEmote
            {
                id = nextEmoteId, gesture = (int)gesture, seconds = clip != null ? Mathf.Min(seconds, clip.length) : seconds,
                x = point.x, y = point.y, z = point.z
            };
            return StartEmote(pose.Validated(), clip) ? nextEmoteId : 0;
        }

        internal void PresentEmote(CharacterEmote pose, AnimationClip clip)
        {
            pose = pose.Validated();
            if (pose.id == 0)
            {
                StopEmote();
                shownRemoteEmoteId = 0;
            }
            else if (pose.id != shownRemoteEmoteId && StartEmote(pose, clip))
                shownRemoteEmoteId = pose.id;
        }

        private bool StartEmote(CharacterEmote pose, AnimationClip clip)
        {
            if (pose.id == 0 || !CanPlayEmote)
                return false;
            var gesture = (ConversationGesture)pose.gesture;
            bool pointing = gesture == ConversationGesture.Point;
            if (pointing ? !hasPointingArm : clip == null)
                return false;

            StopEmote();
            if (pointing)
                pointTarget = new Vector3(pose.x, pose.y, pose.z);
            else
                StartConversationClip(clip, headOnly: gesture == ConversationGesture.Nod);
            emote = pose;
            emoteStartedAt = Time.time - pose.elapsed;
            SampleConversation();
            return true;
        }

        internal void StopEmote(int id = 0)
        {
            if (id != 0 && id != emote.id)
                return;
            emote = default;
            showingConversationGesture = false;
            if (conversationPose.IsValid())
                conversationPose.SetSpeed(0d);
        }

        private float EmotePhase => emote.id == 0 ? 0 : Mathf.Clamp01((Time.time - emoteStartedAt) / emote.seconds);

        private void SampleConversation()
        {
            if (!showingConversationGesture || !conversationPose.IsValid()) return;
            var sample = MotionKeys.Conversation((ConversationGesture)emote.gesture, EmotePhase);
            conversationPose.SetTime(sample * conversationPose.GetAnimationClip().length);
        }

        private void UpdateEmote()
        {
            if (emote.id != 0 && (!CanPlayEmote || target == Work || Time.time - emoteStartedAt >= emote.seconds))
                StopEmote();
            SampleConversation();
            if (conversationPose.IsValid())
                BlendUpperBody(ConversationLayer, showingConversationGesture);
        }

        private PointingArm BindPointingArm()
        {
            var upper = rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var lower = rig.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var hand = rig.GetBoneTransform(HumanBodyBones.RightHand);
            hasPointingArm = upper != null && lower != null && hand != null;
            return hasPointingArm ? new PointingArm
            {
                Upper = rig.BindStreamTransform(upper),
                Lower = rig.BindStreamTransform(lower),
                Hand = rig.BindStreamTransform(hand)
            } : default;
        }

        private struct PointingArm
        {
            public TransformStreamHandle Upper, Lower, Hand;

            public void Aim(AnimationStream stream, Quaternion bodyRotation, Vector3 point, float weight)
            {
                if (weight <= 0f || !stream.isHumanStream || !Upper.IsValid(stream) || !Lower.IsValid(stream) || !Hand.IsValid(stream))
                    return;
                Vector3 shoulder = Upper.GetPosition(stream);
                Vector3 elbow = Lower.GetPosition(stream);
                Vector3 wrist = Hand.GetPosition(stream);
                float reach = .97f * (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist));
                Vector3 aim = Quaternion.Inverse(bodyRotation) * (point - shoulder);
                float horizontal = new Vector2(aim.x, aim.z).magnitude;
                float yaw = Mathf.Clamp(Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, -80f, 110f);
                float pitch = Mathf.Clamp(-Mathf.Atan2(aim.y, horizontal) * Mathf.Rad2Deg, -45f, 55f);
                Vector3 direction = bodyRotation * Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
                Vector3 bend = Vector3.ProjectOnPlane(bodyRotation * new Vector3(.45f, -1f, 0f), direction).normalized;

                var human = stream.AsHuman();
                const AvatarIKGoal hand = AvatarIKGoal.RightHand;
                human.SetGoalPosition(hand, shoulder + direction * reach);
                human.SetGoalWeightPosition(hand, weight);
                human.SetGoalRotation(hand, Quaternion.FromToRotation(wrist - elbow, direction) * human.GetGoalRotationFromPose(hand));
                human.SetGoalWeightRotation(hand, weight);
                human.SetHintPosition(AvatarIKHint.RightElbow, shoulder + (direction * .5f + bend * .35f) * reach);
                human.SetHintWeightPosition(AvatarIKHint.RightElbow, weight);
                human.SolveIK();

                SetFinger(human, HumanPartDof.RightIndex, .7f, weight);
                SetFinger(human, HumanPartDof.RightMiddle, -.8f, weight);
                SetFinger(human, HumanPartDof.RightRing, -.8f, weight);
                SetFinger(human, HumanPartDof.RightLittle, -.8f, weight);
            }

            private static void SetFinger(AnimationHumanStream human, HumanPartDof finger, float stretch, float weight)
            {
                SetMuscle(FingerDof.ProximalDownUp);
                SetMuscle(FingerDof.IntermediateCloseOpen);
                SetMuscle(FingerDof.DistalCloseOpen);

                void SetMuscle(FingerDof joint)
                {
                    var handle = new MuscleHandle(finger, joint);
                    human.SetMuscle(handle, Mathf.Lerp(human.GetMuscle(handle), stretch, weight));
                }
            }
        }
    }
}
