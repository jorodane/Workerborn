using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Workerborn
{
    internal sealed class QuestMaterialTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private VillageHud Hud;
        internal string Item { get; private set; }
        private int owned, required;
        private VillageQuestPage? page;
        private bool hovered;
        private Outline glow;
        private float pulseStart, direction;

        internal void Bind(VillageHud hud, VillageQuestPage? quest, QuestObjective objective)
        {
            if (page != quest || Item != objective.ItemId || required != objective.Required)
            {
                Hide();
                EndPulse();
            }
            else if (quest.HasValue && owned != objective.Owned && isActiveAndEnabled)
            {
                glow ??= gameObject.AddComponent<Outline>();
                glow.effectDistance = new Vector2(3f, -3f);
                glow.enabled = true;
                direction = objective.Owned > owned ? 1f : -1f;
                pulseStart = Time.unscaledTime;
            }
            Hud = hud;
            Item = objective.ItemId;
            page = quest;
            owned = objective.Owned;
            required = objective.Required;
        }

        private void Update()
        {
            if (direction == 0f) return;
            float t = (Time.unscaledTime - pulseStart) / .38f;
            if (t >= 1f) { EndPulse(); return; }
            float weight = Mathf.Sin(Mathf.PI * t);
            glow.effectColor = new Color(1f, .8f, .29f, weight * .85f);
            if (!TitleSettingsView.ReducedMotion)
                transform.localScale = Vector3.one * (1f + direction * .12f * weight);
        }

        private void EndPulse()
        {
            if (glow != null) glow.enabled = false;
            direction = 0f;
            transform.localScale = Vector3.one;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            hovered = true;
            Hud.ShowItemTooltip(Item, data.position);
        }

        public void OnPointerExit(PointerEventData data) => Hide();
        private void OnDisable()
        {
            Hide();
            EndPulse();
            page = null;
        }
        private void Hide()
        {
            if (hovered && Hud != null) Hud.HideItemTooltip();
            hovered = false;
        }
    }

    internal sealed class QuestMaterialIcons
    {
        private sealed class Tile
        {
            internal Image Background, Icon;
            internal TMP_Text Count, Fallback;
            internal QuestMaterialTooltip Tooltip;
        }
        private readonly RectTransform root;
        private readonly TMP_Text template;
        private readonly List<Tile> tiles = new List<Tile>();
        private readonly float size;
        internal RectTransform Rect => root;

        internal QuestMaterialIcons(Transform parent, TMP_Text style, float tileSize = 48f)
        {
            root = VillageUiElements.Rect("Required materials", parent, 0f, 0f, 0f, 0f);
            template = style;
            size = tileSize;
        }

        internal float Show(VillagePrototype game, QuestObjective[] objectives, float width, VillageQuestPage? page = null)
        {
            int count = 0;
            int columns = Mathf.Max(1, Mathf.FloorToInt((width + 5f) / (size + 5f)));
            foreach (var objective in objectives)
            {
                if (string.IsNullOrEmpty(objective.ItemId))
                    continue;
                if (count == tiles.Count)
                    tiles.Add(CreateTile());
                var tile = tiles[count];
                var rect = tile.Background.rectTransform;
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(count % columns * (size + 5f) + size * .5f,
                    -(count / columns * (size + 5f) + size * .5f));
                tile.Background.gameObject.SetActive(true);
                tile.Icon.sprite = game.Settings.FindItem(objective.ItemId)?.Icon;
                tile.Icon.enabled = tile.Icon.sprite != null;
                tile.Fallback.gameObject.SetActive(!tile.Icon.enabled);
                tile.Fallback.text = ItemCatalog.Get(objective.ItemId).Name;
                tile.Count.text = $"({objective.Owned:N0}/{objective.Required:N0})";
                tile.Count.color = objective.Complete ? new Color(.37f,1f,.56f) : Color.white;
                tile.Tooltip.Bind(game.Hud, page, objective);
                count++;
            }
            for(int i=count;i<tiles.Count;i++)tiles[i].Background.gameObject.SetActive(false);
            float height = count==0?0f:Mathf.CeilToInt(count/(float)columns)*(size+5f);
            root.gameObject.SetActive(count>0);
            root.sizeDelta=new Vector2(width,height);
            return height;
        }

        private Tile CreateTile()
        {
            var bg=VillageUiElements.Panel("Material",root,0f,0f,size,size,new Color(.78f,.84f,.84f,.98f));
            var icon=VillageUiElements.Panel("Item icon",bg.transform,3f,0f,size-6f,size-9f,Color.white,false);
            icon.preserveAspect=true;
            VillageUiElements.Panel("Count strip", bg.transform, 0f, size-16f, size, 16f, new Color(.09f,.15f,.21f,.96f), false);
            var count=VillageUiElements.Label("Owned / required",bg.transform,template,1f,size-17f,size-2f,17f,12f,Color.white,TextAlignmentOptions.Center);
            count.enableAutoSizing=true;count.fontSizeMin=8f;count.fontSizeMax=12f;
            var fallback=VillageUiElements.Label("Item name",bg.transform,template,1f,4f,size-2f,size-20f,10f,Color.black,TextAlignmentOptions.Center,true);
            return new Tile{Background=bg,Icon=icon,Count=count,Fallback=fallback,Tooltip=bg.gameObject.AddComponent<QuestMaterialTooltip>()};
        }
    }
}
