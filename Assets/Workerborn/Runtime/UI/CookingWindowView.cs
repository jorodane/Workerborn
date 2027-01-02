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
    internal sealed partial class CookingWindowView : VillageWindowView
    {
        private enum Page { Home, Add, Remove, Vessel }
        private const int Slots = 4, Width = 1040, Height = 162;
        private static readonly Color Gold = new Color32(255, 218, 136, 255);
        private readonly List<CookingBubble> bubbles = new();
        private RectTransform controls, status, companion;
        private CanvasGroup display;
        private Image veil, approach;
        private TMP_Text style, title, contents, quantity, instruction, heldTitle, heldAmount, reading;
        private VesselGauge potGauge, handGauge, actualGauge, targetGauge;
        private TMP_Text targetLabel, actualLabel;
        private readonly List<(Image icon, TMP_Text name)> ingredients = new();
        private RectTransform confirmation;
        private int lastHeld;
        private KitchenState lastPot;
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
            var image = Panel(name, controls, x, 0, 414, Height, Color.white, false);
            WorkPanel(image, Hud.Library);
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
            surface.Miss = reason => Hud.ShowToast(reason switch
            {
                StrokeResult.Outside => "솥 밖으로 벗어났다. 점선을 따라 안쪽에서 움직이자.",
                StrokeResult.Centre => "가운데를 피해 테두리를 따라 젓자.",
                StrokeResult.MoreTurn => "한 방향으로 한 바퀴를 다 채우자.",
                StrokeResult.BrokenArc => "도중에 건너뛰지 않게 천천히 한 번에 움직이자.",
                StrokeResult.Slanted => "솥 가운데에서 세로로 곧게 긋자.",
                StrokeResult.SliceDown => "윗부분에서 시작해 아래쪽 끝까지 긋자.",
                StrokeResult.FlipUp => "아랫부분에서 위쪽 끝까지 밀어 올리자.",
                _ => "누른 채 점선을 따라 움직인 뒤 놓자."
            });
            surface.MoveTool = MoveTool;
            surface.StopTool = StopTool;

            controls = VillageUiElements.Rect("Actions", Rect, 0, 0, Width, Height);
            controls.anchorMin = controls.anchorMax = controls.pivot = new Vector2(.5f, 0);
            controls.anchoredPosition = new Vector2(0, 10);
            display = controls.gameObject.AddComponent<CanvasGroup>();
            status = Readout("Hearth", 313);
            title = Text(status, "Heat", 18, 6, 206, 25, 15, Gold);
            quantity = Text(status, "Volume", 222, 6, 174, 25, 15, Color.white, TextAlignmentOptions.MidlineRight);
            potGauge = new VesselGauge(status, 18, 34, 378, 11);
            contents = Text(status, "Contents", 18, 50, 378, 27, 15, Color.white);
            actualLabel = Text(status, "Actual", 18, 86, 108, 22, 14, Color.white);
            targetLabel = Text(status, "Recipe", 18, 110, 108, 22, 14, Gold);
            actualGauge = new VesselGauge(status, 130, 90, 266, 14);
            targetGauge = new VesselGauge(status, 130, 114, 266, 14);
            instruction = Text(status, "Hint", 18, 132, 378, 22, 14, Gold);
            companion = Readout("In hand", 526);
            heldTitle = Text(companion, "Vessel", 18, 6, 180, 25, 17, Gold);
            heldAmount = Text(companion, "Held volume", 198, 6, 198, 25, 16, Color.white, TextAlignmentOptions.MidlineRight);
            Panel("Preparation", companion, 18, 34, 62, 11, new Color32(54, 73, 80, 255), false);
            approach = Panel("Reach", companion, 18, 34, 0, 11, Gold, false);
            handGauge = new VesselGauge(companion, 85, 34, 311, 11);
            reading = Text(companion, "Measure", 18, 57, 378, 78, 16, Color.white);
            book = new RecipeBookView(game, hud, Rect, style, dish =>
            {
                Send(CookingAction.SelectRecipe, recipeId: dish.id);
                book.Root.gameObject.SetActive(false);
                dirty = true;
            });
            book.Root.anchorMin = book.Root.anchorMax = book.Root.pivot = Vector2.one * .5f;
            book.Root.anchoredPosition = Vector2.zero;
            confirmation = Panel("Discard confirmation", Rect, 0, 0, 0, 0, new Color(0, 0, 0, .56f), true).rectTransform;
            Stretch(confirmation);
            var dialog = Panel("Confirm", confirmation, 0, 0, 400, 158, Color.white, true);
            WorkPanel(dialog, Hud.Library);
            var box = dialog.rectTransform;
            box.anchorMin = box.anchorMax = box.pivot = Vector2.one * .5f;
            box.anchoredPosition = Vector2.zero;
            Text(box, "Question", 16, 19, 368, 53, 20, Gold, TextAlignmentOptions.Center)
                .text = "솥의 내용물을 모두 버리시겠습니까?";
            VillageUiElements.Button(hud, box, "Cancel discard", 26, 89, 166, 42).Bind("취소", CancelDiscard);
            VillageUiElements.Button(hud, box, "Confirm discard", 208, 89, 166, 42).Bind("버리기", () =>
            {
                if (!confirmClear) return;
                CancelDiscard();
                Send(CookingAction.Discard);
            });
            CancelDiscard();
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

        internal void Show(FirePoint point, Transform cutting = null)
        {
            board = cutting;
            target = point;
            fire = null;
            page = selected = 0;
            mode = Page.Home;
            pendingSupply = null;
            guide = null;
            lastPot = null;
            CancelDiscard();
            showing = dirty = true;
            confirmClear = previewing = drinking = ReadyForInput = false;
            lift = 0;
            entered = Time.unscaledTime;
            book.Root.gameObject.SetActive(false);
            controls.gameObject.SetActive(false);
            surface.Display(null, false);
            veil.color = Color.clear;
            Hud.FocusKitchen(this);
            if (board != null)
            {
                Game.CameraRig.ChoppingBoard = board;
                StartBoard();
            }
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
            if (confirmClear) CancelDiscard();
            else if (book.Root.gameObject.activeSelf)
            {
                if (!book.Back()) book.Root.gameObject.SetActive(false);
            }
            else if (mode == Page.Home) Close();
            else Navigate(mode == Page.Vessel ? shelf : Page.Home);
            return true;
        }

        private void OnDisable()
        {
            StopBoard();
            showing = ReadyForInput = false;
            StopTool();
            if (Hud != null) Hud.LeaveKitchen();
            if (Game != null && Game.CameraRig != null) Game.CameraRig.SetKitchenShot(null);
        }

        private void Send(CookingAction action, int amount = 0, int entry = 0, CookingPoint[] path = null, string recipeId = null)
        {
            if (confirmClear || Game.AwaitingWorldCommand || Hud.MeasuringVessel || Game.Worker.IsEating) return;
            Game.Cook(new KitchenCommand { action = action, point = target, amount = amount,
                revision = revision, entry = entry, path = path, recipeId = recipeId });
            dirty = true;
        }

        private void LateUpdate()
        {
            if (!showing || !IsOpen) return;
            Hud.FocusKitchen(this);
            if (cutMenu != null && cutMenu.gameObject.activeSelf)
            {
                if (board == null || Game.State.KitchenAt(target) == null) Close();
                else UpdateBoard();
                return;
            }
            Refresh();
            DropPieces();
            if (!showing || fire == null) return;
            bool reduced = TitleSettingsView.ReducedMotion;
            float elapsed = Time.unscaledTime - entered;
            const float cover = .18f, reveal = .24f, tiltStart = .2f, tiltDuration = .5f;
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
            // Keep the top row clear of the rim. Lower the outer actions
            // into an arc, with a minimum pitch wide enough for each hit box.
            float scale = controls.localScale.x;
            float span = Mathf.Min((size.x - 24) / scale - 112, Mathf.Max(0, count - 1) * 171);
            for (int i = 0; i < count; i++)
            {
                float t = count < 2 ? 0 : 2f * i / (count - 1) - 1;
                float drop = t * t * Mathf.Min(170, .21f * size.y / scale);
                bubbles[i].Root.anchoredPosition = new Vector2(Width * .5f + span * .5f * t,
                    (size.y - 10) / scale - Height - 82 - drop);
            }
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
            if (!showing || !IsOpen || board != null) return;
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
            if (station.kitchen != null && lastPot != station.kitchen)
            {
                lastPot = station.kitchen;
                if (lastPot.Count(VesselContents.Snow) > 0 && version == revision) ShowPot(lastPot);
                else ShowHeat(lastPot, state.IsLit(station));
            }
            if (!dirty && revision == version && inventory == state.Inventory && bagVersion == inventory.Version &&
                (mode != Page.Vessel || fullness == state.Fullness) &&
                busy == Game.AwaitingWorldCommand && eating == Game.Worker.IsEating && lit == state.IsLit(station)) return;
            dirty = false;
            if (revision != version)
            {
                CancelDiscard();
                surface.Display(null, false);
            }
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
                book.Root.gameObject.SetActive(false);
            }
            guide = Rules.Dish(pot.selectedRecipe);
            if (!state.KnowsRecipe(guide) || !Rules.Supports(guide, pot.vessel)) guide = null;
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
            bool withRecipe = guide != null && !pot.Ready;
            status.sizeDelta = new Vector2(414, withRecipe ? Height : 118);
            companion.sizeDelta = status.sizeDelta;
            float top = status.sizeDelta.y - Height;
            status.anchoredPosition = new Vector2(mode == Page.Vessel ? 100 : 313, top);
            companion.anchoredPosition = new Vector2(526, top);
            instruction.rectTransform.anchoredPosition = new Vector2(18, 30 - status.sizeDelta.y);
            reading.rectTransform.sizeDelta = new Vector2(378, status.sizeDelta.y - 70);
            if (!pot.Cooking) surface.Display(null, false);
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
            }
        }

        private void Choice(string label, string glyph, Action click, string reason = null, string item = null,
            string name = null, string note = null, string material = null, int ml = 0, int capacity = 0,
            Action<Component> begin = null, Action<Component> release = null, VesselContents held = default)
        {
            if (count == bubbles.Count) bubbles.Add(new CookingBubble(Hud, controls, style));
            var sprite = glyph == "♨" ? Game.Settings.FindSkill(SkillId.Ignition)?.Icon :
                item == null ? null : Game.Settings.FindItem(item)?.Icon ?? WorkshopIcons.Get(item);
            bubbles[count++].Bind(name ?? label, label, glyph, sprite, click, reason,
                note, material, ml, capacity, begin, release, held);
        }

        private void Close()
        {
            if (!showing || Game.IsWorldTransitioning) return;
            showing = false;
            display.blocksRaycasts = false;
            Game.LeaveKitchen(() =>
            {
                display.blocksRaycasts = true;
                Hud.CloseWindow(Id);
            });
        }

        private static string Strength(int heat) => heat switch { -2 => "가열 멈춤", -1 => "약불", 1 => "강불", _ => "중불" };

        private void ShowHeat(KitchenState pot, bool burning)
        {
            if (!pot.Mounted) { title.text = "조리대"; return; }
            var dish = pot.Ready ? Rules.Dish(pot.output.id) : Rules.Match(pot,
                pot.supplied && Game.State.Supper == CampSupper.Cooking ? Game.State.Rules.Story?.supperDish : null);
            string stage = pot.HeatStatus(Rules, dish, burning);
            title.text = $"{(stage.Length > 0 ? stage : Strength(pot.heat))}  ·  {pot.Temperature:0}°C";
            title.color = burning && pot.heat > -2 ? Gold : Color.gray;
        }

        private void ShowPot(KitchenState pot)
        {
            ShowHeat(pot, lit);
            var parts = pot.Ready ? new[] { pot.output } : pot.inputs;
            PotLevel(pot, parts);
            contents.text = pot.Volume == 0 ? (pot.Mounted ? "솥이 비어 있다." : "걸어 둘 솥을 고르자.") : "";
            var rows = parts.GroupBy(v => v.id).Select(g => (g.First(), g.Sum(p => p.ml))).ToList();
            if (pot.addedSaltMg > 0) rows.Add((new VesselContents { id = ItemIds.Salt }, pot.addedSaltMg / 1000));
            float width = 378f / Mathf.Max(1, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var (part, ml) = rows[i];
                if (i == ingredients.Count)
                {
                    var icon = Panel("Ingredient", status, 0, 50, 29, 29, Color.white, false);
                    icon.preserveAspect = true;
                    ingredients.Add((icon, Text(status, "Ingredient quantity", 0, 50, 110, 29, 15, Color.white)));
                }
                var slot = ingredients[i];
                slot.icon.gameObject.SetActive(true);
                slot.name.gameObject.SetActive(true);
                slot.icon.rectTransform.anchoredPosition = new Vector2(18 + width * i, -50);
                slot.icon.sprite = Game.Settings.FindItem(part.id)?.Icon ?? WorkshopIcons.Get(part.id) ??
                    Game.Settings.FindItem(part.id == VesselContents.Water ? ItemIds.WaterJug : Rules.bowl)?.Icon;
                slot.name.rectTransform.anchoredPosition = new Vector2(50 + width * i, -50);
                slot.name.rectTransform.sizeDelta = new Vector2(Mathf.Max(10, width - 34), 29);
                slot.name.color = VesselGauge.Tint(part.id);
                int unit = ItemCatalog.Contains(part.id) ? ItemCatalog.Get(part.id).IngredientMl : 0;
                slot.name.text = Rules.Name(part) + (unit > 0 ? $" ×{(float)ml / unit:0.##}" : $" {ml:N0} mL");
            }
            for (int i = rows.Count; i < ingredients.Count; i++)
            {
                ingredients[i].icon.gameObject.SetActive(false);
                ingredients[i].name.gameObject.SetActive(false);
            }
            instruction.text = pot.Ready ? "덜어내기에서 빈 용기를 고르자." :
                !pot.Mounted ? "" : guide != null ? guide.Ingredients(Rules) : "재료를 골라 넣자.";
        }

        private void PotLevel(KitchenState pot, IEnumerable<VesselContents> parts)
        {
            actualLabel.text = targetLabel.text = "";
            targetGauge.Hide();
            actualGauge.Hide();
            if (!pot.Mounted)
            {
                quantity.text = "솥 없음";
                potGauge.Hide();
                return;
            }
            var groups = parts.GroupBy(v => v.id).Select(g => (id: g.Key, ml: g.Sum(v => v.ml))).ToArray();
            int total = groups.Sum(g => g.ml);
            quantity.text = $"{total:N0} / {pot.Capacity:N0} mL   {VesselGauge.Percent(total, pot.Capacity)}";
            potGauge.ShowParts(groups, pot.Capacity);
            if (guide == null || pot.Ready) return;
            actualLabel.text = "현재 비율";
            targetLabel.text = guide.title;
            var actual = guide.ratios.Select(r => (r.id, groups.Where(g => r.Accepts(g.id)).Sum(g => g.ml)));
            var others = groups.Where(g => !guide.ratios.Any(r => r.Accepts(g.id)));
            actualGauge.ShowParts(actual.Concat(others), total);
            targetGauge.ShowParts(guide.ratios.Select(r => (r.id, r.parts)), guide.ratios.Sum(r => r.parts));
        }

        private bool ServingSupper(KitchenState pot) => pot.supplied && Game.State.Supper == CampSupper.Cooking &&
            pot.Ready && pot.output.id == Game.State.Rules.Story?.supperDish;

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
                if (ServingSupper(pot))
                    instruction.text = Game.State.CanServeSupper ? "모이라에게 건넬 수프를 다 담았다." :
                        $"덜어내기에서 {ItemCatalog.Get(Rules.bowl).Name}을 고르자.";
                if (pot.CanStrain && Game.State.Camp.kitchen && Game.State.KitchenIndex(target)==Game.State.HearthIndex)
                    Choice("삶은 고기 건지기", "↑", () => Send(CookingAction.Strain), wait, CampProjects.Meat,
                        note: "고기는 도마에 · 육수는 솥에");
                Choice("추가하기", "+", () => Navigate(Page.Add), wait);
                Choice("덜어내기", "−", () => Navigate(Page.Remove), wait, pot.Ready ? Rules.bowl : Rules.ladle);
                if (Rules.recipes.Any(r => Game.State.KnowsRecipe(r) && Rules.Supports(r, pot.vessel)))
                    Choice("조리법 선택", "book", () =>
                    {
                        book.Open();
                    }, wait);
                if (!pot.Ready && Rules.Match(pot)?.category == CookingCategory.Cold)
                    Choice("손질하기", "◇", () => Send(CookingAction.Begin), wait, pot.vessel);
                Choice("화력 조절", "♨", () => Send(CookingAction.Heat, pot.heat == 1 ? -2 : pot.heat + 1),
                    wait ?? (lit ? null : "불이 꺼졌다. 연료를 더 넣자."), note: Strength(pot.heat));
            }
            else Discard(wait);
            Choice("닫기", "×", Close);

            if (!pot.Cooking) return;
            var motion = Rules.Dish(pot.recipe).steps[pot.step].motion;
            instruction.text = motion switch
            {
                CookingMotion.Slice => "손질하기   ·   솥 위에서 아래로 길게 긋자.",
                CookingMotion.Flip => "뒤집기   ·   솥 위에서 위로 밀어 올리자.",
                _ => "섞기   ·   솥 안을 한 바퀴 젓자."
            };
            surface.Finish = path => Send(CookingAction.Gesture, path: path);
            surface.Display(motion, wait == null);
        }

        private void CancelDiscard()
        {
            confirmClear = false;
            confirmation.gameObject.SetActive(false);
        }

        private void Discard(string wait)
        {
            Choice("내용물 버리기", "trash", () =>
            {
                confirmClear = true;
                confirmation.gameObject.SetActive(true);
                confirmation.SetAsLastSibling();
            }, wait);
        }

        private void Pantry(KitchenState pot, string wait)
        {
            bool adding = mode == Page.Add;
            var choices = new List<Action>();
            if (adding) CutChoices(pot, choices, wait);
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
                else if (adding && spec.CapacityMl > 0 && !held.Empty)
                {
                    string obstacle = pot.PlanTransfer(Rules, entry, true, out var transfer, out var material);
                    choices.Add(() => Choice(spec.Name, "↓", null, wait ?? obstacle, entry.ItemId, name,
                        $"{held.ml:N0} mL · 바로 붓기", held.id, held.ml, spec.CapacityMl, held: held,
                        begin: owner =>
                        {
                            var cmd = new KitchenCommand { action = CookingAction.Pour, point = target, entry = entry.Id,
                                revision = revision, measured = true, expected = held };
                            Hud.BeginMeasure(owner, transfer, entry.ItemId, material, amount =>
                            {
                                cmd.amount = amount;
                                Game.Cook(cmd);
                                dirty = true;
                            }, fire.Rim, station: fire, preview: (m, elapsed) =>
                            {
                                previewing = true;
                                instruction.text = $"붓기  ·  {m.Amount(elapsed):N0} mL";
                            });
                        }, release: owner =>
                        {
                            bool tap = Hud.IsMeasureTap(owner);
                            Hud.ReleaseMeasure(owner);
                            if (tap) Game.Cook(new KitchenCommand { action = CookingAction.Pour, entry = entry.Id,
                                point = target, revision = revision, amount = transfer.Limit, expected = held, measured = true });
                            dirty = true;
                        }));
                }
                else if (spec.CapacityMl > 0)
                {
                    choices.Add(() => Choice(spec.Name, "○", () => SelectVessel(entry), wait, entry.ItemId, name,
                        held.Empty ? "비어 있음" : $"{Rules.Describe(held)} {held.ml:N0} mL", held.id, held.ml, spec.CapacityMl, held: held));
                }
                else if (adding && (spec.IngredientMl > 0 || entry.ItemId == ItemIds.Salt) && !pot.Cuts.Any(c => c.id == entry.ItemId))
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
            else if (!adding && pot.Ready) instruction.text = "빈 용기를 고르고 떠내기를 길게 누르자.";
            else if (guide == null || pot.Ready) instruction.text = !pot.Mounted ? "가방에 있는 솥을 걸자." :
                adding ? "재료는 하나씩, 용기는 원하는 양만큼 넣자." : "덜어낼 용기를 고르자.";
            if (page > 0) Choice("이전", "‹", () => Turn(-1));
            for (int i = page * Slots; i < Math.Min(choices.Count, (page + 1) * Slots); i++) choices[i]();
            if (page + 1 < pages) Choice("다음", "›", () => Turn(1));
            if (!adding)
            {
                if (pot.Volume == 0) Choice("솥 챙기기", "↑", () =>
                {
                    Send(CookingAction.Pack);
                    Close();
                }, wait, pot.vessel);
                else
                {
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
            lastHeld = entry.Condition.contents.ml;
            pour = lastHeld > 0;
            Navigate(Page.Vessel);
        }

        private void Vessel(KitchenState pot, InventoryEntry entry, string wait)
        {
            var held = entry.Condition.contents;
            int capacity = entry.Spec.CapacityMl;
            var toPot = pot.PlanTransfer(Rules, entry, true, out var pouring, out var pourId);
            var toHand = pot.PlanTransfer(Rules, entry, false, out var drawing, out var drawId);
            if (lastHeld != held.ml)
            {
                lastHeld = held.ml;
                pour = !held.Empty;
            }
            // If the pot itself is full, the only valid direction is out.
            if (pour && toPot != null && toHand == null) pour = false;
            if (!pour && toHand != null && toPot == null) pour = true;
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
                entry.Spec.Name + "  ·  " + (held.Empty ? "비어 있음" : Rules.Name(held));
            heldAmount.text = $"{held.ml:N0} / {capacity:N0} mL   {VesselGauge.Percent(held.ml, capacity)}";
            handGauge.ShowParts(held.Portions().Select(v => (v.id, v.ml)), capacity);
            approach.rectTransform.sizeDelta = new Vector2(0, 11);
            const string swapHint = "짧게 눌러 방향 전환   ·   길게 눌러 양 조절";
            reading.text = held.Mixed ? Rules.Describe(held, true) : both ? swapHint :
                reason ?? $"{action} 버튼을 길게 눌러 양을 조절하자.";
            if (both && held.Mixed) instruction.text = swapHint;
            else if (ServingSupper(pot))
            {
                int filled = Game.State.SupperBowls, needed = Game.State.Rules.Story.supperServings;
                bool fullBowl = entry.ItemId == Rules.bowl && held.id == pot.output.id && held.ml >= Rules.servingMl;
                instruction.text = filled >= needed ? "모이라에게 건넬 수프를 다 담았다." :
                    fullBowl ? $"돌아가서 다음 그릇을 고르자.  ({filled}/{needed})" :
                    $"{ItemCatalog.Get(Rules.bowl).Name}에 {Rules.servingMl:N0} mL씩 담자.  ({filled}/{needed})";
            }
            else if (!pour && pot.Count(VesselContents.Snow) > 0) instruction.text = reason ?? "떠내기  ·  물이 생기면 물부터 뜬다.";
            else if (guide == null || pot.Ready) instruction.text = reason ?? $"{action}   ·   최대 {transfer.Limit:N0} mL";

            void Measure(Component owner, CookingAction operation, TransferMeasure measure, string id)
            {
                bool sip = operation == CookingAction.Drink;
                // Meltwater can grow without rebuilding the action buttons.
                if (!sip)
                {
                    var current = Game.State.KitchenAt(target);
                    if (current == null || current.revision != revision ||
                        current.PlanTransfer(Rules, entry, measure.Pour, out measure, out id) != null) return;
                    pot = current;
                }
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
                    var inHand = held;
                    if (!sip)
                    {
                        pot = Game.State.KitchenAt(target) ?? pot;
                        var liquid = pot.Ready ? pot.output : VesselContents.Mix(pot.inputs.Where(v => pot.Draws(Rules, v.id)));
                        if (amount > 0)
                        {
                            if (current.Pour) VesselTransfer.Move(ref inHand, ref liquid, pot.Capacity, amount);
                            else VesselTransfer.Move(ref liquid, ref inHand, capacity, amount);
                        }
                        PotLevel(pot, pot.inputs.Where(v => !pot.Draws(Rules, v.id)).Concat(liquid.Portions()));
                        if (pot.Volume == 0 && amount > 0) contents.text = Rules.Describe(held);
                        if (held.Empty && amount > 0) heldTitle.text = entry.Spec.Name + "  ·  " + Rules.Name(id);
                    }
                    else if (amount > 0) inHand.Take(amount);
                    heldAmount.text = $"{left:N0} / {capacity:N0} mL   {VesselGauge.Percent(left, capacity)}";
                    approach.rectTransform.sizeDelta = new Vector2(62 * Mathf.Clamp01((float)(elapsed / TransferMeasure.Preparation)), 11);
                    handGauge.ShowParts(inHand.Portions().Select(v => (v.id, v.ml)), capacity);
                    reading.text = elapsed < TransferMeasure.Preparation ? "준비 중" :
                        $"{(sip ? "마시기" : action)}   {amount:N0} mL   ·   {(amount == current.Limit ? "한도에 닿았다." : "놓으면 멈춘다.")}";
                }
            }
        }
    }
}
