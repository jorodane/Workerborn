using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public sealed class IgnitionRecipe
    {
        public string id, title, material;
        public int rank = 1, quantity = 5;
        public string fuel;
        public int initialMinutes = 240, fuelMinutes = 90, maximumMinutes = 1440;
        internal string Fuel => string.IsNullOrEmpty(fuel) ? material : fuel;
        public float radius = 4.5f, scale = 1f;
        internal float ContactRadius => Math.Min(radius, .38f * scale);
        public float threshold = .8f, gain = .055f, decay = .115f;
        public float duration = 12f, sustain = 2f, overtime = 2f;
        internal bool Valid => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title) &&
            rank is >= 1 and <= SkillProgression.MaxRank && quantity > 0 && ItemCatalog.Contains(material) &&
            initialMinutes > 0 && maximumMinutes >= initialMinutes && fuelMinutes > 0 && ItemCatalog.Contains(Fuel) &&
            radius > 0 && scale > 0 && threshold > 0 && threshold <= 1 && gain > 0 && decay > 0 &&
            duration > 0 && sustain > 0 && overtime >= 0 && float.IsFinite(radius + scale + gain + decay + duration + sustain + overtime);
    }

    [Serializable]
    public struct FirePoint
    {
        public float x, z;
        public FirePoint(float x, float z) { this.x = x; this.z = z; }
        internal bool Valid => Math.Abs(x) <= 10000 && Math.Abs(z) <= 10000;
        internal bool Within(FirePoint other, float distance) =>
            (x - other.x) * (x - other.x) + (z - other.z) * (z - other.z) <= distance * distance;
    }

    [Serializable]
    public struct HeatSource
    {
        public string recipe, facility;
        public float yaw;
        // Old saves default to zero, preserving already exposed ground.
        public float snowRemaining;
        public double expiresAt;
        public bool cooking;
        public KitchenState kitchen;
        public FirePoint point;
    }

    internal struct IgnitionFacilityRule
    {
        internal FirePoint Point;
        internal int RequiredRank;
    }

    internal enum IgnitionResult { Fanning, Success, Failed }

    // Integrate between input timestamps, including threshold crossings inside
    // a frame. The same calculation verifies a completed attempt on the host.
    internal sealed class IgnitionTrial
    {
        internal readonly IgnitionRecipe Recipe;
        internal readonly HeatSource Source;
        internal IgnitionResult Result { get; private set; }
        internal double Elapsed { get; private set; }
        internal double Charge { get; private set; }
        internal double Held { get; private set; }
        internal bool Glowing => Charge >= Recipe.threshold;
        internal bool Extended { get; private set; }
        internal bool LostHold { get; private set; }
        internal int ChargePercent => Glowing
            ? Math.Max((int)Math.Round(Recipe.threshold * 100), (int)Math.Floor(Charge * 100))
            : Math.Min((int)Math.Round(Recipe.threshold * 100) - 1, (int)Math.Floor(Charge * 100));
        internal double HeldTenths => Math.Floor(Held * 10) / 10;
        internal double Remaining => Math.Max(0, Recipe.duration + (Extended ? Recipe.overtime : 0) - Elapsed);

        internal IgnitionTrial(IgnitionRecipe recipe, HeatSource source)
        {
            Recipe = recipe;
            Source = source;
        }

        internal void Fan(double at)
        {
            AdvanceTo(at);
            if (Result == IgnitionResult.Fanning)
                Charge = Math.Min(1, Charge + Recipe.gain);
        }

        internal void AdvanceTo(double at)
        {
            if (Result != IgnitionResult.Fanning || at <= Elapsed)
                return;
            // Overtime is available once, only to a live ember.
            while (Elapsed < at)
            {
                double deadline = Recipe.duration + (Extended ? (double)Recipe.overtime : 0);
                double end = Math.Min(at, deadline);
                double interval = end - Elapsed;
                double hot = Math.Clamp((Charge - Recipe.threshold) / Recipe.decay, 0, interval);
                if (Held + hot >= Recipe.sustain)
                {
                    Elapsed += Recipe.sustain - Held;
                    Held = Recipe.sustain;
                    Result = IgnitionResult.Success;
                    return;
                }
                Charge = Math.Max(0, Charge - Recipe.decay * interval);
                if (!Glowing && Held + hot > 0) LostHold = true;
                if (Glowing) LostHold = false;
                Held = Glowing ? Held + hot : 0;
                Elapsed = end;
                if (Extended && !Glowing)
                {
                    Result = IgnitionResult.Failed;
                    return;
                }
                if (end < deadline)
                    return;
                if (Extended || !Glowing || Recipe.overtime <= 0)
                {
                    Result = IgnitionResult.Failed;
                    return;
                }
                Extended = true;
            }
        }
    }

    public enum CampSupper { None, Gathering, Cooking, Fed, Morning, Deferred, ReportFire }

    public sealed partial class VillageState
    {
        public CampSupper Supper { get; private set; }
        internal bool CanRestAtHearth => !MakingBeds && Supper is CampSupper.Fed or CampSupper.Deferred;
        internal bool AwaitingFireReport => Supper == CampSupper.ReportFire;
        internal bool PreparingSupper => AwaitingFireReport || MakingBeds || CanRestAtHearth || Supper is CampSupper.Gathering or CampSupper.Cooking;
        internal bool CanServeSupper => Supper == CampSupper.Cooking &&
            Rules.Story.supperServings > 0 && SupperBowls >= Rules.Story.supperServings;
        internal int HearthIndex => Array.FindIndex(fires, fire => string.IsNullOrEmpty(fire.facility) &&
            fire.recipe == Rules.Story?.campFireRecipe && AtFireSite(fire.point));

        internal bool TryReportCampFire(string leader)
        {
            int index = HearthIndex;
            if (!AwaitingFireReport || leader != Rules.Story.campLeaderId || index < 0 || !IsLit(fires[index]))
                return false;
            Supper = CampSupper.Gathering;
            return Result(true, null, false);
        }

        internal bool TrySetCookingPot()
        {
            int index = HearthIndex;
            if (Supper != CampSupper.Gathering || index < 0 || Rules.Kitchen == null) return false;
            fires = (HeatSource[])fires.Clone();
            var supplies = Rules.Kitchen.NewStation();
            var kitchen = KitchenAt(fires[index].point)?.Copy() ?? supplies;
            if (!kitchen.Mounted) kitchen.vessel = supplies.vessel;
            kitchen.supplied = true;
            kitchen.waterMl = supplies.waterMl;
            kitchen.bowls = supplies.bowls;
            kitchen.revision++;
            fires[index].cooking = true;
            fires[index].kitchen = kitchen;
            Supper = CampSupper.Cooking;
            return Result(true, null, false);
        }

        internal bool TryServeSupper(string leader)
        {
            if (!CanServeSupper || leader != Rules.Story.campLeaderId || HearthIndex < 0)
                return Result(false, "동료들 몫을 그릇에 담아 와 줘.");
            ServeBowls();
            Supper = CampSupper.Fed;
            return Result(true, Rules.Story.supperReady, false);
        }

        internal bool TryWakeAtHearth(FirePoint point)
        {
            int index = HearthIndex;
            if (!CanRestAtHearth || index < 0 || !point.Within(fires[index].point, ExtendedCamp ? 8f : 3f))
                return false;
            Supper = CampSupper.Morning;
            RestUntilWake(StaminaLimit, collapsed: false);
            return Result(true, "밤을 무사히 넘겼다.", false);
        }

        // Test the swept body, including the middle of a long NavMesh edge.
        // A newly lit fire may already overlap the walker. Allow escape only
        // when the whole segment moves away from the centre.
        internal bool WalkFireHazard(FirePoint from, FirePoint to, float clearance,
            out FirePoint centre, out float radius)
        {
            centre = default;
            radius = 0f;
            float dx = to.x - from.x, dz = to.z - from.z;
            float length2 = dx * dx + dz * dz;
            float nearest = float.PositiveInfinity;
            foreach (var fire in fires)
            {
                if (!IsLit(fire) || Rules.Recipe(fire.recipe) is not { } recipe) continue;
                float reach = recipe.ContactRadius + clearance;
                float projection = dx * (fire.point.x - from.x) + dz * (fire.point.z - from.z);
                if (length2 > 0 && projection <= 0) continue;
                float t = length2 > 0 ? Math.Min(1f, projection / length2) : 0f;
                if (t >= nearest || !new FirePoint(from.x + t * dx, from.z + t * dz).Within(fire.point, reach))
                    continue;
                nearest = t;
                centre = fire.point;
                radius = reach;
            }
            return radius > 0f;
        }

        internal bool IsLit(HeatSource fire) => fire.expiresAt > WorldMinute;
        internal int RemainingMinutes(HeatSource fire) => Math.Max(0, (int)Math.Ceiling(fire.expiresAt - WorldMinute));

        private void ExpireFires()
        {
            if (fires.Length == 0) return;
            double now = WorldMinute;
            foreach (var fire in fires)
                if (!fire.cooking && fire.expiresAt <= now)
                {
                    fires = Array.FindAll(fires, f => f.cooking || f.expiresAt > now);
                    Version++;
                    break;
                }
        }

        internal bool TryFeedFire(HeatSource target, FirePoint actor, int entry)
        {
            int i = Array.FindIndex(fires, f => f.recipe == target.recipe && f.point.Within(target.point, .01f));
            if (i < 0 || !actor.Within(fires[i].point, 2.5f) || AwaitingIncarnation)
                return Result(false, "불 가까이에서 넣자.");
            var recipe = Rules.Recipe(target.recipe);
            double maximum = WorldMinute + recipe.maximumMinutes;
            if (fires[i].expiresAt >= maximum)
                return Result(false, "이미 연료가 충분하다.");
            if (entry < 0 || CarriedItem(entry)?.ItemId != recipe.Fuel || !TryRemoveCarriedItem(entry, 1))
                return Result(false, $"{ItemCatalog.Get(recipe.Fuel).Name}을 들고 넣자.");
            fires = (HeatSource[])fires.Clone();
            if (!IsLit(fires[i]) && SnowOnGround) fires[i].snowRemaining = 1f;
            fires[i].expiresAt = Math.Min(maximum, Math.Max(WorldMinute, fires[i].expiresAt) + recipe.fuelMinutes);
            return Result(true, $"불에 연료를 넣었다. 남은 시간 {RemainingMinutes(fires[i])}분");
        }

        internal const int WarmHealth = 1, WarmStamina = 2, BurnDamage = 4;
        internal const int RestDuration = 30, BurnDuration = 4, RestDelay = 4;

        // Never display zero while a timed effect is still active.
        internal static string EffectTime(float seconds)
        {
            if (!float.IsFinite(seconds) || seconds <= 0) return "";
            if (seconds >= 1) return ((int)Math.Ceiling(seconds)).ToString();
            return "0." + Math.Clamp((int)Math.Ceiling(seconds * 10f), 1, 9);
        }

        public bool Warm { get; private set; }
        public float RestedSeconds { get; private set; }
        public float BurningSeconds { get; private set; }
        private float seatedSeconds, burnTick, warmTick;

        // Effect durations use elapsed play time, independent of calendar pauses.
        internal void UpdateFireEffects(VillageState world, FirePoint point, bool sitting, bool outdoors, float seconds)
        {
            if (seconds <= 0 || !float.IsFinite(seconds) || AwaitingIncarnation || Health <= 0) return;
            bool nearby = false, touching = false;
            if (outdoors)
                foreach (var fire in world.fires)
                {
                    var recipe = world.Rules.Recipe(fire.recipe);
                    if (!world.IsLit(fire) || !point.Within(fire.point, recipe.radius)) continue;
                    nearby = true;
                    touching |= point.Within(fire.point, recipe.ContactRadius);
                }
            RestedSeconds = Math.Max(0, RestedSeconds - seconds);
            if (touching) BurningSeconds = BurnDuration;
            if (BurningSeconds > 0)
            {
                burnTick += Math.Min(seconds, BurningSeconds);
                while (burnTick >= .99999f)
                {
                    TakeHit(BurnDamage);
                    burnTick -= 1f;
                }
                if (!touching) BurningSeconds = Math.Max(0, BurningSeconds - seconds);
            }
            else burnTick = 0;
            float temperature = nearby ? world.TemperatureAt(point) : 0;
            bool comfortable = nearby && temperature >= Rules.Needs.comfortLow && temperature <= Rules.Needs.comfortHigh;
            seatedSeconds = comfortable && sitting && BurningSeconds == 0 ? seatedSeconds + seconds : 0;
            if (seatedSeconds >= RestDelay) RestedSeconds = RestDuration;
            Warm = (comfortable || RestedSeconds > 0) && BurningSeconds == 0 && Health > 0;
            warmTick = Warm ? warmTick + seconds : 0;
            if (warmTick >= 1)
            {
                int ticks = (int)warmTick;
                warmTick -= ticks;
                if (Health < HealthLimit)
                {
                    Health = Math.Min(HealthLimit, Health + ticks * WarmHealth);
                    Version++;
                }
                if (!HasHeldWorkBudget) SetStamina(Stamina + ticks * WarmStamina);
            }
        }

        private HeatSource[] fires = Array.Empty<HeatSource>();
        internal IReadOnlyList<HeatSource> Fires => fires;
        internal IgnitionRecipe CampFire => Rules.Recipe(Rules.Story?.campFireRecipe);
        internal bool NeedsCampFire => IsPrologue && CampStage == CampPhase.Establish &&
            CampArrivalComplete && CampFire != null;
        internal bool HasCampFuel => CampFire is { } recipe && Inventory.AvailableCount(recipe.material) >= recipe.quantity;

        // Only loose, unoccupied fires before the first camp is established can
        // be packed up. This also works for a misplaced fire in an older save.
        private int MisplacedFire => NeedsCampFire && !CampFireLit && Journey == SoulJourney.CampHelper
            ? Array.FindLastIndex(fires, f => f.recipe == CampFire.id && string.IsNullOrEmpty(f.facility) &&
                !f.cooking && f.kitchen?.Mounted != true && IsLit(f) && !AtFireSite(f.point)) : -1;
        internal bool CanReclaimFire => MisplacedFire >= 0;
        internal bool CanReceiveFuel => CampFire is { } recipe && Inventory.CanAdd(recipe.material, recipe.quantity);
        internal bool TryReclaimFire(string leader)
        {
            int index = MisplacedFire;
            if (index < 0 || leader != Rules.Story.campLeaderId) return false;
            var recipe = CampFire;
            if (!Inventory.TryAdd(recipe.material, recipe.quantity))
                return Result(false, "나뭇가지를 챙길 공간이 없다. 가방을 비우고 다시 오자.");
            var remaining = new List<HeatSource>(fires);
            remaining.RemoveAt(index);
            fires = remaining.ToArray();
            return Result(true, null, false);
        }

        internal bool CanLearnIgnition => Journey == SoulJourney.CampHelper && RankOf(SkillId.Ignition) < 1 &&
            CampFire is { } recipe && Inventory.AvailableCount(recipe.material) >= recipe.quantity;

        internal bool TryLearnIgnition(string teacher)
        {
            if (!CanLearnIgnition || teacher != Rules.Story.campLeaderId || !LearnSkill(SkillId.Ignition, 1))
                return Result(false, "나뭇가지를 모아 모이라에게 가져가자.");
            return Result(true, null, announce: false);
        }

        internal IEnumerable<FirePoint> CampFireSites()
        {
            if (Rules.CampJoinPoint is not { } center || Rules.Story?.fireSites == null)
                yield break;
            foreach (var offset in Rules.Story.fireSites)
                yield return new FirePoint(center.X + offset.x, center.Z + offset.z);
        }

        internal bool AtFireSite(FirePoint point)
        {
            foreach (var site in CampFireSites())
                if (point.Within(site, Rules.Story.fireRadius))
                    return true;
            return false;
        }

        internal bool CampFireLit
        {
            get
            {
                foreach (var source in fires)
                    if (IsLit(source) && string.IsNullOrEmpty(source.facility) && source.recipe == Rules.Story?.campFireRecipe && AtFireSite(source.point))
                        return true;
                return false;
            }
        }

        internal float TemperatureAt(FirePoint point)
        {
            float outside = OutdoorTemperature;
            if (InWarmCamp(point)) outside = Math.Max(outside, Rules.Needs.comfortLow);
            foreach (var fire in fires)
                if (IsLit(fire) && Rules.Recipe(fire.recipe) is { } recipe && point.Within(fire.point, recipe.radius))
                    return Math.Max(outside, (Rules.Needs.comfortLow + Rules.Needs.comfortHigh) * .5f);
            return outside;
        }

        internal string IgnitionObstacle(HeatSource source)
        {
            var recipe = Rules.Recipe(source.recipe);
            if (AwaitingIncarnation || !source.point.Valid || !float.IsFinite(source.yaw) || recipe == null)
                return "여기에는 불을 피울 수 없다.";
            int rank = RankOf(SkillId.Ignition);
            if (!string.IsNullOrEmpty(source.facility))
            {
                if (!Rules.IgnitionFacilities.TryGetValue(source.facility, out var facility) || !source.point.Within(facility.Point, .05f))
                    return "불을 붙일 수 없는 시설이다.";
                if (rank < facility.RequiredRank)
                    return $"이 시설은 점화 {facility.RequiredRank}랭크부터 불을 붙일 수 있다.";
            }
            else
                foreach (var fixture in Rules.IgnitionFacilities.Values)
                    if (source.point.Within(fixture.Point, .7f))
                        return "시설을 직접 선택하자.";
            if (rank < recipe.rank)
                return $"점화 {recipe.rank}랭크부터 사용할 수 있다.";
            if (fires.Length >= 128)
                return "이 월드에는 더 이상 불을 놓을 수 없다.";
            foreach (var fire in fires)
                if (source.point.Within(fire.point, .9f) || !string.IsNullOrEmpty(source.facility) && fire.facility == source.facility)
                    return "이미 불이 붙어 있다.";
            return null;
        }

        internal bool TryStartIgnition(HeatSource source, FirePoint actor, out IgnitionTrial trial)
        {
            trial = null;
            if (!actor.Within(source.point, 2f))
                return Result(false, "조금 더 다가가야 한다.");
            if (IgnitionObstacle(source) is { } reason)
                return Result(false, reason);
            var recipe = Rules.Recipe(source.recipe);
            if (Inventory.AvailableCount(recipe.material) < recipe.quantity || !Inventory.TryRemove(recipe.material, recipe.quantity))
                return Result(false, $"{ItemCatalog.Get(recipe.material).Name} {recipe.quantity}개가 필요하다.");
            trial = new IgnitionTrial(recipe, source);
            return Result(true, "불씨가 꺼지지 않게 부채질하자.");
        }

        internal bool TryLightFire(IgnitionTrial trial)
        {
            if (trial == null || trial.Result != IgnitionResult.Success)
                return Result(false, "불씨가 꺼졌다. 재료를 다시 모으자.");
            if (IgnitionObstacle(trial.Source) is { } reason)
                return Result(false, reason);
            Array.Resize(ref fires, fires.Length + 1);
            var lit = trial.Source;
            lit.expiresAt = WorldMinute + trial.Recipe.initialMinutes;
            lit.snowRemaining = SnowOnGround && string.IsNullOrEmpty(lit.facility) ? 1f : 0f;
            lit.cooking = false;
            lit.kitchen = null;
            fires[fires.Length - 1] = lit;
            if (HasJourneyStory)
                CheckCampConstruction();
            return Result(true, "불이 붙었다. 가까이 가면 몸을 녹일 수 있다.");
        }

        private void ApplyHeatSources(HeatSource[] sources)
        {
            if (ReferenceEquals(fires, sources)) return;
            var next = sources ?? Array.Empty<HeatSource>();
            if (next.Length > 128)
                throw new ArgumentException("Too many heat sources.");
            for (int i = 0; i < next.Length; i++)
            {
                var source = next[i];
                if (!source.point.Valid || !float.IsFinite(source.yaw) || !(source.snowRemaining is >= 0f and <= 1f) ||
                    !double.IsFinite(source.expiresAt) || source.expiresAt < 0 || Rules.Recipe(source.recipe) == null)
                    throw new ArgumentException("Invalid heat source.");
                if (!source.cooking) continue;
                // An unused cooking stand can be authored with just the stand flag.
                if (Rules.Kitchen != null && (source.kitchen == null || source.kitchen.Uninitialized))
                {
                    if (ReferenceEquals(next, sources)) next = (HeatSource[])sources.Clone();
                    next[i].kitchen = Rules.Kitchen.NewStation();
                }
                // Resume pre-thermal saves without replaying a gesture or consuming inputs again.
                if (source.kitchen is { Cooking: true } batch && Rules.Kitchen?.Dish(batch.recipe) is { } dish &&
                    dish.category != CookingCategory.Cold && batch.step >= 0 &&
                    (batch.step < dish.steps.Length || batch.recipe == "mushroom_soup" && batch.step == 1))
                {
                    if (ReferenceEquals(next, sources)) next = (HeatSource[])sources.Clone();
                    var resumed = batch.Copy();
                    resumed.step = 0;
                    resumed.recipe = null;
                    next[i].kitchen = resumed;
                }
                if (next[i].kitchen == null || !next[i].kitchen.Valid(Rules.Kitchen))
                    throw new ArgumentException("Invalid cooking station.");
            }
            fires = next;
        }
    }

    [Serializable]
    internal sealed class IgnitionCommand
    {
        public HeatSource target;
        public float[] taps;
        public bool abandon;
    }

    internal sealed partial class VillageCampaign
    {
        internal Func<double> IgnitionSeconds = () => System.Diagnostics.Stopwatch.GetTimestamp() /
            (double)System.Diagnostics.Stopwatch.Frequency;
        private readonly Dictionary<string, (IgnitionTrial trial, double started, int era, int life)> ignitionAttempts = new();

        private static FirePoint FireActor(CampaignProfile profile) => new(profile.character.playerX, profile.character.playerZ);

        private bool StartFanning(CampaignProfile profile, VillageState state, IgnitionCommand command)
        {
            if (command == null || !string.IsNullOrEmpty(profile.character.interior.id) ||
                !state.TryStartIgnition(command.target, FireActor(profile), out var trial))
                return false;
            ignitionAttempts[profile.identity] = (trial, IgnitionSeconds(), World.era, profile.character.life);
            return true;
        }

        private bool FinishFanning(CampaignProfile profile, VillageState state, IgnitionCommand command)
        {
            if (!ignitionAttempts.Remove(profile.identity, out var pending) || pending.era != World.era ||
                pending.life != profile.character.life || command == null)
                return false;
            if (command.abandon)
                return state.TryLightFire(null);
            if (command.taps == null || command.taps.Length > 512 ||
                !string.IsNullOrEmpty(profile.character.interior.id) || !FireActor(profile).Within(pending.trial.Source.point, 2))
                return false;
            double elapsed = IgnitionSeconds() - pending.started;
            var trial = pending.trial;
            if (elapsed > trial.Recipe.duration + trial.Recipe.overtime + 15)
                return false;
            foreach (float at in command.taps)
            {
                if (!float.IsFinite(at) || at < trial.Elapsed || at > elapsed || trial.Result != IgnitionResult.Fanning)
                    return false;
                trial.Fan(at);
            }
            trial.AdvanceTo(elapsed);
            return state.TryLightFire(trial);
        }
    }
}
