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
            workshopClip = clip;
            workshopPhase = phase;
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
            if (back != null)
            {
                UpdatePassengerMotion();
                return;
            }
            if (footingWorker != null && footingWorker.Passenger != null) return;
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
                else if (target == (int)WorkerMotion.Idle) clip = workshopClip;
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
