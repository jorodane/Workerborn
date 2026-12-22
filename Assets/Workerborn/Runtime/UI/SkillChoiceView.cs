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
        internal readonly MaterialRequirement[] Materials;
        internal readonly Sprite Icon;
        internal readonly Action Confirm;
        internal readonly string BlockedReason;

        internal SkillChoice(string id, string title, Sprite icon, MaterialRequirement[] materials, string verb, Action confirm, string blockedReason = null)
        {
            Id = id;
            Title = title;
            Icon = icon;
            Materials = materials;
            Verb = verb;
            BlockedReason = blockedReason;
            Confirm = confirm;
        }
    }

    internal sealed class SkillChoiceView : MaskableGraphic
    {
        private Action refresh;
        internal RectTransform Confirmation { get; private set; }
        internal void RefreshCosts() => refresh?.Invoke();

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
            background.Confirmation = (RectTransform)confirm.transform;
            int index = 0;
            void Display(int offset)
            {
                index = (index + choices.Count + offset) % choices.Count;
                var choice = choices[index];
                title.text = choice.Title;
                var inventory = hud.Owner.State.Inventory;
                var materials = Array.ConvertAll(choice.Materials, item => QuestObjective.Item(
                    item.itemId, inventory.AvailableCount(item.itemId), item.quantity));
                float width = Mathf.Clamp(59 * materials.Length - 5, 0, 231);
                float height = cost.Show(hud.Owner, materials, width);
                cost.Rect.anchoredPosition = new Vector2((320 - width) * .5f, -153);
                confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(88, -160 - height);
                icon.sprite = choice.Icon;
                confirm.name = choice.Id;
                string blocked = choice.BlockedReason;
                foreach (var item in materials)
                    if (!item.Complete)
                        blocked ??= $"{ItemCatalog.Get(item.ItemId).Name} {item.Required - item.Owned}개가 더 필요하다.";
                confirm.Bind(choice.Verb, choice.Confirm, blocked);
            }
            if (choices.Count > 1)
            {
                VillageUiElements.Button(hud, disc, "Previous", 59, 87, 44, 36).Bind("‹", () => Display(-1));
                VillageUiElements.Button(hud, disc, "Next", 217, 87, 44, 36).Bind("›", () => Display(1));
            }
            background.refresh = () => Display(0);
            background.RefreshCosts();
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
