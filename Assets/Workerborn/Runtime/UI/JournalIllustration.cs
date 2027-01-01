using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal enum JournalScene { Training, Supplies, Trail, Moon, Kitchen, Village, Camp, Tools, Council, Dawn }

    internal static class JournalIllustration
    {
        private static readonly Dictionary<JournalScene, Sprite> pictures = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => pictures.Clear();

        internal static RectTransform Place(Transform parent, JournalScene scene, float x, float y, float width, float height)
        {
            if (!pictures.ContainsKey(scene))
                foreach (var sprite in Resources.LoadAll<Sprite>(scene is JournalScene.Council or JournalScene.Dawn
                    ? "MultiplayerScenes" : "JournalScenes"))
                    if (Enum.TryParse(sprite.name, out JournalScene key)) pictures[key] = sprite;

            var frame = Rect(scene + " illustration", parent, x, y, width, height);
            if (!pictures.TryGetValue(scene, out var art)) return frame;
            // Mask only the painting. Its brass frame sits outside the crop.
            var crop = Rect("Crop", frame, 0, 0, width, height);
            crop.gameObject.AddComponent<RectMask2D>();
            float scale = Mathf.Max(width / art.rect.width, height / art.rect.height);
            var size = art.rect.size * scale;
            var image = Panel(scene.ToString(), crop, (width - size.x) / 2, (height - size.y) / 2,
                size.x, size.y, Color.white, false);
            image.sprite = art;
            TrailArt.Frame(frame);
            return frame;
        }
    }
}
