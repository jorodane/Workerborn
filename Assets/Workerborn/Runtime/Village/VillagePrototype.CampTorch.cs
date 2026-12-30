using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private QuestWalkCheckpoint torchCheckpoint;
        private Transform campTorch, torchFlame;
        private Light torchLight;
        private int torchSite;
        private float torchApproachUntil;
        private Vector3 torchDirection;
        internal bool ClearingCampSnow => torchCheckpoint != null;

        // The quest owns one consumable prop. It does not grant Ignition, spend
        // player inventory, create a damaging campfire or start the cooking quest.
        private bool BeginCampTorch(ConversationInteraction interaction, QuestWalkCheckpoint checkpoint)
        {
            if (checkpoint?.ClearingTorch == null || !State.SnowOnGround || State.Rules.CampRestSites.Count == 0 ||
                interaction.WalkQuest.Kind != QuestKind.CampArrival) return false;

            torchCheckpoint = checkpoint;
            torchSite = 0;
            State.CampTorchProgress = 0f;
            worker.StopDialogueFollow();
            var guide = interaction.Partner;
            guide.Cancel();
            interaction.ShowWalkArrival(checkpoint.ClearSnowLine);
            var rig = guide.GetComponent<CharacterActor>()?.Animator;
            if (rig != null && rig.isHuman)
            {
                var palm = rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal) ??
                    rig.GetBoneTransform(HumanBodyBones.RightHand);
                if (palm != null)
                {
                    campTorch = Instantiate(checkpoint.ClearingTorch, palm.position, Quaternion.identity).transform;
                    foreach (var body in campTorch.GetComponentsInChildren<Collider>()) body.enabled = false;
                    campTorch.localScale = Vector3.one * .46f;
                    campTorch.SetParent(palm, true);
                    torchDirection = (guide.transform.forward + guide.transform.right + Vector3.up).normalized;
                    if (settings.FireEffect != null)
                    {
                        torchFlame = Instantiate(settings.FireEffect, campTorch, false).transform;
                        torchFlame.localPosition = Vector3.up * 1.67f;
                        foreach (var particles in torchFlame.GetComponentsInChildren<ParticleSystem>())
                        {
                            var main = particles.main;
                            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                        }
                        torchLight = torchFlame.GetComponentInChildren<Light>();
                        if (torchLight == null) torchLight = torchFlame.gameObject.AddComponent<Light>();
                        torchLight.type = LightType.Point;
                        torchLight.color = new Color(1f, .52f, .19f);
                        torchLight.shadows = LightShadows.None;
                        torchLight.range = 2.8f;
                    }
                }
            }
            ApproachTorchSite(guide);
            return true;
        }

        private Vector3 TorchSitePosition()
        {
            var site = State.Rules.CampRestSites[torchSite];
            return SurfacePosition(site.x, site.z);
        }

        private void ApproachTorchSite(HarvestWorker guide, bool anotherSide = false)
        {
            var center = TorchSitePosition();
            // Approach from the clearing, stopping a torch length short.
            var toward = Vector3.ProjectOnPlane(center - guide.StandingPosition, Vector3.up).normalized;
            if (anotherSide) toward = Vector3.Cross(Vector3.up, toward);
            var stand = center - toward * .95f;
            guide.CommandMove(guide.TryGetReachablePoint(stand, 0f, out var near) ? near : center,
                walk: true, precise: true);
            torchApproachUntil = Time.time + (guide.Action == WorkerAction.Moving ? 8f : 1f);
        }

        private void UpdateCampTorch(ConversationInteraction interaction)
        {
            var guide = interaction.Partner;
            int count = State.Rules.CampRestSites.Count;
            if (torchSite == count)
            {
                // RefreshProjects has now applied the last patch to the terrain
                // and its collider. Resolve landing heights only after this step.
                var checkpoint = torchCheckpoint;
                EndCampTorch();
                BeginRestSites(interaction, checkpoint);
                return;
            }
            if (guide.Action == WorkerAction.Moving)
            {
                if (Time.time < torchApproachUntil) return;
                guide.Cancel();
            }
            var site = TorchSitePosition();
            var toSite = Vector3.ProjectOnPlane(site - guide.StandingPosition, Vector3.up);
            // A blocked approach must not burn fuel or melt a distant bed.
            if (toSite.sqrMagnitude > 1.65f * 1.65f)
            {
                if (Time.time < torchApproachUntil) return;
                if (worker.InReach(site, 2f) && Time.time >= nextClearSpaceHint)
                {
                    hud.ShowToast("모이라가 횃불을 가까이 댈 수 있게 자리를 비켜 주자.");
                    nextClearSpaceHint = Time.time + 5f;
                }
                ApproachTorchSite(guide, anotherSide: true);
                return;
            }
            // The torch is in the right hand. Leave the patch just to that
            // side, clear of the guide's legs, when lowering its burning end.
            var facing = Quaternion.AngleAxis(-30f, Vector3.up) * toSite;
            if (Time.time < torchApproachUntil && Vector3.Angle(guide.transform.forward, facing) > 8f)
            {
                guide.TurnInPlace(facing);
                return;
            }
            const float secondsPerBed = 2.6f;
            float progress = Mathf.MoveTowards(State.CampTorchProgress ?? torchSite,
                torchSite + 1f, Time.deltaTime / secondsPerBed);
            State.CampTorchProgress = progress;
            if (progress < torchSite + 1f) return;
            if (++torchSite < count) ApproachTorchSite(guide);
        }

        // Follow the supporting palm without changing the four carry contacts.
        private void LateUpdate()
        {
            if (campTorch == null || activeQuestWalk?.Partner is not { } guide) return;
            var moving = guide.Action == WorkerAction.Moving;
            var toward = guide.transform.forward + guide.transform.right * (moving ? .85f : .34f);
            var aim = (toward + Vector3.up * (moving ? .65f : -.62f)).normalized;
            torchDirection = Vector3.RotateTowards(torchDirection, aim, 4f * Time.deltaTime, 0f);
            campTorch.up = torchDirection;
            if (torchFlame == null) return;
            torchFlame.rotation = Quaternion.identity;
            float left = State.Rules.CampRestSites.Count - (State.CampTorchProgress ?? 0f);
            if (left <= 0f)
            {
                torchFlame.gameObject.SetActive(false);
                return;
            }
            float strength = Mathf.SmoothStep(0f, 1f, left * 3f);
            torchFlame.localScale = Vector3.one * (.68f * strength);
            if (torchLight != null) torchLight.intensity = 1.7f * strength;
        }

        private void EndCampTorch()
        {
            if (!ClearingCampSnow) return;
            if (campTorch != null) Destroy(campTorch.gameObject);
            campTorch = torchFlame = null;
            torchLight = null;
            State.CampTorchProgress = null;
            torchCheckpoint = null;
        }
    }
}
