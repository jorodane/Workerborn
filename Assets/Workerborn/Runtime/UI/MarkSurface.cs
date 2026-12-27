using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal sealed class MarkSurface
    {
        private readonly List<(Ink Kind, Graphic View)> pool = new();
        private readonly RectTransform stage;
        private readonly VillageHud hud;
        private readonly VillageSettings content;
        private readonly TMP_Text template;

        internal MarkSurface(RectTransform stage, VillageHud hud, VillageSettings content)
        {
            this.stage = stage;
            this.hud = hud;
            this.content = content;
            template = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
        }

        internal void Draw(List<Mark> art, int firstSibling = 0)
        {
            int i = 0;
            foreach (var mark in art)
            {
                if (i >= pool.Count || pool[i].Kind != mark.Kind)
                {
                    if (i < pool.Count)
                    {
                        pool[i].View.gameObject.SetActive(false);
                        Object.Destroy(pool[i].View.gameObject);
                        pool.RemoveAt(i);
                    }
                    Graphic graphic;
                    if (mark.Kind == Ink.Text)
                    {
                        var label = Label("Label", stage, template, 0, 0, 0, 0, mark.Size, Color.white, wrap: true);
                        label.enableAutoSizing = true;
                        label.fontSizeMin = Mathf.Min(13, mark.Size);
                        label.overflowMode = TextOverflowModes.Ellipsis;
                        graphic = label;
                    }
                    else
                    {
                        var image = Panel(mark.Kind.ToString(), stage, 0, 0, 0, 0, Color.white, false);
                        if (mark.Kind == Ink.Card) Bubble(image, hud.Library);
                        if (mark.Kind == Ink.Rim) image.sprite = hud.Library.SkillBalloon.Progress.sprite;
                        if (mark.Kind == Ink.Disc) image.sprite = hud.Library.SkillBalloon.GetComponent<Image>().sprite;
                        if (mark.Kind == Ink.Picture) image.preserveAspect = true;
                        graphic = image;
                    }
                    graphic.transform.SetSiblingIndex(i + firstSibling);
                    pool.Insert(i, (mark.Kind, graphic));
                }
                var view = pool[i++].View;
                if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                Place(view.rectTransform, mark.X, mark.Y, mark.W, mark.H);
                uint c = mark.Color;
                view.color = new Color32((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
                if (view is TMP_Text text)
                {
                    if (text.fontSizeMax != mark.Size) text.fontSizeMax = mark.Size;
                    text.alignment = mark.Align == 0 ? TextAlignmentOptions.Center :
                        mark.Align < 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                    if (text.text != mark.Content) text.text = mark.Content;
                }
                else if (mark.Kind == Ink.Bond)
                    hud.Library.ShowBond((Image)view, int.Parse(mark.Content));
                else if (mark.Kind == Ink.Picture)
                    ((Image)view).sprite = content.FindItem(mark.Content)?.Icon ?? WorkshopIcons.Get(mark.Content);
            }
            for (; i < pool.Count; i++) pool[i].View.gameObject.SetActive(false);
        }
    }
}
