using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    internal sealed class QuestMaterialIcons
    {
        private sealed class Tile
        {
            internal Image Background, Icon;
            internal TMP_Text Count, Fallback;
            internal UiHoverHint Hint;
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

        internal float Show(VillagePrototype game, QuestObjective[] objectives, float width)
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
                VillageUiElements.Place(tile.Background.rectTransform,count%columns*(size+5f),count/columns*(size+5f),size,size);
                tile.Background.gameObject.SetActive(true);
                tile.Icon.sprite = game.Settings.FindItem(objective.ItemId)?.Icon;
                tile.Icon.enabled = tile.Icon.sprite != null;
                tile.Fallback.gameObject.SetActive(!tile.Icon.enabled);
                tile.Fallback.text = ItemCatalog.Get(objective.ItemId).Name;
                tile.Count.text = $"({objective.Owned:N0}/{objective.Required:N0})";
                tile.Count.color = objective.Complete ? new Color(.37f,1f,.56f) : Color.white;
                tile.Hint.Text = objective.Text;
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
            var bg=VillageUiElements.Panel("Material",root,0f,0f,size,size,new Color(.26f,.36f,.43f,.96f));
            var icon=VillageUiElements.Panel("Item icon",bg.transform,3f,0f,size-6f,size-9f,Color.white,false);
            icon.preserveAspect=true;
            var count=VillageUiElements.Label("Owned / required",bg.transform,template,1f,size-19f,size-3f,18f,12f,Color.white,TextAlignmentOptions.BottomRight);
            count.enableAutoSizing=true;count.fontSizeMin=8f;count.fontSizeMax=12f;
            var fallback=VillageUiElements.Label("Item name",bg.transform,template,1f,4f,size-2f,size-20f,10f,Color.white,TextAlignmentOptions.Center,true);
            return new Tile{Background=bg,Icon=icon,Count=count,Fallback=fallback,Hint=bg.gameObject.AddComponent<UiHoverHint>()};
        }
    }
}
