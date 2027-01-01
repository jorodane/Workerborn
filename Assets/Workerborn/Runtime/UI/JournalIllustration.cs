using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal enum JournalScene
    {
        Training, Supplies, Trail, Moon, Kitchen, Village, Camp, Tools,
        Council, Dawn,
        Gameplay, Accessibility, Language, Milestone, LoadGame, QuitGame, OpenRoom, ReturnToTitle,
        Ban, Unban, GrantOperator, RevokeOperator, DeleteCharacter, StopServer
    }

    internal sealed class JournalIllustration
    {
        private static readonly Dictionary<JournalScene, Sprite> pictures = new();
        private readonly RectTransform frame;
        private readonly Image image;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => pictures.Clear();

        private static string Atlas(JournalScene scene) => scene switch
        {
            JournalScene.Council or JournalScene.Dawn => "MultiplayerScenes",
            JournalScene.Gameplay or JournalScene.Accessibility or JournalScene.Language or JournalScene.Milestone or
                JournalScene.LoadGame or JournalScene.QuitGame or JournalScene.OpenRoom or JournalScene.ReturnToTitle => "MenuScenes",
            JournalScene.Ban or JournalScene.Unban or JournalScene.GrantOperator or JournalScene.RevokeOperator or
                JournalScene.DeleteCharacter or JournalScene.StopServer => "AdministrationScenes",
            _ => "JournalScenes"
        };

        internal static RectTransform Place(Transform parent, JournalScene scene, float x, float y, float width, float height)
        {
            var illustration = new JournalIllustration(parent, scene + " illustration", x, y, width, height);
            illustration.Show(scene);
            return illustration.frame;
        }

        internal JournalIllustration(Transform parent, string name, float x, float y, float width, float height)
        {
            frame = Rect(name, parent, x, y, width, height);
            // Mask only the painting. Its brass frame sits outside the crop.
            var crop = Rect("Crop", frame, 0, 0, width, height);
            crop.gameObject.AddComponent<RectMask2D>();
            image = Panel("Painting", crop, 0, 0, width, height, Color.white, false);
            TrailArt.Frame(frame);
        }

        internal void Show(JournalScene scene)
        {
            if (!pictures.ContainsKey(scene))
                foreach (var sprite in Resources.LoadAll<Sprite>(Atlas(scene)))
                    if (Enum.TryParse(sprite.name, out JournalScene key)) pictures[key] = sprite;

            if (!pictures.TryGetValue(scene, out var art))
            {
                image.enabled = false;
                Debug.LogError($"Missing illustration {scene} in {Atlas(scene)}.");
                return;
            }
            var bounds = frame.sizeDelta;
            float scale = Mathf.Max(bounds.x / art.rect.width, bounds.y / art.rect.height);
            var size = art.rect.size * scale;
            var offset = (bounds - size) / 2;
            VillageUiElements.Place(image.rectTransform, offset.x, offset.y, size.x, size.y);
            image.sprite = art;
            image.enabled = true;
        }
    }
}
