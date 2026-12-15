using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // Selection is a stage of the cast. A choice supplies the target art, cost and action.
    internal readonly struct SkillChoice
    {
        internal readonly string Id, Title, Cost, Verb;
        internal readonly Sprite Icon;
        internal readonly Action Confirm;
        internal readonly bool Available;

        internal SkillChoice(string id, string title, Sprite icon, string cost, string verb, bool available, Action confirm)
        {
            Id = id;
            Title = title;
            Icon = icon;
            Cost = cost;
            Verb = verb;
            Available = available;
            Confirm = confirm;
        }
    }

    internal sealed class SkillChoiceView : MaskableGraphic
    {
        internal static GameObject Show(VillageHud hud, RectTransform canvas, TMP_Text style, IReadOnlyList<SkillChoice> choices)
        {
            var disc = VillageUiElements.Rect("Skill selection", canvas, 0, 0, 320, 320);
            disc.anchorMin = disc.anchorMax = new Vector2(.5f, 0);
            disc.pivot = new Vector2(.5f, 0);
            disc.anchoredPosition = new Vector2(0, 34);
            var background = AddGraphic<SkillChoiceView>(disc);
            background.raycastTarget = false;
            var icon = Panel("Target", disc, 126, 60, 68, 68, Color.white, false);
            icon.preserveAspect = true;
            var ink = new Color(.08f, .15f, .19f);
            var title = Label("Selection", disc, style, 22, 132, 276, 32, 22, ink, TextAlignmentOptions.Center);
            var cost = Label("Materials", disc, style, 18, 167, 284, 34, 17, ink, TextAlignmentOptions.Center);
            var confirm = VillageUiElements.Button(hud, disc, "Confirm", 88, 207, 144, 42);
            int index = 0;
            void Display(int offset)
            {
                index = (index + choices.Count + offset) % choices.Count;
                var choice = choices[index];
                title.text = choice.Title;
                cost.text = choice.Cost;
                icon.sprite = choice.Icon;
                confirm.name = choice.Id;
                confirm.Bind(choice.Verb, choice.Confirm, choice.Available);
            }
            if (choices.Count > 1)
            {
                VillageUiElements.Button(hud, disc, "Previous", 59, 87, 44, 36).Bind("‹", () => Display(-1));
                VillageUiElements.Button(hud, disc, "Next", 217, 87, 44, 36).Bind("›", () => Display(1));
            }
            Display(0);
            return disc.gameObject;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int sides = 64;
            var rect = rectTransform.rect;
            mesh.AddVert(rect.center, Color.white, Vector2.zero);
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = rect.width * (ring == 0 ? .31f : ring == 1 ? .4f : .5f);
                var tint = new Color(1, 1, 1, ring == 0 ? .91f : ring == 1 ? .52f : 0);
                for (int i = 0; i < sides; i++)
                {
                    float a = 2 * Mathf.PI * i / sides;
                    mesh.AddVert(rect.center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius, tint, Vector2.zero);
                    int first = 1 + sides * ring, j = first + i, k = first + (i + 1) % sides;
                    if (ring == 0) mesh.AddTriangle(0, j, k);
                    else
                    {
                        mesh.AddTriangle(j - sides, j, k);
                        mesh.AddTriangle(j - sides, k, k - sides);
                    }
                }
            }
        }
    }
}
