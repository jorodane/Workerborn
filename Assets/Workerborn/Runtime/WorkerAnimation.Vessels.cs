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
        private Quaternion vesselRotation;
        private bool usingLadle;
        // P09 right-hand space, at the centre of a 21 mm shaft across the fingers.
        internal static readonly Vector3 LadlePalm = new Vector3(.0345f, .057f, .002f);
        private Vector3 palmOffset, wristToVessel;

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
            usingLadle = item.Id == ItemIds.Ladle;
            if (usingLadle)
            {
                palmOffset = Vector3.Scale(LadlePalm, hand.lossyScale);
                vesselGrip = Vector3.Scale(vesselGrip, hand.lossyScale);
            }
            vesselProp.transform.localScale *= item.HeldScale;
            PoseVessel(transform.rotation);
            vesselProp.transform.SetPositionAndRotation(hand.position + wristToVessel, vesselRotation);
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
            return reachingVessel ? Mathf.Clamp01((float)(elapsed / TransferMeasure.Preparation)) :
                Mathf.Lerp(returnWeight, 0, (float)elapsed / .32f);
        }

        private void ClearVessel()
        {
            if (usingLadle)
            {
                SetLadleGrip(false);
                usingLadle = false;
            }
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

        private void PoseVessel(Quaternion rotation)
        {
            vesselRotation = rotation;
            wristToVessel = rotation * vesselGrip;
            if (!usingLadle) return;
            // The thumb points along the shaft, the fingers wrap beneath it.
            var wrist = vesselRotation * Quaternion.AngleAxis(180f, Vector3.forward);
            SetLadleGrip(true, wrist);
            wristToVessel += wrist * palmOffset;
        }

        private void SampleVessel()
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
            }
            if (vesselProp == null) return;
            bool resting = heldVessel != null;
            float phase = resting ? 0 : ReachWeight();
            if (!resting && !reachingVessel && phase <= 0)
            {
                ClearVessel();
                return;
            }
            var hearth = footingWorker != null && footingWorker.IsLocallyControlled ?
                footingWorker.Village?.CameraRig?.KitchenFocus : null;
            if (resting)
            {
                var hold = actions.vesselHold;
                if (hold != null)
                    SampleInteraction(hold, Mathf.Repeat(Time.unscaledTime / hold.length, 1), 1, upperOnly: true);
                PoseVessel(transform.rotation);
                if (hearth != null)
                    SetHandContact(false, hearth.Rim + transform.right * .30f - transform.forward * .18f +
                        Vector3.up * .11f - wristToVessel, 1f);
                return;
            }

            float weight = Mathf.Clamp01(phase * 4f);
            float tilt = Mathf.InverseLerp(.61f, 1f, phase);
            if (drinkingVessel)
            {
                // The source take includes lowering the cup. Hold its sipping pose during the transfer.
                float sip = reachingVessel ? phase * .5f : returnWeight >= 1f ? 1f - phase * .5f : phase * .5f;
                SampleInteraction(actions.drink, sip, weight, upperOnly: true);
                PoseVessel(transform.rotation * Quaternion.Euler(-68f * tilt, 0, 0));
                return;
            }

            var clip = pouringVessel ? actions.vesselPour :
                overVessel || hearth != null ? actions.vesselDip : actions.scoopSnow;
            SampleInteraction(clip, phase, weight);
            var rotation = usingLadle && pouringVessel
                ? Quaternion.AngleAxis(102f * tilt, Vector3.forward)
                : Quaternion.Euler((pouringVessel ? 102 : overVessel ? 0 : -17) * tilt, 0, 0);
            PoseVessel(transform.rotation * rotation);
            // A ground click selects a patch of snow. Only the rim of a container
            // is a hand target, since the click itself may be well outside arm's reach.
            if (!overVessel && hearth == null) return;
            var contact = vesselTarget + (pouringVessel
                ? transform.right * .17f - transform.forward * .19f + Vector3.up * .26f
                : Vector3.down * .022f);
            SetHandContact(false, contact - wristToVessel, Mathf.InverseLerp(.53f, 1f, phase));
        }

        // The stream starts at the actual rim after graph evaluation. Never move the skeleton here.
        private void UpdateVesselProp()
        {
            if (vesselProp == null) return;
            if (target != (int)WorkerMotion.Idle || riding || RestPose != WorkerRestPose.None ||
                Gesture != WorkerGesture.None || workshopClip != null || actions == null)
            {
                ClearVessel();
                return;
            }
            var prop = vesselProp.transform;
            Vector3 grip = usingLadle ? prop.parent.TransformPoint(LadlePalm) : prop.parent.position;
            prop.SetPositionAndRotation(grip + vesselRotation * vesselGrip, vesselRotation);
            if (reachingVessel && vesselFill != null)
            {
                int moved = vesselMeasure.Amount(Time.unscaledTimeAsDouble - reachTime);
                vesselFill.Show(vesselMaterial, vesselMeasure.Remaining(moved), vesselMeasure.Capacity);
            }
            double pouringTime = Time.unscaledTimeAsDouble - reachTime - TransferMeasure.Preparation;
            if (stream != null && reachingVessel && pouringTime >= 0 && pouringTime < flowDuration)
                PourFrom(vesselFill != null ? vesselFill.Rim : prop.position);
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
    }
}
