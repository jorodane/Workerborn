using System;

namespace Workerborn
{
    // A heat source stores the fraction still to melt at the coldest point
    // on its rim. One scalar per fire reconstructs the depth at any position.
    internal readonly struct SnowCover : IEquatable<SnowCover>
    {
        internal const float FullDepth = .42f;
        // The saved heightmap is bare soil. Heights are normalized, snow is in metres.
        internal static float SurfaceHeight(float soil, float metres, float depth) =>
            Math.Min(1f, soil + Math.Clamp(depth, 0f, FullDepth) / metres);

        // Measure support from the actual surface, including interpolation across
        // a partially melted cell. The fire simulation can be a tick ahead of it.
        internal static float BootSink(float depth) => Math.Clamp(depth, 0f, FullDepth);

        // A falling body meets the snow before the end of the clip. Limit
        // the offset by the remaining hip clearance above the resting pose.
        internal static float RestSink(float depth, float hipHeight, float scale) =>
            Math.Clamp(hipHeight - .22f * scale, 0f, BootSink(depth));

        // Grade is rise / horizontal run. Full cover up to 25 degrees,
        // a smooth transition to exposed ground at 40 degrees.
        internal static float Retention(float gradeSquared)
        {
            const float full = .21744f, bare = .70409f; // tan(angle)^2
            float t = Math.Clamp((gradeSquared - full) / (bare - full), 0f, 1f);
            return 1f - t * t * (3f - 2f * t);
        }

        internal readonly FirePoint Center;
        internal readonly float Radius, Remaining;

        internal SnowCover(FirePoint center, float radius, float remaining)
        {
            Center = center;
            Radius = radius;
            Remaining = remaining;
        }

        public bool Equals(SnowCover other) => Center.x == other.Center.x && Center.z == other.Center.z &&
            Radius == other.Radius && Remaining == other.Remaining;
        public override bool Equals(object obj) => obj is SnowCover other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Center.x, Center.z, Radius, Remaining);

        internal float Depth(float x, float z)
        {
            float dx = x - Center.x, dz = z - Center.z;
            float distance2 = dx * dx + dz * dz;
            if (Radius <= 0f || distance2 > Radius * Radius) return FullDepth;
            // The center receives four times as much heat as the outer rim.
            float time = .25f + .75f * distance2 / (Radius * Radius);
            return FullDepth * Math.Max(0f, 1f - (1f - Remaining) / time);
        }
    }

    public sealed partial class VillageState
    {
        internal bool SnowOnGround => Rules.Calendar.DateAt(Day).Season == VillageSeason.Samhain;
        internal const float ThawedCampRadius = 14f;
        internal bool InWarmCamp(FirePoint point) => Camp.lamps == 4 && Rules.CampJoinPoint is { } camp &&
            point.Within(new FirePoint(camp.X, camp.Z), ThawedCampRadius);

        internal SnowCover CampCover => Camp.lamps == 4 && Rules.CampJoinPoint is { } camp
            ? new SnowCover(new FirePoint(camp.X, camp.Z), ThawedCampRadius, Camp.snowRemaining) : default;

        internal SnowCover FireCover(HeatSource fire) => IsLit(fire) && string.IsNullOrEmpty(fire.facility)
            ? new SnowCover(fire.point, Rules.Recipe(fire.recipe)?.radius ?? 0f, fire.snowRemaining) : default;

        // Only the live demonstration needs a cursor. On a restored camp
        // the completed arrival already establishes both cleared beds.
        internal float? CampTorchProgress { get; set; }
        internal SnowCover RestSiteCover(int index)
        {
            // Lighting the first fire advances the camp stage before it
            // warms the beds. Keep the cleared soil until the patients wake.
            bool occupied = CampClearingFound && (CampStage == CampPhase.Establish || PreparingSupper);
            float cleared = CampTorchProgress ?? (occupied ? Rules.CampRestSites.Count : 0);
            float fraction = Math.Clamp(cleared - index, 0f, 1f);
            return fraction > 0f ? new SnowCover(Rules.CampRestSites[index], 2.1f, 1f - fraction) : default;
        }

        internal float SnowDepthAt(FirePoint point)
        {
            if (!SnowOnGround) return 0f;
            float depth = CampCover.Depth(point.x, point.z);
            foreach (var fire in fires)
                depth = Math.Min(depth, FireCover(fire).Depth(point.x, point.z));
            for (int i = 0; i < Rules.CampRestSites.Count; i++)
                depth = Math.Min(depth, RestSiteCover(i).Depth(point.x, point.z));
            return depth * (Rules.SnowRetention?.Invoke(point.x, point.z) ?? 1f);
        }

        internal bool SnowAt(FirePoint point) => SnowDepthAt(point) > 0f;

        // Heat follows real simulation seconds even when a story beat holds
        // the calendar still. Local and shared worlds use the same step.
        internal void AdvanceSnow(float seconds)
        {
            var camp = Camp;
            AdvanceSnow(ref fires, ref camp, Rules, Day, Minute, seconds);
            Camp = camp;
        }

        internal static bool AdvanceSnow(ref HeatSource[] sources, ref CampProjects camp, VillageRules rules,
            int day, float minute, float seconds)
        {
            if (!float.IsFinite(seconds) || seconds <= 0f) return false;
            bool warmCamp = camp is { lamps: 4, snowRemaining: > 0f };
            if (!warmCamp && !(sources is { Length: > 0 })) return false;
            float outside = rules.Calendar.Temperature(day, minute);
            // At 20 C a full column takes twelve seconds at the rim.
            float Loss(float heated) => Math.Max(0f, Math.Max(outside, heated) + Math.Min(0f, outside) * .25f) * seconds / 240f;
            warmCamp &= Loss(rules.Needs.comfortLow) > 0f;
            if (warmCamp)
            {
                camp = camp.Copy();
                camp.snowRemaining = Math.Max(0f, camp.snowRemaining - Loss(rules.Needs.comfortLow));
            }
            if (sources == null) return warmCamp;
            double clock = VillageCalendar.Clock(day, minute);
            float loss = Loss((rules.Needs.comfortLow + rules.Needs.comfortHigh) * .5f);
            bool changed = false;
            for (int i = 0; i < sources.Length; i++)
            {
                var fire = sources[i];
                if (fire.snowRemaining <= 0 || fire.expiresAt <= clock || loss <= 0f) continue;
                if (!changed) sources = (HeatSource[])sources.Clone();
                sources[i].snowRemaining = Math.Max(0f, fire.snowRemaining - loss);
                changed = true;
            }
            return warmCamp || changed;
        }
    }
}
