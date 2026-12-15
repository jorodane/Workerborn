using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public sealed class IgnitionRecipe
    {
        public string id, title, material;
        public int rank = 1, quantity = 5;
        public float radius = 4.5f, scale = 1f;
        public float threshold = .8f, gain = .055f, decay = .115f;
        public float duration = 12f, sustain = 2f, overtime = 2f;
        internal bool Valid => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title) &&
            rank is >= 1 and <= SkillProgression.MaxRank && quantity > 0 && ItemCatalog.Contains(material) &&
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

    public sealed partial class VillageState
    {
        private HeatSource[] fires = Array.Empty<HeatSource>();
        internal IReadOnlyList<HeatSource> Fires => fires;
        internal IgnitionRecipe CampFire => Rules.Recipe(Rules.Story?.campFireRecipe);
        internal bool NeedsCampFire => IsPrologue && CampStage == CampPhase.Establish &&
            CampArrivalComplete && CampFire != null;
        internal bool CanLearnIgnition => Journey == SoulJourney.CampHelper && RankOf(SkillId.Ignition) < 1 &&
            CampFire is { } recipe && Inventory.AvailableCount(recipe.material) >= recipe.quantity;

        internal bool TryLearnIgnition(string teacher)
        {
            if (!CanLearnIgnition || teacher != Rules.Story.campLeaderId || !LearnSkill(SkillId.Ignition, 1))
                return Result(false, "나뭇가지를 모아 모이라에게 가져가세요.");
            return Result(true, "점화 1랭크를 배웠어요. 불씨를 고르고 위치를 지정하세요.");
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
                if (point.Within(site, .38f))
                    return true;
            return false;
        }

        internal bool CampFireLit
        {
            get
            {
                foreach (var source in fires)
                    if (string.IsNullOrEmpty(source.facility) && source.recipe == Rules.Story?.campFireRecipe && AtFireSite(source.point))
                        return true;
                return false;
            }
        }

        internal float TemperatureAt(FirePoint point)
        {
            float outside = OutdoorTemperature;
            foreach (var fire in fires)
                if (Rules.Recipe(fire.recipe) is { } recipe && point.Within(fire.point, recipe.radius))
                    return Math.Max(outside, (Rules.Needs.comfortLow + Rules.Needs.comfortHigh) * .5f);
            return outside;
        }

        internal string IgnitionObstacle(HeatSource source)
        {
            var recipe = Rules.Recipe(source.recipe);
            if (AwaitingIncarnation || !source.point.Valid || recipe == null)
                return "여기에는 불을 피울 수 없어요.";
            int rank = RankOf(SkillId.Ignition);
            if (!string.IsNullOrEmpty(source.facility))
            {
                if (!Rules.IgnitionFacilities.TryGetValue(source.facility, out var facility) || !source.point.Within(facility.Point, .05f))
                    return "불을 붙일 수 없는 시설이에요.";
                if (rank < facility.RequiredRank)
                    return $"이 시설은 점화 {facility.RequiredRank}랭크부터 불을 붙일 수 있어요.";
            }
            else
                foreach (var fixture in Rules.IgnitionFacilities.Values)
                    if (source.point.Within(fixture.Point, .7f))
                        return "시설을 직접 선택하세요.";
            if (rank < recipe.rank)
                return $"점화 {recipe.rank}랭크부터 사용할 수 있어요.";
            // Keep a nearby free placement from blocking the last objective site.
            if (NeedsCampFire && (source.recipe != CampFire.id || !AtFireSite(source.point)))
                foreach (var site in CampFireSites())
                    if (source.point.Within(site, .9f))
                        return "표시된 자리에는 지정된 불씨를 놓아 주세요.";
            if (fires.Length >= 128)
                return "이 월드에는 더 이상 불을 놓을 수 없어요.";
            foreach (var fire in fires)
                if (source.point.Within(fire.point, .9f) || !string.IsNullOrEmpty(source.facility) && fire.facility == source.facility)
                    return "이미 불이 붙어 있어요.";
            return null;
        }

        internal bool TryStartIgnition(HeatSource source, FirePoint actor, out IgnitionTrial trial)
        {
            trial = null;
            if (!actor.Within(source.point, 2f))
                return Result(false, "조금 더 가까이 가야 해요.");
            if (IgnitionObstacle(source) is { } reason)
                return Result(false, reason);
            var recipe = Rules.Recipe(source.recipe);
            if (Inventory.AvailableCount(recipe.material) < recipe.quantity || !Inventory.TryRemove(recipe.material, recipe.quantity))
                return Result(false, $"{ItemCatalog.Get(recipe.material).Name} {recipe.quantity}개가 필요해요.");
            trial = new IgnitionTrial(recipe, source);
            return Result(true, "불씨가 꺼지지 않게 부채질하세요.");
        }

        internal bool TryLightFire(IgnitionTrial trial)
        {
            if (trial == null || trial.Result != IgnitionResult.Success)
                return Result(false, "불씨가 꺼졌어요. 재료를 다시 모아 주세요.");
            if (IgnitionObstacle(trial.Source) is { } reason)
                return Result(false, reason);
            Array.Resize(ref fires, fires.Length + 1);
            fires[fires.Length - 1] = trial.Source;
            if (HasJourneyStory)
                CheckCampConstruction();
            return Result(true, "불이 붙었어요. 가까이 가면 몸을 녹일 수 있어요.");
        }

        private void ApplyHeatSources(HeatSource[] sources)
        {
            fires = sources ?? Array.Empty<HeatSource>();
            if (fires.Length > 128)
                throw new ArgumentException("Too many heat sources.");
            foreach (var source in fires)
                if (!source.point.Valid || Rules.Recipe(source.recipe) == null)
                    throw new ArgumentException("Invalid heat source.");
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
