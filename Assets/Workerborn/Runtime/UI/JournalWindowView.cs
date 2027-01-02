using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // One window owns the major tabs. The map and system reuse the
    // existing authored functional views instead of a parallel UI implementation.
    public sealed class JournalWindowView : VillageWindowView
    {
        internal enum Tab { Character, Inventory, Map, Progress, Recipes, Neighbours, System }
        private const float Width = 1200f, Height = 650f;
        private static readonly Color Ink = new Color(.08f,.19f,.19f);
        private static readonly Color Slate = new Color(.17f,.32f,.32f);
        private readonly RectTransform[] panels = new RectTransform[7];
        private readonly UiActionView[] tabs = new UiActionView[7];
        private RectTransform art;
        internal RectTransform Artwork => art;
        internal MenuConfirmation Confirmation => system?.Confirmation;
        private TMP_Text style;
        private CharacterWindowView stats;
        internal InventoryWindowView Inventory { get; private set; }
        private RectTransform sections;
        private UiActionView journalTab;
        private Tab lastPage = Tab.Map;
        internal Tab LastPage => lastPage;
        internal bool ShowingJournal => InJournal(Selected);
        private static readonly Color Rule = new Color32(156, 105, 40, 255);
        private readonly List<(Keycap cap, string action, string pad)> directKeys = new();
        private readonly List<(Keycap cap, string key, string pad, string action)> cycleKeys = new();
        private bool padLabels;
        private int keyRevision = -1;
        private static readonly Tab[] Main = { Tab.Character, Tab.Inventory, Tab.Map, Tab.System };
        private static bool InJournal(Tab tab) => tab >= Tab.Map && tab <= Tab.Neighbours;
        private bool trading;
        private TMP_Text padGuide;
        private bool showingPad;
        private MapWindowView map;
        private SystemWindowView system;
        private SettingsWindowView settings;
        private GameObject informationPanel;
        private ServerAdminWindowView administration;
        private EraWindowView era;
        private UiActionView systemBack;
        private bool returnToAdministration;
        internal string SystemPage { get; private set; } = "settings";
        private SkillGrid skills;
        private QuestList quests;
        private WorldProgressView progressView;
        private RecipeBookView recipes;
        private RectTransform playerSummary;
        private TMP_Text information, playerName, playerLife, placeName, areaTitle, rosterTitle;
        private ScrollRect informationScroll;
        private readonly UiActionView[] infoTabs = new UiActionView[3];
        private int infoPage;
        private MarkSurface notebook;
        private readonly HandworkLayout pages = new();
        private UiActionView previousNotes, nextNotes, villageNews;
        private UiActionView[] storyButtons;
        private int notePage, selectedNeighbour = -1;
        internal Tab Selected { get; private set; }

        internal static bool TryTab(string id, out Tab tab)
        {
            switch (id)
            {
                case "character": case "skills": tab = Tab.Character; return true;
                case "inventory": tab = Tab.Inventory; return true;
                case "quests": case "map": tab = Tab.Map; return true;
                case "neighbours": tab = Tab.Neighbours; return true;
                case "recipes": tab = Tab.Recipes; return true;
                case "calendar": case "progress": tab = Tab.Progress; return true;
                case "system": case "settings": case "server-admin": case "era": tab = Tab.System; return true;
                case "journal": tab = Tab.Map; return true;
                default: tab = Tab.Character; return false;
            }
        }

        internal static JournalWindowView Create(VillageHud hud)
        {
            var root = new GameObject("Journal", typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(hud.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,1);
            rect.sizeDelta = new Vector2(Width,Height);
            rect.anchoredPosition = Vector2.zero;
            var view = root.AddComponent<JournalWindowView>();
            view.art = VillageUiElements.Rect("Journal artwork",rect,0,0,Width,Height);
            view.art.anchorMin = view.art.anchorMax = view.art.pivot = new Vector2(.5f, 1);
            view.art.anchoredPosition = Vector2.zero;
            var background = VillageUiElements.AddGraphic<Image>(view.art);
            VillageUiElements.Bubble(background,hud.Library);
            var close = VillageUiElements.Button(hud,view.art,"Close journal",Width-50f,10f,40f,40f);
            close.Bind("닫기", () => { });
            view.ConfigureWindow("journal",close.GetComponent<Button>());
            var transition = root.AddComponent<WindowTransition>();
            transition.ConfigurePopup(view.art,view.art.gameObject.AddComponent<CanvasGroup>());
            return view;
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game,hud);
            style=hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            string[] titles = { "스탯 · 스킬", "소지품", "퀘스트 · 지도", "세계 일지", "조리법", "마을 수첩", "시스템" };
            string[] symbols = { "Skills", "Bag", "Map", "Diary", "Cooking", "Quest", "Gear" };
            var row = Bar("Main tabs", 9, false);
            sections = Bar("Journal sections", 54, true);
            journalTab = Segment(row, 2, "저널", "Journal", () => Select(lastPage));
            AddDirectKey(journalTab, "Journal");
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = (Tab)i;
                bool sub = InJournal(tab);
                int column = sub ? i - (int)Tab.Map : Array.IndexOf(Main, tab);
                tabs[i] = Segment(sub ? sections : row, column, titles[i], symbols[i], () => Select(tab));
                switch (tab)
                {
                    case Tab.Character: AddDirectKey(tabs[i], "Skills"); break;
                    case Tab.Inventory: AddDirectKey(tabs[i], "Inventory", "View"); break;
                    case Tab.Map: AddDirectKey(tabs[i], "Map"); break;
                    case Tab.System: AddDirectKey(tabs[i], "System", "Menu"); break;
                }
                panels[i] = VillageUiElements.Rect(titles[i] + " panel", art, 16, sub ? 105 : 60, Width - 32, Height - 76);
                panels[i].gameObject.SetActive(false);
            }
            sections.gameObject.SetActive(false);
            padGuide = VillageUiElements.Label("Controller help", art, style, 16, 0, Width - 32, 28, 16, Ink, TextAlignmentOptions.Center);
            padGuide.gameObject.SetActive(false);
            Locale.BindLabels(art.gameObject);
            Fit();
        }

        private RectTransform Bar(string name, int y, bool secondary)
        {
            var bar = VillageUiElements.Rect(name, art, 14, y, 1128, 42);
            VillageUiElements.Panel("Rule", bar, 0, 41, 1128, 1, Rule, false);
            VillageUiElements.Panel("Divider", bar, 1083, 5, 1, 31, Rule, false);
            cycleKeys.Add((new Keycap(bar, style, 5, 6, 34, 29, 15), secondary ? "A" : "Q",
                secondary ? "LT" : "LB", secondary ? "UI/PreviousSection" : "UI/PreviousTab"));
            cycleKeys.Add((new Keycap(bar, style, 1089, 6, 34, 29, 15), secondary ? "D" : "E",
                secondary ? "RT" : "RB", secondary ? "UI/NextSection" : "UI/NextTab"));
            return bar;
        }

        private void AddDirectKey(UiActionView tab, string action, string pad = null)
        {
            directKeys.Add((new Keycap(tab.transform, style, 249, 9, 23, 23, 13), action, pad));
        }

        private void UpdateKeys()
        {
            if (padLabels != Hud.PadActive || keyRevision != GameplayBindings.Revision)
            {
                padLabels = Hud.PadActive;
                keyRevision = GameplayBindings.Revision;
                foreach (var key in directKeys)
                {
                    string caption = padLabels ? key.pad : GameplayBindings.PrimaryKey(key.action);
                    if (!padLabels && caption is "Q" or "E" or "A" or "D") caption = "";
                    if (!padLabels && key.action == "Skills")
                    {
                        string character = GameplayBindings.PrimaryKey("Character");
                        if (character is not ("" or "Q" or "E" or "A" or "D"))
                            caption = caption.Length == 0 ? character : character + "/" + caption;
                    }
                    key.cap.Show(caption, true);
                }
                foreach (var key in cycleKeys) key.cap.Show(padLabels ? key.pad : key.key);
            }
            var pad = UnityEngine.InputSystem.Gamepad.current;
            foreach (var key in cycleKeys)
            {
                bool down = padLabels && pad != null ? key.pad switch
                {
                    "LB" => pad.leftShoulder.isPressed, "RB" => pad.rightShoulder.isPressed,
                    "LT" => pad.leftTrigger.isPressed, _ => pad.rightTrigger.isPressed
                } : WorkerbornInput.Held(key.action);
                key.cap.Press(down && !GameplayBindings.Capturing && !VillageHud.IsTextInputFocused);
            }
        }

        private UiActionView Segment(Transform bar, int column, string title, string icon, Action action)
        {
            var segment = VillageUiElements.Button(Hud, bar, title, 44 + column * 260, 0, 260, 41);
            segment.Bind(title, action);
            var button = segment.GetComponent<Button>();
            button.image.sprite = null;
            button.image.type = Image.Type.Simple;
            var label = segment.GetComponentInChildren<TMP_Text>(true);
            TrailArt.Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(51, 0);
            label.rectTransform.offsetMax = new Vector2(-51, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 18;
            label.fontStyle |= FontStyles.Bold;
            var palette = button.colors;
            palette.normalColor = Color.white;
            palette.highlightedColor = new Color(.96f, .93f, .86f);
            palette.pressedColor = new Color(.9f, .85f, .76f);
            button.colors = palette;
            label.fontSize = 18;
            TrailArt.Icon(segment.transform, icon, 17, 6, 28);
            VillageUiElements.Panel("Divider", segment.transform, 0, 5, 1, 31, new Color(.55f, .4f, .23f, .55f), false);
            var line = VillageUiElements.Panel("Selection", segment.transform, 4, 38, 252, 3, Rule, false);
            var point = VillageUiElements.Panel("Diamond", line.transform, 121, -3, 9, 9, Rule, false);
            point.rectTransform.pivot = Vector2.one * .5f;
            point.rectTransform.anchoredPosition = new Vector2(126, -1);
            point.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            return segment;
        }

        private static void Mark(UiActionView segment, bool selected)
        {
            var button = segment.GetComponent<Button>();
            button.image.color = selected ? new Color32(223, 201, 157, 255) : new Color32(253, 242, 219, 255);
            segment.GetComponentInChildren<TMP_Text>(true).color = selected ? new Color32(106, 61, 19, 255) : Ink;
            segment.transform.Find("Selection").gameObject.SetActive(selected);
        }

        internal void Cycle(int delta, bool secondary)
        {
            if (Hud.IsShopOpen || (secondary && !InJournal(Selected))) return;
            if (secondary)
            {
                Select(Tab.Map + ((Selected - Tab.Map + delta + 4) % 4));
                return;
            }
            int index = Array.IndexOf(Main, InJournal(Selected) ? Tab.Map : Selected);
            var next = Main[(index + delta + Main.Length) % Main.Length];
            Select(next == Tab.Map ? lastPage : next);
        }

        internal void Select(Tab tab, string page = null)
        {
            if (Confirmation?.Visible == true || Hud.IsShopOpen && tab != Tab.Inventory) return;
            if (Selected == Tab.Inventory && tab != Tab.Inventory) Hud.LeaveInventory();
            Selected=tab;
            if (InJournal(tab)) lastPage = tab;
            sections.gameObject.SetActive(InJournal(tab));
            Mark(journalTab, InJournal(tab));
            int index=(int)tab;
            if(tab==Tab.Character && stats==null)BuildCharacter();
            else if(tab==Tab.Inventory && Inventory==null)BuildInventory();
            else if(tab==Tab.Map && map==null)BuildMap();
            else if(tab==Tab.Progress && progressView==null)
                progressView=new WorldProgressView(Game,style,panels[index]);
            else if(tab==Tab.Recipes && recipes==null)
                recipes = new RecipeBookView(Game, Hud, panels[index], style);
            else if(tab==Tab.Neighbours && notebook==null)
            {
                var panel = panels[index];
                notebook = new MarkSurface(VillageUiElements.Rect("Notebook", panel, 0, 0, 1168, 574), Hud, Game.Settings);
                JournalIllustration.Place(panel, JournalScene.Village, 17, 17, 292, 96);
                previousNotes = VillageUiElements.Button(Hud, panel, "Previous neighbours", 200, 518, 54, 35);
                nextNotes = VillageUiElements.Button(Hud, panel, "Next neighbours", 359, 518, 54, 35);
                previousNotes.Bind("‹", () => { notePage--; Refresh(); });
                nextNotes.Bind("›", () => { notePage++; Refresh(); });
                storyButtons = new UiActionView[pages.StoryRows.Length];
                for (int row = 0; row < storyButtons.Length; row++)
                {
                    int storyRow = row;
                    var button = VillageUiElements.Button(Hud, panel, "Resident story", 504, 142 + 63 * row, 81, 36);
                    button.Bind("이야기", () => { selectedNeighbour = pages.StoryRows[storyRow]; Refresh(); });
                    storyButtons[row] = button;
                }
                villageNews = VillageUiElements.Button(Hud, panel, "Town news", 1001, 513, 141, 38);
                villageNews.Bind("마을 소식", () => { selectedNeighbour = -1; Refresh(); });
            }
            else if(tab==Tab.System && system==null)BuildSystem();
            if (tab == Tab.System) SetSystemPage(page);
            for(int i=0;i<panels.Length;i++)
            {
                panels[i].gameObject.SetActive(i==index);
                Mark(tabs[i], i == index);
            }
            Fit();
            Refresh();
        }

        private void BuildInventory()
        {
            var root = panels[(int)Tab.Inventory];
            Inventory = Embedded<InventoryWindowView>("inventory", root, 4, 4, 860, 350);
            Hud.RegisterInventory(Inventory);
            var frame = VillageUiElements.Panel("Dressing mirror", root, 870, 4, 295, 328, TrailArt.Ink);
            frame.gameObject.AddComponent<EquipmentMirror>().Bind(Game, Hud);
        }

        internal void SetTradeLayout(bool trading)
        {
            if (Inventory == null) return;
            this.trading = trading;
            Inventory.Rect.localScale = Vector3.one * (trading ? .82f : .92f);
            Inventory.Rect.anchoredPosition = new Vector2(trading ? 48 : 4, -4);
            Fit();
        }

        private void BuildCharacter()
        {
            var root=panels[(int)Tab.Character];
            stats=Embedded<CharacterWindowView>("character",root,0f,0f,340f,574f);
            skills=new SkillGrid(Game,Hud,style,root,352f);
        }

        private void BuildMap()
        {
            var root=panels[(int)Tab.Map];
            quests=new QuestList(Game,Hud,style,root);
            map=Embedded<MapWindowView>("map",root,414f,0f,754f,574f);
        }

        private void BuildSystem()
        {
            var root = panels[(int)Tab.System];
            system = Embedded<SystemWindowView>("system", root, 0, 0, 216, 574);
            settings = Embedded<SettingsWindowView>("settings", root, 228, 0, 686, 574);
            var box = VillageUiElements.Panel("System information", root, 926, 0, 242, 574, Color.white);
            informationPanel = box.gameObject;
            VillageUiElements.Bubble(box, Hud.Library);
            string[] labels = { "참가자", "가이드", "크레딧" };
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = infoTabs[i] = VillageUiElements.Button(Hud, box.transform, labels[i], 10 + i * 75, 12, 72, 35);
                var caption = button.GetComponentInChildren<TMP_Text>(true);
                caption.fontSizeMax = 16;
                button.Bind(labels[i], () =>
                {
                    infoPage = index;
                    informationScroll.StopMovement();
                    information.rectTransform.anchoredPosition = Vector2.zero;
                    RefreshInformation();
                });
            }
            playerSummary = VillageUiElements.Rect("Player summary", box.transform, 13, 59, 216, 218);
            TrailArt.Icon(playerSummary, "Star", 0, 6, 26);
            playerName = Field("Current player", 33, 4, 32, 19);
            playerLife = Field("Current life", 0, 38, 32, 16);
            RuleAt(79);
            TrailArt.Icon(playerSummary, "Map", 0, 96, 26);
            areaTitle = Field("Location", 33, 93, 32, 18);
            placeName = Field("Area name", 0, 128, 37, 16);
            RuleAt(174);
            rosterTitle = Field("Player count", 0, 184, 32, 18);

            TMP_Text Field(string name, int x, int y, int height, int size)
            {
                var field = VillageUiElements.Label(name, playerSummary, style, x, y, 216 - x, height, size, Ink, TextAlignmentOptions.Left);
                field.richText = false;
                field.enableAutoSizing = true;
                field.fontSizeMin = 13;
                field.fontSizeMax = size;
                field.overflowMode = TextOverflowModes.Ellipsis;
                return field;
            }
            void RuleAt(int y) => VillageUiElements.Panel("Rule", playerSummary, 0, y, 216, 1, Rule, false);

            var viewport = VillageUiElements.Panel("Information viewport", box.transform, 13, 59, 216, 500, Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = informationScroll = viewport.gameObject.AddComponent<ScrollRect>();
            information = VillageUiElements.Label("Information", viewport.transform, style, 0, 0, 216, 500, 16, Ink, wrap:true);
            information.richText = false;
            scroll.content = information.rectTransform;
            scroll.viewport = viewport.rectTransform;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            Locale.BindLabels(root.gameObject);
        }

        private void SetSystemPage(string requested)
        {
            string page = requested switch
            {
                "server-admin" when Game.CanManageServer => "server-admin",
                "era" when Game.IsOnline => "era",
                _ => "settings"
            };
            var root = panels[(int)Tab.System];
            if (page == "server-admin" && administration == null)
                administration = Embedded<ServerAdminWindowView>("server-admin", root, 228, 0, 940, 574);
            if (page == "era" && era == null)
                era = Embedded<EraWindowView>("era", root, 228, 0, 940, 574);
            returnToAdministration = page == "era" && SystemPage == "server-admin";
            SystemPage = page;
            settings.gameObject.SetActive(page == "settings");
            informationPanel.SetActive(page == "settings");
            if (administration != null) administration.gameObject.SetActive(page == "server-admin");
            if (era != null) era.gameObject.SetActive(page == "era");
            if (systemBack == null && page != "settings")
            {
                systemBack = VillageUiElements.Button(Hud, root, "Back to system", 1030, 15, 122, 37);
                systemBack.GetComponentInChildren<TMP_Text>(true).fontSizeMax = 16;
                systemBack.Bind("‹   " + Locale.Text("돌아가기"), () => BackFromSystemPage());
            }
            if (systemBack != null)
            {
                systemBack.gameObject.SetActive(page != "settings");
                systemBack.transform.SetAsLastSibling();
            }
        }

        internal bool BackFromSystemPage()
        {
            if (Selected != Tab.System || SystemPage == "settings" || Confirmation?.Visible == true) return false;
            SetSystemPage(returnToAdministration ? "server-admin" : "settings");
            Refresh();
            return true;
        }

        private T Embedded<T>(string id,Transform parent,float x,float y,float width,float height) where T:VillageWindowView
        {
            var view=Instantiate((T)Hud.Library.Find(id),parent);
            view.EmbedPanel();
            view.Bind(Game,Hud);
            view.gameObject.SetActive(true);
            var rect=view.Rect;
            Vector2 native=rect.sizeDelta;
            VillageUiElements.Place(rect,x,y,native.x,native.y);
            rect.localScale=Vector3.one*Mathf.Min(1f,width/native.x,height/native.y);
            return view;
        }

        private void RefreshInformation()
        {
            if (information == null) return;
            for (int i = 0; i < infoTabs.Length; i++)
                infoTabs[i].ShowTab(i == infoPage, Hud.Library.activeTab);
            bool players = infoPage == 0;
            playerSummary.gameObject.SetActive(players);
            float offset = players ? playerSummary.sizeDelta.y : 0;
            if (informationScroll.viewport.sizeDelta.y != 500 - offset)
                VillageUiElements.Place(informationScroll.viewport, 13, 59 + offset, 216, 500 - offset);
            var names = players ? Game.PresentPlayerNames() : null;
            if (players)
            {
                var state = Game.State;
                playerName.text = $"Lv.{state.Level}   {Game.LegendPlayerName}";
                playerLife.text = Locale.English ? $"Life {state.Life}   ·   Day {state.LifeDay}"
                    : $"{state.Era}시대  ·  {state.Life}번째 생  ·  {state.LifeDay}일째";
                areaTitle.text = Locale.English ? "Location" : "현재 위치";
                placeName.text = Game.CurrentArea.Name;
                rosterTitle.text = Locale.English ? $"Players online   {names.Length}" : $"현재 입장 인원   {names.Length}명";
            }
            information.text=infoPage switch
            {
                0=>string.Join("\n", names),
                1=>ControlGuide(),
                _=>"Workerborn\n\n게임 디자인 및 제작: Workerborn 프로젝트\n\n사용 에셋\nP09 Modular Humanoid\nSynty Polygon Nature\nPureNature Meadows\nMagica Cloth 2\nlilToon\nCOZY Weather\nFlat Kit\n\nPowered by Unity"
            };
            float height = information.GetPreferredValues(information.text, 216, 10000).y;
            information.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(500 - offset, height + 6));
        }
        private static string ControlGuide()
        {
            string Line(string name, string label) => Locale.Text(label) + "   " + GameplayBindings.Guide(name) + "\n";
            return Line("Move", "이동") + Line("Target", "대상 고정") + Line("Sit", "앉기 · 탑승") +
                Line("Inventory", "소지품") + Line("ShortcutBank", "보조 단축키") + Line("Chat", "채팅") +
                Line("Cancel", "취소") + Locale.Text("바닥 클릭으로 이동하고, 우클릭 드래그로 회전하며, 휠로 확대하거나 축소할 수 있습니다.");
        }

        internal RectTransform SkillGuideTarget(SkillId skill, out bool icon)
        {
            icon = false;
            if (Selected != Tab.Character) return (RectTransform)tabs[(int)Tab.Character].transform;
            return skills.GuideTarget(skill, out icon);
        }

        private void Fit()
        {
            float height = Selected == Tab.Inventory && !trading ? 410 : InJournal(Selected) ? Height + 45 : Height;
            bool help = Hud.PadActive && Inventory != null && Selected == Tab.Inventory && !trading;
            if (showingPad != help)
            {
                showingPad = help;
                padGuide.gameObject.SetActive(help);
                if (help)
                {
                    padGuide.rectTransform.anchoredPosition = new Vector2(16, -height + 4);
                    padGuide.text = Locale.English
                        ? "D-pad  Slot      LS  Cursor      A  Pick up / Place      X  Menu      Y  Use      RS  Rotate      B  Back"
                        : "방향키  칸 이동      L 스틱  커서      A  들기 / 놓기      X  메뉴      Y  사용      R 스틱  회전      B  뒤로";
                }
            }
            if (help) height += 32;
            if (Rect.sizeDelta.y != height) Rect.sizeDelta = art.sizeDelta = new Vector2(Width, height);
            // Reserve both shortcut rows and the tallest page on every tab.
            // Only the bottom edge follows the content height.
            Vector2 size = Hud.CanvasRect.rect.size;
            float top = Hud.MenuTop;
            float scale = Mathf.Clamp(Mathf.Min((size.x - 32) / Width, (size.y - top - 16) / (Height + 45)), .1f, 1f);
            Rect.localScale = Vector3.one * scale;
            Rect.anchoredPosition = new Vector2(0, -Mathf.Max(top, (size.y - (Height + 45) * scale) * .5f));
            UpdateKeys();
        }
        private float nextInfoRefresh;
        private void LateUpdate()
        {
            if (Game == null || !IsOpen)
                return;
            Fit();
            Confirmation?.Fit();
            if (Selected == Tab.System && Time.unscaledTime >= nextInfoRefresh)
            {
                nextInfoRefresh = Time.unscaledTime + 1f;
                if (SystemPage == "server-admin" && !Game.CanManageServer || SystemPage == "era" && !Game.IsOnline)
                {
                    Confirmation?.Close();
                    SetSystemPage("settings");
                }
                system.RefreshSession();
                if (SystemPage == "settings") RefreshInformation();
            }
        }
        public override void Refresh()
        {
            switch(Selected)
            {
                case Tab.Inventory:
                    SetTradeLayout(Hud.IsShopOpen);
                    Inventory.Refresh();
                    break;
                case Tab.Character:stats?.Refresh();skills?.Refresh();break;
                case Tab.Map:quests?.Refresh();break;
                case Tab.Recipes:recipes?.Refresh();break;
                case Tab.Progress:progressView?.Refresh();break;
                case Tab.Neighbours:
                    int count = pages.DrawNeighbours(Game.State, ref notePage, selectedNeighbour);
                    selectedNeighbour = pages.OpenStory;
                    notebook.Draw(pages.Art);
                    for (int row = 0; row < storyButtons.Length; row++)
                        storyButtons[row].gameObject.SetActive(pages.StoryRows[row] >= 0 && pages.StoryRows[row] != selectedNeighbour);
                    villageNews.gameObject.SetActive(selectedNeighbour >= 0);
                    previousNotes.gameObject.SetActive(notePage > 0);
                    nextNotes.gameObject.SetActive(notePage + 1 < count);
                    break;
                case Tab.System:
                    system?.Refresh();
                    if (SystemPage == "server-admin") administration.Refresh();
                    else if (SystemPage == "era") era.Refresh();
                    else RefreshInformation();
                    break;
            }
        }

        private sealed class SkillGrid
        {
            private sealed class Cell
            {
                internal Image Back,Icon;
                internal TMP_Text Name,Rank;
                internal SkillId Skill;
                internal SkillShortcutDrag Drag;
            }
            private readonly VillagePrototype game;
            private readonly VillageHud hud;
            private readonly TMP_Text template, ap, name, rankLabel, description, skillCount, emptySkills;
            private readonly GameObject rankDetails;
            private readonly RectTransform grid, fill, preview;
            private readonly Image detailIcon;
            private readonly UiActionView step, grade, maximum, use;
            private readonly List<Cell> cells=new List<Cell>();
            private readonly UiActionView[] filters;
            private SkillId? selected;
            private int category;
            private int previewRank;

            internal RectTransform GuideTarget(SkillId skill, out bool icon)
            {
                foreach (var cell in cells)
                    if (cell.Skill == skill && cell.Back.gameObject.activeInHierarchy)
                    {
                        icon = true;
                        return cell.Icon.rectTransform;
                    }
                icon = false;
                return (RectTransform)filters[Category(skill)].transform;
            }

            internal SkillGrid(VillagePrototype game,VillageHud hud,TMP_Text style,Transform parent,float x)
            {
                this.game=game;this.hud=hud;template=style;
                var list=VillageUiElements.Panel("Skill library",parent,x,0f,432f,574f,new Color32(237, 222, 189, 255));
                skillCount = VillageUiElements.Label("Skill header",list.transform,style,12f,8f,290f,28f,22f,Ink);
                var crystal = TrailArt.Icon(list.transform, "Ability", 322, 10, 24);
                crystal.raycastTarget = true;
                TrailArt.Hint(crystal, TrailArt.AbilityHint);
                ap = VillageUiElements.Label("AP", list.transform, style, 349, 8, 76, 28, 17, Ink, TextAlignmentOptions.Left);
                ap.enableAutoSizing = true;
                ap.fontSizeMin = 12;
                ap.fontSizeMax = 17;
                ap.raycastTarget = true;
                TrailArt.Hint(ap, TrailArt.AbilityHint);
                string[] labels={"전체","생활","전투","성장"};
                filters = new UiActionView[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    int value=i;
                    filters[i]=VillageUiElements.Button(hud,list.transform,labels[i],10f+i*104f,44f,100f,34f);
                    filters[i].Bind(labels[i],()=>{category=value;selected=null;previewRank=0;grid.anchoredPosition=Vector2.zero;Refresh();});
                }
                var viewport=VillageUiElements.Panel("Skill viewport",list.transform,10f,90f,412f,474f,new Color(.12f,.19f,.23f,.15f));
                viewport.gameObject.AddComponent<RectMask2D>();
                grid=VillageUiElements.Rect("Learned skills",viewport.transform,0,0,412,474);
                JournalIllustration.Place(grid, JournalScene.Training, 6, 6, 400, 116);
                emptySkills = VillageUiElements.Label("No skills", grid, style, 20, 163, 372, 110, 18, Slate, TextAlignmentOptions.Center, true);
                var scroll=list.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport.rectTransform;scroll.content=grid;scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;
                var detail=VillageUiElements.Panel("Skill description",parent,x+444f,0f,372f,574f,new Color32(237, 222, 189, 255));
                detailIcon=VillageUiElements.Panel("Selected skill icon",detail.transform,16f,16f,62f,62f,Color.white,false);
                detailIcon.preserveAspect=true;
                name=VillageUiElements.Label("Skill name",detail.transform,style,90f,17f,267f,34f,22f,Ink);
                rankDetails = VillageUiElements.Rect("Rank details", detail.transform, 0, 0, 372, 170).gameObject;
                rankLabel=VillageUiElements.Label("Rank",rankDetails.transform,style,16f,91f,340f,22f,17f,Ink,TextAlignmentOptions.Center);
                var bar=VillageUiElements.Panel("Rank bar",rankDetails.transform,16f,119f,340f,25f,new Color(.12f,.19f,.26f));
                fill=Fill("Rank fill",bar.transform,new Color(.16f,.54f,.48f));
                preview=Fill("Rank preview",bar.transform,new Color(.91f,.69f,.31f,.85f));
                VillageUiElements.Label("Rank minimum",rankDetails.transform,style,16f,147f,80f,20f,13f,Ink).text="0";
                VillageUiElements.Label("Rank maximum",rankDetails.transform,style,276f,147f,80f,20f,13f,Ink,TextAlignmentOptions.TopRight).text="100";
                step=Make("Advance",177f,()=>game.UpgradeSkill(selected.Value),()=>game.State.RankOf(selected.Value)+1);
                grade=Make("Advance grade",221f,()=>game.UpgradeSkillToNextGrade(selected.Value),()=>game.State.NextSkillGradeRankFor(selected.Value));
                maximum=Make("Advance maximum",265f,()=>game.UpgradeSkillToMaximum(selected.Value),()=>game.State.AffordableSkillRankFor(selected.Value));
                use=VillageUiElements.Button(hud,detail.transform,"Use skill",16f,309f,340f,36f);
                use.Bind("스킬 사용",()=>{if(selected.HasValue)game.UseSkill(selected.Value);});
                description=VillageUiElements.Label("Effects",detail.transform,style,16f,360f,340f,200f,16f,Ink,wrap:true);

                UiActionView Make(string label,float y,Action action,Func<int> predicted)
                {
                    var button=VillageUiElements.Button(hud,detail.transform,label,16f,y,340f,36f);
                    var hover=button.gameObject.AddComponent<RankPreviewHover>();
                    hover.Enter=()=>{if(selected.HasValue){previewRank=predicted();RefreshBar();}};
                    hover.Exit=()=>{previewRank=0;RefreshBar();};
                    button.Bind(label,()=>{if(selected.HasValue){action();previewRank=0;Refresh();}});
                    return button;
                }
                RectTransform Fill(string label,Transform root,Color color)
                {
                    var image=VillageUiElements.Panel(label,root,0f,0f,340f,25f,color,false);
                    image.rectTransform.anchorMin=Vector2.zero;image.rectTransform.anchorMax=new Vector2(0f,1f);
                    image.rectTransform.offsetMin=image.rectTransform.offsetMax=Vector2.zero;
                    return image.rectTransform;
                }
            }

            private static int Category(SkillId skill)=>skill switch
            {
                SkillId.UnarmedCombat or SkillId.CriticalHit or SkillId.Throwing=>2,
                SkillId.SoulGrowth or SkillId.RestMaster or SkillId.HarvestAcquisition=>3,
                _=>1
            };

            internal void Refresh()
            {
                var state=game.State;
                ap.text=$"{state.AP:N0} AP";
                for (int i = 0; i < filters.Length; i++) filters[i].ShowTab(i == category, hud.Library.activeTab);
                int index=0;
                bool selectionVisible=false;
                foreach(var skill in SkillProgression.All)
                {
                    if(!state.IsSkillLearned(skill)||category!=0&&Category(skill)!=category)continue;
                    if(index==cells.Count)cells.Add(CreateCell());
                    var cell=cells[index];
                    cell.Skill=skill;
                    cell.Drag.Skill=skill;
                    cell.Drag.enabled=SkillProgression.CanActivate(skill)&&!state.AwaitingIncarnation;
                    cell.Back.gameObject.SetActive(true);
                    VillageUiElements.Place(cell.Back.rectTransform,4f+(index%3)*136f,133f+(index/3)*104f,130f,98f);
                    cell.Name.text=state.Rules.Skill(skill).Name;
                    cell.Rank.text=SkillProgression.RankLabel(state.RankOf(skill));
                    cell.Icon.sprite=game.Settings.FindSkill(skill)?.Icon;
                    cell.Icon.enabled=cell.Icon.sprite!=null;
                    selectionVisible|=selected==skill;
                    index++;
                }
                for(int i=index;i<cells.Count;i++)cells[i].Back.gameObject.SetActive(false);
                grid.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(474f,Mathf.CeilToInt(index/3f)*104f+137f));
                skillCount.text = Locale.English ? $"Skills   {index}" : $"스킬   {index}";
                emptySkills.gameObject.SetActive(index == 0);
                emptySkills.text = Locale.English ? "No skills learned in this category." : "이 분류에서 아직 배운 스킬이 없습니다.";
                if(!selectionVisible){selected=index>0?cells[0].Skill:(SkillId?)null;previewRank=0;}
                for (int i = 0; i < index; i++)
                {
                    var cell = cells[i];
                    bool active = cell.Skill == selected;
                    cell.Back.overrideSprite = active ? hud.Library.activeTab : null;
                    cell.Name.color = cell.Rank.color = active ? Ink : Color.white;
                }
                rankDetails.SetActive(selected.HasValue);
                VillageUiElements.Place(name.rectTransform, selected.HasValue ? 90 : 18, 17, selected.HasValue ? 267 : 336, 34);
                VillageUiElements.Place(description.rectTransform, 16, selected.HasValue ? 360 : 72, 340, selected.HasValue ? 200 : 462);
                if(!selected.HasValue)
                {
                    name.text = Locale.English ? "Learning skills" : "스킬 배우기";
                    detailIcon.enabled = false;
                    description.text = Locale.English
                        ? "Read a skill book or finish your first task at a workshop to learn a skill.\n\nSpend AP to increase its rank. Drag an active skill to your shortcut bar to use it."
                        : "스킬 교본을 읽거나 손작업을 처음 마치면 새 스킬을 배울 수 있습니다.\n\n배운 스킬은 AP를 사용해 승급할 수 있습니다. 사용 가능한 스킬은 아이콘을 단축키 칸에 끌어 놓으세요.";
                    step.gameObject.SetActive(false);grade.gameObject.SetActive(false);maximum.gameObject.SetActive(false);
                    use.gameObject.SetActive(false);RefreshBar();return;
                }
                var chosen=selected.Value;
                int rank=state.RankOf(chosen),next=state.NextSkillGradeRankFor(chosen),affordable=state.AffordableSkillRankFor(chosen);
                name.text=state.Rules.Skill(chosen).Name;
                detailIcon.sprite=game.Settings.FindSkill(chosen)?.Icon;detailIcon.enabled=detailIcon.sprite!=null;
                BindUpgrade(step,rank+1,"+1",()=>game.UpgradeSkill(chosen));
                BindUpgrade(grade,next,"+다음 급수",()=>game.UpgradeSkillToNextGrade(chosen));
                BindUpgrade(maximum,affordable,$"+모든 AP ({Mathf.Max(0,affordable-rank)})",()=>game.UpgradeSkillToMaximum(chosen));
                use.gameObject.SetActive(SkillProgression.CanActivate(chosen));
                if (SkillProgression.CanActivate(chosen)) use.SetAvailability(game.SkillObstacle(chosen));
                description.text=SkillsWindowView.Describe(state,chosen)+(SkillProgression.CanActivate(chosen)?"\n\n아이콘을 단축키 칸으로 끌어 등록할 수 있습니다.":"");
                RefreshBar();

                void BindUpgrade(UiActionView button,int target,string label,Action action)
                {
                    bool valid=target>rank&&target<=SkillProgression.MaxRank;
                    int cost=valid?state.Rules.Skill(chosen).UpgradeCost(rank,target):0;
                    button.gameObject.SetActive(true);
                    string reason = rank >= SkillProgression.MaxRank ? "이미 최고 랭크입니다." :
                        !valid || state.AP < cost ? "승급에 필요한 AP가 부족합니다." : null;
                    button.Bind(valid?$"{label} · AP {cost:N0}":label,()=>{action();previewRank=0;Refresh();}, reason);
                }
            }
            private void RefreshBar()
            {
                int rank=selected.HasValue?game.State.RankOf(selected.Value):0;
                int target=previewRank>rank?Mathf.Min(100,previewRank):rank;
                fill.anchorMax=new Vector2(rank/100f,1f);
                preview.anchorMin=new Vector2(rank/100f,0f);preview.anchorMax=new Vector2(target/100f,1f);
                rankLabel.text=selected.HasValue?(target>rank?$"{rank} → {target} / 100":$"{rank} / 100"):"";
            }
            private Cell CreateCell()
            {
                var bg=VillageUiElements.Panel("Skill cell",grid,0,0,130,98,Color.white);
                bg.sprite = hud.Library.slot;
                bg.type = Image.Type.Sliced;
                var button=bg.gameObject.AddComponent<Button>();button.targetGraphic=bg;
                var icon=VillageUiElements.Panel("Icon",bg.transform,43,5,44,44,Color.white);
                icon.preserveAspect=true;
                var drag=icon.gameObject.AddComponent<SkillShortcutDrag>();drag.Hud=hud;
                var cell=new Cell{Back=bg,Icon=icon,Name=VillageUiElements.Label("Skill",bg.transform,template,2,50,126,22,15,Color.white,TextAlignmentOptions.Center),
                    Rank=VillageUiElements.Label("Rank",bg.transform,template,2,72,126,22,13,Color.white,TextAlignmentOptions.Center),Drag=drag};
                button.onClick.AddListener(()=>{selected=cell.Skill;previewRank=0;Refresh();});
                return cell;
            }
        }

        private sealed class QuestList
        {
            private sealed class Row{internal RectTransform Root;internal QuestProgressCellView Cell;internal UiActionView Toggle;}
            private readonly VillagePrototype game;
            private readonly VillageHud hud;
            private readonly RectTransform content;
            private readonly TMP_Text activeCount, emptyQuests;
            private const float ViewHeight = 396;
            private readonly List<QuestProgress> progress=new List<QuestProgress>();
            private readonly List<Row> rows=new List<Row>();
            internal QuestList(VillagePrototype game,VillageHud hud,TMP_Text style,Transform parent)
            {
                this.game=game;this.hud=hud;
                var root=VillageUiElements.Panel("Quest list",parent,0,0,402,574,new Color32(237, 222, 189, 255));
                JournalIllustration.Place(root.transform, JournalScene.Trail, 13, 13, 376, 104);
                VillageUiElements.Label("Quest header", root.transform, style, 13, 126, 174, 32, 22, Ink, TextAlignmentOptions.Left).text = Locale.Text("퀘스트");
                activeCount = VillageUiElements.Label("Quest count", root.transform, style, 183, 126, 204, 32, 16, Slate, TextAlignmentOptions.Right);
                var viewport = VillageUiElements.Panel("Quest viewport", root.transform, 10, 166, 382, ViewHeight, new Color(.12f,.19f,.23f,.12f));
                viewport.gameObject.AddComponent<RectMask2D>();
                content = VillageUiElements.Rect("Quests", viewport.transform, 0, 0, 382, ViewHeight);
                emptyQuests = VillageUiElements.Label("Empty quests", content, style, 16, 64, 350, 108, 17, Slate, TextAlignmentOptions.Center, true);
                var scroll=root.gameObject.AddComponent<ScrollRect>();scroll.content=content;scroll.viewport=viewport.rectTransform;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            }
            internal void Refresh()
            {
                game.ReadQuestProgress(progress);
                int active = 0;
                foreach (var quest in progress)
                    if (quest.Status == QuestProgressStatus.Active) active++;
                activeCount.text = Locale.English ? $"{active} active" : $"진행 중  {active}건";
                emptyQuests.gameObject.SetActive(progress.Count == 0);
                emptyQuests.text = Locale.English ? "No quests recorded yet. Talk to the villagers to find work."
                    : "아직 기록된 퀘스트가 없습니다.\n마을 사람들과 이야기를 나눠 보세요.";
                progress.Sort((a,b)=>a.Status==b.Status?b.Importance.CompareTo(a.Importance):a.Status.CompareTo(b.Status));
                float y=0;
                for(int i=0;i<progress.Count;i++)
                {
                    if(i==rows.Count)
                    {
                        var root=VillageUiElements.Rect("Quest row",content,0,0,382,80);
                        var cell=UnityEngine.Object.Instantiate(hud.QuestCellTemplate,root);
                        cell.Bind(hud);
                        var toggle=VillageUiElements.Button(hud,root,"Progress display",4,0,374,27);
                        rows.Add(new Row{Root=root,Cell=cell,Toggle=toggle});
                    }
                    var row=rows[i];var quest=progress[i];row.Root.gameObject.SetActive(true);
                    var rect=(RectTransform)row.Cell.transform;
                    VillageUiElements.Place(rect,0,0,382,65);
                    row.Cell.Show(quest);
                    float h=rect.rect.height;
                    VillageUiElements.Place((RectTransform)row.Toggle.transform,4,h+2f,374,28);
                    row.Toggle.gameObject.SetActive(quest.Status==QuestProgressStatus.Active);
                    if(quest.Status==QuestProgressStatus.Active)hud.BindQuestProgressToggle(row.Toggle,quest.Page);
                    float height=h+(quest.Status==QuestProgressStatus.Active?36f:8f);
                    VillageUiElements.Place(row.Root,0,y,382,height);y+=height+6;
                }
                for(int i=progress.Count;i<rows.Count;i++)rows[i].Root.gameObject.SetActive(false);
                content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(ViewHeight,y));
            }
        }

    }

}
