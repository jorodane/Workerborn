using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        private sealed class LuckySequence
        {
            internal readonly List<LuckyHarvestTarget<HarvestableCrop>> Steps;
            internal readonly HashSet<HarvestableCrop> Reserved;
            internal readonly Dictionary<string, int> Rewards = new Dictionary<string, int>();
            internal readonly Vector3 Origin;
            internal readonly SkillId Skill;
            internal readonly float Seconds;
            internal readonly string Tool;
            internal int Next = 1, Completed;
            internal double Stamina;
            internal int Wear;
            internal float Elapsed;
            internal bool StepStarted, Finishing, AwaitingClaims;
            internal Vector3? Cast;

            internal LuckySequence(List<LuckyHarvestTarget<HarvestableCrop>> steps, HashSet<HarvestableCrop> reserved,
                Vector3 origin, SkillId skill, float seconds, string tool, Vector3? cast)
            {
                Steps = steps; Reserved = reserved; Origin = origin; Skill = skill; Seconds = seconds; Tool = tool; Cast = cast;
            }

            internal void Record(LuckyHarvestTarget<HarvestableCrop> step)
            {
                Stamina += step.Cost.Stamina;
                Wear += step.Cost.Wear;
                Rewards.TryGetValue(step.Item, out int quantity);
                Rewards[step.Item] = (int)Math.Min(int.MaxValue, (long)quantity + step.Yield);
                Completed++;
            }

            internal float Progress => Finishing ? 1f :
                Mathf.Clamp01((Next + (StepStarted ? Mathf.Clamp01(Elapsed / Seconds) : 0f)) / Steps.Count);
        }

        private LuckySequence luckyHarvest;
        private int savedLuckyActions;
        internal bool IsLuckyHarvesting => luckyHarvest != null;
        internal int LuckyStepSerial { get; private set; }
        internal string LuckyWorkTarget => luckyHarvest is { StepStarted: true, Finishing: false } ? cropTarget?.PersistentId : null;
        internal float LuckyWorkPhase => luckyHarvest != null ? Mathf.Clamp01(luckyHarvest.Elapsed / luckyHarvest.Seconds) : 0f;
        internal float LuckyWorkSeconds => luckyHarvest?.Seconds ?? .15f;
        internal int SavedAttemptLuckyActions => Action == WorkerAction.Harvesting && cropTarget != null
            ? cropTarget.AttemptLuckyActions : savedLuckyActions;

        // Invoked by the ordinary successful gather attempt while it still
        // owns its first crop. The first charge is spent by HarvestCycle;
        // every remaining charge is spent by a separate rapid work step.
        internal bool TryStartLuckyHarvest(HarvestableCrop first)
        {
            var state = CharacterState;
            if (luckyHarvest != null || !state.HasHeldWorkBudget || first.AttemptLuckyActions <= 1)
                return false;
            var origin = first.transform.position;
            float radius = Mathf.Clamp(state.Rules.LuckyChainRadius, .1f, 30f);
            var initial = Describe(first, first.AttemptCost);
            var nearby = new List<LuckyHarvestTarget<HarvestableCrop>>();
            foreach (var crop in village.HarvestTargets)
            {
                if (crop == null || crop == first || crop is LoggingTree || crop.Definition == null ||
                    crop.Definition.Skill != first.Definition.Skill || !WithinLuckyRadius(origin, crop.transform.position, radius) ||
                    !village.CanHarvest(this, crop, showNotice: false, requireStamina: false) ||
                    !TryLuckyFooting(crop, StandingPosition, out _, out _, out _))
                    continue;
                nearby.Add(Describe(crop, crop.WorkCostFor(this)));
            }

            var plan = LuckyHarvestPlanner.Plan(initial, nearby, first.AttemptLuckyActions, radius, state.NewHarvestBudget());
            if (plan.Count <= 1)
                return false;

            var reserved = new HashSet<HarvestableCrop>();
            // Reserve the actual targets, not empty spaces or nearest
            // transforms. Do not disturb an existing worker's reservation.
            foreach (var step in plan)
            {
                if (step.Target == first || reserved.Contains(step.Target))
                    continue;
                if (!step.Target.TryReserveLucky(this))
                {
                    foreach (var crop in reserved)
                        crop.Cancel(this);
                    return false;
                }
                reserved.Add(step.Target);
            }
            if (!first.TryReserveLucky(this))
            {
                foreach (var crop in reserved)
                    crop.Cancel(this);
                return false;
            }
            reserved.Add(first);
            luckyHarvest = new LuckySequence(plan, reserved, origin, first.Definition.Skill,
                Mathf.Clamp(state.Rules.LuckyChainStepSeconds, .08f, .4f), state.EquippedWorkTool, FishingPoint);
            luckyHarvest.Record(initial);
            state.CommitHeldWorkBudget();
            first.TransferDeferredPayment(this);
            ExtendHarvestLease(luckyHarvest);
            return true;

            LuckyHarvestTarget<HarvestableCrop> Describe(HarvestableCrop crop, HarvestWorkCost cost) =>
                new LuckyHarvestTarget<HarvestableCrop>
                {
                    Target = crop, Id = crop.PersistentId, X = crop.transform.position.x, Z = crop.transform.position.z,
                    Available = crop.Remaining, Cost = cost, Item = crop.Definition.ItemId,
                    Yield = state.ScaledYield(crop.Definition.Skill, crop.Definition.ItemsPerHarvest)
                };
        }

        private bool TryLuckyFooting(HarvestableCrop crop, Vector3 from, out Vector3 stand, out Vector3 aim, out Vector3? cast)
        {
            cast = null;
            stand = default;
            aim = crop.transform.position;
            if (crop is FishingWater water)
            {
                if (crop == cropTarget && FishingPoint is Vector3 existing && water.CoversGround(existing))
                    aim = existing;
                else if (!water.TryLuckyCastPoint(from, out aim))
                    return false;
                cast = aim;
                if (InReach(aim, crop.InteractionDistance) && !water.CoversGround(StandingPosition) && SharesMap(aim))
                {
                    stand = StandingPosition;
                    return true;
                }
                return TryFindCastPath(water, aim, out _, out stand);
            }

            if (crop == cropTarget && InReach(aim, crop.InteractionDistance + .1f) && SharesMap(aim))
            {
                stand = StandingPosition;
                return true;
            }

            return TryApproachPath(aim, crop.InteractionDistance * .85f, out _, out stand, from) &&
                HorizontalDistance(stand, aim) <= crop.InteractionDistance + .15f;
        }

        private static bool WithinLuckyRadius(Vector3 origin, Vector3 target, float radius) =>
            HorizontalDistance(origin, target) <= radius;

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            Vector3 delta = a - b;
            delta.y = 0f;
            return delta.magnitude;
        }

        private bool LuckyTargetStillUsable(LuckySequence sequence, HarvestableCrop target) =>
            target != null && target.ReservedBy(this) && target.Remaining > 0 && target.Definition.Skill == sequence.Skill &&
            WithinLuckyRadius(sequence.Origin, target.transform.position, Mathf.Clamp(CharacterState.Rules.LuckyChainRadius, .1f, 30f)) &&
            village.CanHarvest(this, target, showNotice: false, requireStamina: false);

        private void UpdateLuckyHarvest()
        {
            var sequence = luckyHarvest;
            if (sequence == null || sequence.AwaitingClaims)
                return;
            if (sequence.Finishing)
            {
                sequence.Elapsed += Time.unscaledDeltaTime;
                if (animationDriver == null || sequence.Elapsed >= 1.3f ||
                    sequence.Elapsed >= .12f && animationDriver.Gesture != WorkerGesture.GatherSuccess)
                    FinishLuckyHarvest(present: true);
                return;
            }

            if (!sequence.StepStarted)
            {
                // If a reserved target was removed by a world event, skip
                // its unused reservation; already completed rewards remain.
                while (sequence.Next < sequence.Steps.Count)
                {
                    var step = sequence.Steps[sequence.Next];
                    var target = step.Target;
                    if (LuckyTargetStillUsable(sequence, target) &&
                        TryLuckyFooting(target, StandingPosition, out var stand, out var aim, out var cast))
                    {
                        village.PlayLuckyAfterimage(this);
                        agent.ResetPath();
                        agent.isStopped = true;
                        if ((stand - StandingPosition).sqrMagnitude > .0001f && !agent.Warp(stand))
                        {
                            sequence.Next++;
                            continue;
                        }
                        Face(aim);
                        cropTarget = LastCrop = target;
                        harvestOrigin = aim;
                        ClearFishingCast();
                        FishingPoint = cast;
                        if (cast is Vector3 point)
                            ShowFishingCast(point);
                        animationDriver?.BeginWork(target.Definition.WorkAnimation, sequence.Seconds, target.GroundChopContact(StandingPosition));
                        animationDriver?.SampleWork(0f);
                        LuckyStepSerial++;
                        sequence.Elapsed = 0f;
                        sequence.StepStarted = true;
                        return;
                    }
                    sequence.Next++;
                }
                BeginLuckySuccess(sequence);
                return;
            }

            sequence.Elapsed += Time.unscaledDeltaTime;
            animationDriver?.SampleWork(Mathf.Clamp01(sequence.Elapsed / sequence.Seconds));
            if (sequence.Elapsed < sequence.Seconds)
                return;
            var current = sequence.Steps[sequence.Next];
            // Moving after a rapid strike has started does not invalidate its reserved yield.
            if (current.Target != null && current.Target.ReservedBy(this) && current.Target.Remaining > 0)
                current.Target.ConsumeLuckyCharge(this, () =>
                {
                    RecordHarvestCharge(current.Target);
                    sequence.Record(current);
                });

            if (luckyHarvest != sequence)
                return;
            sequence.Next++;
            sequence.StepStarted = false;
            if (sequence.Next >= sequence.Steps.Count)
                BeginLuckySuccess(sequence);
        }

        private void BeginLuckySuccess(LuckySequence sequence)
        {
            sequence.Finishing = true;
            sequence.Elapsed = 0f;
            ClearFishingCast();
            animationDriver?.SetAction((int)WorkerMotion.Idle);
            ShowGatherResult(true);
        }

        // A normal burst is uninterruptible by new input. On a forced map
        // change, save, disable or death, settle the completed steps exactly
        // once and release the unperformed reservations.
        internal void FinishLuckyHarvest(bool present)
        {
            var sequence = luckyHarvest;
            if (sequence == null)
                return;
            luckyHarvest = null;
            foreach (var crop in sequence.Reserved)
                if (crop != null)
                    crop.Cancel(this);
            var state = CharacterState;
            int level = state.Level;
            var (experience, waiting) = state.SettleLuckyHarvest(new HarvestWorkCost(sequence.Stamina, sequence.Tool, sequence.Wear),
                sequence.Rewards, sequence.Completed, village?.PickupUtcNow ?? GroundDropSave.UtcNow);
            completedWorkSkill = sequence.Skill;
            workFeedbackUntil = Time.unscaledTime + .22f;
            cropTarget = null;
            savedHarvestProgress = 0f;
            savedLuckyActions = 0;
            ClearFishingCast();
            Action = WorkerAction.Idle;
            FinishHarvestLease(checkpoint: true);
            if (present)
                village.ShowLuckyFinish(this, sequence.Rewards, sequence.Completed, experience, waiting, level);
            HarvestAttemptFinished?.Invoke();
        }
    }
}
