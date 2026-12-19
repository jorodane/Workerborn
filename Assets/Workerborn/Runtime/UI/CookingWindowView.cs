using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal sealed class CookingWindowView : VillageWindowView
    {
        private const int Width = 1080, Height = 620, Rows = 4;
        private static readonly Color Ink = new(.11f, .19f, .22f), Sage = new(.15f, .38f, .36f),
            Rust = new(.57f, .25f, .11f), Paper = new(.93f, .91f, .83f);
        private readonly UiActionView[] ingredients = new UiActionView[Rows], water = new UiActionView[3];
        private readonly UiActionView[] pourAll = new UiActionView[Rows];
        private readonly Image[] icons = new Image[Rows];
        private readonly TMP_Text[] labels = new TMP_Text[Rows];
        private TMP_Text style, title, jug, bagPage, stage, instruction, contents, quantity, salt, recipeTitle, recipeInfo, portions, bookPage;
        private UiActionView refill, fill, previous, next, less, more, primary, secondary, clear;
        private CookingSurface surface;
        private FirePoint target;
        private int page, recipeIndex, revision, bagVersion;
        private DishRecipe lastMatch;
        private bool lit, showing, busy, dirty, confirmClear;
        private GridInventory inventory;
        private KitchenRules Rules => Game.State.Rules.Kitchen;

        internal static CookingWindowView Create(VillageHud hud)
        {
            var rect = VillageUiElements.Rect("Camp kitchen", hud.transform, 0, 0, Width, Height);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            Bubble(AddGraphic<Image>(rect), hud.Library);
            var view = rect.gameObject.AddComponent<CookingWindowView>();
            var close = VillageUiElements.Button(hud, rect, "Close", Width - 106, 15, 76, 34);
            close.Bind("닫기", () => { });
            view.ConfigureWindow("kitchen", close.GetComponent<Button>());
            return view;
        }

        private TMP_Text Text(string name, int x, int y, int w, int h, int size, Color color, bool left = false)
        {
            var label = Label(name, Rect, style, x, y, w, h, size, color,
                left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center, true);
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .8f;
            label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private UiActionView ActionButton(string name, int x, int y, int width, int height = 36)
        {
            var button = VillageUiElements.Button(Hud, Rect, name, x, y, width, height);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 18;
            return button;
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            style = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            title = Text("Station", 36, 12, 910, 38, 24, Ink, true);
            Panel("Pantry", Rect, 28, 60, 310, 518, Paper, false);
            Panel("Recipe book", Rect, 742, 60, 310, 518, Paper, false);
            jug = Text("Water", 44, 73, 278, 34, 19, Sage, true);
            for (int i = 0; i < water.Length; i++)
                water[i] = ActionButton("Pour water", 42 + 95 * i, 116, 90);
            refill = ActionButton("Refill", 42, 160, 134);
            fill = ActionButton("Fill vessel", 183, 160, 140);
            Text("Bag", 44, 214, 278, 28, 19, Sage, true).text = "가방에서 꺼내기";
            for (int i = 0; i < Rows; i++)
            {
                int y = 250 + i * 67;
                Panel("Item row", Rect, 40, y, 286, 60, new Color(1, 1, 1, .66f), false);
                icons[i] = Panel("Item", Rect, 47, y + 10, 40, 40, Color.white, false);
                icons[i].preserveAspect = true;
                labels[i] = Text("Ingredient", 94, y + 3, 130, 54, 16, Ink, true);
                ingredients[i] = ActionButton("Add", 225, y + 10, 94, 40);
                pourAll[i] = ActionButton("Pour all", 265, y + 10, 54, 40);
            }
            previous = ActionButton("Previous", 65, 527, 54, 32);
            next = ActionButton("Next", 246, 527, 54, 32);
            bagPage = Text("Bag page", 120, 527, 126, 32, 15, Ink);

            stage = Text("Cooking step", 344, 62, 392, 36, 22, Sage);
            instruction = Text("Gesture hint", 344, 98, 392, 48, 17, Ink);
            surface = AddGraphic<CookingSurface>(VillageUiElements.Rect("Pan", Rect, 366, 148, 348, 274));
            surface.Finish = path => Send(CookingAction.Gesture, path: path);
            surface.Miss = () => Hud.ShowToast("흰색 안내선을 따라 한 번에 움직여 주세요.");
            quantity = Text("Volume", 344, 424, 392, 30, 19, Ink);
            less = ActionButton("Less salt", 362, 462, 62);
            more = ActionButton("More salt", 656, 462, 62);
            salt = Text("Seasoning", 426, 457, 228, 44, 16, Rust);
            primary = ActionButton("Main action", 353, 518, 184, 48);
            secondary = ActionButton("Secondary action", 543, 518, 184, 48);

            Text("Recipe book", 758, 73, 278, 30, 19, Sage, true).text = "조리법  ·  부피 비율";
            recipeTitle = Text("Recipe", 758, 111, 278, 32, 21, Rust);
            recipeInfo = Text("Ratio", 756, 145, 282, 101, 16, Ink);
            ActionButton("Previous recipe", 780, 252, 54, 32).Bind("‹", () => ChangeRecipe(-1));
            ActionButton("Next recipe", 960, 252, 54, 32).Bind("›", () => ChangeRecipe(1));
            bookPage = Text("Recipe page", 836, 252, 122, 32, 15, Ink);
            Text("In the pot", 758, 304, 278, 32, 19, Sage, true).text = "솥 안의 재료";
            contents = Text("Contents", 758, 337, 278, 94, 16, Ink, true);
            portions = Text("Servings", 758, 432, 278, 80, 16, Sage, true);
            clear = ActionButton("Empty pot", 759, 519, 276, 40);
        }

        internal void Show(FirePoint point)
        {
            target = point;
            page = recipeIndex = 0;
            lastMatch = null;
            surface.Display(default, 0, null, false, Array.Empty<Sprite>());
            showing = dirty = true;
            confirmClear = false;
            Refresh();
        }

        private void ChangeRecipe(int delta)
        {
            int count = Rules.recipes.Length + (Rules.mixedDish == null ? 0 : 1);
            recipeIndex = (recipeIndex + delta + count) % count;
            var dish = recipeIndex < Rules.recipes.Length ? Rules.recipes[recipeIndex] : Rules.mixedDish;
            bookPage.text = $"{recipeIndex + 1} / {count}";
            recipeTitle.text = dish.title;
            string ratio = dish == Rules.mixedDish ? "고형 재료와 액체를 섞어 보세요." :
                string.Join("  +  ", dish.ratios.Select(r => $"{Rules.Name(r.id)} {r.parts}"));
            var swap = dish.ratios.FirstOrDefault(r => !string.IsNullOrEmpty(r.substitute));
            if (swap != null) ratio += $"\n{Rules.Name(swap.id)} 대신 {Rules.Name(swap.substitute)} 사용 가능";
            recipeInfo.text = $"{ratio}\n최소 {dish.minimumMl} mL  ·  한 그릇 포만감 +{dish.fullness}\n" +
                string.Join("  →  ", dish.steps.Select(s => Verb(s.motion)).Append("담기"));
        }

        private static string Verb(CookingMotion motion) => motion switch
        {
            CookingMotion.Slice => "다듬기", CookingMotion.Stir => "젓기", _ => "뒤집기"
        };

        private void Send(CookingAction action, int amount = 0, int entry = 0, CookingPoint[] path = null)
        {
            if (Game.AwaitingWorldCommand) return;
            confirmClear = false;
            Game.Cook(new KitchenCommand { action = action, point = target, amount = amount,
                revision = revision, entry = entry, path = path });
            dirty = true;
        }

        private void LateUpdate()
        {
            if (!showing || !IsOpen) return;
            var size = Hud.CanvasRect.rect.size;
            Rect.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((size.x - 24) / Width, (size.y - 24) / Height), .25f, 1);
            Refresh();
        }

        public override void Refresh()
        {
            if (!showing || !IsOpen) return;
            var state = Game.State;
            int index = state.KitchenIndex(target);
            var player = Game.Worker.StandingPosition;
            if (index < 0 || Game.CurrentInterior != null || !target.Within(new FirePoint(player.x, player.z), 2.5f))
            {
                Hud.CloseWindow(Id);
                return;
            }
            var fire = state.Fires[index];
            int version = fire.kitchen?.revision ?? 0;
            if (!dirty && revision == version && inventory == state.Inventory && bagVersion == inventory.Version &&
                lit == state.IsLit(fire) && busy == Game.AwaitingWorldCommand) return;
            if (version != revision) confirmClear = false;
            dirty = false;
            revision = version;
            inventory = state.Inventory;
            bagVersion = inventory.Version;
            lit = state.IsLit(fire);
            busy = Game.AwaitingWorldCommand;
            var pot = state.KitchenAt(target) ?? new KitchenState();
            bool adding = pot.Mounted && !busy && !pot.Cooking && !pot.Ready;
            int volume = pot.Volume;
            var dish = pot.Ready ? Rules.Dish(pot.output.id) : pot.Cooking ? Rules.Dish(pot.recipe) : Rules.Match(pot);
            var mixture = pot.Ready ? pot.output : pot.Mixture(dish?.id);
            title.text = (pot.Mounted ? Rules.Name(pot.vessel) : "모닥불") + (lit ? "   ·   불이 타고 있어요" : "   ·   불이 꺼졌어요. 연료를 넣어 주세요.");
            if (lastMatch != dish)
            {
                if (dish != null && dish != Rules.mixedDish) recipeIndex = Array.IndexOf(Rules.recipes, dish);
                lastMatch = dish;
            }
            ChangeRecipe(0);
            Pantry(pot, adding);
            CookingMotion? motion = pot.Cooking ? dish.steps[pot.step].motion : null;
            stage.text = !pot.Mounted ? "솥 걸기" : pot.Ready ? dish.title + " 완성" : motion.HasValue ?
                $"{pot.step + 1} / {dish.steps.Length}   {Verb(motion.Value)}" : dish?.title ?? "재료 넣기";
            instruction.text = !pot.Mounted ? "가방에서 빈 솥을 꺼내 걸어 주세요." :
                pot.Ready ? "가방의 빈 용기부터 채워요." : motion switch
                {
                    CookingMotion.Slice => "위에서 아래로 한 번 그어 주세요.",
                    CookingMotion.Flip => "아래에서 위로 밀어 올려 주세요.",
                    CookingMotion.Stir => "흰색 원을 따라 한 바퀴 저어 주세요.",
                    _ => dish != null ? "간을 맞춘 뒤 조리를 시작하세요." : "재료를 넣으면 만들 수 있는 요리가 보여요."
                };
            var sprites = (mixture.ingredients ?? Array.Empty<string>()).Where(ItemCatalog.Contains)
                .Select(id => Game.Settings.FindItem(id)?.Icon).Where(s => s != null).ToArray();
            surface.Display(mixture, pot.Capacity, motion, !busy && lit && motion.HasValue, sprites);
            quantity.text = pot.Mounted ? $"{volume:N0} / {pot.Capacity:N0} mL" : "솥 없음";
            salt.text = volume > 0 ? $"소금 {mixture.saltMg / 1000f:0.##} g  ·  {mixture.Taste}" : "소금 한 꼬집  ·  1 g";
            less.Bind("−", () => Send(CookingAction.Season, -1), adding && pot.addedSaltMg > 0);
            more.Bind("+", () => Send(CookingAction.Season, 1), adding && mixture.saltMg + 1000 <= 20 * volume);
            contents.text = pot.Ready ? string.Join(", ", (pot.output.ingredients ?? Array.Empty<string>()).Select(Rules.Name)) :
                volume == 0 ? "아직 비어 있어요." : string.Join("\n", pot.inputs.GroupBy(i => i.id)
                    .Select(g => $"{Rules.Name(g.Key)}   {g.Sum(i => i.ml)} mL"));
            int empty = inventory.Entries.Count(e => !e.IsListed && e.Spec.CapacityMl >= Rules.servingMl &&
                !e.Spec.Cookware && e.Condition.contents.Empty);
            int remainder = volume % Rules.servingMl;
            portions.text = $"한 그릇 {Rules.servingMl} mL  ·  {volume / Rules.servingMl}그릇" +
                (remainder == 0 ? "" : $" + {remainder} mL") + $"\n빈 그릇   가방 {empty}개   조리대 {pot.bowls}개";
            if (dish != null)
            {
                var favorites = Game.Residents.Where(actor => actor != null && actor.isActiveAndEnabled)
                    .Select(actor => actor.GetComponent<VillageInteractable>()?.Definition)
                    .Where(npc => npc?.Palate?.Score(dish.id, dish, mixture) >= 4)
                    .Select(npc => npc.DisplayName).Distinct().Take(2).ToArray();
                portions.text += "\n" + dish.FlavorName +
                    (favorites.Length > 0 ? "  ·  선호  " + string.Join(", ", favorites) : "");
            }
            if (pot.Ready)
            {
                primary.Bind("한 그릇 담기", () => Send(CookingAction.Portion, Math.Min(volume, Rules.servingMl)), !busy);
                secondary.Bind("모두 담기", () => Send(CookingAction.PortionAll), !busy);
            }
            else
            {
                primary.Bind(pot.Cooking ? "조리 중" : "조리 시작", () => Send(CookingAction.Begin), adding && lit && dish != null);
                if (volume == 0) secondary.Bind("솥 챙기기", () => Send(CookingAction.Pack), adding);
                else secondary.Bind("마지막 재료 빼기", () => Send(CookingAction.Undo), adding);
            }
            clear.Bind(confirmClear ? "한 번 더 누르면 버려요" : "내용물 버리기", () =>
            {
                if (confirmClear) Send(CookingAction.Discard);
                else confirmClear = dirty = true;
            }, !busy && volume > 0);
        }

        private void Pantry(KitchenState pot, bool adding)
        {
            jug.text = pot.supplied ? $"물통   {pot.waterMl:N0} / {Rules.waterCapacityMl:N0} mL" : "가방의 물과 육수를 부어 보세요.";
            for (int i = 0; i < water.Length; i++)
            {
                int ml = i == 0 ? 50 : i == 1 ? 100 : Rules.servingMl;
                water[i].gameObject.SetActive(pot.supplied);
                water[i].Bind($"+{ml} mL", () => Send(CookingAction.PourWater, ml),
                    adding && pot.waterMl >= ml && pot.Volume + ml <= pot.Capacity);
            }
            fill.gameObject.SetActive(pot.supplied);
            refill.gameObject.SetActive(pot.supplied);
            fill.Bind("물 담아 가기", () => Send(CookingAction.FillWater, Rules.servingMl),
                !busy && pot.waterMl >= Rules.servingMl);
            refill.Bind("물통 채우기", () => Send(CookingAction.RefillWater), !busy && pot.waterMl < Rules.waterCapacityMl);
            var entries = inventory.Entries.Where(e => !e.IsListed && (!pot.Mounted ? e.Spec.Cookware :
                e.Spec.IngredientMl > 0 || Rules.Liquid(e.Condition.contents.id))).ToArray();
            int pages = Math.Max(1, (entries.Length + Rows - 1) / Rows);
            page = Math.Min(page, pages - 1);
            previous.Bind("‹", () => { --page; dirty = true; }, page > 0);
            next.Bind("›", () => { ++page; dirty = true; }, page < pages - 1);
            bagPage.text = $"{page + 1} / {pages}";
            for (int i = 0; i < Rows; i++)
            {
                int n = page * Rows + i;
                var button = ingredients[i];
                button.gameObject.SetActive(n < entries.Length);
                pourAll[i].gameObject.SetActive(false);
                if (n >= entries.Length)
                {
                    icons[i].enabled = false;
                    labels[i].text = i == 0 ? "재료 없음" : "";
                    continue;
                }
                var e = entries[n];
                var liquid = e.Condition.contents;
                icons[i].sprite = Game.Settings.FindItem(e.ItemId)?.Icon;
                icons[i].enabled = icons[i].sprite != null;
                int y = 260 + i * 67;
                bool split = pot.Mounted && liquid.ml > 100;
                Place((RectTransform)button.transform, split ? 204 : 225, y, split ? 58 : 94, 40);
                labels[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, split ? 106 : 130);
                if (!pot.Mounted)
                {
                    labels[i].text = e.Spec.Name;
                    button.Bind("걸기", () => Send(CookingAction.Mount, entry: e.Id), !busy && liquid.Empty);
                }
                else if (!liquid.Empty)
                {
                    int pour = Math.Min(100, liquid.ml);
                    labels[i].text = $"{Rules.Name(liquid.id)}\n{liquid.ml} mL";
                    button.Bind(split ? "100" : $"{pour} 붓기", () => Send(CookingAction.Pour, pour, e.Id), adding && pot.Volume + pour <= pot.Capacity);
                    pourAll[i].gameObject.SetActive(split);
                    pourAll[i].Bind("전부", () => Send(CookingAction.Pour, liquid.ml, e.Id), adding && pot.Volume + liquid.ml <= pot.Capacity);
                }
                else
                {
                    labels[i].text = $"{e.Spec.Name} × {e.Quantity}\n{e.Spec.IngredientMl} mL / 개";
                    button.Bind("넣기", () => Send(CookingAction.Add, 1, e.Id), adding && pot.Volume + e.Spec.IngredientMl <= pot.Capacity);
                }
            }
        }
    }
}
