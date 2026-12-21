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
        internal readonly string Id, Title, Verb;
        internal readonly QuestObjective[] Materials;
        internal readonly Sprite Icon;
        internal readonly Action Confirm;
        internal readonly bool Available;

        internal SkillChoice(string id, string title, Sprite icon, QuestObjective[] materials, string verb, bool available, Action confirm)
        {
            Id = id;
            Title = title;
            Icon = icon;
            Materials = materials;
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
            Panel("Icon background", disc, 128, 48, 64, 64, new Color(.14f, .23f, .31f), false);
            var icon = Panel("Target", disc, 134, 54, 52, 52, Color.white, false);
            icon.preserveAspect = true;
            var ink = new Color(.08f, .15f, .19f);
            var title = Label("Selection", disc, style, 22, 115, 276, 32, 22, ink, TextAlignmentOptions.Center);
            var cost = new QuestMaterialIcons(disc, style, 54);
            var confirm = VillageUiElements.Button(hud, disc, "Confirm", 88, 219, 144, 42);
            int index = 0;
            void Display(int offset)
            {
                index = (index + choices.Count + offset) % choices.Count;
                var choice = choices[index];
                title.text = choice.Title;
                float width = Mathf.Min(231, 59 * choice.Materials.Length - 5);
                float height = cost.Show(hud.Owner, choice.Materials, width);
                cost.Rect.anchoredPosition = new Vector2((320 - width) * .5f, -153);
                confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(88, -160 - height);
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
