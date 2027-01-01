using UnityEngine.InputSystem;
using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class VillageHud : MonoBehaviour
    {
        private VillagePrototype game;
        internal bool FemaleCut => game != null && game.PlayerActor != null && !game.PlayerActor.CurrentLook.Male;
        [SerializeField]
        private VillageUiLibrary library;
        [SerializeField]
        private PickupNames pickupNames;
        [SerializeField]
        private TargetLinkView targetLink;
        private readonly Dictionary<string, VillageWindowView> views = new Dictionary<string, VillageWindowView>();
        public VillageUiLibrary Library => library;
        public TargetLinkView TargetLink => targetLink;
        public RectTransform CanvasRect => (RectTransform)transform;
        [SerializeField] private RawImage selectionOutline;
        [SerializeField] private ItemShortcutBarView itemShortcuts;
        [SerializeField] private RectTransform shortcutControls;
        [SerializeField] private Button inventoryButton;
        [SerializeField] private Button skillsButton;
        [SerializeField] private Button shiftButton;
        [SerializeField] private NavigationButtonHint[] navigationButtonHints = Array.Empty<NavigationButtonHint>();
        [SerializeField] private GroundTrackingGuide trackingGuide;
        [SerializeField] private RectTransform chatLayer;
        [SerializeField] private PlayerStatusView characterStatus;
        internal PlayerStatusView StatusCard => characterStatus;
        [SerializeField] private ItemActivityFeedView itemActivity;
        [SerializeField] private VillageClockView clock;
        [SerializeField] private VillageMapView minimap;
        [SerializeField] private QuestProgressView questProgress;
        [SerializeField] private EraObjectiveView eraObjective;
        [SerializeField] private PartTimeScheduleView mapSchedule;
        [SerializeField] private CanvasGroup worldFade;
        [SerializeField] private CanvasGroup areaAnnouncement;
        [SerializeField] private TMP_Text areaTitle;
        [SerializeField] private TMP_Text areaDescription;
        private readonly List<VillageWindowView> windowFocus = new List<VillageWindowView>();
        private Vector2 lastCanvasSize;
        internal VillagePrototype Owner => game;
        internal QuestProgressCellView QuestCellTemplate => library.QuestCell;
        internal VillageJobSchedule Jobs { get; private set; }


        [SerializeField]
        private TMP_Text toastText;
        [SerializeField]
        private CanvasGroup toast;
        private const float ToastFadeIn = .22f;
        private const float ToastHold = 2.5f;
        private const float ToastFadeOut = .48f;
        private float toastStartedAt;
        private float toastInitialAlpha;
        private const float AreaFadeIn = .25f;
        private const float AreaHold = 2f;
        private const float AreaFadeOut = 1f;
        private MonoBehaviour announcedArea;
        private string announcedAreaName;
        private int announcedDay;
        private float areaAnnouncedAt;
        private RectTransform skillBubble;
        private SkillBalloonView skillBalloon;
        private RectTransform hoverTip;
        private readonly Queue<string> log = new Queue<string>();
        private string lastLoggedMessage;
        private readonly Dictionary<string, RectTransform> windows = new Dictionary<string, RectTransform>();
        private readonly List<FloatingText> floating = new List<FloatingText>();
        private PrefabPool<TMP_Text> floatingTexts;
        private int seenVersion = -1;
        private int seenInventoryVersion = -1;
        private int seenNotice = -1;
        private bool suppressRightContext;
        public bool IsDialogueOpen => dialogueTarget != null || dialogueInteraction?.Counter >= 0;
        public bool IsShopOpen => dialogueInteraction?.HasShop == true && views.TryGetValue("shop", out var shop) && shop.IsOpen;
        internal bool CookingOpen => views.TryGetValue("kitchen", out var kitchen) && kitchen.IsOpen;
        public bool WorldActionsLocked => stationMeasure.HasValue || handworkPanel != null || IsShopOpen || Recommending || HasQuantityPrompt || CookingOpen;
        public bool AllowsGroundItems => game != null && !stationMeasure.HasValue && handworkPanel == null && !CookingOpen && !game.DialogueBlocksInput && !game.IsWorldTransitioning && !game.AwaitingWorldCommand && !IsChatTyping;
        public bool HasQuantityPrompt => views.TryGetValue("quantity", out var quantity) && quantity.IsOpen;
        internal bool TradeQuantityOpen => views.TryGetValue("quantity", out var quantity) &&
            quantity is QuantityWindowView { IsOpen: true, IsTrade: true };
        public bool IsHoldingItem => draggedEntry != 0 || game?.State.CursorItem != null;
        internal bool JournalOpen => views.TryGetValue("journal", out var menu) && menu.IsOpen;
        public bool InventoryOpen => views.TryGetValue("journal", out var journal) &&
            journal is JournalWindowView { Selected: JournalWindowView.Tab.Inventory, IsOpen: true } &&
            views.TryGetValue("inventory", out var inventory) && inventory.IsOpen;

        private struct FloatingText
        {
            public TMP_Text Text;
            public Vector3 Position;
            public float Started;
        }

        [Serializable]
        private struct NavigationButtonHint
        {
            public Button button;
            public string label;
        }

        public void Initialize(VillagePrototype prototype, TMP_FontAsset interfaceFont)
        {
            game = prototype;
            if (GetComponent<Canvas>() == null || GetComponent<GraphicRaycaster>() == null)
            {
                Debug.LogError("Assign the complete HUD prefab with its Canvas and raycaster.", this);
                return;
            }

            if (EventSystem.current == null)
            {
                var events = new GameObject("Village input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                WorkerbornInput.Current?.BindUi(events.GetComponent<InputSystemUIInputModule>());
            }
            else
                WorkerbornInput.Current?.BindUi(EventSystem.current.GetComponent<InputSystemUIInputModule>());
            if (clock == null || library == null)
            {
                Debug.LogError("Assign the authored HUD and UI prefab library.", this);
                return;
            }

            Jobs = new VillageJobSchedule(game);
            clock.Bind(game);
            minimap?.Bind(game);
            questProgress?.Bind(game);
            if (eraObjective != null)
                eraObjective.gameObject.SetActive(false);
            mapSchedule?.Bind(game);
            itemActivity?.Bind(game);
            BuildWorldFeedback();
            BindShortcuts();
            LayoutTopDock();
            InitializeChat();
            floatingTexts = new PrefabPool<TMP_Text>(library.FloatingText, transform);
            floatingTexts.Prewarm(12);
            pickupNames?.Initialize(game, game.PrewarmGroundPickups);
            game.Worker.Message += ShowToast;
        }

        // A contextual action can own the same feedback as a learned skill.
        // Finishing an older action must not dismiss its replacement.
        private object bubbleOwner;
        private Action cancelBubble;
        private Func<float> bubbleProgress;
        private Sprite bubbleIcon;

        internal void ShowActionBubble(object owner, Sprite icon, Action cancel, Func<float> progress = null)
        {
            bubbleOwner = owner;
            bubbleIcon = icon;
            cancelBubble = cancel;
            bubbleProgress = progress;
            skillBubble.SetAsLastSibling();
        }

        internal void HideActionBubble(object owner)
        {
            if (!ReferenceEquals(owner, bubbleOwner)) return;
            bubbleOwner = null;
            bubbleIcon = null;
            cancelBubble = null;
            bubbleProgress = null;
        }

        private bool CancelSkill()
        {
            if (cancelBubble == null) return game.Worker.TryCancelActiveSkill();
            cancelBubble();
            return true;
        }

        internal bool OverSkillBubble(Vector2 pointer) => skillBubble.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(skillBubble, pointer);

        private void BuildWorldFeedback()
        {
            var balloon = Instantiate(library.SkillBalloon, transform);
            skillBubble = balloon.Rect;
            skillBalloon = balloon;
            var cancel = skillBubble.gameObject.AddComponent<Button>();
            cancel.transition = Selectable.Transition.None;
            balloon.Follow(() => PositionSkillBubble(game.Worker));
            balloon.GetComponent<Image>().raycastTarget = true;
            cancel.onClick.AddListener(() => CancelSkill());
            skillBubble.gameObject.SetActive(false);
            var tooltip = Instantiate(library.WorldTooltip, transform);
            tooltip.Bind();
            hoverTip = tooltip.Rect;
            hoverTip.gameObject.SetActive(false);
        }

        public void ShowToast(string message)
        {
            if (toast == null || toastText == null || string.IsNullOrEmpty(message))
                return;
            toastInitialAlpha = toast.gameObject.activeSelf && toastText.text == message ? toast.alpha : 0f;
            toastStartedAt = Time.unscaledTime;
            toastText.text = message;
            toast.alpha = toastInitialAlpha;
            if (CookingOpen) toast.transform.SetAsLastSibling();
            toast.gameObject.SetActive(true);
            string shortMessage = message.Length > 42 ? message.Substring(0, 41) + "…" : message;
            if (lastLoggedMessage != message)
            {
                log.Enqueue(shortMessage);
                while (log.Count > 3)
                    log.Dequeue();
                lastLoggedMessage = message;
            }
        }

        private void UpdateToast()
        {
            if (toast == null || !toast.gameObject.activeSelf)
                return;
            float elapsed = Time.unscaledTime - toastStartedAt;
            float remaining = ToastFadeIn + ToastHold + ToastFadeOut - elapsed;
            if (remaining <= 0f)
            {
                toast.gameObject.SetActive(false);
                return;
            }
            float fadeIn = Mathf.SmoothStep(toastInitialAlpha, 1f, elapsed / ToastFadeIn);
            float fadeOut = Mathf.SmoothStep(0f, 1f, remaining / ToastFadeOut);
            toast.alpha = fadeIn * fadeOut;
        }

        private readonly List<(CanvasGroup Group, float Alpha, bool Raycasts)> hiddenWalkWidgets = new();

        internal void SetWalkHudHidden(bool active)
        {
            if (active)
            {
                if (hiddenWalkWidgets.Count != 0) return;
                // The party still navigates during the story walk.
                foreach (Component widget in new Component[] { characterStatus, clock,
                    eraObjective, mapSchedule, shortcutControls, itemShortcuts, shiftShortcuts })
                {
                    if (widget == null)
                        continue;
                    if (!widget.TryGetComponent<CanvasGroup>(out var group))
                        group = widget.gameObject.AddComponent<CanvasGroup>();
                    hiddenWalkWidgets.Add((group, group.alpha, group.blocksRaycasts));
                    group.alpha = 0f;
                    group.blocksRaycasts = false;
                }
                return;
            }
            foreach (var original in hiddenWalkWidgets)
                if (original.Group != null)
                {
                    original.Group.alpha = original.Alpha;
                    original.Group.blocksRaycasts = original.Raycasts;
                }
            hiddenWalkWidgets.Clear();
        }

        private void UpdateAreaAnnouncement()
        {
            if (areaAnnouncement == null)
                return;
            float now = Time.unscaledTime;
            if (!game.IsWorldTransitioning && game.PresentedWalk?.HideHud != true)
            {
                var area = game.CurrentArea;
                bool newArea = area.Source != announcedArea || area.Name != announcedAreaName;
                bool newDay = !game.InRebirthZone && announcedDay != game.State.Day;
                if (newArea || newDay)
                {
                    announcedArea = area.Source;
                    announcedAreaName = area.Name;
                    if (newDay)
                        announcedDay = game.State.Day;
                    areaAnnouncedAt = now;
                    string date = newDay ? game.State.Date.Title : "";
                    areaTitle.text = newArea ? area.Name : date;
                    areaDescription.text = newArea ? (newDay ? date : area.Description) : "";
                    areaAnnouncement.gameObject.SetActive(true);
                }
            }
            if (!areaAnnouncement.gameObject.activeSelf)
                return;
            float elapsed = now - areaAnnouncedAt;
            float remaining = AreaFadeIn + AreaHold + AreaFadeOut - elapsed;
            areaAnnouncement.alpha = Mathf.SmoothStep(0f, 1f, elapsed / AreaFadeIn) *
                Mathf.SmoothStep(0f, 1f, remaining / AreaFadeOut);
            if (remaining <= 0f)
                areaAnnouncement.gameObject.SetActive(false);
        }

        public void ShowFloatingText(Vector3 position, string content, Color color)
        {
            var text = floatingTexts.Rent();
            text.text = content;
            text.color = color;
            PlaceWorld(text.rectTransform, position);
            floating.Add(new FloatingText { Text = text, Position = position, Started = Time.unscaledTime });
        }

        internal void ClearFloatingText()
        {
            foreach (var entry in floating)
                floatingTexts.Return(entry.Text);
            floating.Clear();
        }

        private void Update()
        {
            if (game != null && dialogueInteraction != null) CheckNeighbourDistance();
            if (handworkPanel != null)
            {
                UpdateHandwork();
                return;
            }
            if (UpdateMeasure()) return;
            if (AppearanceUiConcealed || CharacterCreationFlow.BlocksGameplay || WorkerbornInput.Current == null || game == null ||
                game.State.HasDepartedForIncarnation || game.IsWorldTransitioning)
                return;
            if (JournalConfirmation is { Visible: true } popup)
            {
                if (WorkerbornInput.Pressed("Gameplay/Cancel") || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
                    popup.Close();
                return;
            }
            if (CookingOpen)
            {
                if (WorkerbornInput.Pressed("Gameplay/Cancel"))
                {
                    var kitchen = (CookingWindowView)views["kitchen"];
                    if (!kitchen.Back()) CloseWindow(kitchen.Id);
                }
                return;
            }
            TryCustomerGreeting();
            bool hasPointer = WorkerbornInput.TryGetPointerPosition(out var cursor);
            if (hasPointer && !game.AwaitingWorldCommand &&
                (WorkerbornInput.Pressed("Gameplay/Interact") || WorkerbornInput.Pressed("Camera/OrbitRight")))
            {
                var hit = game.Targeting?.UiAt(cursor);
                if (hit == null || hit.GetComponentInParent<WorldContextView>() == null)
                    CloseWorldContext();
                if (hit != null)
                    FocusWindow(hit.GetComponentInParent<VillageWindowView>());
            }
            if (HandleDialoguePageInput() || HandleChatInput() || game.AwaitingWorldCommand || MenuTabInput() || MenuPadInput())
                return;
            if (WorkerbornInput.Pressed("Gameplay/Cancel"))
            {
                if (!CloseFocusedWindow() && !game.CancelPlacement() && !CancelSkill() && !game.WorldToolInput)
                    OpenWindow("system")?.Refresh();
                return;
            }

            if (game.DialogueBlocksInput || game.WorldToolInput)
                return;
            if (IsTextInputFocused || IsChatTyping) return;
            if (WorkerbornInput.Pressed("Gameplay/System"))
                ToggleWindow("system");
            if (WorkerbornInput.Pressed("Gameplay/Journal"))
                ToggleWindow("journal");
            if (WorkerbornInput.Pressed("Gameplay/Inventory"))
                ToggleWindow("inventory");
            if (WorkerbornInput.Pressed("Gameplay/Quests"))
                ToggleWindow("quests");
            if (WorkerbornInput.Pressed("Gameplay/Skills"))
                ToggleWindow("skills");
            if (WorkerbornInput.Pressed("Gameplay/Character"))
                ToggleWindow("character");
            if (WorkerbornInput.Pressed("Gameplay/Map"))
                ToggleWindow("map");
            if (WorkerbornInput.Pressed("Gameplay/Emotes") && CanUseEmoteMenu)
                ToggleEmoteMenu(hasPointer ? cursor : new Vector2(Screen.width, Screen.height) * .5f);
            ReadItemShortcuts();
            if (hasPointer)
            {
                if (IsHoldingItem)
                    MoveItemDrag(cursor);
                if (WorkerbornInput.Pressed("Camera/OrbitRight"))
                {
                    suppressRightContext = IsHoldingItem && !CanShowHeldItemContext(cursor);
                    if (suppressRightContext && !HasQuantityPrompt)
                        CancelItemDrag();
                }
            }
        }

        private void LateUpdate()
        {
            if (game == null || game.Worker == null || AppearanceUiConcealed)
                return;
            if (handworkPanel != null)
            {
                FocusKitchen(handworkPanel);
                return;
            }
            if (refreshAfterMeasure && !Measuring)
            {
                refreshAfterMeasure = false;
                if (InventoryOpen) RefreshInventoryItems();
            }
            RefreshHeldStack();
            if (!game.IsWorldTransitioning && !game.AwaitingWorldCommand)
                ReleaseDraggedItem();
            var state = game.State;
            if (lastCanvasSize != CanvasRect.rect.size)
            {
                lastCanvasSize = CanvasRect.rect.size;
                LayoutChat();
                LayoutTopDock();
                foreach (var view in views.Values)
                    if (view.IsFloating && view.IsOpen)
                        WindowDragHandle.KeepOnScreen(view.Rect);
            }
            else if (dockHasSchedule != ShowSchedule) LayoutTopDock();
            if (pickupNames == null) PositionOverheads();
            characterStatus?.Refresh(game.LegendPlayerName, state, library);
            if (state.NoticeSerial != seenNotice)
            {
                if (state.NoticeSerial > 0)
                    ShowToast(state.LastNotice);
                seenNotice = state.NoticeSerial;
            }
            Jobs.Update();
            UpdateTracking();
            UpdateToast();
            UpdateAreaAnnouncement();
            DisplayStatusEffects(game.State);
            itemActivity?.UpdateCards(state);

            UpdateShortcutRows();
            UpdateTopShortcutPosition();

            if (state.Version != seenVersion || state.Inventory.Version != seenInventoryVersion)
            {
                seenVersion = state.Version;
                seenInventoryVersion = state.Inventory.Version;
                RefreshWindows();
            }

            UpdateWorldFeedback();
            UpdateTutorial();
            UpdateControls();
        }

        internal void SetCommandPending(bool pending)
        {
            if (!TryGetComponent<CanvasGroup>(out var controls))
            {
                if (!pending)
                    return;
                controls = gameObject.AddComponent<CanvasGroup>();
            }
            controls.interactable = !pending;
        }

        internal void SetWorldFade(float opacity, bool active)
        {
            if (worldFade == null)
                return;
            if (active && !worldFade.gameObject.activeSelf) worldFade.transform.SetAsLastSibling();
            worldFade.alpha = opacity;
            if (worldFade.gameObject.activeSelf != active)
            {
                if (active)
                    releaseHeldOnMouseUp = false;
                worldFade.gameObject.SetActive(active);
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
                return;
            CancelMeasure();
            CancelSkillShortcutDrag();
            if (draggedEntry != 0)
                CancelItemDrag();
        }

        private void UpdateWorldFeedback()
        {
            var worker = game.Worker;
            var active = worker.ActiveCrop;
            SkillId? skill = worker.TimberSkill ?? worker.DisplayedWorkSkill;
            bool contextual = bubbleOwner != null;
            skillBubble.gameObject.SetActive(contextual || skill.HasValue);
            if (contextual || skill.HasValue)
            {
                skillBalloon.SetCancelable(contextual ? cancelBubble != null : worker.CanCancelWork);
                skillBalloon.SetIcon(contextual ? bubbleIcon : game.Settings.FindSkill(skill.Value)?.Icon ?? active?.Definition.SkillIcon);
                if (contextual || worker.TimberSkill.HasValue)
                    skillBalloon.SetProgress(Mathf.Clamp01(bubbleProgress?.Invoke() ?? 1f));
                else if (worker.DisplayedWorkSteps is { } steps)
                    skillBalloon.SetWorkSteps(steps.Confirmed, steps.Next, worker.WorkSequence);
                else
                    skillBalloon.SetProgress(worker.DisplayedWorkProgress);
            }

            var target = game.Targeting != null ? game.Targeting.CurrentTarget : null;
            var throwAim = game.Targeting != null && worker.AimingTimberThrow && !game.ControlsBlocked
                ? game.Targeting.ThrowAim : TimberThrowAim.None;
            string verb = throwAim switch
            {
                TimberThrowAim.Ready => "던지기",
                TimberThrowAim.OutOfRange => "범위 초과",
                TimberThrowAim.NoGround => "바닥을 고르자",
                _ => target != null && target.CanInteract && worker.CanRequestInteraction(target) ? target.InteractionVerbFor(worker) : null
            };
            var hoveredUi = game.Targeting != null ? game.Targeting.HoveredUi : null;
            var questTrackingButton = hoveredUi != null ? hoveredUi.GetComponentInParent<QuestTrackingButton>() : null;
            var hoveredNameplate = hoveredUi != null ? hoveredUi.GetComponentInParent<WorldNameplateView>() : null;
            string questList = null;
            if (hoveredNameplate != null && hoveredNameplate.IsQuestLabel(hoveredUi) &&
                QuestLabelFor(hoveredNameplate.Subject) is { } questCue)
                questList = hoveredNameplate.IsJobLabel(hoveredUi) ? $"아르바이트: {questCue.JobTitle}" : questCue.Details;
            var hover = hoveredUi != null ? hoveredUi.GetComponentInParent<UiHoverHint>() : null;
            bool disabledHint = hover != null && !string.IsNullOrEmpty(hover.Text) &&
                hover.TryGetComponent<Button>(out var button) && !button.IsInteractable();
            if (WorkerbornInput.TryGetPointerPosition(out var pointer) &&
                (questList ?? hover?.Caption ?? questTrackingButton?.Hint ?? ConversationSharingHint(pointer)) is { } hint)
                verb = hint;
            bool overWork = !contextual && skill.HasValue && hoveredUi != null &&
                hoveredUi.GetComponentInParent<SkillBalloonView>() == skillBalloon;
            if (overWork)
            {
                string name = game.State.Rules.Skill(skill.Value).Name;
                float completed = worker.DisplayedWorkSteps?.Confirmed ?? worker.DisplayedWorkProgress;
                string progress = worker.TimberSkill.HasValue ? "" : $"  {Mathf.FloorToInt(Mathf.Clamp01(completed) * 100)}%";
                string action = worker.IsLuckyHarvesting ? "연속 수확 중" : !worker.CanCancelWork ? "" :
                    worker.CarriedLogs > 0 ? "클릭해서 내려놓기" : "클릭해서 취소";
                verb = name + progress + (action.Length == 0 ? "" : "   ·   " + action);
            }
            if (IsHoldingItem && !disabledHint)
                verb = Measuring ? null : HeldTransferHint(target);
            if (CookingOpen && !disabledHint) verb = null;
            bool show = !string.IsNullOrEmpty(verb) && skillShortcutGhost == null;
            hoverTip.gameObject.SetActive(show);
            if (show)
            {
                var tooltip = hoverTip.GetComponent<WorldTooltipView>();
                if (hoverTip.GetSiblingIndex() != CanvasRect.childCount - 1)
                    hoverTip.SetAsLastSibling();
                tooltip.ShowText(verb, hover, CanvasRect.rect.width);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, WorkerbornInput.Point, null, out var cursor);
                var offset = tooltip.CursorOffset;
                Vector2 at = cursor + offset;
                Rect bounds = CanvasRect.rect;
                if (at.x + hoverTip.rect.width > bounds.xMax)
                    at.x = cursor.x - offset.x - hoverTip.rect.width;
                if (at.y - hoverTip.rect.height < bounds.yMin)
                    at.y = cursor.y - offset.y + hoverTip.rect.height;
                at.x = Mathf.Clamp(at.x, bounds.xMin + 4, bounds.xMax - hoverTip.rect.width - 4);
                at.y = Mathf.Clamp(at.y, bounds.yMin + hoverTip.rect.height + 4, bounds.yMax - 4);
                hoverTip.anchoredPosition = at - CanvasRect.rect.min;
            }

            for (int i = floating.Count - 1; i >= 0; i--)
            {
                var entry = floating[i];
                float age = Time.unscaledTime - entry.Started;
                if (age >= 1.5f)
                {
                    floatingTexts.Return(entry.Text);
                    floating.RemoveAt(i);
                    continue;
                }

                Color color = entry.Text.color;
                color.a = 1f - age / 1.5f;
                entry.Text.color = color;
                PlaceWorld(entry.Text.rectTransform, entry.Position + Vector3.up * age * 0.6f);
            }
        }

        private readonly HashSet<SpeechBubbleView> activeSpeech = new();
        private readonly List<SpeechBubbleLayout.Area> speechBounds = new();

        internal void TrackSpeech(SpeechBubbleView view, bool visible)
        {
            if (visible) activeSpeech.Add(view);
            else activeSpeech.Remove(view);
        }

        // PickupNames runs after snow loading and the paired carry IK. Sample
        // the head once the pose is final, just before sorting the name layer.
        internal void PositionOverheads()
        {
            if (game?.Worker == null || AppearanceUiConcealed || handworkPanel != null) return;
            UpdatePlayerOverhead();
            UpdateWalkOverhead();
            UpdateNeedRemark();
            UpdateConversationThoughts();
        }

        private void PositionSkillBubble(HarvestWorker worker)
        {
            // A fixed height in metres separates the bubble from the head at
            // close zoom. Project the animated head, then leave room for the name.
            if (!PickupNames.TryProject(game, CanvasRect, worker.StandingPosition, worker.ConversationNamePosition,
                out var anchor, out _))
            {
                skillBubble.gameObject.SetActive(false);
                return;
            }
            if (worker.Passenger is { } rider && PickupNames.TryProject(game, CanvasRect, worker.StandingPosition,
                    rider.ConversationNamePosition, out var other, out _))
                anchor.y = Mathf.Max(anchor.y, other.y);
            var canvas = CanvasRect.rect;
            var size = skillBubble.rect.size;
            speechBounds.Clear();
            // The local name has a bottom pivot. Use its rendered bounds in
            // canvas units, including the hover bar, at every camera distance.
            if (localOverhead?.Nameplate is { isActiveAndEnabled: true } label)
            {
                var plate = BoundsOnCanvas(label.Rect, label.HealthHeight);
                speechBounds.Add(new SpeechBubbleLayout.Area(plate.xMin, plate.xMax, plate.yMin, plate.yMax));
                anchor.y = Mathf.Max(anchor.y, plate.yMax);
            }
            foreach (var bubble in activeSpeech)
            {
                // Only the local speaker owns space at this anchor. Keep passing
                // speech behind the cancel button, including its raycast targets.
                if (bubble.LineActor != worker)
                {
                    KeepSkillAbove(bubble.transform);
                    continue;
                }
                var bounds = BoundsOnCanvas(bubble.Rect, bubble.SpaceAbove, bubble.SpaceBelow);
                speechBounds.Add(new SpeechBubbleLayout.Area(bounds.xMin, bounds.xMax, bounds.yMin, bounds.yMax));
            }
            if (conversationPreview != null && conversationPreview.isActiveAndEnabled)
                KeepSkillAbove(conversationPreview.transform);
            var screen = new SpeechBubbleLayout.Area(canvas.xMin + 4f, canvas.xMax - 4f, canvas.yMin + 4f, canvas.yMax - 4f);
            var spot = SpeechBubbleLayout.PlaceSkill(anchor.x, anchor.y + 8f, size.x, size.y, screen, speechBounds);
            skillBubble.anchoredPosition = new Vector2(spot.X, spot.Y) - canvas.min;
        }

        private void KeepSkillAbove(Transform view)
        {
            while (view != null && view.parent != transform) view = view.parent;
            if (view != null && view.GetSiblingIndex() > skillBubble.GetSiblingIndex())
                skillBubble.SetSiblingIndex(view.GetSiblingIndex());
        }

        private void PlaceWorld(RectTransform rect, Vector3 position)
        {
            Vector3 screen = game.WorldCamera.WorldToScreenPoint(position);
            bool visible = screen.z > 0f && screen.z <= game.WorldCamera.farClipPlane &&
                screen.x > -30f && screen.x < Screen.width + 30f && screen.y > 0f && screen.y < Screen.height;
            rect.gameObject.SetActive(visible);
            if (!visible)
                return;
            var root = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
            rect.anchoredPosition = local - root.rect.min;
        }

        internal void RegisterInventory(InventoryWindowView inventory)
        {
            views["inventory"] = inventory;
            windows["inventory"] = inventory.Rect;
        }

        internal void LeaveInventory()
        {
            // A picked-up stack can be used in the world once the journal is out of the way.
            if (releaseHeldOnMouseUp) CancelItemDrag();
            CloseItemContext();
            HideItemTooltip();
        }

        internal void OpenBoard(FirePoint point, Transform board)
        {
            if (!WorldActionsLocked && !IsHoldingItem)
                (OpenWindow("kitchen") as CookingWindowView)?.Show(point, board);
        }

        internal void OpenKitchen(FirePoint point)
        {
            if (!WorldActionsLocked && !IsHoldingItem && game.State.Rules.Kitchen != null)
                (OpenWindow("kitchen") as CookingWindowView)?.Show(point);
        }

        public VillageWindowView OpenWindow(string id)
        {
            if (id == "shop" && dialogueInteraction?.HasShop != true && !Recommending) return null;
            if (id == "era" && !game.IsOnline || id == "server-admin" && !game.CanManageServer) return null;
            string requested = id;
            bool resumeJournal = id == "journal";
            bool journal = JournalWindowView.TryTab(id, out var tab);
            if (journal)
                id = "journal";
            if (!CanShowInCurrentLife(id))
                return null;
            bool opening;
            if (!views.TryGetValue(id, out var view))
            {
                var prefab = library != null ? library.Find(id) : null;
                if (prefab == null && !journal && id != "kitchen")
                {
                    Debug.LogError("Assign the UI prefab for " + id, this);
                    return null;
                }

                view = journal ? JournalWindowView.Create(this) :
                    id == "kitchen" ? CookingWindowView.Create(this) : Instantiate(prefab, transform);
                views.Add(id, view);
                windows.Add(id, view.Rect);
                view.Bind(game, this);
                opening = true;
            }
            else
                opening = !view.IsOpen;

            view.gameObject.SetActive(true);
            if (view is JournalWindowView menu)
                menu.Select(resumeJournal ? menu.LastPage : tab, requested);
            if (view.IsFloating)
                WindowDragHandle.KeepOnScreen(view.Rect);
            if (opening)
                view.PlayOpening();
            FocusWindow(view);
            if (id == "tooltip")
                view.transform.SetAsLastSibling();
            return journal && tab == JournalWindowView.Tab.Inventory ? ((JournalWindowView)view).Inventory : view;
        }

        private bool CanShowInCurrentLife(string id) => game == null || !game.State.AwaitingIncarnation ||
            id is "journal" or "system" or "settings" or "character" or "inventory" or "skills" or "quests" or "questdetail" or
                "map" or "conversation" or "worldcontext";

        internal void SetIncarnationPresentation()
        {
            foreach (var view in views.Values)
                if (!CanShowInCurrentLife(view.Id))
                    HideWindow(view.Id, animate: false);
            UpdateItemShortcutPresentation();
        }

        private void FocusWindow(VillageWindowView view)
        {
            if (view != null && view.GetComponentInParent<JournalWindowView>() is { } parent)
                view = parent;
            if (view == null || view.Id == "tooltip" || !view.IsOpen)
                return;
            windowFocus.Remove(view);
            windowFocus.Add(view);
            view.transform.SetAsLastSibling();
            if (view.Id == "journal" && IsShopOpen)
            {
                var trade = views["shop"];
                windowFocus.Remove(trade);
                windowFocus.Add(trade);
                trade.transform.SetAsLastSibling();
            }
            if ((view.Id is "journal" or "shop" or "conversation") && TradeQuantityOpen)
                views["quantity"].transform.SetAsLastSibling();
            if (dragGhost != null)
                dragGhost.SetAsLastSibling();
        }

        private MenuConfirmation JournalConfirmation => views.TryGetValue("journal", out var menu)
            ? (menu as JournalWindowView)?.Confirmation : null;

        private bool CloseFocusedWindow()
        {
            if (JournalConfirmation is { Visible: true } popup)
            {
                popup.Close();
                return true;
            }
            if (views.TryGetValue("worldcontext", out var menu) && menu.IsOpen)
            {
                CloseWorldContext();
                return true;
            }
            if (skillShortcutGhost != null)
            {
                CancelSkillShortcutDrag();
                return true;
            }
            if (IsHoldingItem && !HasQuantityPrompt)
            {
                CancelItemDrag();
                return true;
            }
            for (int index = windowFocus.Count - 1; index >= 0; index--)
            {
                var view = windowFocus[index];
                if (view == null || !view.IsOpen)
                {
                    windowFocus.RemoveAt(index);
                    continue;
                }
                if (view is JournalWindowView journal && journal.BackFromSystemPage()) return true;
                if (view.Id is "conversation" or "shop")
                {
                    // Escape can still reach the system menu when dialogue cannot close.
                    if (DialogueExitBlocked)
                        continue;
                    if (!IsDialogueOpen)
                        HideWindow(view.Id);
                    else if (Recommending || view is ConversationWindowView { CanLeave: true })
                        TryLeaveDialogue();
                    else if (!AwaitingDialogueReply)
                        CloseDialogue(animate: true);
                }
                else
                    CloseWindow(view.Id);
                return true;
            }
            return false;
        }

        public void CloseWindow(string id)
        {
            if (id is "server-admin" or "era")
            {
                if (views.TryGetValue("journal", out var current) && current is JournalWindowView journal &&
                    journal.SystemPage == id) journal.BackFromSystemPage();
                return;
            }
            if (JournalWindowView.TryTab(id, out _))
                id = "journal";
            if (id == "conversation" || (id == "shop" && IsDialogueOpen))
            {
                TryLeaveDialogue();
                return;
            }
            if (id == "journal" && InventoryOpen && IsShopOpen)
                CloseDialogue(animate: true);
            HideWindow(id);
        }

        private void HideWindow(string id, bool animate = true)
        {
            if (!views.TryGetValue(id, out var view) || !view.gameObject.activeSelf || (animate && view.IsClosing))
                return;
            view.Hide(animate);
            windowFocus.Remove(view);
            HideItemTooltip();
            if (id == "quantity")
                SetTradeSlotInput(true);
            if (view is JournalWindowView { Selected: JournalWindowView.Tab.Inventory })
                LeaveInventory();
        }

        public void ToggleWindow(string id)
        {
            if (JournalWindowView.TryTab(id, out var tab))
            {
                if (views.TryGetValue("journal", out var existing) && existing is JournalWindowView menu && menu.IsOpen &&
                    menu.Selected == (id == "journal" ? menu.LastPage : tab) && (id is not ("server-admin" or "era") || menu.SystemPage == id))
                    CloseWindow(id);
                else
                    OpenWindow(id)?.Refresh();
                return;
            }
            if (views.TryGetValue(id, out var view) && view.IsOpen)
                CloseWindow(id);
            else
                OpenWindow(id)?.Refresh();
        }

        internal void SetSelectionOutline(RenderTexture texture)
        {
            if (selectionOutline == null)
                return;
            selectionOutline.texture = texture;
            selectionOutline.uvRect = SystemInfo.graphicsUVStartsAtTop ? new Rect(0, 1, 1, -1) : new Rect(0, 0, 1, 1);
            selectionOutline.gameObject.SetActive(texture != null);
        }

        public void OpenQuestDetail(bool expansion) => OpenQuestDetail(expansion ? VillageQuestPage.Expansion : VillageQuestPage.FirstWork);

        internal bool CanUseEmoteMenu => !WorldActionsLocked && !IsHoldingItem && !IsChatTyping && !IsTextInputFocused &&
            !game.AwaitingWorldCommand && game.Worker.CanEmote;

        private void ToggleEmoteMenu(Vector2 screen)
        {
            if (views.TryGetValue("worldcontext", out var current) && current is WorldContextView { IsEmoteMenu: true })
            {
                CloseWorldContext();
                return;
            }

            Vector3? point = game.Targeting?.CurrentTarget?.TargetCenter;
            if (!point.HasValue && game.Targeting != null && game.Targeting.TryDropPoint(screen, out var ground))
                point = ground + Vector3.up * .75f;

            HideItemTooltip();
            if (OpenWindow("worldcontext") is not WorldContextView view)
                return;
            var actor = game.Worker;
            view.ShowEmotes(new[]
            {
                new WorldContextAction("손 흔들기", () => actor.CommandEmote(ConversationGesture.Wave)),
                new WorldContextAction("끄덕이기", () => actor.CommandEmote(ConversationGesture.Nod)),
                new WorldContextAction("손짓하기", () => actor.CommandEmote(ConversationGesture.Talk)),
                new WorldContextAction("가리키기", () => actor.CommandEmote(ConversationGesture.Point, point: point))
            });
            PlaceContextMenu(view, screen);
        }

        public void OpenWorldContext(WorldInteractable subject, Vector2 screen)
        {
            if (subject == null || !subject.CanInteract || !game.Worker.CanRequestInteraction(subject) || IsHoldingItem ||
                !WorkerbornInput.IsInView(game.WorldCamera, screen))
                return;
            HideItemTooltip();
            CloseItemContext();
            var view = OpenWindow("worldcontext") as WorldContextView;
            if (view == null)
                return;
            if (!view.Show(subject, game.WorldCamera.ScreenPointToRay(screen)))
            {
                CloseWorldContext();
                return;
            }
            PlaceContextMenu(view, screen);
        }

        private bool ShowActionMenu(string title, IReadOnlyList<WorldContextAction> actions, Vector2 screen,
            Func<bool> valid, bool inventory = false)
        {
            if (actions.Count == 0) return false;
            HideItemTooltip();
            if (OpenWindow("worldcontext") is not WorldContextView view || !view.Show(title, actions, valid, inventory))
                return false;
            PlaceContextMenu(view, screen);
            return true;
        }

        private void PlaceContextMenu(WorldContextView view, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var point);
            var bounds = CanvasRect.rect;
            point.x = Mathf.Clamp(point.x, bounds.xMin, bounds.xMax - view.Rect.rect.width);
            point.y = Mathf.Clamp(point.y, bounds.yMin + view.Rect.rect.height, bounds.yMax);
            view.Rect.anchoredPosition = point;
            view.transform.SetAsLastSibling();
        }

        public void CloseWorldContext()
        {
            if (views.TryGetValue("worldcontext", out var view))
                CloseWindow(view.Id);
        }

        internal WorldInteractable ContextGazeTarget => views.TryGetValue("worldcontext", out var view) &&
            view is WorldContextView { IsOpen: true } context ? context.Target : null;

        public void OpenQuestDetail(VillageQuestPage page)
        {
            var view = OpenWindow("questdetail") as QuestDetailWindowView;
            view?.Select(page);
        }

        internal void OpenPlot(VillagePlot plot)
        {
            HideItemTooltip();
            (OpenWindow("plot") as PlotWindowView)?.Show(plot);
        }

        internal void OpenShop(VillageInteractable npc)
        {
            if (npc == null || dialogueTarget != npc || dialogueInteraction?.IsActive != true ||
                !views.TryGetValue("conversation", out var dialogue) || !dialogue.IsOpen) return;
            if (dialogueInteraction.Counter >= 0)
            {
                if (dialogueInteraction.OpenShop()) ShowTradeWindows();
                else { CloseDialogue(); ShowToast("주변에 점원이 없다."); }
                return;
            }
            if (dialogueInteraction.OpenShop()) ShowTradeWindows();
        }

        internal int ShopPrice(string id) => Recommending ? game.State.CounterPrice(recommendationCounter, id) :
            dialogueInteraction?.Counter >= 0 ?
            game.State.CounterPrice(dialogueInteraction.Counter, id) : ItemCatalog.Get(id).Price;

        private void ShowTradeWindows()
        {
            CloseQuantity();
            CancelItemDrag();
            if (!InventoryOpen)
                OpenWindow("inventory")?.Refresh();
            if (OpenWindow("shop") is not ShopWindowView shop)
                return;
            HideWindow("conversation", animate: false);
            shop.Open(dialogueInteraction);
        }

        internal void ClickShopItem(string id, Vector2 screen, int listingId = 0)
        {
            if (!IsShopOpen || HasQuantityPrompt)
                return;
            if (IsHoldingItem)
                SellHeldItem(screen);
            else if (WorkerbornInput.Held("Gameplay/Target"))
                TryBuyShopItem(id, 1, placeOnCursor: false, listingId: listingId);
            else
                OpenQuantity(id, QuantityAction.Buy, listingId, screen: screen);
        }

        internal bool TryBuyShopItem(string id, int quantity, bool placeOnCursor, int listingId = 0) =>
            IsShopOpen && dialogueInteraction.TryBuy(id, quantity, placeOnCursor, listingId);

        internal int MaximumShopBuy(string id, int listingId) =>
            IsShopOpen ? dialogueInteraction.MaximumBuy(id, listingId, placeOnCursor: true) : 0;
        internal InventoryEntry ShopEntry(string id, int listingId) =>
            IsShopOpen ? dialogueInteraction.StockEntry(id, listingId) : null;
        internal int MaximumShopSell(int entryId) => IsShopOpen ? dialogueInteraction.MaximumSell(entryId) : 0;

        internal bool TrySellShopItem(int entryId, int quantity) =>
            IsShopOpen && dialogueInteraction.TrySell(entryId, quantity);

        private void OpenQuantity(string id, QuantityAction action, int stackId = 0, Vector2? screen = null,
            bool confirmQuickSale = false)
        {
            if (TradeQuantityOpen)
                return;
            HideItemTooltip();
            CloseItemContext();
            bool wasOpen = HasQuantityPrompt;
            if (!(OpenWindow("quantity") is QuantityWindowView prompt))
                return;
            prompt.Open(id, action, stackId, confirmQuickSale);
            if (prompt.IsTrade)
            {
                PlaceTradeQuantity(prompt.Rect, screen ?? WorkerbornInput.Point);
                SetTradeSlotInput(false);
                return;
            }
            if (wasOpen || prompt.HasSavedPosition)
                return;

            const float gap = 10f;
            var canvas = CanvasRect.rect;
            float right = canvas.xMax - gap;
            if (views.TryGetValue("inventory", out var panel) && panel.IsOpen)
                right = BoundsOnCanvas(panel.Rect).xMin - gap;
            var rect = prompt.Rect;
            rect.anchoredPosition = new Vector2(right - canvas.xMax, Mathf.Max(28f, (canvas.height - rect.rect.height) * .5f));
            WindowDragHandle.KeepOnScreen(rect);
        }

        private void PlaceTradeQuantity(RectTransform rect, Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var point))
                return;

            const float gap = 10f;
            Rect canvas = CanvasRect.rect;
            Rect popup = WindowDragHandle.BoundsInParent(rect);
            float x = point.x + gap;
            float y = point.y - gap - popup.height;
            if (x + popup.width > canvas.xMax)
                x = point.x - gap - popup.width;
            if (y < canvas.yMin)
                y = point.y + gap;
            rect.anchoredPosition += new Vector2(x, y) - popup.min;
            WindowDragHandle.KeepOnScreen(rect);
        }

        private void SetTradeSlotInput(bool enabled)
        {
            if (views.TryGetValue("inventory", out var inventory))
                inventory.SetBodyInputEnabled(enabled);
            if (views.TryGetValue("shop", out var shop))
                shop.SetBodyInputEnabled(enabled);
        }

        private void CloseQuantity()
        {
            CloseWindow("quantity");
        }

        public void SellHeldItem(Vector2 screen)
        {
            if (IsHoldingItem)
                OpenSaleQuantity(draggedEntry, screen);
        }

        private void OpenSaleQuantity(int entryId, Vector2 screen, bool quick = false)
        {
            if (!IsShopOpen || TradeQuantityOpen)
                return;
            var item = game.State.CarriedItem(entryId);
            if (item == null)
                return;
            if (entryId != 0)
                CancelItemDrag();
            if (MaximumShopSell(item.Id) == 0)
            {
                ShowToast("이 물건은 판매할 수 없다.");
                return;
            }
            bool warn = quick && game.Settings.FindItem(item.ItemId)?.ConfirmQuickSale == true;
            if (quick && !warn)
                TrySellShopItem(item.Id, MaximumShopSell(item.Id));
            else
                OpenQuantity(item.ItemId, QuantityAction.Sell, item.Id, screen, warn);
        }

        private void ShowAt(VillageWindowView view, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var local);
            var bounds = CanvasRect.rect;
            local.x = Mathf.Clamp(local.x, bounds.xMin, bounds.xMax - view.Rect.rect.width);
            local.y = Mathf.Clamp(local.y, bounds.yMin + view.Rect.rect.height, bounds.yMax);
            view.Rect.anchoredPosition = local;
        }

        private void OnDisable()
        {
            InputSystem.onAfterUpdate -= UpdateMenuPointer;
            ReleaseMenuPointer();
            CloseHandwork();
            CancelMeasure();
        }

        private void OnDestroy()
        {
            if (game != null && game.Worker != null)
                game.Worker.Message -= ShowToast;
        }
    }
}
