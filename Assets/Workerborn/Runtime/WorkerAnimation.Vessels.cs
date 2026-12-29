using UnityEngine;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private GameObject vesselProp;
        internal Transform HeldVesselRoot => vesselProp != null ? vesselProp.transform : null;
        private ItemDefinition heldVessel;
        private VesselFill vesselFill;
        private TransferMeasure vesselMeasure;
        private string vesselMaterial;
        private bool overVessel, drinkingVessel;

        internal void AimVessel(Vector3 point)
        {
            vesselTarget = point;
        }
        private Vector3 vesselTarget, vesselGrip;
        private bool reachingVessel, pouringVessel;
        private double reachTime;
        private float returnWeight;
        private ParticleSystem stream;
        private Material streamMaterial;
        private double flowDuration;
        private float drops;
        private bool powder;
        private Transform vesselHips, vesselSpine;
        private Vector3 hipsBeforeReach;
        private Quaternion spineBeforeReach;

        // A paused cooking view may evaluate the same frame repeatedly.
        // Undo only the additive offsets applied by the last vessel reach.
        private void RestoreVesselPose()
        {
            if (vesselHips != null) vesselHips.localPosition = hipsBeforeReach;
            if (vesselSpine != null) vesselSpine.localRotation = spineBeforeReach;
            vesselHips = vesselSpine = null;
        }

        private bool EquipVessel(ItemDefinition item)
        {
            if (!humanoid || rig == null || item == null || item.WorldPrefab == null) return false;
            var hand = rig.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) return false;
            ClearVessel();
            vesselProp = Instantiate(item.WorldPrefab, hand, false);
            foreach (var hit in vesselProp.GetComponentsInChildren<Collider>(true)) hit.enabled = false;
            foreach (var part in vesselProp.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = rig.gameObject.layer;
            vesselGrip = item.VesselGrip;
            vesselProp.transform.localPosition = vesselGrip;
            vesselProp.transform.localScale *= item.HeldScale;
            vesselFill = VesselFill.Attach(vesselProp, item, footingWorker?.Village?.Settings?.VesselLiquid);
            return true;
        }

        internal void ReachWithVessel(ItemDefinition item, Vector3 point, TransferMeasure measure, string material, bool station = false, bool drink = false)
        {
            if (!EquipVessel(item)) return;
            overVessel = station;
            vesselMeasure = measure;
            vesselMaterial = material;
            vesselTarget = point;
            reachingVessel = true;
            drinkingVessel = drink;
            pouringVessel = measure.Pour && !drink;
            if (pouringVessel)
            {
                powder = material == VesselContents.Snow;
                flowDuration = (double)measure.Limit / measure.Rate;
                PrepareStream(VesselGauge.Tint(material));
            }
            reachTime = Time.unscaledTimeAsDouble;
        }

        internal void StopVesselReach()
        {
            if (!reachingVessel) return;
            returnWeight = ReachWeight();
            reachingVessel = false;
            reachTime = Time.unscaledTimeAsDouble;
        }

        private float ReachWeight()
        {
            double elapsed = Time.unscaledTimeAsDouble - reachTime;
            return reachingVessel ? Mathf.SmoothStep(0, 1, (float)(elapsed / TransferMeasure.Preparation)) :
                Mathf.SmoothStep(returnWeight, 0, (float)elapsed / .32f);
        }

        private void ClearVessel()
        {
            if (vesselProp != null)
            {
                vesselProp.SetActive(false);
                Destroy(vesselProp);
            }
            if (streamMaterial != null) Destroy(streamMaterial);
            stream = null;
            streamMaterial = null;
            heldVessel = null;
            vesselFill = null;
            vesselProp = null;
            reachingVessel = false;
        }

        private void PoseVessel()
        {
            if (!reachingVessel && (vesselProp == null || heldVessel != null) &&
                footingWorker != null && footingWorker.IsLocallyControlled)
            {
                var village = footingWorker.Village;
                var entry = !riding && Gesture == WorkerGesture.None && RestPose == WorkerRestPose.None &&
                    target == (int)WorkerMotion.Idle ? village?.Hud?.HeldVessel : null;
                if (entry == null)
                {
                    if (heldVessel != null) ClearVessel();
                    return;
                }
                var item = village.Settings.FindItem(entry.ItemId);
                if (heldVessel == null || heldVessel != item || vesselProp == null)
                {
                    if (!EquipVessel(item)) return;
                    heldVessel = item;
                }
                vesselFill?.Show(entry.Condition.contents.id, entry.Condition.contents.ml, entry.Spec.CapacityMl);
                if (village.CameraRig?.KitchenFocus == null)
                {
                    HoldAtWaist();
                    return;
                }
            }
            if (vesselProp == null) return;
            bool resting = heldVessel != null;
            float weight = resting ? 0 : ReachWeight();
            if (rig == null || !humanoid || !resting && !reachingVessel && weight <= 0 || target != (int)WorkerMotion.Idle)
            {
                ClearVessel();
                return;
            }

            void HoldAtWaist()
            {
                var handBone = rig.GetBoneTransform(HumanBodyBones.RightHand);
                var direction = transform.forward;
                var rest = rig.GetBoneTransform(HumanBodyBones.Hips).position + direction * .3f +
                    Vector3.up * .18f + transform.right * .22f;
                ReachLimb(rig.GetBoneTransform(HumanBodyBones.RightUpperArm),
                    rig.GetBoneTransform(HumanBodyBones.RightLowerArm), handBone, rest, transform.right - direction * .5f);
                vesselProp.transform.rotation = Quaternion.LookRotation(direction);
                vesselProp.transform.position = handBone.position + vesselProp.transform.rotation * vesselGrip;
            }

            Transform Bone(HumanBodyBones bone) => rig.GetBoneTransform(bone);
            var hip = Bone(HumanBodyBones.Hips);
            var spine = Bone(HumanBodyBones.Spine);
            var shoulder = Bone(HumanBodyBones.RightUpperArm);
            var elbow = Bone(HumanBodyBones.RightLowerArm);
            var hand = Bone(HumanBodyBones.RightHand);
            var left = Bone(HumanBodyBones.LeftFoot);
            var right = Bone(HumanBodyBones.RightFoot);
            if (hip == null || left == null || right == null || spine == null || shoulder == null || elbow == null || hand == null)
                return;

            if (reachingVessel && vesselFill != null)
            {
                int moved = vesselMeasure.Amount(Time.unscaledTimeAsDouble - reachTime);
                vesselFill.Show(vesselMaterial, vesselMeasure.Remaining(moved), vesselMeasure.Capacity);
            }
            var hearth = footingWorker != null && footingWorker.IsLocallyControlled ?
                footingWorker.Village?.CameraRig?.KitchenFocus : null;
            bool sip = !resting && drinkingVessel;

            // Keep both ankles at their animated contacts while lowering the hips.
            var l = left.position;
            var r = right.position;
            var lr = left.rotation;
            var rr = right.rotation;
            float height = Mathf.Abs(hip.position.y - .5f * (l.y + r.y));
            Vector3 forward = transform.forward;
            float lower = MotionKeys.Ramp(0, .76f, weight);
            float tiltWeight = MotionKeys.Ramp(.58f, 1f, weight);
            var arc = (Vector3.up * .078f + transform.right * .027f) * (4 * weight * (1 - weight));
            float bend = lower * (pouringVessel ? .44f : 1) *
                Mathf.Clamp01(1 - (vesselTarget.y - transform.position.y) * .8f);
            if (hearth != null) bend = Mathf.Lerp(.4f, sip ? 0 : pouringVessel ? .57f : .78f, lower);
            vesselHips = hip;
            hipsBeforeReach = hip.localPosition;
            vesselSpine = spine;
            spineBeforeReach = spine.localRotation;
            hip.position -= height * bend * (Vector3.up * .45f + forward * .145f - transform.right * .045f);
            ReachLimb(Bone(HumanBodyBones.LeftUpperLeg), Bone(HumanBodyBones.LeftLowerLeg), left, l, forward - transform.right * .24f);
            ReachLimb(Bone(HumanBodyBones.RightUpperLeg), Bone(HumanBodyBones.RightLowerLeg), right, r, forward + transform.right * .24f);
            left.rotation = lr;
            right.rotation = rr;
            spine.rotation = Quaternion.AngleAxis(53 * bend, transform.right) * spine.rotation;
            var prop = vesselProp.transform;
            if (hearth != null)
            {
                // Keep the selected vessel beside the rim, including during
                // the approach and return, so the user can see both levels.
                var rest = hearth.Rim + transform.right * .30f - forward * .18f + Vector3.up * .11f;
                var contact = sip ? (EyePosition ?? Bone(HumanBodyBones.Head).position) + forward * .31f -
                        Vector3.up * .12f + transform.right * .04f :
                    pouringVessel ? vesselTarget + transform.right * .17f - forward * .19f + Vector3.up * .26f :
                    vesselTarget - Vector3.up * .022f;
                float tilt = sip ? -68 : pouringVessel ? 102 : 0;
                var rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(tilt * tiltWeight, 0, 0);
                var bowl = Vector3.Lerp(rest, contact, weight) + arc;
                var goal = bowl - rotation * vesselGrip;
                ReachLimb(shoulder, elbow, hand, goal, transform.right - forward * .5f);
                prop.SetPositionAndRotation(bowl, rotation);
            }
            else
            {
                var grip = overVessel ? vesselTarget + Vector3.up * (pouringVessel ? .31f : -.025f) :
                    vesselTarget + Vector3.up * (pouringVessel ? .78f : .09f) + transform.right * .085f;
                grip -= forward * vesselGrip.z;
                ReachLimb(shoulder, elbow, hand, Vector3.Lerp(hand.position, grip, weight) + arc, transform.right - forward * .5f);
                prop.rotation = Quaternion.LookRotation(forward) *
                    Quaternion.Euler(pouringVessel ? 112 * tiltWeight : 16 * (1 - weight), 0, -8);
                prop.position = hand.position + prop.rotation * vesselGrip;
                if (overVessel && !pouringVessel)
                {
                    // Dip the bowl of the utensil through the surface, keeping the
                    // handle at the grasp point during the approach.
                    var contact = vesselTarget - Vector3.up * .022f;
                    prop.position = Vector3.Lerp(prop.position, contact, weight);
                    ReachLimb(shoulder, elbow, hand, prop.position - prop.rotation * vesselGrip, transform.right - forward * .5f);
                }
            }
            double pouringTime = Time.unscaledTimeAsDouble - reachTime - TransferMeasure.Preparation;
            if (stream != null && reachingVessel && pouringTime >= 0 && pouringTime < flowDuration)
                PourFrom(hearth != null && vesselFill != null ? vesselFill.Rim : prop.position);
        }

        private void PrepareStream(Color color)
        {
            var shader = Resources.Load<Shader>("VesselStream");
            if (shader == null) return;
            var node = new GameObject("Pour");
            node.transform.SetParent(vesselProp.transform, false);
            node.layer = vesselProp.layer;
            stream = node.AddComponent<ParticleSystem>();
            stream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = stream.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.useUnscaledTime = true;
            main.startColor = color;
            main.startSize = powder ? .044f : .033f;
            main.gravityModifier = 1;
            main.maxParticles = 96;
            var emission = stream.emission;
            emission.enabled = false;
            var shape = stream.shape;
            shape.enabled = false;
            streamMaterial = new Material(shader);
            stream.GetComponent<ParticleSystemRenderer>().sharedMaterial = streamMaterial;
            drops = 0;
            stream.Play();
        }

        private void PourFrom(Vector3 lip)
        {
            float height = Mathf.Max(0, lip.y - vesselTarget.y);
            const float speed = .6f;
            float gravity = Mathf.Max(.1f, -Physics.gravity.y);
            float fallTime = (Mathf.Sqrt(speed * speed + 2 * gravity * height) - speed) / gravity;
            if (fallTime < .01f) return;
            float frequency = powder ? 38 : 125;
            drops += frequency * Mathf.Min(Time.unscaledDeltaTime, .1f);
            while (drops >= 1)
            {
                // Distribute samples along the same ballistic arc on slower frames.
                float age = (drops - 1) / frequency;
                drops--;
                Vector3 drift = Vector3.ProjectOnPlane(vesselTarget - lip, Vector3.up) / fallTime;
                if (powder) drift += transform.right * (.15f * Mathf.Sin((float)stream.particleCount * 4));
                stream.Emit(new ParticleSystem.EmitParams
                {
                    position = lip + drift * age - Vector3.up * ((speed + .5f * gravity * age) * age),
                    velocity = drift - Vector3.up * (speed + gravity * age),
                    startLifetime = Mathf.Max(.01f, fallTime - age)
                }, 1);
            }
        }

        private static void ReachLimb(Transform upper, Transform lower, Transform tip, Vector3 goal, Vector3 pole)
        {
            if (upper == null || lower == null) return;
            float a = Vector3.Distance(upper.position, lower.position);
            float b = Vector3.Distance(lower.position, tip.position);
            var axis = goal - upper.position;
            if (a < .001f || b < .001f || axis.sqrMagnitude < .00001f) return;
            float length = Mathf.Clamp(axis.magnitude, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            axis.Normalize();
            float along = (a * a - b * b + length * length) / (2 * length);
            var bend = Vector3.ProjectOnPlane(pole, axis).normalized * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, axis * along + bend) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(tip.position - lower.position, goal - lower.position) * lower.rotation;
        }
    }
}
