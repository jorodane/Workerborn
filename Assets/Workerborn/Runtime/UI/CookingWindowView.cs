using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // The only work surface is the pot in the world. This strip lists real
    // inventory entries and sends commands against the revision it displayed.
    internal sealed class CookingWindowView : VillageWindowView
    {
        private const int Width = 1080, Height = 208, Slots = 5;
        private static readonly Color Ink = new(.11f, .19f, .22f), Sage = new(.13f, .35f, .31f);
        private readonly UiActionView[] slots = new UiActionView[Slots];
        private readonly Image[] icons = new Image[Slots];
        private readonly VesselGauge[] amounts = new VesselGauge[Slots];
        private readonly TMP_Text[] names = new TMP_Text[Slots];
        private TMP_Text style, title, contents, instruction, quantity, pageText;
        private UiActionView primary, secondary, clear, previous, next, takeJug, takeLadle, eat, recipes;
        private VesselGauge potGauge;
        private CookingSurface surface;
        private RecipeBookView book;
        private FirePoint target;
        private int page, revision, bagVersion, selected;
        internal int SelectedEntry => selected;
        private DishRecipe guide;
        private bool lit, showing, busy, dirty, confirmClear, eating;
        private GridInventory inventory;
        private CampfireView fire;
        private WorkerAnimation tool;
        private KitchenRules Rules => Game.State.Rules.Kitchen;

        internal static CookingWindowView Create(VillageHud hud)
        {
            var rect = VillageUiElements.Rect("Cooking controls", hud.transform, 0, 0, Width, Height);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 14);
            Bubble(AddGraphic<Image>(rect), hud.Library);
            var view = rect.gameObject.AddComponent<CookingWindowView>();
            var close = VillageUiElements.Button(hud, rect, "Close", 980, 12, 80, 34);
            close.Bind("닫기", () => { });
            view.ConfigureWindow("kitchen", close.GetComponent<Button>());
            return view;
        }

        private TMP_Text Text(string name, int x, int y, int width, int height, int size, Color color, bool centered = false)
        {
            var label = Label(name, Rect, style, x, y, width, height, size, color,
                centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft, true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private UiActionView ActionButton(string name, int x, int y, int width, int height = 34)
        {
            var button = VillageUiElements.Button(Hud, Rect, name, x, y, width, height);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 17;
            return button;
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            style = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            title = Text("Station", 25, 10, 275, 34, 20, Sage);
            instruction = Text("Action", 308, 10, 522, 36, 17, Ink, true);
            recipes = ActionButton("Recipes", 854, 12, 116);
            recipes.Bind("조리법", () =>
            {
                book.Refresh();
                book.Root.gameObject.SetActive(!book.Root.gameObject.activeSelf);
            });
            quantity = Text("Pot volume", 25, 48, 245, 26, 16, Ink);
            potGauge = new VesselGauge(Rect, 25, 76, 240, 12);
            contents = Text("Contents", 25, 90, 245, 58, 15, Ink);
            takeJug = ActionButton("Take water", 25, 154, 116);
            takeLadle = ActionButton("Take ladle", 149, 154, 116);
            for (int i = 0; i < Slots; i++)
            {
                int x = 310 + i * 102;
                slots[i] = ActionButton("Inventory entry", x, 49, 96, 98);
                icons[i] = Panel("Item", slots[i].transform, 28, 5, 40, 40, Color.white, false);
                icons[i].preserveAspect = true;
                names[i] = Text("Material", x + 2, 94, 92, 42, 14, Color.white, true);
                amounts[i] = new VesselGauge(Rect, x + 5, 135, 86, 9);
            }
            previous = ActionButton("Previous", 276, 76, 30, 44);
            next = ActionButton("Next", 820, 76, 30, 44);
            pageText = Text("Selected", 310, 153, 340, 36, 15, Ink);
            eat = ActionButton("Eat", 655, 154, 159);
            primary = ActionButton("Cook", 854, 53, 206, 40);
            secondary = ActionButton("Serve", 854, 100, 206, 40);
            clear = ActionButton("Discard", 854, 147, 206, 40);
            surface = AddGraphic<CookingSurface>(VillageUiElements.Rect("Vessel input", Rect, 0, 0, 160, 160));
            surface.rectTransform.pivot = new Vector2(.5f, .5f);
            surface.color = new Color(1, 1, 1, .001f);
            surface.Release = Hud.ReleaseMeasure;
            surface.Miss = () => Hud.ShowToast("솥 위에서 한 번에 움직이자.");
            surface.MoveTool = MoveTool;
            surface.StopTool = StopTool;
            book = new RecipeBookView(game, hud, Rect, style, dish =>
            {
                guide = dish;
                book.Root.gameObject.SetActive(false);
                dirty = true;
            });
            book.Root.anchoredPosition = new Vector2(5, 397);
            book.Root.gameObject.SetActive(false);
        }

        private void MoveTool(Vector3 point)
        {
            fire.Swirl(point);
            if (tool == null)
            {
                tool = Game.Worker.GetComponent<WorkerAnimation>();
                var ladle = Game.Settings.FindItem(Rules.ladle);
                tool?.ReachWithVessel(ladle, point, new TransferMeasure(ItemCatalog.Get(Rules.ladle).CapacityMl, 0, 0, false),
                    null, station: true);
            }
            tool?.AimVessel(point);
        }

        private void StopTool()
        {
            tool?.StopVesselReach();
            tool = null;
        }

        internal void Show(FirePoint point)
        {
            target = point;
            page = selected = 0;
            guide = null;
            showing = dirty = true;
            confirmClear = false;
            book.Root.gameObject.SetActive(false);
            Refresh();
        }

        internal bool CloseBook()
        {
            if (!book.Root.gameObject.activeSelf) return false;
            book.Root.gameObject.SetActive(false);
            return true;
        }

        private void OnDisable()
        {
            showing = false;
            StopTool();
            if (Game != null && Game.CameraRig != null) Game.CameraRig.KitchenFocus = null;
        }

        private void Send(CookingAction action, int amount = 0, int entry = 0, CookingPoint[] path = null)
        {
            if (Game.AwaitingWorldCommand || Hud.MeasuringVessel || Game.Worker.IsEating) return;
            confirmClear = false;
            Game.Cook(new KitchenCommand { action = action, point = target, amount = amount,
                revision = revision, entry = entry, path = path });
            dirty = true;
        }

        private void LateUpdate()
        {
            if (!showing || !IsOpen) return;
            var size = Hud.CanvasRect.rect.size;
            Rect.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((size.x - 24) / Width, (size.y - 30) / 610), .25f, 1);
            Refresh();
            if (fire != null) surface.Project(Game.WorldCamera, fire, Rect);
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
            var station = state.Fires[index];
            var model = Game.FireView(target);
            int version = station.kitchen?.revision ?? 0;
            if (!dirty && revision == version && inventory == state.Inventory && bagVersion == inventory.Version &&
                busy == Game.AwaitingWorldCommand && eating == Game.Worker.IsEating &&
                lit == state.IsLit(station) && fire == model) return;
            if (Hud.MeasuringVessel) return;
            dirty = false;
            if (revision != version) confirmClear = false;
            revision = version;
            inventory = state.Inventory;
            bagVersion = inventory.Version;
            busy = Game.AwaitingWorldCommand;
            eating = Game.Worker.IsEating;
            lit = state.IsLit(station);
            fire = model;
            Game.CameraRig.KitchenFocus = fire;
            if (fire != null) Game.Worker.FaceVesselTarget(fire.transform.position);
            var pot = station.kitchen ?? new KitchenState();
            if (book.Cookware != pot.vessel)
            {
                book.Cookware = pot.vessel;
                if (!Rules.Supports(guide, pot.vessel)) guide = null;
                if (book.Root.gameObject.activeSelf) book.Refresh();
            }
            recipes.gameObject.SetActive(pot.Mounted && Rules.recipes.Any(recipe =>
                state.KnowsRecipe(recipe) && Rules.Supports(recipe, pot.vessel)));
            string wait = busy ? "앞선 작업이 아직 끝나지 않았다." : eating ? "아직 먹는 중이다." : null;
            string locked = wait ?? (!pot.Mounted ? "먼저 솥을 걸어야 한다." : pot.Cooking ? "아직 조리 중이다." :
                pot.Ready ? "완성한 요리를 먼저 담아야 한다." : null);
            string heat = locked ?? (!lit ? "먼저 불을 피워야 한다." : null);
            bool enabled = wait == null;
            var dish = Rules.Dish(pot.Ready ? pot.output.id : pot.recipe);
            CookingMotion? motion = pot.Cooking ? dish.steps[pot.step].motion : null;
            bool simmer = pot.Ready && dish.category != CookingCategory.Cold &&
                pot.output.preparation?.Any(p => p.cooked < 100) == true;
            if (simmer) motion = dish.steps.Last().motion;
            title.text = (pot.Mounted ? ItemCatalog.Get(pot.vessel).Name : "간이 조리대") + (lit ? "  ·  불이 타고 있다" : "  ·  불이 꺼졌다");
            quantity.text = pot.Mounted ? $"{pot.Volume:N0} / {pot.Capacity:N0} mL  ·  {VesselGauge.Percent(pot.Volume, pot.Capacity)}" : "솥 없음";
            if (pot.Mounted) potGauge.Show(pot.Ready ? pot.output.id : pot.inputs.FirstOrDefault().id, pot.Volume, pot.Capacity);
            else potGauge.Hide();
            contents.text = pot.Ready ? $"{dish.title}   ·   {pot.Volume / Rules.servingMl}그릇" :
                guide != null ? guide.title + "   현재 / 목표\n" + guide.Percentages(Rules, pot) :
                pot.Volume == 0 ? "가방에서 재료를 골라 넣자." :
                string.Join("  ·  ", pot.inputs.GroupBy(i => i.id).Select(g => $"{Rules.Name(g.Key)} {g.Sum(i => i.ml)} mL"));
            instruction.text = !lit ? "불을 먼저 피워야 한다." : pot.Ready ?
                (simmer ? "솥에서 한 번 더 저어 익히거나 그릇에 담자." : "빈 용기를 길게 눌러 덜어내자.") :
                motion switch
                {
                    CookingMotion.Slice => "손질하기   ·   솥 위에서 아래로 길게 긋자.",
                    CookingMotion.Flip => "뒤집기   ·   솥 위에서 위로 밀어 올리자.",
                    CookingMotion.Stir => "끓이기   ·   솥 안을 한 바퀴 젓자.",
                    _ => "재료 넣기   ·   용기를 길게 누르면 붓거나 덜어낼 수 있다."
                };
            bool utensil = pot.supplied && !pot.ladleTaken || inventory.AvailableCount(Rules.ladle) > 0;
            if (motion.HasValue && !utensil) instruction.text = "젓거나 손질할 도구가 필요하다.";
            if (!utensil || !lit) motion = null;
            surface.Finish = path => Send(simmer ? CookingAction.CookLonger : CookingAction.Gesture, path: path);
            takeJug.gameObject.SetActive(pot.supplied && !pot.jugTaken);
            takeJug.Bind("물통 챙기기", () => Send(CookingAction.TakeJug),
                wait ?? (inventory.CanAdd(ItemIds.WaterJug, 1) ? null : "가방에 물통을 놓을 자리가 없다."));
            takeLadle.gameObject.SetActive(pot.supplied && !pot.ladleTaken);
            takeLadle.Bind("국자 꺼내기", () => Send(CookingAction.TakeLadle),
                wait ?? (inventory.CanAdd(Rules.ladle, 1) ? null : "가방에 국자를 놓을 자리가 없다."));
            bool snow = pot.Count(VesselContents.Snow) > 0;
            if (pot.Ready)
            {
                int empty = pot.bowls + inventory.Entries.Count(e => !e.IsListed && e.ItemId == Rules.bowl && e.Condition.contents.Empty);
                int count = Math.Min(empty, pot.Volume / Rules.servingMl);
                bool limited = empty * Rules.servingMl < pot.Volume;
                primary.Bind(limited ? $"{count}그릇 담기" : "모두 담기",
                    () => Send(CookingAction.PortionAll, limited ? count : 0),
                    wait ?? (empty == 0 ? "요리를 담을 빈 그릇이 없다." : null));
            }
            else if (snow) primary.Bind("눈 녹이기", () => Send(CookingAction.Melt), heat);
            else primary.Bind(pot.Cooking ? "조리 중" : "조리 시작", () => Send(CookingAction.Begin),
                heat ?? (pot.Volume == 0 ? "먼저 재료를 넣어야 한다." :
                    Rules.Match(pot) == null ? "재료의 비율과 최소량을 확인하자." : null));
            if (pot.Volume == 0) secondary.Bind("솥 챙기기", () => Send(CookingAction.Pack), locked);
            else secondary.Bind("마지막 재료 빼기", () => Send(CookingAction.Undo), locked);
            clear.Bind(confirmClear ? "한 번 더 눌러 버리기" : "내용물 버리기", () =>
            {
                if (confirmClear) Send(CookingAction.Discard);
                else confirmClear = dirty = true;
            }, wait ?? (pot.Volume == 0 ? "버릴 내용물이 없다." : null));
            surface.Measure = null;
            Pantry(pot, locked, wait);
            surface.Display(motion, enabled);
            if (surface.Measure != null)
                instruction.text = "솥을 길게 눌러 양을 조절하자.  ·  선택한 용기를 다시 짧게 누르면 내려놓는다.";
        }

        private void Pantry(KitchenState pot, string locked, string wait)
        {
            bool adding = locked == null, enabled = wait == null;
            var entries = inventory.Entries.Where(e => !e.IsListed && (!pot.Mounted ? e.Spec.Cookware :
                e.Spec.IngredientMl > 0 || e.Spec.CapacityMl > 0 || e.ItemId == ItemIds.Salt)).ToArray();
            int pages = Math.Max(1, (entries.Length + Slots - 1) / Slots);
            page = Math.Min(page, pages - 1);
            previous.Bind("‹", () => { page--; dirty = true; }, page > 0);
            next.Bind("›", () => { page++; dirty = true; }, page + 1 < pages);
            var held = entries.FirstOrDefault(x => x.Id == selected);
            pageText.text = $"{page + 1} / {pages}   " + (held == null ? "소지품" :
                held.Spec.Name + "   " + Rules.Name(held.Condition.contents.id ?? "") + $"  {held.Condition.contents.ml:N0} mL");
            bool edible = held != null && Game.State.CanConsume(held);
            eat.gameObject.SetActive(edible);
            if (edible) eat.Bind(held.Condition.contents.id == VesselContents.Water ? "마시기" : "먹기",
                () => Game.Worker.CommandEat(held.Id), wait);
            for (int i = 0; i < Slots; i++)
            {
                var entry = entries.ElementAtOrDefault(page * Slots + i);
                var button = slots[i];
                button.gameObject.SetActive(entry != null);
                names[i].enabled = entry != null;
                if (button.TryGetComponent<HoldButton>(out var press)) press.Begin = null;
                amounts[i].Hide();
                if (entry == null) continue;
                var liquid = entry.Condition.contents;
                icons[i].sprite = Game.Settings.FindItem(entry.ItemId)?.Icon;
                icons[i].enabled = icons[i].sprite != null;
                button.name = "Entry " + entry.Id;
                button.Bind("", () => { }, wait);
                if (!pot.Mounted)
                {
                    names[i].text = "솥 걸기";
                    button.Bind("", () => Send(CookingAction.Mount, entry: entry.Id), wait);
                }
                else if (entry.Spec.CapacityMl > 0)
                {
                    bool pour = !liquid.Empty;
                    var measure = new TransferMeasure(entry.Spec.CapacityMl, liquid.ml,
                        pour ? pot.Capacity - pot.Volume : pot.Volume, pour);
                    bool transfer = pour ? adding && Rules.CanPour(liquid.id) : enabled && (pot.Ready || pot.Drawable(Rules));
                    string material = pour ? liquid.id : pot.Ready ? pot.output.id : pot.inputs.FirstOrDefault().id;
                    names[i].text = entry.Spec.Name + "\n" + (pour ? $"{Rules.Name(material)} {liquid.ml} mL" : "비어 있음");
                    amounts[i].Show(liquid.id, liquid.ml, entry.Spec.CapacityMl);
                    if (press == null) press = button.gameObject.AddComponent<HoldButton>();
                    var action = pour ? CookingAction.Pour : pot.Ready ? CookingAction.Portion : CookingAction.Draw;
                    bool CanTransfer() => transfer && fire != null && measure.Limit > 0;
                    bool Begin(Component owner)
                    {
                        if (!CanTransfer()) return false;
                        int original = revision;
                        var point = target;
                        return Hud.BeginMeasure(owner, measure, entry.ItemId, material, amount =>
                        {
                            if (!IsOpen || !target.Within(point, .01f)) return;
                            selected = entry.Id;
                            Game.Cook(new KitchenCommand { action = action, point = point, amount = amount, revision = original,
                                entry = entry.Id, expected = liquid, measured = true });
                            dirty = true;
                        }, true, pour ? fire.Rim : fire.Surface, station: fire);
                    }
                    if (held == entry && CanTransfer()) surface.Measure = Begin;
                    press.Bind(owner =>
                    {
                        selected = selected == entry.Id ? 0 : entry.Id;
                        dirty = true;
                        Begin(owner);
                    }, Hud.ReleaseMeasure);
                }
                else
                {
                    bool salt = entry.ItemId == ItemIds.Salt;
                    names[i].text = entry.Spec.Name + (salt ? $"  {entry.Quantity} mL\n간하기" : $" × {entry.Quantity}\n넣기");
                    string reason = salt
                        ? pot.Volume == 0 ? "먼저 재료를 넣어야 한다." : !pot.CanSeason ? "소금을 더 넣을 수 없다." : null
                        : pot.Volume + entry.Spec.IngredientMl > pot.Capacity ? "솥에 더 들어갈 자리가 없다." : null;
                    button.Bind("", () => Send(salt ? CookingAction.Season : CookingAction.Add, 1, entry.Id), locked ?? reason);
                }
            }
        }
    }
}
