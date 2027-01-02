using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private CharacterActionClips actions;
        private AnimationClipPlayable interactionPose, supportPose;
        private AvatarMask supportMask;
        private AnimationClip workshopClip;
        private float workshopPhase;
        private FanStroke fan;

        internal void SetFanningReady(bool ready) => fan.Ready = ready;
        internal void FanEmbers() => fan.Tap();

        internal void SetWorkshopClip(AnimationClip clip, float phase = 0)
        {
            handPoint = null;
            workshopClip = clip;
            workshopPhase = phase;
        }

        private Vector3? handPoint;
        internal void GuideHand(Vector3? point) => handPoint = point;

        // The animation supplies the torso, grip and elbow plane. Solve the two arm
        // segments after sampling. Never lengthen a bone to reach across a wide loom.
        private void ReachWorkpiece()
        {
            if (!handPoint.HasValue || !humanoid || rig == null || riding || target != (int)WorkerMotion.Idle) return;
            Vector3 point = handPoint.Value;
            bool left = Vector3.Dot(point - transform.position, transform.right) < -.11f;
            var arm = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var forearm = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var palm = rig.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (arm == null || forearm == null || palm == null) return;
            Vector3 dir = point - arm.position;
            float a = Vector3.Distance(arm.position,forearm.position);
            float b = Vector3.Distance(forearm.position,palm.position);
            if (dir.sqrMagnitude < .001f || a < .02f || b < .02f) return;
            float length = Mathf.Clamp(dir.magnitude,Mathf.Abs(a-b)+.005f,a+b-.005f);
            dir.Normalize();
            float reach = (a*a-b*b+length*length)/(2*length);
            var bend = Vector3.ProjectOnPlane(Vector3.down + transform.right*(left ? -.65f : .65f),dir).normalized;
            Vector3 elbow = dir*reach + bend*Mathf.Sqrt(Mathf.Max(0,a*a-reach*reach));
            Vector3 wrist = arm.position + dir*length;
            arm.rotation = Quaternion.FromToRotation(forearm.position-arm.position,elbow) * arm.rotation;
            forearm.rotation = Quaternion.FromToRotation(palm.position-forearm.position,wrist-forearm.position) * forearm.rotation;
        }

        private void SampleInteraction(AnimationClip clip, float phase, float weight, bool upperOnly = false)
        {
            if (!humanoid || !upperBodyLayers.IsValid()) return;
            int layer = upperOnly ? SupportLayer : InteractionLayer;
            if (weight <= 0 || clip == null)
            {
                upperBodyLayers.SetInputWeight(layer, 0f);
                return;
            }
            ref var input = ref (upperOnly ? ref supportPose : ref interactionPose);
            if (!input.IsValid() || input.GetAnimationClip() != clip)
            {
                BindLayerClip(ref input, layer, clip);
                input.SetSpeed(0);
                if (upperOnly && supportMask == null)
                {
                    supportMask = UpperBodyMask(AvatarMaskBodyPart.Body);
                    supportMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
                    upperBodyLayers.SetLayerMaskFromAvatarMask(SupportLayer, supportMask);
                }
            }
            input.SetTime(clip.length * Mathf.Clamp01(phase));
            upperBodyLayers.SetInputWeight(layer, Mathf.Clamp01(weight));
        }

        private void ResetInteractionWeights()
        {
            if (!upperBodyLayers.IsValid()) return;
            upperBodyLayers.SetInputWeight(InteractionLayer, 0f);
            upperBodyLayers.SetInputWeight(SupportLayer, 0f);
        }

        private void UpdateInteraction()
        {
            if (!humanoid || actions == null) return;
            ClearHandContact();
            if (back != null || footingWorker != null && footingWorker.Passenger != null) return;
            ResetInteractionWeights();
            bool tending = Time.time < reachUntil;
            if (target != (int)WorkerMotion.GroundSit || tending) fan = default;
            if (riding || RestPose != WorkerRestPose.None || Gesture != WorkerGesture.None) return;
            if (target == (int)WorkerMotion.GroundSit)
            {
                if (sitInput >= 0)
                {
                    reachStarted = Time.time;
                    return;
                }
                if (tending) SampleSeatedReach();
                else
                {
                    fan.Advance(Time.unscaledDeltaTime);
                    SampleInteraction(actions.fanEmbers, fan.Phase, fan.Weight, upperOnly: true);
                }
                return;
            }
            if (target != (int)WorkerMotion.Idle || sitInput >= 0) return;
            if (workshopClip != null)
                SampleInteraction(workshopClip, workshopPhase, 1);
            else
                SampleVessel();
        }

        private AnimationClip stationToolClip;
        private GameObject stationTool;

        private void ClearStationTool()
        {
            if (stationTool != null)
            {
                stationTool.SetActive(false);
                Destroy(stationTool);
            }
            stationTool = null;
            stationToolClip = null;
        }

        private void UpdateStationTool()
        {
            if (actions == null || !humanoid || !graph.IsValid()) return;
            AnimationClip clip = null;
            if (!riding && RestPose == WorkerRestPose.None && Gesture == WorkerGesture.None && sitInput < 0)
            {
                if (target == Work && !timedWork) clip = clips[Work].GetAnimationClip();
                else if (target == (int)WorkerMotion.Idle && !handPoint.HasValue) clip = workshopClip;
                else if (target == (int)WorkerMotion.GroundSit && Time.time < reachUntil) clip = seatedTask;
            }
            if (clip == stationToolClip) return;
            ClearStationTool();
            stationToolClip = clip;
            if (clip == null) return;
            var prop = actions.ToolFor(clip);
            if (prop != null)
            {
                var socket = rig.GetBoneTransform(HumanBodyBones.RightHand)?.Find("Weapon_Target_Hand_R");
                if (socket == null) return;
                stationTool = Instantiate(prop, socket, false);
                stationTool.transform.SetLocalPositionAndRotation(new Vector3(0, .0065f, -.019f), Quaternion.Euler(180, 0, 0));
                if (actions.toolMaterial != null)
                    foreach (var renderer in stationTool.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterial = actions.toolMaterial;
            }
            else if (character != null && clip == footingWorker?.Village?.Settings?.Timber?.Split)
                stationTool = CharacterAssembler.AttachPart(actions.splittingAxe, rig.transform, appearance: character.Appearance, optional: true);
            if (stationTool != null)
                foreach (var child in stationTool.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = rig.gameObject.layer;
        }

        private void ClearInteraction()
        {
            if (supportMask != null) Destroy(supportMask);
            supportMask = null;
            interactionPose = supportPose = default;
            workshopClip = null;
        }
    }
}
