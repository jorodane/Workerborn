using System;
using System.Linq;

namespace Workerborn
{
    // A station offers one interaction. Only the batch and its clock survive
    // leaving the area. No camera, input state or worker owns a hot charge.
    internal enum StationTool { Site, Crucible, Bellows, Mould, Anvil, Tongs, Bath }
    internal enum StationAction { Add, Wait, Draw, Pour, Take, Hand }

    internal readonly struct StationStep
    {
        internal readonly StationTool Tool;
        internal readonly StationAction Action;
        internal readonly string Verb;
        internal readonly int Limit;
        internal readonly string Material;
        internal readonly int Volume;
        internal bool Timed => Action == StationAction.Wait;
        internal bool Transfer => Action is StationAction.Draw or StationAction.Pour;
        internal bool Fan => Timed && Tool == StationTool.Bellows;

        private StationStep(StationTool tool, StationAction action, string verb, int limit = 1, string material = null, int volume = 0)
        {
            Tool = tool;
            Action = action;
            Verb = verb;
            Limit = limit;
            Material = material;
            Volume = volume;
        }

        internal static StationStep[] Plan(WorkOrder order)
        {
            const StationTool site = StationTool.Site, pot = StationTool.Crucible, air = StationTool.Bellows,
                mould = StationTool.Mould, anvil = StationTool.Anvil, bath = StationTool.Bath;
            static StationStep Add(string what, StationTool where = site, int count = 1) => new(where, StationAction.Add, what, count);
            static StationStep Wait(string what, int seconds, StationTool where = site) => new(where, StationAction.Wait, what, seconds);
            static StationStep Take(string what, StationTool where = site) => new(where, StationAction.Take, what);
            static StationStep Hand(string what, int hits, StationTool where = site) => new(where, StationAction.Hand, what, hits);

            switch (order.Game)
            {
                case Craft.Meter:
                    bool pour = order.Id is Milestone.Fill or Milestone.Reserve or Milestone.Water or Milestone.Irrigate or Milestone.Rinse;
                    return new[] { new StationStep(site, pour ? StationAction.Pour : StationAction.Draw, order.Verb, order.Goal) };
                case Craft.Smelt:
                    bool tin = order.Id == Milestone.MeltTin, bronze = order.Id == Milestone.Bronze;
                    // Three copper pieces of 150 g and one 50 g piece of tin
                    // give the smith's 9:1 alloy. The ladle measures molten mL.
                    int volume = tin ? 21 : bronze ? 64 : 56;
                    var charge = tin ? new StationStep(pot, StationAction.Add, "주석 50 g 넣기", 3, "tin", 21) :
                        new StationStep(pot, StationAction.Add, "구리 150 g 넣기", 3, "copper", 56);
                    var alloy = new StationStep(pot, StationAction.Add, "주석 50 g 넣기", 1, "tin", 8);
                    var melt = Wait("녹이는 중", MetalCharge.WholeSeconds(tin), air);
                    var draw = new StationStep(pot, StationAction.Draw, "쇳물 뜨기", volume);
                    var pourMetal = new StationStep(mould, StationAction.Pour, "쇳물 붓기", volume);
                    var cool = Wait("굳는 중", tin ? 16 : 25, mould);
                    var take = Take(bronze ? "청동 꼭지 꺼내기" : "주괴 꺼내기", mould);
                    return bronze ? new[] { charge, alloy, melt, draw, pourMetal, cool, take }
                        : new[] { charge, melt, draw, pourMetal, cool, take };
                case Craft.Temper:
                    return new[] { Add("화로에 쇠 넣기"), Wait("달구는 중", 35, air), Take("달군 쇠 꺼내기") };
                case Craft.Hammer when order.Id != Milestone.Cast:
                    return new[] { Hand("앞면 두드리기", order.Goal / 2, anvil), Add("집게로 뒤집기", StationTool.Tongs),
                        Hand("뒷면 두드리기", order.Goal, anvil), Add("달군 쇠 담그기", bath),
                        Wait("식히는 중", 15, bath), Take("건져 내기", bath) };
                case Craft.Heat when order.Id == Milestone.Coal:
                    return new[] { Add("가마에 장작 넣기"), Wait("숯 굽는 중", 55, air), Take("숯 꺼내기") };
                case Craft.Heat when order.Id == Milestone.Bake:
                    return new[] { Add("반죽 넣기"), Wait("빵 굽는 중", 50), Take("빵 꺼내기") };
                case Craft.Heat when order.Id != Milestone.Spin:
                    return new[] { Add("솥에 재료 넣기"), Wait("데우는 중", 24), Wait("익히는 중", 36),
                        new StationStep(site, StationAction.Draw, "국자로 뜨기", 1800) };
                case Craft.Decide when order.Id is Milestone.Dye or Milestone.DyeAgain:
                    return new[] { Hand("물감 고르기", 1), Wait("물들이는 중", 35), Take("원단 건지기") };
                case Craft.Scrub when order.Id == Milestone.Dry:
                    return new[] { Hand(order.Verb, order.Goal), Wait("말리는 중", order.Goal == 2 ? 25 : 45), Take("원단 걷기") };
                default:
                    return Array.Empty<StationStep>();
            }
        }
    }

    [Serializable]
    public struct StationBatch
    {
        public int orderId, index, amount, choice, pumps;
        public double started, deadline, lastPump;
        // One bit per original piece, in loading order. Record heat accumulated
        // before the latest bellows stroke so only future heating speeds up.
        public int splitMask;
        public double heatAtPump;
        // The common ladle belongs to the job. A second worker can finish a
        // partial transfer without creating a second copy of the contents.
        public VesselContents vessel, ladle;

        internal bool Move(StationStep step, int moved, string liquid)
        {
            if (step.Material != null)
            {
                int volume = (amount + 1) * step.Volume / step.Limit - amount * step.Volume / step.Limit;
                var piece = new VesselContents { id = step.Material, ml = volume };
                return VesselTransfer.Move(ref piece, ref vessel, KitchenRules.Limit, volume);
            }
            if (!step.Transfer) return true;
            bool pour = step.Action == StationAction.Pour;
            if (amount == 0 && step.Tool == StationTool.Site)
            {
                var full = new VesselContents { id = liquid, ml = step.Limit };
                if (pour) ladle = full;
                else vessel = full;
            }
            return pour ? VesselTransfer.Move(ref ladle, ref vessel, step.Limit, moved)
                : VesselTransfer.Move(ref vessel, ref ladle, step.Limit, moved);
        }

        internal const int MaxPumps = 6;

        internal static bool Valid(StationBatch[] batches, int era)
        {
            if (batches == null || batches.Length == 0) return true;
            if (batches.Length > 40 || batches.Select(b => b.orderId).Distinct().Count() != batches.Length) return false;
            foreach (var b in batches)
            {
                var order = SettlementStory.Chapter(era).Concat(SettlementStory.Jobs).FirstOrDefault(o => (int)o.Id == b.orderId);
                if (order == null || b.index < 0 || b.index >= order.Steps.Length || b.choice is < 0 or > 1 ||
                    b.pumps is < 0 or > MaxPumps || !double.IsFinite(b.started) || !double.IsFinite(b.deadline) ||
                    !double.IsFinite(b.lastPump) || b.started < 0 || b.lastPump < 0) return false;
                var step = order.Steps[b.index];
                if (!double.IsFinite(b.heatAtPump) || b.heatAtPump < 0 || b.heatAtPump > 0 && b.pumps == 0) return false;
                if (b.amount < 0 || b.amount >= step.Limit || (step.Timed || step.Action == StationAction.Hand) && b.amount != 0 ||
                    !step.Fan && b.pumps != 0 || (step.Timed ? b.deadline <= b.started : b.deadline != 0)) return false;
                if (b.vessel.ml != 0 && !b.vessel.Valid(KitchenRules.Limit) ||
                    b.ladle.ml != 0 && !b.ladle.Valid(KitchenRules.Limit)) return false;
                if (order.Game == Craft.Smelt ? !MetalCharge.Valid(order, b) : b.splitMask != 0 || b.heatAtPump != 0) return false;
                if (step.Transfer && (b.amount > 0 || step.Tool != StationTool.Site))
                {
                    int held = step.Action == StationAction.Pour ? step.Limit - b.amount : b.amount;
                    if (b.ladle.ml != held || b.vessel.ml != step.Limit - held) return false;
                }
            }
            return true;
        }

        internal void Next(WorkOrder order, double now, float speed)
        {
            index++;
            amount = pumps = 0;
            started = deadline = lastPump = heatAtPump = 0;
            if (index >= order.Steps.Length) return;
            var step = order.Steps[index];
            if (step.Action == StationAction.Draw) amount = ladle.ml;
            if (step.Timed)
            {
                started = now;
                double seconds = step.Fan && order.Game == Craft.Smelt ? new MetalCharge(order, this, now, speed).Finish : step.Limit;
                deadline = now + seconds * speed;
            }
        }
    }

    internal readonly struct StationWork
    {
        internal readonly WorkOrder Order;
        internal readonly StationBatch Batch;
        internal readonly int Seconds;
        internal readonly float Progress;
        internal readonly MetalCharge Metal;
        internal bool Melting => Order.Game == Craft.Smelt && Step.Fan;
        internal int LiquidMl => Step.Material != null ? 0 : Melting ? Math.Max(0, Metal.Melted - Batch.ladle.ml) : Batch.vessel.ml;
        internal bool CanSkim => Melting && LiquidMl > 0;
        internal StationStep Step => Order.Steps[Batch.index];
        internal bool CanFan => Step.Fan && Batch.pumps < StationBatch.MaxPumps;
        internal string Verb => Melting ? $"{(int)Metal.Temperature}°C · 쇳물 {LiquidMl} mL · {Seconds}초" :
            Step.Action == StationAction.Draw && Order.Game == Craft.Smelt ? $"{Step.Verb} · 남은 양 {LiquidMl} mL" :
            Step.Timed ? $"{Step.Verb} · {Seconds}초" :
            Step.Transfer ? $"{Step.Verb} · {Batch.amount:N0}/{Step.Limit:N0} mL" :
            Step.Action == StationAction.Add && Step.Limit > 1 ? $"{Step.Verb} · {Batch.amount}/{Step.Limit}" : Step.Verb;

        internal StationWork(WorkOrder order, StationBatch batch, double now, float speed)
        {
            Order = order;
            // Project elapsed stages without modifying the published save. Start
            // the next timer at the actual boundary even if nobody visited.
            Metal = order.Game == Craft.Smelt ? new MetalCharge(order, batch, now, speed) : default;
            while (order.Steps[batch.index].Timed)
            {
                bool melting = order.Game == Craft.Smelt && order.Steps[batch.index].Fan;
                if (melting ? !Metal.Complete : now < batch.deadline) break;
                batch.Next(order, batch.deadline, speed);
            }
            Batch = batch;
            var step = order.Steps[batch.index];
            if (step.Fan && order.Game == Craft.Smelt)
            {
                Seconds = (int)Math.Ceiling((Metal.Finish - Metal.Age) / MetalCharge.Rate(batch.pumps));
                Progress = (float)(Metal.LiquidVolume / Metal.Capacity);
                return;
            }
            Seconds = step.Timed ? (int)Math.Ceiling((batch.deadline - now) / speed) : 0;
            Progress = step.Timed ? Math.Clamp(1 - (float)((batch.deadline - now) / (step.Limit * speed)), 0, 1)
                : (float)batch.amount / step.Limit;
        }

        internal bool SameSource(StationWork current) => Batch.Equals(current.Batch) ||
            Melting && current.Step.Action == StationAction.Draw && Batch.ladle.Equals(current.Batch.ladle) &&
            Batch.vessel.Equals(current.Batch.vessel);

        internal string Liquid(Settlement town) => Order.Game == Craft.Heat ?
            (town.hunter ? "forest_stew" : "mushroom_soup") : VesselContents.Water;

        internal TransferMeasure Measure => Melting ? new(Metal.Capacity, Batch.ladle.ml, LiquidMl, false, Metal.Capacity / 3) :
            new(Step.Limit, Step.Action == StationAction.Pour ? Step.Limit - Batch.amount : Batch.amount,
            Step.Limit - Batch.amount, Step.Action == StationAction.Pour, Order.Game == Craft.Smelt ? Step.Limit / 3 : 450);
    }

    public sealed partial class VillageState
    {
        internal StationWork Station(WorkOrder order) =>
            new(order, Town.Batch(order.Id), WorldMinute, Rules.MinutesPerSecond);

        internal string StationCommand(StationWork work, bool split = false) =>
            $"{WorkCommand(work.Order)}/{work.Batch.index}" + (split ? "-split" : "");

        // This command may cross the very last melting instant while the
        // player is holding the ladle. It can never operate the bellows.
        internal string ScoopCommand(StationWork work) => $"{WorkCommand(work.Order)}/scoop-{work.Batch.ladle.ml}";

        internal string WorkHint(WorkOrder order)
        {
            if (order.Steps.Length == 0) return order.Verb;
            var work = Station(order);
            return work.CanFan ? work.Verb + " · 풀무질 가능" :
                work.Step.Action == StationAction.Hand && order.Game == Craft.Decide ? order.Verb : work.Verb;
        }

        private bool TryStation(WorkOrder order, string command, int value, FirePoint actor, string player, string name)
        {
            var work = Station(order);
            var step = work.Step;
            var b = work.Batch;
            bool split = step.Material != null && command == StationCommand(work, split: true);
            bool scoop = order.Game == Craft.Smelt && (work.CanSkim || step.Action == StationAction.Draw) && command == ScoopCommand(work);
            if ((!split && !scoop && command != StationCommand(work)) || !actor.Within(WorkPoint(order.Site), 3.75f))
                return Result(false, "지금 작업할 곳을 다시 확인하자.");
            if (WorkBlock(order) is string reason) return Result(false, reason);

            float speed = Rules.MinutesPerSecond;
            var town = Town.Copy();
            if (scoop && work.Melting)
            {
                if (!work.Metal.Scoop(ref b, value)) return Result(false, "녹아 있는 쇳물만 뜰 수 있다.");
            }
            else if (step.Timed)
            {
                if (!work.CanFan || value != 1) return Result(false, work.Verb);
                if (b.pumps > 0 && WorldMinute - b.lastPump < .45 * speed) return Result(false, "풀무가 다시 펴지면 누르자.");
                b.lastPump = WorldMinute;
                b.pumps++;
                if (work.Melting)
                {
                    b.heatAtPump = work.Metal.Age;
                    b.deadline = WorldMinute + (work.Metal.Finish - work.Metal.Age) * speed / MetalCharge.Rate(b.pumps);
                }
                else b.deadline = Math.Max(WorldMinute, b.deadline - step.Limit * (double)speed / 15);
            }
            else
            {
                if (step.Action == StationAction.Hand && order.Game == Craft.Decide)
                {
                    if (value is < 0 or > 1) return Result(false, "물감을 고르자.");
                    b.choice = value;
                }
                else if (step.Action == StationAction.Hand)
                {
                    if (value != step.Limit) return Result(false, "아직 작업이 끝나지 않았다.");
                }
                else
                {
                    if (value <= 0 || value > step.Limit - b.amount || !step.Transfer && value != 1)
                        return Result(false, "남은 양을 확인하자.");
                    if (!b.Move(step, value, work.Liquid(town)))
                        return Result(false, "용기와 남은 양을 확인하자.");
                    if (split) b.splitMask |= 1 << work.Metal.Pieces;
                    b.amount += value;
                }
                if (order.Id == Milestone.Bake && b.index == 0)
                {
                    town.grain -= 2;
                    town.water -= 1000;
                    town.wood--;
                }
                if (b.amount == step.Limit || step.Action == StationAction.Hand) b.Next(order, WorldMinute, speed);
                if (b.index == order.Steps.Length)
                    return FinishWork(town, order, order.Game == Craft.Decide ? b.choice : order.Goal, player, name);
            }
            town.PutBatch(b);
            SetTown(town);
            string hint = WorkHint(order);
            if (work.Batch.index == 0 && work.Batch.amount == 0 && step.Action == StationAction.Add)
                hint = $"{order.Speaker}  “{order.Line}”\n{hint}";
            return Result(true, hint);
        }
    }
}
