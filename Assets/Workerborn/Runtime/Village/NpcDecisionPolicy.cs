using System;
using System.Collections.Generic;

namespace Workerborn
{
    // Shortage is an episode, not a periodic speech timer. A persistent
    // shortage can last days without repeating its complaint. A fresh meal
    // window or sustained recovery can begin a genuinely new episode.
    internal sealed class NeedEpisodeMemory
    {
        private const double RecoveryMinutes = 60d;
        private const double SpeechGapMinutes = 90d;
        private sealed class Episode
        {
            internal bool Unmet, Spoken, Seen;
            internal double RecoveredSince = -1d, Period;
        }
        private readonly Dictionary<string, Episode> episodes = new Dictionary<string, Episode>(StringComparer.Ordinal);
        private readonly List<string> expired = new List<string>();
        private double nextSpeech = -1d;

        internal void Observe(IReadOnlyList<CharacterNeed> needs, double now)
        {
            foreach (var episode in episodes.Values)
                episode.Seen = false;
            foreach (var need in needs)
            {
                string id = need.Rule.id;
                if (!episodes.TryGetValue(id, out var episode) ||
                    need.Rule.source == NeedSource.Meal && episode.Period != need.PeriodStartedAt)
                    episodes[id] = episode = new Episode { Period = need.PeriodStartedAt };
                episode.Seen = true;
                float trigger = Math.Clamp(need.Rule.complainBelow, 0f, 1f);
                if (need.Satisfaction < trigger)
                {
                    episode.Unmet = true;
                    episode.RecoveredSince = -1d;
                }
                else if (episode.Unmet)
                {
                    float recovered = need.Rule.source == NeedSource.ItemReserve ? 1f : Math.Max(.7f, Math.Min(1f, trigger + .25f));
                    if (need.Satisfaction < recovered)
                        episode.RecoveredSince = -1d;
                    else if (episode.RecoveredSince < 0d)
                        episode.RecoveredSince = now;
                    else if (now - episode.RecoveredSince >= RecoveryMinutes)
                    {
                        episode.Unmet = false;
                        episode.Spoken = false;
                        episode.RecoveredSince = -1d;
                    }
                }
            }
            expired.Clear();
            foreach (var entry in episodes)
                if (!entry.Value.Seen)
                    expired.Add(entry.Key);
            foreach (var id in expired)
                episodes.Remove(id);
        }

        internal bool TryAnnounce(CharacterNeed need, double now)
        {
            if (!episodes.TryGetValue(need.Rule.id, out var episode) || !episode.Unmet || episode.Spoken ||
                need.Satisfaction >= need.Rule.complainBelow || now < nextSpeech)
                return false;
            episode.Spoken = true;
            nextSpeech = now + SpeechGapMinutes;
            return true;
        }
    }

    internal static class NpcRestPolicy
    {
        internal const float SeatSpaceRadius = .36f;
        internal static bool FootprintsOverlap(float horizontalDistanceSquared, float firstRadius, float secondRadius)
        {
            float spacing = firstRadius + secondRadius;
            return horizontalDistanceSquared < spacing * spacing;
        }

        internal static float SocialInterval(float baseline, float sociability) =>
            baseline / Math.Clamp(sociability, .35f, 1.8f);

        internal static float RestDistanceCost(float nearestPerson, float preferredDistance, float sociability)
        {
            float difference = Math.Clamp(nearestPerson, 0f, 6f) - Math.Clamp(preferredDistance, 1.3f, 4f);
            return difference < 0f ? -difference * 2.7f : difference * .3f * Math.Clamp(sociability, .35f, 1.8f);
        }
    }

    internal static class NpcSupplyPolicy
    {
        internal static int BatchSize(int configured, int capacity) => Math.Min(Math.Max(1, configured), Math.Max(0, capacity));

        internal static bool WorthRestocking(int configured, int capacity, int remaining)
        {
            int batch = BatchSize(configured, capacity);
            return batch > 0 && remaining >= batch;
        }

        internal static bool ShouldDeliver(int carried, int target, int remaining, bool canGatherMore, bool alreadyDelivering)
            => carried > 0 && remaining > 0 && (alreadyDelivering ||
                carried >= Math.Min(Math.Max(1, target), remaining) || !canGatherMore);
    }
}
