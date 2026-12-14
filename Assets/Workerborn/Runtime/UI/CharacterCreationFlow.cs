using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Workerborn
{
    internal enum CharacterCreationMode { NewProfile, EditProfile, FirstLife, Rebirth }

    internal readonly struct CharacterCreationResult
    {
        internal readonly string Name;
        internal readonly CharacterLook Look;

        internal CharacterCreationResult(string name, CharacterLook look)
        {
            Name = name;
            Look = look.Validated();
        }
    }

    // The editor is its own authored scene. Loading it additively preserves
    // the exact village, save context and network connection behind it.
    internal static class CharacterCreationFlow
    {
        internal const string ScenePath = "Assets/Workerborn/Scenes/CharacterCreation.unity";

        internal sealed class Request
        {
            internal MonoBehaviour Owner;
            internal CharacterCreationMode Mode;
            internal CharacterLook Look;
            internal string Name;
            internal int Life;
            internal Action<CharacterCreationResult?> Completed;
            internal CharacterCreationView View;
            internal bool Closing;
            internal readonly List<Canvas> SuspendedCanvases = new List<Canvas>();
            internal readonly List<GraphicRaycaster> SuspendedRaycasters = new List<GraphicRaycaster>();
        }

        private static Request current;
        private static int resumeAfterFrame = -1;
        internal static bool IsOpen => current != null;
        internal static bool BlocksGameplay => IsOpen || Time.frameCount <= resumeAfterFrame;
        internal static bool ShowingProfileStage => current?.View != null && current.View.AppearanceActor != null;
        internal static bool AllowsCamera => current?.View?.AllowsEditorInput == true && !current.Closing;
        internal static bool AllowsCameraFor(VillagePrototype game) => AllowsCamera && current.Owner == game;
        internal static bool AllowsInput(string action) => !BlocksGameplay || AllowsCamera &&
            (action.StartsWith("Camera/", StringComparison.Ordinal) || action == "Gameplay/Point");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            current = null;
            resumeAfterFrame = -1;
        }

        internal static bool Open(MonoBehaviour owner, CharacterCreationMode mode,
            string name, CharacterLook look, int life, Action<CharacterCreationResult?> completed)
        {
            int index = SceneUtility.GetBuildIndexByScenePath(ScenePath);
            if (IsOpen || owner == null || index < 0 || SceneManager.GetSceneByPath(ScenePath).isLoaded)
                return false;
            var request = new Request
            {
                Owner = owner, Mode = mode, Name = name, Look = look.Validated(),
                Life = life, Completed = completed
            };
            current = request;
            EventSystem.current?.SetSelectedGameObject(null);
            foreach (var root in owner.gameObject.scene.GetRootGameObjects())
            {
                if (mode is CharacterCreationMode.NewProfile or CharacterCreationMode.EditProfile)
                    foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                        if (canvas.enabled)
                        {
                            canvas.enabled = false;
                            request.SuspendedCanvases.Add(canvas);
                        }
                foreach (var raycaster in root.GetComponentsInChildren<GraphicRaycaster>(true))
                    if (raycaster.enabled)
                    {
                        raycaster.enabled = false;
                        request.SuspendedRaycasters.Add(raycaster);
                    }
            }
            try
            {
                var loading = SceneManager.LoadSceneAsync(index, LoadSceneMode.Additive);
                if (loading == null)
                {
                    Release(request, null, notify: false);
                    return false;
                }
                loading.completed += _ =>
                {
                    if (current != request || request.View != null)
                        return;
                    Debug.LogError("CharacterCreation scene needs an active CharacterCreationView.");
                    CloseScene(request, SceneManager.GetSceneByPath(ScenePath), null);
                };
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogWarning("Could not open the character creation scene: " + exception.Message);
                Release(request, null, notify: false);
                return false;
            }
        }

        internal static Request Attach(CharacterCreationView view)
        {
            if (current == null || current.View != null || view.gameObject.scene.path != ScenePath)
                return null;
            current.View = view;
            return current;
        }

        internal static void Finish(CharacterCreationView view, CharacterCreationResult? result)
        {
            if (current == null || current.View != view || current.Closing)
                return;
            CloseScene(current, view.gameObject.scene, result);
        }

        private static void CloseScene(Request request, Scene scene, CharacterCreationResult? result)
        {
            request.Closing = true;
            EventSystem.current?.SetSelectedGameObject(null);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Release(request, null);
                return;
            }
            // The caller may have left the world while the additive load was
            // pending. Unity cannot unload its only remaining scene.
            if (request.Owner == null && SceneManager.sceneCount == 1)
            {
                Release(request, null, notify: false);
                SceneManager.LoadScene(VillageSession.MenuScene);
                return;
            }
            try
            {
                var unloading = SceneManager.UnloadSceneAsync(scene);
                if (unloading != null)
                {
                    unloading.completed += _ => Release(request, result);
                    return;
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogWarning("Could not return from the character creation scene: " + exception.Message);
            }
            request.Closing = false;
            if (request.View != null)
                request.View.ResumeAfterFailedClose();
            else
                Release(request, null);
        }

        internal static void ViewDestroyed(CharacterCreationView view)
        {
            if (current != null && current.View == view && !current.Closing)
                Release(current, null, notify: false);
        }

        private static void Release(Request request, CharacterCreationResult? result, bool notify = true)
        {
            if (current != request)
                return;
            current = null;
            // The button release or Escape that closed the editor must not
            // be interpreted as a world click or as a second window close.
            resumeAfterFrame = Time.frameCount;
            foreach (var canvas in request.SuspendedCanvases)
                if (canvas != null)
                    canvas.enabled = true;
            foreach (var raycaster in request.SuspendedRaycasters)
                if (raycaster != null)
                    raycaster.enabled = true;
            if (notify && request.Owner != null && request.Owner.isActiveAndEnabled)
                request.Completed?.Invoke(result);
        }
    }
}
