using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Workerborn
{
    internal static class VideoPreferences
    {
        private const string Prefix = TitleSettingsView.Prefix;
        private const string Width = Prefix + "Width", Height = Prefix + "Height";
        private const string VSync = Prefix + "VSync", Rate = Prefix + "FrameRate";
        private const string Scale = Prefix + "Scale", Shadows = Prefix + "ShadowDistance";
        private const string Samples = Prefix + "MSAA", Textures = Prefix + "Textures";
        private const string Detail = Prefix + "Detail", Filtering = Prefix + "Anisotropic";
        internal const string Filter = Prefix + "ColorVision";
        private static readonly int[] Rates = { -1, 30, 60, 90, 120, 144, 165, 240 };
        private static readonly int[] Scales = { 60, 70, 80, 90, 100, 110, 125 };
        private static readonly int[] Distances = { 0, 25, 50, 80, 120 };
        private static readonly float[] Lod = { .5f, 1f, 1.5f, 2f, 3f };
        private static UniversalRenderPipelineAsset runtime, original;
        private static int TextureLimit
        {
#if UNITY_2022_2_OR_NEWER
            get => QualitySettings.globalTextureMipmapLimit;
            set => QualitySettings.globalTextureMipmapLimit = value;
#else
            get => QualitySettings.masterTextureLimit;
            set => QualitySettings.masterTextureLimit = value;
#endif
        }

        internal static int VisionMode { get; private set; }
        // The screen-space HUD is drawn after URP's color correction.
        internal static Color HealthColor => VisionMode == 3 ? new Color32(224, 79, 120, 255) : new Color32(236, 155, 41, 255);
        internal static Color StaminaColor => VisionMode == 3 ? new Color32(37, 195, 158, 255) : new Color32(76, 175, 230, 255);

        internal static void Restore()
        {
            if (PlayerPrefs.HasKey(Width) || PlayerPrefs.HasKey(SettingsWindowView.FullscreenKey))
                SetDisplay(SelectedResolution(Resolutions()));
            ApplyRate();
            ApplyDetail();
            ApplyFilter();
        }

        internal static Vector2Int[] Resolutions()
        {
            var choices = new List<Vector2Int>();
            foreach (var mode in Screen.resolutions)
            {
                var size = new Vector2Int(mode.width, mode.height);
                if (!choices.Contains(size))
                    choices.Add(size);
            }
            var current = new Vector2Int(Screen.width, Screen.height);
            if (!choices.Contains(current))
                choices.Add(current);
            choices.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return choices.ToArray();
        }

        private static Vector2Int SelectedResolution(Vector2Int[] choices)
        {
            var requested = new Vector2Int(PlayerPrefs.GetInt(Width, Screen.width), PlayerPrefs.GetInt(Height, Screen.height));
            return Array.IndexOf(choices, requested) >= 0 ? requested : new Vector2Int(Screen.width, Screen.height);
        }

        private static void SetDisplay(Vector2Int size)
        {
            bool full = PlayerPrefs.GetInt(SettingsWindowView.FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            PlayerPrefs.SetInt(Width, size.x);
            PlayerPrefs.SetInt(Height, size.y);
            Screen.SetResolution(size.x, size.y, full ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        private static int Read(string key, int max, int fallback = 0) => Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), 0, max);

        private static void ApplyRate()
        {
            if (PlayerPrefs.HasKey(VSync))
                QualitySettings.vSyncCount = Read(VSync, 1);
            if (PlayerPrefs.HasKey(Rate))
                Application.targetFrameRate = Rates[Read(Rate, Rates.Length - 1)];
        }

        private static void ApplyDetail()
        {
            if (PlayerPrefs.HasKey(Textures))
                TextureLimit = Read(Textures, 2);
            if (PlayerPrefs.HasKey(Detail))
                QualitySettings.lodBias = Lod[Read(Detail, Lod.Length - 1)];
            if (PlayerPrefs.HasKey(Filtering))
                QualitySettings.anisotropicFiltering = (AnisotropicFiltering)Read(Filtering, 2);
            if (!PlayerPrefs.HasKey(Scale) && !PlayerPrefs.HasKey(Shadows) && !PlayerPrefs.HasKey(Samples))
                return;
            // Never edit the serialized pipeline shared by all scenes in the Editor.
            if (runtime == null)
            {
                original = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                if (original == null)
                    return;
                runtime = UnityEngine.Object.Instantiate(original);
                runtime.hideFlags = HideFlags.DontSave;
                QualitySettings.renderPipeline = runtime;
                Application.quitting += Release;
            }
            if (PlayerPrefs.HasKey(Scale))
                runtime.renderScale = Scales[Read(Scale, Scales.Length - 1)] * .01f;
            if (PlayerPrefs.HasKey(Shadows))
                runtime.shadowDistance = Distances[Read(Shadows, Distances.Length - 1)];
            if (PlayerPrefs.HasKey(Samples))
                runtime.msaaSampleCount = 1 << Read(Samples, 3);
        }

        private static void Release()
        {
            Application.quitting -= Release;
            if (QualitySettings.renderPipeline == runtime)
                QualitySettings.renderPipeline = original;
            UnityEngine.Object.Destroy(runtime);
            runtime = null;
        }

        internal static void ApplyFilter()
        {
            VisionMode = Read(Filter, 3);
            Shader.SetGlobalFloat("_WorkerbornVision", VisionMode);
        }

        internal static void Draw(TitleSettingsView view, Vector2Int[] choices)
        {
            Vector2Int size = SelectedResolution(choices);
            int index = Array.IndexOf(choices, size);
            view.Toggle("화면 모드", SettingsWindowView.FullscreenKey, "창 모드", "전체 화면", Screen.fullScreen, () => SetDisplay(size));
            view.Step("해상도", $"{size.x} × {size.y}", d => SetDisplay(choices[(index + d + choices.Length) % choices.Length]),
                choices.Length > 1, choices.Length > 1);
            view.Choice("프레임 제한", Rate, 0, Array.ConvertAll(Rates, rate => rate < 0 ? "제한 없음" : rate + " FPS"), () =>
            {
                PlayerPrefs.SetInt(VSync, 0);
                ApplyRate();
            });
            view.Toggle("수직 동기화", VSync, fallback: QualitySettings.vSyncCount > 0, apply: () =>
            {
                if (Read(VSync, 1) == 1)
                    PlayerPrefs.SetInt(Rate, 0);
                ApplyRate();
            });
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                view.Choice("렌더링 해상도", Scale, Array.IndexOf(Scales, Mathf.RoundToInt(pipeline.renderScale * 100)),
                    Array.ConvertAll(Scales, scale => scale + "%"), ApplyDetail);
                view.Choice("그림자 거리", Shadows, 2, Array.ConvertAll(Distances, v => v == 0 ? "끄기" : v + " m"), ApplyDetail);
                view.Choice("안티앨리어싱", Samples, 0, new[] { "끄기", "MSAA 2×", "MSAA 4×", "MSAA 8×" }, ApplyDetail);
            }
            view.Choice("텍스처 품질", Textures, TextureLimit, new[] { "높음", "중간", "낮음" }, ApplyDetail);
            view.Choice("이방성 필터링", Filtering, (int)QualitySettings.anisotropicFiltering, new[] { "끄기", "기본값", "강제 적용" }, ApplyDetail);
            view.Choice("물체 세부 묘사", Detail, Array.IndexOf(Lod, QualitySettings.lodBias),
                new[] { "0.5×", "1×", "1.5×", "2×", "3×" }, ApplyDetail);
        }
    }
}
