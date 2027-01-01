using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal sealed class RecipeBookView
    {
        private readonly VillagePrototype game;
        private readonly Action<DishRecipe> select;
        private readonly TMP_Text heading, text, page;
        private readonly UiActionView previous, next, choose;
        private readonly UiActionView[] categories;
        private readonly UiActionView[] cards = new UiActionView[6];
        private readonly Image[] icons = new Image[6];
        private readonly UiActionView back;
        private readonly Sprite activeTab;
        private readonly TMP_Text total, method, noRecipes, ingredientTitle;
        private readonly List<(Image row, Image icon, TMP_Text caption)> ingredients = new();
        private readonly Image portrait;
        private readonly ScrollRect instructions;
        private bool Journal => select == null;
        private int index;
        private DishRecipe detail;
        internal void Open()
        {
            detail = null;
            Root.gameObject.SetActive(true);
            Refresh();
        }

        internal bool Back()
        {
            if (detail == null) return false;
            detail = null;
            Refresh();
            return true;
        }
        internal string Cookware { get; set; }
        private CookingCategory? category;
        internal readonly RectTransform Root;

        internal RecipeBookView(VillagePrototype game, VillageHud hud, Transform parent, TMP_Text style, Action<DishRecipe> select = null)
        {
            this.game = game;
            this.select = select;
            // The kitchen keeps its small picker. The journal can show the
            // recipe and its index side by side without covering the cards.
            activeTab = hud.Library.activeTab;
            Root = Rect("Recipes", parent, 0, 0, Journal ? 1168 : 518, Journal ? 574 : 388);
            Transform library = Root;
            var ink = new Color(.11f, .19f, .22f);
            if (Journal)
            {
                library = Panel("Cookbook", Root, 0, 0, 544, 574, new Color32(237, 222, 189, 255)).transform;
                JournalIllustration.Place(library, JournalScene.Kitchen, 16, 16, 512, 158);
                total = Label("Recipe count", library, style, 18, 186, 503, 35, 21, ink, TextAlignmentOptions.Left);
                noRecipes = Label("Learning recipes", library, style, 28, 274, 488, 134, 18, ink, TextAlignmentOptions.Center, true);
                var sheet = Panel("Recipe page", Root, 556, 0, 612, 574, Color.white);
                Bubble(sheet, hud.Library);
                portrait = Panel("Selected dish", sheet.transform, 24, 22, 84, 84, Color.white, false);
                portrait.preserveAspect = true;
                heading = Label("Recipe", sheet.transform, style, 124, 23, 462, 41, 26, ink, TextAlignmentOptions.Left);
                heading.enableAutoSizing = true;
                heading.fontSizeMin = 18;
                heading.fontSizeMax = 26;
                method = Label("Cooking method", sheet.transform, style, 124, 65, 462, 36, 18, ink, TextAlignmentOptions.Left);
                Panel("Rule", sheet.transform, 25, 123, 562, 2, new Color32(167, 126, 61, 160), false);
                var area = Panel("Directions", sheet.transform, 26, 144, 560, 408, Color.clear);
                area.gameObject.AddComponent<RectMask2D>();
                instructions = area.gameObject.AddComponent<ScrollRect>();
                var content = Rect("Recipe details", area.transform, 0, 0, 560, 408);
                ingredientTitle = Label("Ingredients", content, style, 0, 0, 560, 30, 19, ink);
                ingredientTitle.fontStyle |= FontStyles.Bold;
                text = Label("Method", content, style, 0, 0, 560, 408, 19, ink, TextAlignmentOptions.TopLeft, true);
                text.lineSpacing = 8;
                instructions.viewport = area.rectTransform;
                instructions.content = content;
                instructions.horizontal = false;
                instructions.movementType = ScrollRect.MovementType.Clamped;
            }
            else
            {
                Bubble(AddGraphic<Image>(Root), hud.Library);
                heading = Label("Recipe", Root, style, 26, 65, 460, 37, 23, ink, TextAlignmentOptions.MidlineLeft);
                text = Label("Method", Root, style, 26, 112, 464, 195, 17, ink, TextAlignmentOptions.TopLeft, true);
                text.enableAutoSizing = true;
                text.fontSizeMin = 13;
                text.fontSizeMax = 18;
            }
            string[] names = { "끓이기", "볶기", "무치기" };
            categories = new UiActionView[names.Length];
            for (int i = 0; i < names.Length; ++i)
            {
                var method = (CookingCategory)i;
                categories[i] = VillageUiElements.Button(hud, library, names[i], 0, 0, Journal ? 164 : 124, 34);
                if (Journal) categories[i].GetComponentInChildren<TMP_Text>(true).fontSizeMax = 17;
                categories[i].Bind(names[i], () => { category = method; detail = null; index = 0; Refresh(); });
            }
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i] = Journal
                    ? VillageUiElements.Button(hud, library, "Recipe card " + i, 16 + i % 2 * 260, 272 + i / 2 * 80, 252, 73)
                    : VillageUiElements.Button(hud, library, "Recipe card " + i, 24 + i % 3 * 159, 67 + i / 3 * 124, 151, 114);
                var icon = icons[i] = Panel("Dish", card.transform, Journal ? 10 : 46, 9, Journal ? 52 : 59, Journal ? 52 : 59, Color.white, false);
                icon.preserveAspect = true;
                var label = card.GetComponentInChildren<TMP_Text>(true);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(Journal ? 70 : 5, 7);
                label.rectTransform.offsetMax = Journal ? new Vector2(-9, -4) : new Vector2(-5, -69);
                label.enableAutoSizing = true;
                label.fontSizeMax = 17;
            }
            int left = Journal ? 164 : 24, bottom = Journal ? 521 : 325;
            previous = VillageUiElements.Button(hud, library, "Previous", left, bottom, 54, 38);
            next = VillageUiElements.Button(hud, library, "Next", left + 162, bottom, 54, 38);
            page = Label("Page", library, style, left + 54, bottom, 108, 38, 17, ink, TextAlignmentOptions.Center);
            if (select != null)
            {
                back = VillageUiElements.Button(hud, Root, "Recipe grid", 24, 325, 122, 38);
                back.Bind("목록으로", () => Back());
                choose = VillageUiElements.Button(hud, Root, "Select recipe", 286, 325, 208, 38);
                VillageUiElements.Button(hud, Root, "Close recipes", 420, 18, 75, 34)
                    .Bind("닫기", () => Root.gameObject.SetActive(false));
            }
        }

        internal void Refresh()
        {
            var rules = game.State.Rules.Kitchen;
            var known = (rules?.recipes ?? Array.Empty<DishRecipe>()).Where(d =>
                game.State.KnowsRecipe(d) && (select == null || rules.Supports(d, Cookware))).ToArray();
            if (!known.Any(d => d.category == category)) category = known.FirstOrDefault()?.category;
            int slot = 0;
            for (int i = 0; i < categories.Length; ++i)
            {
                var button = categories[i];
                bool visible = known.Any(d => d.category == (CookingCategory)i);
                button.gameObject.SetActive(visible);
                if (!visible) continue;
                ((RectTransform)button.transform).anchoredPosition = Journal
                    ? new Vector2(16 + 174 * slot++, -226) : new Vector2(22 + 134 * slot++, -18);
                button.ShowTab(category == (CookingCategory)i, activeTab);
            }
            var list = known.Where(d => d.category == category).ToArray();
            int pages = Math.Max(1, (list.Length + cards.Length - 1) / cards.Length);
            index = Mathf.Clamp(index, 0, pages - 1);
            int first = index * cards.Length;
            int selected = Array.IndexOf(list, detail);
            if (selected < first || selected >= first + cards.Length) detail = null;
            if (Journal) detail ??= list.ElementAtOrDefault(first);
            var dish = detail;
            bool showList = Journal || dish == null;
            if (Journal)
                ShowPage(rules, dish, known.Length);
            else
            {
                heading.gameObject.SetActive(dish != null || list.Length == 0);
                text.gameObject.SetActive(dish != null);
                heading.text = dish?.title ?? "아직 배운 조리법이 없다.";
                text.text = dish == null ? "" : dish.Directions(rules);
                back.gameObject.SetActive(dish != null);
            }
            for (int i = 0; i < cards.Length; i++)
            {
                var recipe = list.ElementAtOrDefault(first + i);
                var card = cards[i];
                card.gameObject.SetActive(showList && recipe != null);
                if (!showList || recipe == null) continue;
                icons[i].sprite = Icon(recipe, rules);
                card.Bind(recipe.title, () => { detail = recipe; Refresh(); });
                if (Journal) card.ShowChoice(recipe == detail, activeTab);
            }
            previous.gameObject.SetActive(showList && pages > 1);
            next.gameObject.SetActive(showList && pages > 1);
            page.gameObject.SetActive(showList && pages > 1);
            page.text = $"{index + 1} / {pages}";
            previous.Bind("‹", () => { index--; Refresh(); }, index > 0);
            next.Bind("›", () => { index++; Refresh(); }, index + 1 < pages);
            if (choose != null)
            {
                choose.gameObject.SetActive(dish != null);
                if (dish != null) choose.Bind("이 조리법으로 준비", () => select(dish));
            }
        }

        private Sprite Icon(DishRecipe dish, KitchenRules rules) =>
            game.Settings.FindItem(dish.id)?.Icon ?? WorkshopIcons.Get(dish.id) ??
            game.Settings.FindItem(dish.ratios.FirstOrDefault()?.id ?? rules.bowl)?.Icon ?? game.Settings.FindItem(rules.bowl)?.Icon;

        private float ShowIngredients(KitchenRules rules, DishRecipe dish)
        {
            ingredientTitle.gameObject.SetActive(dish != null);
            ingredientTitle.text = Locale.English ? "Ingredients" : "재료";
            int count = dish?.ratios.Length ?? 0;
            while (ingredients.Count < count)
            {
                int i = ingredients.Count;
                var row = Panel("Ingredient", instructions.content, i % 2 * 285, 36 + i / 2 * 66,
                    275, 58, new Color32(223, 201, 157, 136), false);
                var icon = Panel("Ingredient icon", row.transform, 8, 6, 46, 46, Color.white, false);
                icon.preserveAspect = true;
                var caption = Label("Amount", row.transform, text, 64, 0, 204, 58, 17, text.color, TextAlignmentOptions.Left, true);
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 13;
                caption.fontSizeMax = 17;
                ingredients.Add((row, icon, caption));
            }
            for (int i = 0; i < ingredients.Count; i++)
            {
                var (row, icon, caption) = ingredients[i];
                row.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var ratio = dish.ratios[i];
                icon.sprite = game.Settings.FindItem(ratio.id)?.Icon ?? WorkshopIcons.Get(ratio.id);
                icon.enabled = icon.sprite != null;
                caption.text = dish.IngredientLabel(rules, ratio);
            }
            return count > 0 ? 56 + ((count + 1) / 2) * 66 : 0;
        }

        private void ShowPage(KitchenRules rules, DishRecipe dish, int known)
        {
            total.text = Locale.English ? $"Learned recipes   {known}" : $"배운 조리법   {known}개";
            noRecipes.gameObject.SetActive(known == 0);
            noRecipes.text = Locale.English ? "Finish a new dish to record its recipe here."
                : "요리를 완성하면 배운 조리법이 이곳에 기록됩니다.";
            heading.text = dish?.title ?? Locale.Text("조리법");
            portrait.sprite = dish != null ? Icon(dish, rules) : TrailArt.Get("Cooking");
            method.text = dish?.Method ?? (Locale.English ? "Cooking methods" : "조리 방법");
            float top = ShowIngredients(rules, dish);
            string body = dish == null
                ? (Locale.English ? "Boil, fry or mix ingredients. The journal keeps the ingredients and steps of dishes you learn."
                    : "끓이기 · 볶기 · 무치기\n\n재료를 조합해 요리를 완성해 보세요. 배운 요리를 선택하면 필요한 재료와 조리 순서를 함께 볼 수 있습니다.")
                : $"<b>{(Locale.English ? "Steps" : "조리 순서")}</b>\n{dish.NumberedSteps()}";
            if (text.text == body && text.rectTransform.anchoredPosition.y == -top) return;
            text.text = body;
            float height = text.GetPreferredValues(body, 560, 10000).y + 8;
            Place(text.rectTransform, 0, top, 560, height);
            instructions.StopMovement();
            instructions.content.anchoredPosition = Vector2.zero;
            instructions.content.sizeDelta = new Vector2(560, Mathf.Max(408, top + height));
        }
    }
}
