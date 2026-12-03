using System;
using System.Collections;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private const float AppearanceIrisSeconds = .42f;
        private const float AppearanceOrbitSeconds = .48f;
        private AppearancePresentation appearancePresentation;

        // The character is the real player, not an offscreen clone. While
        // this is active, only movement and orbit input can reach the world.
        internal bool IsAppearanceEditing => appearancePresentation != null;
        internal bool AppearanceNavigationAllowed => IsAppearanceEditing && InRebirthZone &&
            State?.Departure == IncarnationDeparture.EditAppearance &&
            CharacterCreationFlow.AllowsNavigationFor(this);

        internal void ApplyAppearanceDraft(CharacterLook look)
        {
            if (IsAppearanceEditing && InRebirthZone)
                player.ApplyProfileLook(look);
        }

        internal void PreviewAppearanceFullness(float? fullness)
        {
            if (IsAppearanceEditing && player != null)
                player.Deformation?.SetPreviewFullness(fullness);
        }

        private IEnumerator EnterAppearancePresentation()
        {
            if (appearancePresentation == null)
                appearancePresentation = new AppearancePresentation(this);
            var presentation = appearancePresentation;
            hud.SetWorldFade(0f, false);
            incarnationCovered = false;
            float started = Time.unscaledTime;
            for (float progress = 0; progress < 1f; progress = (Time.unscaledTime - started) / AppearanceIrisSeconds)
            {
                presentation.SetIris(Mathf.SmoothStep(0f, 1f, progress));
                yield return null;
            }
            presentation.SetIris(1f);
            var from = cameraRig.CaptureOrbit();
            var front = cameraRig.AppearanceFrontOrbit;
            started = Time.unscaledTime;
            for (float progress = 0; progress < 1f; progress = (Time.unscaledTime - started) / AppearanceOrbitSeconds)
            {
                cameraRig.BlendOrbit(from, front, Mathf.SmoothStep(0f, 1f, progress));
                yield return null;
            }
            cameraRig.BlendOrbit(from, front, 1f);
        }

        private IEnumerator LeaveAppearancePresentation()
        {
            if (appearancePresentation == null)
                yield break;
            var presentation = appearancePresentation;
            cameraRig.ReturnAppearanceFocus();
            var from = cameraRig.CaptureOrbit();
            float started = Time.unscaledTime;
            for (float progress = 0; progress < 1f; progress = (Time.unscaledTime - started) / AppearanceOrbitSeconds)
            {
                float blend = Mathf.SmoothStep(0f, 1f, progress);
                cameraRig.BlendOrbit(from, presentation.HomeOrbit, blend);
                yield return null;
            }
            cameraRig.BlendOrbit(presentation.HomeOrbit, presentation.HomeOrbit, 1f);
            started = Time.unscaledTime;
            for (float progress = 0; progress < 1f; progress = (Time.unscaledTime - started) / AppearanceIrisSeconds)
            {
                presentation.SetIris(1f - Mathf.SmoothStep(0f, 1f, progress));
                yield return null;
            }
            presentation.SetIris(0f);
            EndAppearancePresentation();
        }

        private void EndAppearancePresentation()
        {
            if (appearancePresentation != null)
                PreviewAppearanceFullness(null);
            appearancePresentation?.Dispose();
            appearancePresentation = null;
        }

        // The iris operates on screen pixels, not the distance to world
        // objects. Scenery and NPCs keep all of their simulation and colliders.
        private sealed class AppearancePresentation : IDisposable
        {
            private readonly VillagePrototype game;
            private readonly Camera camera;
            private readonly CameraVisibility visibility;
            private readonly bool visibilityWasEnabled;
            private readonly int ordinaryMask, isolatedMask;
            private readonly AppearanceIris iris;
            internal VillageCameraRig.OrbitPose HomeOrbit { get; }

            internal AppearancePresentation(VillagePrototype game)
            {
                this.game = game;
                camera = game.WorldCamera;
                HomeOrbit = game.cameraRig.CaptureOrbit();
                ordinaryMask = camera.cullingMask;
                // The authored local player owns PlayerAppearance, whereas
                // NPCs and remote avatars use the regular world layer.
                isolatedMask = (1 << game.player.RenderLayer) | (ordinaryMask & (1 << VillageWeather.SkyLayer));
                visibility = camera.GetComponent<CameraVisibility>();
                visibilityWasEnabled = visibility != null && visibility.enabled;
                if (visibility != null)
                    visibility.enabled = false;
                iris = new AppearanceIris(camera, game.targeting, game.player.RenderLayer);
                game.targeting?.InvalidatePicking();
                game.hud.BeginAppearanceConcealment();
            }

            internal void SetIris(float amount)
            {
                float progress = Mathf.Clamp01(amount);
                if (camera != null)
                    camera.cullingMask = progress >= 1f ? isolatedMask : ordinaryMask;
                iris.SetProgress(progress);
                game.hud.SetAppearanceConcealment(progress);
            }

            public void Dispose()
            {
                iris.Dispose();
                game.targeting?.InvalidatePicking();
                // A real map change may already have installed the next
                // area's camera settings. Only restore the cloud mask here.
                if (camera != null && game.InRebirthZone)
                    camera.cullingMask = ordinaryMask;
                if (visibility != null)
                    visibility.enabled = visibilityWasEnabled;
                if (game.cameraRig != null)
                {
                    game.cameraRig.ReturnAppearanceFocus(immediate: true);
                    game.cameraRig.BlendOrbit(HomeOrbit, HomeOrbit, 1f);
                }
                if (game.hud != null)
                    game.hud.EndAppearanceConcealment();
            }
        }
    }
}
