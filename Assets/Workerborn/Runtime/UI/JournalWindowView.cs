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
        private RenderTexture preview;
        private TMP_Text equipmentHint;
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
                case "progress": tab = Tab.Progress; return true;
                case "system": case "settings": tab = Tab.System; return true;
                default: tab = Tab.Character; return id == "journal";
            }
        }

        internal static JournalWindowView Create(VillageHud hud)
        {
            var root = new GameObject("Journal", typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(hud.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2(Width,Height);
            rect.anchoredPosition = Vector2.zero;
            var view = root.AddComponent<JournalWindowView>();
            view.art = VillageUiElements.Rect("Journal artwork",rect,0,0,Width,Height);
            view.art.anchorMin = view.art.anchorMax = view.art.pivot = new Vector2(.5f, .5f);
            view.art.anchoredPosition = Vector2.zero;
            var background = VillageUiElements.AddGraphic<Image>(view.art);
            VillageUiElements.Bubble(background,hud.Library);
            var close = VillageUiElements.Button(hud,view.art,"Close journal",Width-92f,12f,76f,34f);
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
            string[] titles={"스텟 · 스킬","소지품","퀘스트 · 지도","세계 일지","조리법","마을 수첩","시스템"};
            for(int i=0;i<tabs.Length;i++)
            {
                Tab tab=(Tab)i;
                tabs[i]=VillageUiElements.Button(hud,art,titles[i],28f+i*152f,12f,143f,34f);
                panels[i]=VillageUiElements.Rect(titles[i]+" panel", art,16f,60f,Width-32f,Height-76f);
                panels[i].gameObject.SetActive(false);
                tabs[i].Bind(titles[i],()=>Select(tab));
            }
            Locale.BindLabels(art.gameObject);
            Fit();
        }

        internal void Select(Tab tab)
        {
            if (Hud.IsShopOpen && tab != Tab.Inventory) return;
            if (Selected == Tab.Inventory && tab != Tab.Inventory) Hud.LeaveInventory();
            Selected=tab;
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
                tabs[i].ShowTab(i == index, Hud.Library.activeTab);
            }
            Refresh();
        }

        private void BuildInventory()
        {
            var root = panels[(int)Tab.Inventory];
            Inventory = Embedded<InventoryWindowView>("inventory", root, 0, 70, 860, 350);
            Hud.RegisterInventory(Inventory);
            equipmentHint = VillageUiElements.Label("Item controls", root, style, 12, 452, 846, 64, 17, Slate,
                TextAlignmentOptions.Center, wrap: true);
            equipmentHint.text = "장비를 선택하면 착용한 모습을 확인할 수 있습니다.\n아이템을 든 채로 모닥불이나 동료를 클릭하면 건넬 수 있습니다.";
            var frame = VillageUiElements.Panel("Dressing mirror", root, 866, 0, 302, 570, new Color(.28f,.38f,.41f));
            var portrait = VillageUiElements.AddGraphic<RawImage>(VillageUiElements.Rect("Equipped character",
                frame.transform, 2, 2, 298, 566));
            portrait.raycastTarget = false;
            preview = new RenderTexture(448, 850, 24) { name = "Equipment preview" };
            portrait.texture = preview;
            var cameraObject = new GameObject("Equipment portrait");
            cameraObject.transform.SetParent(frame.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.cullingMask = 1 << 10;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.38f,.49f,.51f);
            camera.orthographic = true;
            camera.orthographicSize = 1.16f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 7f;
            camera.targetTexture = preview;
            cameraObject.AddComponent<NpcPortrait>().Initialize(camera, Game.PlayerActor);
        }

        private void OnDestroy()
        {
            if (preview != null) Destroy(preview);
        }

        internal void SetTradeLayout(bool trading)
        {
            if (Inventory == null) return;
            Inventory.Rect.localScale = Vector3.one * (trading ? .82f : .92f);
            Inventory.Rect.anchoredPosition = new Vector2(trading ? 48 : 4, trading ? -4 : -70);
            equipmentHint.gameObject.SetActive(!trading);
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
            Vector2 size=Hud.CanvasRect.rect.size;
            Rect.localScale=Vector3.one*Mathf.Clamp(Mathf.Min((size.x-32f)/Width,(size.y-32f)/Height),.25f,1f);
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
                ap=VillageUiElements.Label("AP",list.transform,style,12f,10f,410f,28f,17f,Ink,TextAlignmentOptions.TopRight);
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
                ap.text=$"AP {state.AP:N0}";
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
