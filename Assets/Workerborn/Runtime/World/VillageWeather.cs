using System;
using DistantLands.Cozy;
using DistantLands.Cozy.Data;
using UnityEngine;

namespace Workerborn
{
    [DefaultExecutionOrder(100)]
    public sealed class VillageWeather : MonoBehaviour
    {
        public const int SkyLayer = 12;

        [Serializable]
        private struct WeatherChoice
        {
            public WeatherProfile profile;
            [Min(0)] public int weight;
            public VillageSeasons seasons;
            [Min(0), Tooltip("Outdoor visibility in metres. Zero leaves the view clear.")]
            public float sightRange;
            public bool blowingSnow;
        }

        [SerializeField] private CozyWeather sphere;
        [SerializeField] private int seed = 125;
        [SerializeField] private WeatherChoice[] forecast;
        [SerializeField] private WeatherProfile timelessWeather;
        [SerializeField, Tooltip("Optional forecast for the starting date of this map.")]
        private WeatherProfile openingWeather;

        private int appliedDay;
        private int openingDay;
        private SeasonalCalendarRules calendar;
        private AtmosphereProfile originalAtmosphere, seasonalAtmosphere;
        private VillageSeason? appliedSeason;
        internal void SetCalendar(SeasonalCalendarRules rules, int firstDay)
        {
            calendar = rules;
            openingDay = firstDay;
            appliedDay = 0;
            appliedSeason = null;
        }

        private bool MatchesSeason(WeatherChoice choice, int day) => calendar == null || choice.seasons == 0 ||
            (choice.seasons & (VillageSeasons)(1 << (int)calendar.DateAt(day).Season)) != 0;
        private bool indoors;
        private bool timeless;
        private WeatherProfile visibilityProfile;
        private (float Range, bool Snow) visibility;
        internal (float Range, bool Snow) Visibility => indoors || timeless ? default : visibility;

        internal (float Range, bool Snow) VisibilityFor(WeatherProfile profile)
        {
            if (profile != null && forecast != null)
                foreach (var choice in forecast)
                    if (choice.profile == profile)
                        return (choice.sightRange, choice.blowingSnow);
            return default;
        }

        private void UpdateVisibility(WeatherProfile profile)
        {
            if (profile == visibilityProfile)
                return;
            visibilityProfile = profile;
            visibility = VisibilityFor(profile);
        }

        internal void SetPresentation(bool inside, bool outsideTime)
        {
            indoors = inside;
            if (timeless != outsideTime)
            {
                timeless = outsideTime;
                // Reapply the real forecast when leaving, even on the same day.
                appliedDay = 0;
                if (timeless && sphere != null && sphere.isActiveAndEnabled && sphere.timeModule != null)
                {
                    if (originalAtmosphere != null && sphere.atmosphereModule != null)
                        sphere.atmosphereModule.atmosphereProfile = originalAtmosphere;
                    appliedSeason = null;
                    SetClock(720f);
                    // COZY's weather profiles also drive ambient audio and
                    // other FX; a fixed clear profile avoids freezing rain
                    // sounds or storms while just hiding the weather meshes.
                    ApplyWeather(timelessWeather);
                }
            }
            ClassifyWeatherEffects();
        }

        private void LateUpdate()
        {
            ClassifyWeatherEffects();
            if (sphere != null && sphere.weatherModule?.ecosystem?.currentWeather is { } current)
                UpdateVisibility(current);
        }

        private void ApplySeason(VillageSeason season)
        {
            var module = sphere.atmosphereModule;
            if (appliedSeason == season || module == null || module.atmosphereProfile == null)
                return;
            if (seasonalAtmosphere == null)
            {
                originalAtmosphere = module.atmosphereProfile;
                seasonalAtmosphere = Instantiate(originalAtmosphere);
                seasonalAtmosphere.hideFlags = HideFlags.DontSave;
            }
            var (zenith, horizon) = season switch
            {
                VillageSeason.Imbolc => (new Color(.26f, .56f, .76f), new Color(.61f, .78f, .82f)),
                VillageSeason.Beltane => (new Color(.13f, .42f, .75f), new Color(.42f, .66f, .89f)),
                VillageSeason.Lughnasadh => (new Color(.34f, .49f, .67f), new Color(.80f, .68f, .55f)),
                _ => (new Color(.52f, .65f, .80f), new Color(.80f, .87f, .94f))
            };
            seasonalAtmosphere.skyZenithColor = SeasonalGradient(originalAtmosphere.skyZenithColor, zenith);
            seasonalAtmosphere.skyHorizonColor = SeasonalGradient(originalAtmosphere.skyHorizonColor, horizon);
            seasonalAtmosphere.fogColor5 = SeasonalGradient(originalAtmosphere.fogColor5, horizon);
            module.atmosphereProfile = seasonalAtmosphere;
            appliedSeason = season;
        }

        private static VariableProperty SeasonalGradient(VariableProperty original, Color daylight)
        {
            if (original == null)
                return new VariableProperty { colorVal = daylight };
            var source = original.gradientVal;
            var keys = source != null && original.mode == VariableProperty.Mode.interpolate ? source.colorKeys :
                new[] { new GradientColorKey(original.colorVal, 0f), new GradientColorKey(original.colorVal, 1f) };
            for (int i = 0; i < keys.Length; i++)
            {
                float hour = keys[i].time * 24f;
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6.5f, 8.5f, hour)) *
                    Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(15.5f, 18.5f, hour));
                keys[i].color = Color.Lerp(keys[i].color, daylight, weight * .83f);
            }
            var gradient = new Gradient();
            gradient.SetKeys(keys, source?.alphaKeys ?? new[] {
                new GradientAlphaKey(original.colorVal.a, 0f), new GradientAlphaKey(original.colorVal.a, 1f) });
            return new VariableProperty { mode = VariableProperty.Mode.interpolate, gradientVal = gradient };
        }

        private void ClassifyWeatherEffects()
        {
            if (!indoors || sphere == null)
                return;
            // COZY can instantiate new effects when the forecast changes indoors.
            SetSkyLayer(sphere.particleFXParent);
            SetSkyLayer(sphere.thunderFXParent);
            SetSkyLayer(sphere.visualFXParent);
        }

        private static void SetSkyLayer(Transform effect)
        {
            if (effect == null)
                return;
            if (effect.gameObject.layer != SkyLayer)
                effect.gameObject.layer = SkyLayer;
            for (int i = 0; i < effect.childCount; i++)
                SetSkyLayer(effect.GetChild(i));
        }

        public WeatherProfile ProfileForDay(int day)
        {
            if (day == openingDay && openingWeather != null)
                return openingWeather;
            if (forecast == null)
                return null;

            double total = 0;
            foreach (var choice in forecast)
                if (choice.profile != null && choice.weight > 0 && MatchesSeason(choice, day))
                    total += choice.weight;

            if (total <= 0)
                return null;

            double roll = DayRoll(day) * total;
            foreach (var choice in forecast)
                if (choice.profile != null && choice.weight > 0 && MatchesSeason(choice, day))
                {
                    roll -= choice.weight;
                    if (roll < 0)
                        return choice.profile;
                }

            return null;
        }

        public string NameForDay(int day)
        {
            // Use the same effective profile as the fog and snow renderer.
            var effective = day == appliedDay && visibilityProfile != null ? visibilityProfile : ProfileForDay(day);
            if (VisibilityFor(effective).Snow) return "눈보라";
            string profile = effective?.name;
            return profile switch
            {
                "Clear" => "맑음",
                "Mist" or "Foggy" or "Fog" => "안개",
                "Thunderstorm" or "Storm" => "뇌우",
                "Blizzard" or "Heavy Snow" => "눈보라",
                "Partly Cloudy" => "구름 조금",
                "Light Rain" => "약한 비",
                "Cloudy" => "흐림",
                "Overcast" => "흐림",
                "Rain" => "비",
                "Heavy Rain" => "비바람",
                "Light Snow" or "VillageSnow" => "눈",
                _ => profile ?? ""
            };
        }

        private double DayRoll(int day)
        {
            // Mix the saved date and the authored seed without touching the game's random state.
            unchecked
            {
                uint hash = (uint)seed + (uint)day * 0x9e3779b9u;
                hash = (hash ^ (hash >> 16)) * 0x85ebca6bu;
                hash = (hash ^ (hash >> 13)) * 0xc2b2ae35u;
                return (hash ^ (hash >> 16)) / 4294967296d;
            }
        }

        public void SetDate(int day, float minute)
        {
            if (timeless || sphere == null || !sphere.isActiveAndEnabled || sphere.timeModule == null)
                return;

            SetClock(minute);

            if (sphere.weatherModule?.ecosystem == null)
                return;
            // The world calendar owns the forecast, including a stopped clock.
            if (appliedDay == day)
            {
                ApplyWeather(ProfileForDay(day));
                return;
            }

            appliedDay = day;
            var time = sphere.timeModule;
            int yearLength = Mathf.Max(1, time.DaysPerYear);
            if (calendar != null)
            {
                var date = calendar.DateAt(day);
                ApplySeason(date.Season);
                // Keep the weather package's original seasonal presentation
                // (Imbolc/spring at zero), independent of the civil new year
                // beginning at Samhain.
                long visualDay = (long)(date.Year - 1) * calendar.DaysPerYear + date.DayOfYear - 1 +
                    calendar.DaysPerYear - SeasonalCalendarRules.DaysInSeason(VillageSeason.Samhain);
                time.currentDay = (int)((visualDay % calendar.DaysPerYear) * yearLength / calendar.DaysPerYear);
                time.currentYear = (int)(visualDay / calendar.DaysPerYear);
            }
            else
            {
                time.currentDay = (day - 1) % yearLength;
                time.currentYear = (day - 1) / yearLength;
            }

            ApplyWeather(ProfileForDay(day));
        }

        private void SetClock(float minute)
        {
            var clock = sphere.timeModule.currentTime ??= new MeridiemTime();
            int seconds = Mathf.FloorToInt(Mathf.Repeat(minute, 1440) * 60f);
            clock.hours = seconds / 3600;
            clock.minutes = seconds / 60 % 60;
            clock.seconds = seconds % 60;
            clock.milliseconds = 0;
        }

        private void ApplyWeather(WeatherProfile selected)
        {
            UpdateVisibility(selected);
            var ecosystem = sphere.weatherModule?.ecosystem;
            if (ecosystem != null && selected != null && ecosystem.currentWeather != selected)
                ecosystem.SetWeather(selected, 0f);
        }

        private void OnDestroy()
        {
            if (seasonalAtmosphere == null)
                return;
            if (sphere != null && sphere.atmosphereModule != null && sphere.atmosphereModule.atmosphereProfile == seasonalAtmosphere)
                sphere.atmosphereModule.atmosphereProfile = originalAtmosphere;
            Destroy(seasonalAtmosphere);
        }
    }
}
