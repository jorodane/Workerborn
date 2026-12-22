using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // The station in the scene is the work surface. The HUD only presents
    // the quantities and the choices available at this point in the task.
    [DefaultExecutionOrder(150)]
    internal sealed class CookingWindowView : VillageWindowView
    {
        private enum Page { Home, Add, Remove, Vessel }
        private const int Slots = 4, Width = 1040, Height = 245;
        private static readonly Color Gold = new Color32(255, 218, 136, 255);
        private readonly List<CookingBubble> bubbles = new();
        private RectTransform controls, status, companion;
        private CanvasGroup display;
        private Image veil, approach;
        private TMP_Text style, title, contents, quantity, instruction, heldTitle, heldAmount, reading;
        private VesselGauge potGauge, handGauge;
        private CookingSurface surface;
        private RecipeBookView book;
        private FirePoint target;
        private int page, revision, bagVersion, selected, count, fullness;
        private Page mode, shelf;
        internal int SelectedEntry => selected;
        internal bool ReadyForInput { get; private set; }
        private DishRecipe guide;
        private bool lit, showing, busy, dirty, confirmClear, eating, pour, previewing, drinking;
        private float entered, revealed, lift;
        private GridInventory inventory;
        private CampfireView fire;
        private WorkerAnimation tool;
        private KitchenRules Rules => Game.State.Rules.Kitchen;
        private string pendingSupply;
        private HashSet<int> priorEntries;

        internal static CookingWindowView Create(VillageHud hud)
        {
            var rect = VillageUiElements.Rect("Cooking", hud.transform, 0, 0, 0, 0);
            Stretch(rect);
            var view = rect.gameObject.AddComponent<CookingWindowView>();
            view.ConfigureWindow("kitchen", null);
            return view;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.pivot = Vector2.one * .5f;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private TMP_Text Text(Transform parent, string name, int x, int y, int width, int height, int size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = Label(name, parent, style, x, y, width, height, size, color, alignment);
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private RectTransform Readout(string name, int x)
        {
            var image = Panel(name, controls, x, 0, 414, 102, Color.white, false);
            Bubble(image, Hud.Library);
            image.color = new Color32(21, 39, 49, 235);
            return image.rectTransform;
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            style = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            veil = Panel("Approach", Rect, 0, 0, 0, 0, Color.clear);
            Stretch(veil.rectTransform);
            surface = AddGraphic<CookingSurface>(VillageUiElements.Rect("Vessel input", Rect, 0, 0, 160, 160));
            surface.rectTransform.pivot = Vector2.one * .5f;
            surface.color = new Color(1, 1, 1, .001f);
            surface.Miss = () => Hud.ShowToast("솥 위에서 한 번에 움직이자.");
            surface.MoveTool = MoveTool;
            surface.StopTool = StopTool;

            controls = VillageUiElements.Rect("Actions", Rect, 0, 0, Width, Height);
            controls.anchorMin = controls.anchorMax = controls.pivot = new Vector2(.5f, 0);
            controls.anchoredPosition = new Vector2(0, 10);
            display = controls.gameObject.AddComponent<CanvasGroup>();
            status = Readout("Hearth", 313);
            title = Text(status, "Heat", 18, 6, 186, 25, 17, Gold);
            quantity = Text(status, "Volume", 198, 6, 198, 25, 16, Color.white, TextAlignmentOptions.MidlineRight);
            potGauge = new VesselGauge(status, 18, 34, 378, 11);
            contents = Text(status, "Contents", 18, 47, 378, 22, 15, Color.white);
            instruction = Text(status, "Hint", 18, 69, 378, 22, 14, Gold);
            companion = Readout("In hand", 526);
            heldTitle = Text(companion, "Vessel", 18, 6, 180, 25, 17, Gold);
            heldAmount = Text(companion, "Held volume", 198, 6, 198, 25, 16, Color.white, TextAlignmentOptions.MidlineRight);
            Panel("Preparation", companion, 18, 34, 62, 11, new Color32(54, 73, 80, 255), false);
            approach = Panel("Reach", companion, 18, 34, 0, 11, Gold, false);
            handGauge = new VesselGauge(companion, 85, 34, 311, 11);
            reading = Text(companion, "Measure", 18, 53, 378, 32, 16, Color.white);
            book = new RecipeBookView(game, hud, Rect, style, dish =>
            {
                guide = dish;
                book.Root.gameObject.SetActive(false);
                dirty = true;
            });
            book.Root.anchorMin = book.Root.anchorMax = book.Root.pivot = Vector2.one * .5f;
            book.Root.anchoredPosition = Vector2.zero;
            book.Root.gameObject.SetActive(false);
        }

        private void MoveTool(Vector3 point)
        {
            if (fire == null) return;
            fire.Swirl(point);
            if (tool == null)
            {
                tool = Game.Worker.GetComponent<WorkerAnimation>();
                tool?.ReachWithVessel(Game.Settings.FindItem(Rules.ladle), point,
                    new TransferMeasure(ItemCatalog.Get(Rules.ladle).CapacityMl, 0, 0, false), null, station: true);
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
            fire = null;
            page = selected = 0;
            mode = Page.Home;
            pendingSupply = null;
            guide = null;
            showing = dirty = true;
            confirmClear = previewing = drinking = ReadyForInput = false;
            lift = 0;
            entered = Time.unscaledTime;
            book.Root.gameObject.SetActive(false);
            controls.gameObject.SetActive(false);
            surface.Display(null, false);
            veil.color = Color.clear;
            Hud.FocusKitchen(this);
            Refresh();
        }

        private void Navigate(Page to)
        {
            if (Hud.MeasuringVessel || pendingSupply != null) return;
            if (to != Page.Vessel) selected = 0;
            if (mode != Page.Vessel && to != Page.Vessel) page = 0;
            mode = to;
            confirmClear = false;
            revealed = Time.unscaledTime;
            dirty = true;
        }

        internal bool Back()
        {
            if (book.Root.gameObject.activeSelf) book.Root.gameObject.SetActive(false);
            else if (mode == Page.Home) return false;
            else Navigate(mode == Page.Vessel ? shelf : Page.Home);
            return true;
        }

        private void OnDisable()
        {
            showing = ReadyForInput = false;
            StopTool();
            if (Hud != null) Hud.LeaveKitchen();
            if (Game != null && Game.CameraRig != null) Game.CameraRig.SetKitchenShot(null);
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
            Hud.FocusKitchen(this);
            Refresh();
            if (!showing || fire == null) return;
            bool reduced = TitleSettingsView.ReducedMotion;
            float elapsed = Time.unscaledTime - entered;
            // Switch to eye level under black. Uncover the horizon first,
            // then dolly in and tilt down together, without changing orbit settings.
            const float cover = .22f, reveal = .32f, tiltStart = .36f, tiltDuration = .88f;
            float opacity = elapsed < cover ? elapsed / cover : 1 - (elapsed - cover) / reveal;
            veil.color = new Color(0, 0, 0, reduced ? 0 : Mathf.Clamp01(opacity));
            if (!reduced && elapsed < cover) return;
            float progress = reduced ? 1 : Mathf.Clamp01((elapsed - tiltStart) / tiltDuration);
            if (!Hud.MeasuringVessel && previewing)
            {
                previewing = drinking = false;
                dirty = true;
                Refresh();
            }
            lift = Mathf.MoveTowards(lift, drinking && !reduced ? 1 : 0, Time.unscaledDeltaTime * 2.8f);
            Game.CameraRig.SetKitchenShot(fire, progress, Mathf.SmoothStep(0, 1, lift));
            if (progress < 1) return;
            if (!ReadyForInput)
            {
                ReadyForInput = true;
                revealed = Time.unscaledTime;
                dirty = true;
                Refresh();
            }
            var size = Hud.CanvasRect.rect.size;
            float rowWidth = Mathf.Max(selected > 0 ? 850 : 440, count * 114);
            controls.localScale = Vector3.one * Mathf.Min(1, Mathf.Min((size.x - 20) / rowWidth, size.y * .34f / Height));
            book.Root.localScale = Vector3.one * Mathf.Min(1, Mathf.Min((size.x - 24) / 518, (size.y - 24) / 388));
            bool choosing = book.Root.gameObject.activeSelf;
            controls.gameObject.SetActive(!choosing);
            surface.gameObject.SetActive(!choosing);
            if (choosing) return;
            surface.Project(Game.WorldCamera, fire, Rect);
            display.alpha = reduced ? 1 : Mathf.Clamp01((Time.unscaledTime - entered - tiltStart - tiltDuration) / .14f);
            for (int i = 0; i < count; ++i)
                bubbles[i].Reveal(reduced ? 1 : (Time.unscaledTime - revealed - .055f * i) / .16f);
        }

        public override void Refresh()
        {
            if (!showing || !IsOpen) return;
            var state = Game.State;
            int index = state.KitchenIndex(target);
            var player = Game.Worker.StandingPosition;
            if (index < 0 || Game.CurrentInterior != null || Game.IsWorldTransitioning || Game.DialogueBlocksInput ||
                !target.Within(new FirePoint(player.x, player.z), 2.5f) || Game.FireView(target) == null)
            {
                Hud.CloseWindow(Id);
                return;
            }
            var station = state.Fires[index];
            var model = Game.FireView(target);
            int version = station.kitchen?.revision ?? 0;
            if (fire != model)
            {
                fire = model;
                Game.Worker.FaceVesselTarget(fire.transform.position);
                dirty = true;
            }
            if (!ReadyForInput || Hud.MeasuringVessel) return;
            if (!dirty && revision == version && inventory == state.Inventory && bagVersion == inventory.Version &&
                (mode != Page.Vessel || fullness == state.Fullness) &&
                busy == Game.AwaitingWorldCommand && eating == Game.Worker.IsEating && lit == state.IsLit(station)) return;
            dirty = false;
            if (revision != version) confirmClear = false;
            revision = version;
            inventory = state.Inventory;
            bagVersion = inventory.Version;
            fullness = state.Fullness;
            busy = Game.AwaitingWorldCommand;
            eating = Game.Worker.IsEating;
            lit = state.IsLit(station);
            var pot = station.kitchen ?? new KitchenState();
            if (book.Cookware != pot.vessel)
            {
                book.Cookware = pot.vessel;
                if (!Rules.Supports(guide, pot.vessel)) guide = null;
                book.Root.gameObject.SetActive(false);
            }
            if (!busy && pendingSupply != null)
            {
                var supply = inventory.Entries.FirstOrDefault(e => e.ItemId == pendingSupply && !priorEntries.Contains(e.Id));
                pendingSupply = null;
                priorEntries = null;
                if (supply != null) SelectVessel(supply);
            }
            var held = inventory.Find(selected);
            if (mode == Page.Vessel && (held == null || held.IsListed || held.Spec.CapacityMl == 0)) Navigate(shelf);
            if (mode != Page.Home && (pot.Cooking || !pot.Mounted && mode != Page.Add)) Navigate(Page.Home);
            count = 0;
            string wait = busy ? "앞선 작업이 아직 끝나지 않았다." : eating ? "아직 먹는 중이다." : null;
            ShowPot(pot);
            companion.gameObject.SetActive(mode == Page.Vessel);
            status.anchoredPosition = new Vector2(mode == Page.Vessel ? 100 : 313, 0);
            surface.Display(null, false);
            switch (mode)
            {
                case Page.Home: Home(pot, wait); break;
                case Page.Vessel: Vessel(pot, held, wait); break;
                default: Pantry(pot, wait); break;
            }
            for (int i = 0; i < bubbles.Count; ++i)
            {
                var root = bubbles[i].Root;
                if (i >= count) root.gameObject.SetActive(false);
                else root.anchoredPosition = new Vector2(Width / 2f + (i - (count - 1) * .5f) * 114, -178);
            }
        }

        private void Choice(string label, string glyph, Action click, string reason = null, string item = null,
            string name = null, string note = null, string material = null, int ml = 0, int capacity = 0,
            Action<Component> begin = null, Action<Component> release = null)
        {
            if (count == bubbles.Count) bubbles.Add(new CookingBubble(Hud, controls, style));
            var sprite = item == null ? null : Game.Settings.FindItem(item)?.Icon;
            bubbles[count++].Bind(name ?? label, label, glyph, sprite, click, reason,
                note, material, ml, capacity, begin, release);
        }

        private void Close() => Hud.CloseWindow(Id);

        private void ShowPot(KitchenState pot)
        {
            title.text = (pot.Mounted ? ItemCatalog.Get(pot.vessel).Name : "조리대") + (lit ? "  ·  불이 타고 있다" : "  ·  불이 꺼졌다");
            title.color = lit ? Gold : Color.gray;
            PotLevel(pot, pot.Volume, pot.DrawId(Rules) ?? pot.recipe);
            contents.text = pot.Ready ? $"{Rules.Name(pot.output.id)}  ·  {pot.Volume / Rules.servingMl}그릇" :
                pot.Volume == 0 ? (pot.Mounted ? "솥이 비어 있다." : "걸어 둘 솥을 고르자.") :
                string.Join("   ·   ", pot.inputs.GroupBy(i => i.id).Select(g =>
                {
                    int ml = g.Sum(input => input.ml);
                    int unit = ItemCatalog.Contains(g.Key) ? ItemCatalog.Get(g.Key).IngredientMl : 0;
                    return Rules.Name(g.Key) + (unit > 0 ? $" {ml / unit}개" : $" {ml:N0} mL");
                })) + (pot.addedSaltMg > 0 ? $"   ·   소금 {pot.addedSaltMg / 1000} mL" : "");
            instruction.text = guide != null && !pot.Ready ? guide.title + "   " + guide.Percentages(Rules, pot) :
                pot.Ready ? "그릇에 담거나 용기에 덜어낼 수 있다." :
                pot.Mounted ? "재료를 골라 넣자." : "";
        }

        private void PotLevel(KitchenState pot, int ml, string material)
        {
            if (!pot.Mounted)
            {
                quantity.text = "솥 없음";
                potGauge.Hide();
                return;
            }
            quantity.text = $"{ml:N0} / {pot.Capacity:N0} mL   {VesselGauge.Percent(ml, pot.Capacity)}";
            potGauge.Show(material, ml, pot.Capacity);
        }

        private void Home(KitchenState pot, string wait)
        {
            if (!pot.Mounted)
            {
                Choice("솥 걸기", "+", () => Navigate(Page.Add), wait ?? (Game.State.CanMountPot ? null : "가방에 솥이 없다."), Rules.pot);
                Choice("닫기", "×", Close);
                return;
            }
            if (!pot.Cooking)
            {
                Choice("추가하기", "+", () => Navigate(Page.Add), wait);
                Choice("덜어내기", "−", () => Navigate(Page.Remove), wait, Rules.ladle);
                if (Rules.recipes.Any(r => Game.State.KnowsRecipe(r) && Rules.Supports(r, pot.vessel)))
                    Choice("조리법 선택", "book", () =>
                    {
                        book.Refresh();
                        book.Root.gameObject.SetActive(true);
                    }, wait);
                if (pot.Ready)
                {
                    int empty = pot.bowls + inventory.Entries.Count(e => !e.IsListed && e.ItemId == Rules.bowl && e.Condition.contents.Empty);
                    bool limited = empty * Rules.servingMl < pot.Volume;
                    Choice(limited ? $"{empty}그릇 담기" : "모두 담기", "↓",
                        () => Send(CookingAction.PortionAll, limited ? empty : 0),
                        wait ?? (empty == 0 ? "요리를 담을 빈 그릇이 없다." : null), Rules.bowl);
                }
                else if (pot.Volume > 0) StartChoice(pot, wait);
            }
            else Discard(wait);
            Choice("닫기", "×", Close);

            var dish = Rules.Dish(pot.Ready ? pot.output.id : pot.recipe);
            bool simmer = pot.Ready && dish.category != CookingCategory.Cold &&
                pot.output.preparation?.Any(p => p.cooked < 100) == true;
            if (!pot.Cooking && !simmer) return;
            var motion = simmer ? dish.steps.Last().motion : dish.steps[pot.step].motion;
            bool utensil = pot.supplied && !pot.ladleTaken || inventory.AvailableCount(Rules.ladle) > 0;
            instruction.text = !lit ? "불을 먼저 피워야 한다." : !utensil ? "조리할 도구가 필요하다." :
                simmer ? "한 번 더 저어 익히거나 그릇에 담자." : motion switch
                {
                    CookingMotion.Slice => "손질하기   ·   솥 위에서 아래로 길게 긋자.",
                    CookingMotion.Flip => "뒤집기   ·   솥 위에서 위로 밀어 올리자.",
                    _ => "끓이기   ·   솥 안을 한 바퀴 젓자."
                };
            surface.Finish = path => Send(simmer ? CookingAction.CookLonger : CookingAction.Gesture, path: path);
            surface.Display(motion, utensil && lit && wait == null);
        }

        private void StartChoice(KitchenState pot, string wait)
        {
            bool snow = pot.Count(VesselContents.Snow) > 0;
            string reason = wait ?? (!lit ? "먼저 불을 피워야 한다." :
                !snow && Rules.Match(pot) == null ? "재료의 비율과 최소량을 확인하자." : null);
            Choice(snow ? "눈 녹이기" : "조리 시작", "♨", () =>
            {
                Navigate(Page.Home);
                Send(snow ? CookingAction.Melt : CookingAction.Begin);
            }, reason, pot.vessel);
        }

        private void Discard(string wait)
        {
            Choice(confirmClear ? "버리기 확인" : "내용물 버리기", "×", () =>
            {
                if (confirmClear) Send(CookingAction.Discard);
                else confirmClear = dirty = true;
            }, wait);
        }

        private void Pantry(KitchenState pot, string wait)
        {
            bool adding = mode == Page.Add;
            var choices = new List<Action>();
            // Station supplies are finite. Taking one creates a real inventory
            // entry before the vessel can be used, including in shared worlds.
            void Supply(string id, CookingAction action, int amount = 0, int stock = 1)
            {
                choices.Add(() => Choice(ItemCatalog.Get(id).Name, "+", () =>
                {
                    priorEntries = inventory.Entries.Select(e => e.Id).ToHashSet();
                    pendingSupply = id;
                    Send(action);
                }, wait ?? (inventory.CanAdd(id, 1) ? null : "가방에 넣을 자리가 없다."), id, "Supply " + id,
                    amount > 0 ? $"물 {amount:N0} mL" : $"조리대 × {stock}",
                    amount > 0 ? VesselContents.Water : null, amount, ItemCatalog.Get(id).CapacityMl));
            }
            if (pot.Mounted && pot.supplied)
            {
                if (!pot.jugTaken) Supply(ItemIds.WaterJug, CookingAction.TakeJug, pot.waterMl);
                if (!pot.ladleTaken) Supply(Rules.ladle, CookingAction.TakeLadle);
                if (pot.bowls > 0) Supply(Rules.bowl, CookingAction.TakeBowl, stock: pot.bowls);
            }
            foreach (var entry in inventory.Entries)
            {
                if (entry.IsListed) continue;
                var spec = entry.Spec;
                var held = entry.Condition.contents;
                string name = "Entry " + entry.Id;
                if (!pot.Mounted)
                {
                    if (spec.Cookware) choices.Add(() => Choice(spec.Name, "+", () =>
                    {
                        Navigate(Page.Home);
                        Send(CookingAction.Mount, entry: entry.Id);
                    }, wait, entry.ItemId, name));
                }
                else if (spec.CapacityMl > 0)
                {
                    choices.Add(() => Choice(spec.Name, "○", () => SelectVessel(entry), wait, entry.ItemId, name,
                        held.Empty ? "비어 있음" : $"{Rules.Describe(held)} {held.ml:N0} mL", held.id, held.ml, spec.CapacityMl));
                }
                else if (adding && (spec.IngredientMl > 0 || entry.ItemId == ItemIds.Salt))
                {
                    bool salt = entry.ItemId == ItemIds.Salt;
                    string reason = pot.Ready ? "완성한 요리를 먼저 담아야 한다." :
                        salt ? pot.Volume == 0 ? "먼저 재료를 넣어야 한다." : !pot.CanSeason ? "소금을 더 넣을 수 없다." : null :
                        pot.Volume + spec.IngredientMl > pot.Capacity ? "솥에 더 들어갈 자리가 없다." : null;
                    choices.Add(() => Choice(spec.Name, "+", () => Send(salt ? CookingAction.Season : CookingAction.Add, 1, entry.Id),
                        wait ?? reason, entry.ItemId, name, salt ? $"{entry.Quantity} mL" : $"× {entry.Quantity}"));
                }
            }

            int pages = Math.Max(1, (choices.Count + Slots - 1) / Slots);
            page = Math.Min(page, pages - 1);
            if (choices.Count == 0) instruction.text = adding ? "넣을 재료가 없다." : "덜어낼 용기가 없다.";
            else if (pages > 1) instruction.text = $"{(adding ? "추가하기" : "덜어내기")}   {page + 1} / {pages}";
            else if (guide == null) instruction.text = !pot.Mounted ? "가방에 있는 솥을 걸자." :
                adding ? "재료는 하나씩, 용기는 원하는 양만큼 넣자." : "덜어낼 용기를 고르자.";
            if (page > 0) Choice("이전", "‹", () => Turn(-1));
            for (int i = page * Slots; i < Math.Min(choices.Count, (page + 1) * Slots); i++) choices[i]();
            if (page + 1 < pages) Choice("다음", "›", () => Turn(1));
            if (adding && !pot.Ready && pot.Volume > 0) StartChoice(pot, wait);
            if (!adding)
            {
                if (pot.Volume == 0) Choice("솥 챙기기", "↑", () =>
                {
                    Send(CookingAction.Pack);
                    Close();
                }, wait, pot.vessel);
                else
                {
                    if (!pot.Ready) Choice("마지막 재료 빼기", "−", () => Send(CookingAction.Undo), wait);
                    Discard(wait);
                }
            }
            Choice("돌아가기", "‹", () => Navigate(Page.Home));

            void Turn(int step)
            {
                page += step;
                revealed = Time.unscaledTime;
                dirty = true;
            }
        }

        private void SelectVessel(InventoryEntry entry)
        {
            shelf = mode;
            selected = entry.Id;
            pour = mode == Page.Add && !entry.Condition.contents.Empty;
            Navigate(Page.Vessel);
        }

        private void Vessel(KitchenState pot, InventoryEntry entry, string wait)
        {
            var held = entry.Condition.contents;
            int capacity = entry.Spec.CapacityMl;
            var toPot = pot.PlanTransfer(Rules, entry, true, out var pouring, out var pourId);
            var toHand = pot.PlanTransfer(Rules, entry, false, out var drawing, out var drawId);
            if (held.Empty || pour && toPot != null && toHand == null) pour = false;
            else if (!pour && toHand != null && toPot == null) pour = true;
            bool both = toPot == null && toHand == null;
            var transfer = pour ? pouring : drawing;
            string material = pour ? pourId : drawId;
            string action = pour ? "붓기" : "떠내기";
            var command = pour ? CookingAction.Pour : pot.Ready ? CookingAction.Portion : CookingAction.Draw;
            string reason = wait ?? (pour ? toPot : toHand);
            Choice(action, pour ? "↓" : "↑", null, reason, note: "길게 누르기",
                begin: owner => Measure(owner, command, transfer, material),
                release: owner =>
                {
                    bool swap = both && Hud.IsMeasureTap(owner);
                    Hud.ReleaseMeasure(owner);
                    if (swap) pour = !pour;
                    dirty = true;
                });
            if (Game.State.CanConsume(entry))
            {
                if (Game.State.Drinkable(held))
                {
                    var drink = new TransferMeasure(capacity, held.ml, Game.State.DrinkLimit(entry), true);
                    Choice("마시기", "◇", null, wait ?? (drink.Limit > 0 ? null : "배가 부르다. 조금 소화한 뒤에 마시자."),
                        entry.ItemId, note: "길게 누르기", begin: owner => Measure(owner, CookingAction.Drink, drink, held.id),
                        release: Hud.ReleaseMeasure);
                }
                else Choice("먹기", "◇", () => Game.Worker.CommandEat(entry.Id),
                    wait ?? (Game.State.CanEatFood(entry, out var why) ? null : why), entry.ItemId);
            }
            Choice("돌아가기", "‹", () => Navigate(shelf));
            Choice("닫기", "×", Close);
            heldTitle.text = held.Mixed ? entry.Spec.Name :
                entry.Spec.Name + "  ·  " + (held.Empty ? "비어 있음" : Rules.Name(held.id));
            heldAmount.text = $"{held.ml:N0} / {capacity:N0} mL   {VesselGauge.Percent(held.ml, capacity)}";
            handGauge.Show(held.id, held.ml, capacity, pour);
            approach.rectTransform.sizeDelta = new Vector2(0, 11);
            const string swapHint = "짧게 눌러 방향 전환   ·   길게 눌러 양 조절";
            reading.text = held.Mixed ? Rules.Describe(held, true) : both ? swapHint :
                reason ?? $"{action} 버튼을 길게 눌러 양을 조절하자.";
            if (both && held.Mixed) instruction.text = swapHint;
            else if (guide == null) instruction.text = reason ?? $"{action}   ·   최대 {transfer.Limit:N0} mL";

            void Measure(Component owner, CookingAction operation, TransferMeasure measure, string id)
            {
                bool sip = operation == CookingAction.Drink;
                var cmd = new KitchenCommand { action = operation, entry = entry.Id, measured = true,
                    expected = held, point = target, revision = revision };
                Hud.BeginMeasure(owner, measure, entry.ItemId, id, amount =>
                {
                    if (!IsOpen || !target.Within(cmd.point, .01f)) return;
                    cmd.amount = amount;
                    Game.Cook(cmd);
                    dirty = true;
                }, measure.Pour ? fire.Rim : fire.Surface, station: sip ? null : fire, preview: Preview, drink: sip);

                void Preview(TransferMeasure current, double elapsed)
                {
                    previewing = true;
                    drinking = sip;
                    int amount = current.Amount(elapsed);
                    int left = current.Remaining(amount);
                    if (!sip)
                    {
                        PotLevel(pot, pot.Volume + (current.Pour ? amount : -amount), id);
                        if (pot.Volume == 0 && amount > 0) contents.text = Rules.Describe(held);
                        if (held.Empty && amount > 0) heldTitle.text = entry.Spec.Name + "  ·  " + Rules.Name(id);
                    }
                    heldAmount.text = $"{left:N0} / {capacity:N0} mL   {VesselGauge.Percent(left, capacity)}";
                    approach.rectTransform.sizeDelta = new Vector2(62 * Mathf.Clamp01((float)(elapsed / TransferMeasure.Preparation)), 11);
                    handGauge.Show(id, left, capacity, current.Pour);
                    reading.text = elapsed < TransferMeasure.Preparation ? "준비 중" :
                        $"{(sip ? "마시기" : action)}   {amount:N0} mL   ·   {(amount == current.Limit ? "한도에 닿았다." : "놓으면 멈춘다.")}";
                }
            }
        }
    }
}
