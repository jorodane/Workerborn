using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    public sealed class VillageLighting : MonoBehaviour
    {
        [SerializeField] private Light sun;
        [SerializeField] private Light[] lanterns;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private VillageWeather weather;
        [SerializeField, Range(0f, 24f)] private float dawnHour = 5.5f;
        [SerializeField, Range(0f, 24f)] private float duskHour = 17.5f;
        [SerializeField, Min(.1f)] private float transitionHours = 2f;
        [SerializeField] private Color dayLight = new Color(1f, .96f, .88f);
        [SerializeField] private Color nightLight = new Color(.68f, .8f, 1f);
        [SerializeField, Range(.1f, 1f)] private float nightIntensity = .77f;
        [SerializeField] private Color nightSkyTint = new Color(.31f, .43f, .58f);
        [SerializeField] private Color dayAmbient = new Color(.79f, .84f, .77f);
        [SerializeField] private Color nightAmbient = new Color(.56f, .68f, .83f);
        [SerializeField] private Color cloudBackground = new Color(.72f, .80f, .91f, 1f);
        [Header("Outdoor light")]
        [SerializeField] private Color horizonLight = new Color(1f, .70f, .44f);
        [SerializeField] private Color snowBounce = new Color(.52f, .66f, .78f);
        [Header("Seasonal landscape")]
        [SerializeField] private LandscapeSeasonColor spring = new LandscapeSeasonColor(new Color(.68f, .76f, .35f), .6f, 0f, .2f);
        [SerializeField] private LandscapeSeasonColor summer = new LandscapeSeasonColor(new Color(.31f, .69f, .24f), .52f, 0f, .18f);
        [SerializeField] private LandscapeSeasonColor autumn = new LandscapeSeasonColor(new Color(1f, .64f, .24f), .86f, .12f, .28f);
        [SerializeField] private LandscapeSeasonColor winter = new LandscapeSeasonColor(new Color(.94f, .97f, 1f), .97f, .77f, .72f);

        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private Material sourceSky, sceneSky;
        private Color daySkyTint;
        private float sunIntensity;
        private float[] lanternIntensities;
        private Vector3 sunAngles;
        private float previousNight = -1f, previousArc;
        private bool winterGround, previousSnow;
        private CameraClearFlags outdoorClearFlags;
        private int outdoorCullingMask;
        private Color outdoorBackground;
        private bool indoors;
        private bool timeless;
        private SeasonalCalendarRules calendar;
        private VillageSeasonLandscape landscape;

        private void Awake()
        {
            if (worldCamera != null)
            {
                outdoorClearFlags = worldCamera.clearFlags;
                outdoorCullingMask = worldCamera.cullingMask;
                outdoorBackground = worldCamera.backgroundColor;
            }
            if (sun != null)
            {
                sunIntensity = sun.intensity;
                sunAngles = sun.transform.eulerAngles;
            }
            lanternIntensities = new float[lanterns?.Length ?? 0];
            for (int i = 0; i < lanternIntensities.Length; i++)
                if (lanterns[i] != null)
                    lanternIntensities[i] = lanterns[i].intensity;

            sourceSky = RenderSettings.skybox;
            if (sourceSky != null && sourceSky.HasProperty(Tint))
            {
                daySkyTint = sourceSky.GetColor(Tint);
                sceneSky = new Material(sourceSky) { name = sourceSky.name + " (Village Lighting)" };
                RenderSettings.skybox = sceneSky;
            }
        }

        internal void SetCalendar(VillageRules rules, Terrain terrain, IReadOnlyList<HarvestableCrop> crops)
        {
            calendar = rules.Calendar;
            weather?.SetCalendar(calendar, rules.InitialDay);
            if (terrain == null) return;
            var slopes = new SnowSlopes(terrain);
            rules.SnowRetention = slopes.At;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                Resources.Load<Shader>("VillageSeasonPalette") is { isSupported: true } shader)
                landscape = new VillageSeasonLandscape(terrain, shader, crops, slopes);
        }

        internal bool UpdateThaw(VillageState state) => landscape?.UpdateThaw(state) == true;
        internal TerrainData AuthoredGround => landscape?.AuthoredGround;

        internal (float Range, bool Snow) Visibility => weather != null ? weather.Visibility : default;

        public string WeatherName(int day) => weather != null ? weather.NameForDay(day) : "";

        internal void SetAreaBackground(bool inside, bool clouds)
        {
            if (indoors == inside && timeless == clouds)
                return;
            indoors = inside;
            timeless = clouds;
            bool hideWeather = inside || clouds;
            weather?.SetPresentation(hideWeather, clouds);
            previousNight = -1f;
            if (clouds)
                SetTime(720f);
            if (worldCamera == null)
                return;
            worldCamera.clearFlags = hideWeather ? CameraClearFlags.SolidColor : outdoorClearFlags;
            worldCamera.backgroundColor = clouds ? cloudBackground : inside ? Color.black : outdoorBackground;
            worldCamera.cullingMask = hideWeather ? outdoorCullingMask & ~(1 << VillageWeather.SkyLayer) : outdoorCullingMask;
        }

        public void SetDate(int day, float minute)
        {
            if (timeless)
                return;
            if (calendar != null)
            {
                var season = calendar.DateAt(day).Season;
                winterGround = season == VillageSeason.Samhain;
                landscape?.Apply(season, season switch
                {
                    VillageSeason.Imbolc => spring,
                    VillageSeason.Beltane => summer,
                    VillageSeason.Lughnasadh => autumn,
                    _ => winter
                });
            }
            weather?.SetDate(day, minute);
            SetTime(minute);
        }

        public void SetTime(float minute)
        {
            if (timeless)
                minute = 720f;
            float hour = Mathf.Repeat(minute / 60f, 24f);
            float daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(dawnHour, dawnHour + transitionHours, hour))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(duskHour, duskHour + transitionHours, hour));
            float night = 1f - daylight;
            // Return to the authored moon direction at both ends of the day.
            bool outdoors = !indoors && !timeless;
            bool snow = outdoors && winterGround;
            float arc = outdoors ? daylight * (2f * Mathf.InverseLerp(dawnHour, duskHour + transitionHours, hour) - 1f) : 0f;
            if (Mathf.Approximately(night, previousNight) && Mathf.Approximately(arc, previousArc) && previousSnow == snow)
                return;
            previousNight = night;
            previousArc = arc;
            previousSnow = snow;
            float twilight = outdoors ? 4f * daylight * night : 0f;
            Color noon = snow ? Color.Lerp(dayLight, Color.white, .42f) : dayLight;
            if (sun != null)
            {
                sun.color = Color.Lerp(Color.Lerp(noon, nightLight, night), horizonLight, twilight * .82f);
                sun.intensity = sunIntensity * Mathf.Lerp(1f, nightIntensity, night);
                float drop = Mathf.Min(Mathf.Max(sunAngles.x - 22f, 0f), 14f);
                sun.transform.rotation = Quaternion.Euler(sunAngles.x - drop * arc * arc,
                    sunAngles.y + night * 28f + arc * 40f, sunAngles.z);
            }
            if (sceneSky != null)
                sceneSky.SetColor(Tint, Color.Lerp(Color.Lerp(daySkyTint, nightSkyTint, night), horizonLight, twilight * .32f));
            Color sky = Color.Lerp(snow ? new Color(.73f, .84f, .94f) : dayAmbient, nightAmbient, night);
            outdoorBackground = Color.Lerp(sky, horizonLight, twilight * .18f);
            if (worldCamera != null && !indoors && !timeless)
                worldCamera.backgroundColor = outdoorBackground;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            Color horizon = Color.Lerp(snow ? new Color(.53f, .62f, .73f) : new Color(.54f, .61f, .49f),
                new Color(.39f, .5f, .66f), night);
            RenderSettings.ambientEquatorColor = Color.Lerp(horizon, horizonLight, twilight * .16f);
            RenderSettings.ambientGroundColor = Color.Lerp(snow ? snowBounce : new Color(.36f, .42f, .31f),
                new Color(.27f, .35f, .48f), night);

            float glow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .9f, night));
            for (int i = 0; i < lanternIntensities.Length; i++)
                if (lanterns[i] != null)
                {
                    lanterns[i].intensity = lanternIntensities[i] * glow;
                    lanterns[i].enabled = glow > .001f;
                }
        }

        private void OnDestroy()
        {
            landscape?.Dispose();
            if (sceneSky == null)
                return;
            if (RenderSettings.skybox == sceneSky)
                RenderSettings.skybox = sourceSky;
            Destroy(sceneSky);
        }
    }
}
