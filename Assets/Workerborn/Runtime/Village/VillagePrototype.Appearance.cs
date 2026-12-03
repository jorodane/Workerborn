using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private const float SceneryWipeSeconds = .42f;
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
            for (float progress = 0; progress < 1f; progress = (Time.unscaledTime - started) / SceneryWipeSeconds)
            {
                presentation.SetWipe(Mathf.SmoothStep(0f, 1f, progress));
                yield return null;
            }
            presentation.SetWipe(1f);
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
                presentation.SetWipe(1f - blend);
                yield return null;
            }
            EndAppearancePresentation();
        }

        private void EndAppearancePresentation()
        {
            if (appearancePresentation != null)
                PreviewAppearanceFullness(null);
            appearancePresentation?.Dispose();
            appearancePresentation = null;
        }

        // A camera-only radial reveal. Do not deactivate scenery or NPCs:
        // their routines, colliders, navigation and simulation remain live.
        private sealed class AppearancePresentation : IDisposable
        {
            private readonly VillagePrototype game;
            private readonly Camera camera;
            private readonly CameraVisibility visibility;
            private readonly bool visibilityWasEnabled;
            private readonly int ordinaryMask, isolatedMask;
            private readonly List<(Renderer Renderer, float Distance)> scenery = new List<(Renderer, float)>();
            private readonly List<(Renderer Renderer, bool WasHidden)> temporarilyHidden = new List<(Renderer, bool)>();
            private readonly float radius;
            private float wipe;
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
                Vector3 center = game.worker.transform.position;
                radius = Mathf.Max(12f, game.rebirthZone.Area.extents.magnitude * 2f + 4f);
                foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (renderer.gameObject.scene != game.gameObject.scene ||
                        renderer.transform.IsChildOf(game.player.transform) ||
                        renderer.gameObject.layer == VillageWeather.SkyLayer ||
                        (ordinaryMask & (1 << renderer.gameObject.layer)) == 0)
                        continue;
                    scenery.Add((renderer, Vector3.Distance(center, renderer.bounds.ClosestPoint(center))));
                }
                game.hud.BeginAppearanceConcealment();
                RenderPipelineManager.beginCameraRendering += BeforeCamera;
                RenderPipelineManager.endCameraRendering += AfterCamera;
            }

            internal void SetWipe(float amount)
            {
                wipe = Mathf.Clamp01(amount);
                if (camera != null)
                    camera.cullingMask = wipe >= 1f ? isolatedMask : ordinaryMask;
                game.hud.SetAppearanceConcealment(wipe);
            }

            private void BeforeCamera(ScriptableRenderContext context, Camera renderingCamera)
            {
                if (renderingCamera != camera)
                    return;
                RestoreRenderers();
                if (wipe <= 0f || wipe >= 1f)
                    return;
                float reach = radius * wipe;
                foreach (var entry in scenery)
                    if (entry.Renderer != null && entry.Distance <= reach && entry.Renderer.enabled)
                    {
                        temporarilyHidden.Add((entry.Renderer, entry.Renderer.forceRenderingOff));
                        entry.Renderer.forceRenderingOff = true;
                    }
            }

            private void AfterCamera(ScriptableRenderContext context, Camera renderingCamera)
            {
                if (renderingCamera == camera)
                    RestoreRenderers();
            }

            private void RestoreRenderers()
            {
                foreach (var entry in temporarilyHidden)
                    if (entry.Renderer != null)
                        entry.Renderer.forceRenderingOff = entry.WasHidden;
                temporarilyHidden.Clear();
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering -= BeforeCamera;
                RenderPipelineManager.endCameraRendering -= AfterCamera;
                RestoreRenderers();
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
