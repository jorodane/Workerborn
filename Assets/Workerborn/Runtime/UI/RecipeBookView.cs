using System;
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
            Root = Rect("Recipes", parent, 0, 0, 518, 388);
            Bubble(AddGraphic<Image>(Root), hud.Library);
            var ink = new Color(.11f, .19f, .22f);
            string[] names = { "끓이기", "볶기", "무치기" };
            categories = new UiActionView[names.Length];
            for (int i = 0; i < names.Length; ++i)
            {
                var method = (CookingCategory)i;
                categories[i] = VillageUiElements.Button(hud, Root, names[i], 22 + i * 134, 18, 124, 34);
                categories[i].Bind(names[i], () => { category = method; detail = null; index = 0; Refresh(); });
            }
            heading = Label("Recipe", Root, style, 26, 65, 460, 37, 23, ink, TextAlignmentOptions.MidlineLeft);
            text = Label("Method", Root, style, 26, 112, 464, 195, 17, ink, TextAlignmentOptions.TopLeft, true);
            text.enableAutoSizing = true;
            text.fontSizeMin = 13;
            text.fontSizeMax = 18;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i] = VillageUiElements.Button(hud, Root, "Recipe card " + i,
                    24 + i % 3 * 159, 67 + i / 3 * 124, 151, 114);
                var icon = icons[i] = Panel("Dish", card.transform, 46, 9, 59, 59, Color.white, false);
                icon.preserveAspect = true;
                var label = card.GetComponentInChildren<TMP_Text>(true);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(5, 7);
                label.rectTransform.offsetMax = new Vector2(-5, -69);
                label.enableAutoSizing = true;
                label.fontSizeMax = 17;
            }
            back = VillageUiElements.Button(hud, Root, "Recipe grid", 24, 325, 122, 38);
            back.Bind("목록으로", () => Back());
            previous = VillageUiElements.Button(hud, Root, "Previous", 24, 325, 54, 38);
            next = VillageUiElements.Button(hud, Root, "Next", 186, 325, 54, 38);
            page = Label("Page", Root, style, 78, 325, 108, 38, 17, ink, TextAlignmentOptions.Center);
            if (select != null)
            {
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
                ((RectTransform)button.transform).anchoredPosition = new Vector2(22 + 134 * slot++, -18);
                button.GetComponent<Button>().interactable = category != (CookingCategory)i;
            }
            var list = known.Where(d => d.category == category).ToArray();
            int pages = Math.Max(1, (list.Length + cards.Length - 1) / cards.Length);
            index = Mathf.Clamp(index, 0, pages - 1);
            if (!list.Contains(detail)) detail = null;
            var dish = detail;
            heading.gameObject.SetActive(dish != null || list.Length == 0);
            text.gameObject.SetActive(dish != null);
            heading.text = dish?.title ?? "아직 배운 조리법이 없다.";
            text.text = dish == null ? "" : dish.Directions(rules);
            back.gameObject.SetActive(dish != null);
            for (int i = 0; i < cards.Length; i++)
            {
                var recipe = list.ElementAtOrDefault(index * cards.Length + i);
                cards[i].gameObject.SetActive(dish == null && recipe != null);
                if (dish != null || recipe == null) continue;
                icons[i].sprite = game.Settings.FindItem(recipe.id)?.Icon ?? WorkshopIcons.Get(recipe.id) ??
                    game.Settings.FindItem(recipe.ratios[0].id)?.Icon ?? game.Settings.FindItem(rules.bowl)?.Icon;
                cards[i].Bind(recipe.title, () => { detail = recipe; Refresh(); });
            }
            previous.gameObject.SetActive(dish == null && pages > 1);
            next.gameObject.SetActive(dish == null && pages > 1);
            page.gameObject.SetActive(dish == null && pages > 1);
            page.text = $"{index + 1} / {pages}";
            previous.Bind("‹", () => { index--; Refresh(); }, index > 0);
            next.Bind("›", () => { index++; Refresh(); }, index + 1 < pages);
            if (choose != null)
            {
                choose.gameObject.SetActive(dish != null);
                if (dish != null) choose.Bind("이 조리법으로 준비", () => select(dish));
            }
        }
    }
}
