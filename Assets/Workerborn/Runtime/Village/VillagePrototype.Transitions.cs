using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private const float CoverDuration = .22f;
        private const float RevealDuration = .30f;
        private readonly Queue<(Func<bool> NeedsFade, Action Apply)> pendingWorldUpdates =
            new Queue<(Func<bool>, Action)>();

        public bool IsWorldTransitioning { get; private set; }

        internal void LeaveKitchen(Action close)
        {
            if (TitleSettingsView.ReducedMotion) close();
            else TryWorldTransition(close);
        }

        private bool TryWorldTransition(Action commit, float coverDelay = 0f, float revealSeconds = RevealDuration)
        {
            if (IsWorldTransitioning)
                return false;
            IsWorldTransitioning = true;
            if (commit != null)
                worker.Cancel();
            // The departing character is already behind a black screen.
            // Keep that cover when returning from the separate editor.
            bool alreadyCovered = incarnationCovered;
            hud.SetWorldFade(commit == null || alreadyCovered ? 1f : 0f, true);
            StartCoroutine(PlayWorldTransition(commit, coverDelay, alreadyCovered, revealSeconds));
            return true;
        }

        private void PresentWorldUpdate(Func<bool> needsFade, Action apply)
        {
            if (IsWorldTransitioning)
                pendingWorldUpdates.Enqueue((needsFade, apply));
            else if (needsFade())
                TryWorldTransition(apply);
            else
                apply();
        }

        private IEnumerator PlayWorldTransition(Action commit, float coverDelay, bool alreadyCovered, float revealSeconds)
        {
            try
            {
                if (commit != null)
                {
                    if (!alreadyCovered)
                    {
                        if (coverDelay > 0f)
                            yield return new WaitForSecondsRealtime(coverDelay);
                        yield return FadeWorld(0f, 1f, CoverDuration);
                    }
                    commit();
                }

                // A successful reload replaces this scene. Its HUD starts the reveal.
                while (!initialized)
                    yield return null;
                while (pendingWorldUpdates.Count > 0)
                    pendingWorldUpdates.Dequeue().Apply();
                lighting?.SetDate(State.Day, State.Minute);
                yield return null;
                if (!incarnationCovered)
                    yield return FadeWorld(1f, 0f, revealSeconds);
            }
            finally
            {
                if (hud != null && !incarnationCovered)
                {
                    hud.SetWorldFade(0f, false);
                    hud.SetWorldFadeTint(Color.black);
                }
                IsWorldTransitioning = false;
            }

            while (!IsWorldTransitioning && pendingWorldUpdates.Count > 0)
            {
                var update = pendingWorldUpdates.Dequeue();
                PresentWorldUpdate(update.NeedsFade, update.Apply);
            }
        }

        private IEnumerator FadeWorld(float from, float to, float duration)
        {
            float started = Time.unscaledTime;
            for (float progress = 0f; progress < 1f; progress = (Time.unscaledTime - started) / duration)
            {
                hud.SetWorldFade(Mathf.SmoothStep(from, to, progress), true);
                yield return null;
            }
            hud.SetWorldFade(to, true);
        }
    }
}
