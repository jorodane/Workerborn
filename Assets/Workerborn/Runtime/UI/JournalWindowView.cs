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
        private SkillGrid skills;
        private QuestList quests;
        private WorldProgressView progressView;
        private RecipeBookView recipes;
        private TMP_Text information;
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
                case "system": case "settings": tab = Tab.System; return true;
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

        internal void Select(Tab tab)
        {
            if (Hud.IsShopOpen && tab != Tab.Inventory) return;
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
            {
                recipes = new RecipeBookView(Game,Hud,panels[index],style);
                recipes.Root.anchoredPosition = new Vector2(275,-52);
                recipes.Root.localScale = Vector3.one * 1.2f;
            }
            else if(tab==Tab.Neighbours && notebook==null)
            {
                var panel = panels[index];
                notebook = new MarkSurface(VillageUiElements.Rect("Notebook", panel, 0, 0, 1168, 574), Hud, Game.Settings);
                previousNotes = VillageUiElements.Button(Hud, panel, "Previous neighbours", 200, 518, 54, 35);
                nextNotes = VillageUiElements.Button(Hud, panel, "Next neighbours", 359, 518, 54, 35);
                previousNotes.Bind("‹", () => { notePage--; Refresh(); });
                nextNotes.Bind("›", () => { notePage++; Refresh(); });
                storyButtons = new UiActionView[pages.StoryRows.Length];
                for (int row = 0; row < storyButtons.Length; row++)
                {
                    int storyRow = row;
                    var button = VillageUiElements.Button(Hud, panel, "Resident story", 504, 78 + 74 * row, 81, 36);
                    button.Bind("이야기", () => { selectedNeighbour = pages.StoryRows[storyRow]; Refresh(); });
                    storyButtons[row] = button;
                }
                villageNews = VillageUiElements.Button(Hud, panel, "Town news", 1001, 513, 141, 38);
                villageNews.Bind("마을 소식", () => { selectedNeighbour = -1; Refresh(); });
            }
            else if(tab==Tab.System && system==null)BuildSystem();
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
            var root=panels[(int)Tab.System];
            system=Embedded<SystemWindowView>("system",root,6f,0f,270f,560f);
            settings=Embedded<SettingsWindowView>("settings",root,280f,0f,574f,530f);
            var quit=VillageUiElements.Button(Hud,root,"Quit application",280f,492f,574f,42f);
            quit.Bind("게임 종료", () => quit.Bind(Locale.Text("저장하고 게임 종료"), () =>
            {
                if (Game.SaveGame(true)) Application.Quit();
            }));
            var box=VillageUiElements.Panel("System information",root,862f,0f,304f,570f,new Color(.90f,.84f,.68f));
            string[] labels={"참가자","가이드","크레딧"};
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                var button=VillageUiElements.Button(Hud,box.transform,labels[i],6f+i*98f,12f,94f,34f);
                button.Bind(labels[i],()=>{infoPage=index;RefreshInformation();});
            }
            information=VillageUiElements.Label("Information",box.transform,style,14f,60f,276f,496f,16f,Ink,wrap:true);
            information.richText=false;
            Locale.BindLabels(root.gameObject);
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
            if(information==null)return;
            information.text=infoPage switch
            {
                0=>Locale.Text(Game.SessionName)+(Locale.English ? "\n\nPlayers online " : "\n\n현재 입장 인원 ")+Game.PresentPlayerNames().Length+(Locale.English ? "\n\n" : "명\n\n")+string.Join("\n",Game.PresentPlayerNames()),
                1=>ControlGuide(),
                _=>"Workerborn\n\n게임 디자인 및 제작: Workerborn 프로젝트\n\n사용 에셋\nP09 Modular Humanoid\nSynty Polygon Nature\nPureNature Meadows\nMagica Cloth 2\nlilToon\nCOZY Weather\nFlat Kit\n\nPowered by Unity"
            };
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
            if (Selected == Tab.System && infoPage != 2 && Time.unscaledTime >= nextInfoRefresh)
            {
                nextInfoRefresh = Time.unscaledTime + 1f;
                RefreshInformation();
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
                case Tab.System:system?.Refresh();settings?.Refresh();RefreshInformation();break;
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
            private readonly TMP_Text template, ap, name, rankLabel, description;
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
                VillageUiElements.Label("Skill header",list.transform,style,12f,8f,410f,28f,22f,Ink).text="스킬";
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
                    filters[i].Bind(labels[i],()=>{category=value;selected=null;previewRank=0;Refresh();});
                }
                var viewport=VillageUiElements.Panel("Skill viewport",list.transform,10f,90f,412f,474f,new Color(.12f,.19f,.23f,.15f));
                viewport.gameObject.AddComponent<RectMask2D>();
                grid=VillageUiElements.Rect("Learned skills",viewport.transform,0,0,412,474);
                var scroll=list.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport.rectTransform;scroll.content=grid;scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;
                var detail=VillageUiElements.Panel("Skill description",parent,x+444f,0f,372f,574f,new Color32(237, 222, 189, 255));
                detailIcon=VillageUiElements.Panel("Selected skill icon",detail.transform,16f,16f,62f,62f,Color.white,false);
                detailIcon.preserveAspect=true;
                name=VillageUiElements.Label("Skill name",detail.transform,style,90f,17f,267f,34f,22f,Ink);
                rankLabel=VillageUiElements.Label("Rank",detail.transform,style,16f,91f,340f,22f,17f,Ink,TextAlignmentOptions.Center);
                var bar=VillageUiElements.Panel("Rank bar",detail.transform,16f,119f,340f,25f,new Color(.12f,.19f,.26f));
                fill=Fill("Rank fill",bar.transform,new Color(.16f,.54f,.48f));
                preview=Fill("Rank preview",bar.transform,new Color(.91f,.69f,.31f,.85f));
                VillageUiElements.Label("Rank minimum",detail.transform,style,16f,147f,80f,20f,13f,Ink).text="0";
                VillageUiElements.Label("Rank maximum",detail.transform,style,276f,147f,80f,20f,13f,Ink,TextAlignmentOptions.TopRight).text="100";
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
                    VillageUiElements.Place(cell.Back.rectTransform,4f+(index%3)*136f,4f+(index/3)*104f,130f,98f);
                    cell.Name.text=state.Rules.Skill(skill).Name;
                    cell.Rank.text=SkillProgression.RankLabel(state.RankOf(skill));
                    cell.Icon.sprite=game.Settings.FindSkill(skill)?.Icon;
                    cell.Icon.enabled=cell.Icon.sprite!=null;
                    selectionVisible|=selected==skill;
                    index++;
                }
                for(int i=index;i<cells.Count;i++)cells[i].Back.gameObject.SetActive(false);
                grid.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(474f,Mathf.CeilToInt(index/3f)*104f+8f));
                if(!selectionVisible){selected=index>0?cells[0].Skill:(SkillId?)null;previewRank=0;}
                for (int i = 0; i < index; i++)
                {
                    var cell = cells[i];
                    bool active = cell.Skill == selected;
                    cell.Back.overrideSprite = active ? hud.Library.activeTab : null;
                    cell.Name.color = cell.Rank.color = active ? Ink : Color.white;
                }
                if(!selected.HasValue)
                {
                    name.text="습득한 스킬 없음";detailIcon.enabled=false;
                    rankLabel.text="";description.text="스킬을 배우면 이곳에 표시됩니다.";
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
            private readonly List<QuestProgress> progress=new List<QuestProgress>();
            private readonly List<Row> rows=new List<Row>();
            internal QuestList(VillagePrototype game,VillageHud hud,TMP_Text style,Transform parent)
            {
                this.game=game;this.hud=hud;
                var root=VillageUiElements.Panel("Quest list",parent,0,0,402,574,new Color32(237, 222, 189, 255));
                VillageUiElements.Label("Quest header",root.transform,style,10,6,380,30,22,Ink).text="퀘스트";
                var viewport=VillageUiElements.Panel("Quest viewport",root.transform,10,42,382,520,new Color(.12f,.19f,.23f,.12f));
                viewport.gameObject.AddComponent<RectMask2D>();content=VillageUiElements.Rect("Quests",viewport.transform,0,0,382,520);
                var scroll=root.gameObject.AddComponent<ScrollRect>();scroll.content=content;scroll.viewport=viewport.rectTransform;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            }
            internal void Refresh()
            {
                game.ReadQuestProgress(progress);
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
                content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(520f,y));
            }
        }

    }

}
