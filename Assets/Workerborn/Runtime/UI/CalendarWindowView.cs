using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class CalendarWindowView : VillageWindowView
    {
        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text status;
        [SerializeField] private RectTransform choices;
        [SerializeField] private ScrollRect scroll;
        private sealed class DateCell
        {
            internal Image Background;
            internal TMP_Text Number;
            internal CalendarGlyph Festival;
            internal UiHoverHint Hint;
        }
        private TMP_Text needsText;
        private TMP_Text brightHeading, darkHeading;
        private readonly DateCell[] cells = new DateCell[SeasonalCalendarRules.MonthLength];
        private readonly List<CharacterNeed> needs = new List<CharacterNeed>();
        private int year, month;
        private float nextRefresh;
        private static readonly Color Bright = new Color(.94f,.74f,.32f);
        private static readonly Color Dark = new Color(.66f,.48f,.91f);
        private static readonly Color Cell = new Color(.17f,.24f,.31f,.94f);

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var navigation = new GameObject("Month navigation", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            navigation.transform.SetParent(choices, false);
            var layout = navigation.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 7f;
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            navigation.GetComponent<LayoutElement>().preferredHeight = 34f;
            AddButton("이전 달", () => Move(-1));
            AddButton("오늘", Today);
            AddButton("다음 달", () => Move(1));
            brightHeading = CreateFortnight(0, Bright);
            darkHeading = CreateFortnight(15, Dark);
            needsText = Instantiate(status, choices);
            needsText.name = "Current needs";
            needsText.gameObject.SetActive(true);
            needsText.alignment = TextAlignmentOptions.TopLeft;
            needsText.enableAutoSizing = false;
            needsText.fontSize = 16f;
            needsText.gameObject.AddComponent<LayoutElement>();
            Today();

            void AddButton(string label, System.Action action)
            {
                var button = Instantiate(Hud.Library.ActionButton, navigation.transform);
                button.Bind(label, action);
                DisableButtonSelection(button.GetComponent<Button>());
            }
        }

        private TMP_Text CreateFortnight(int offset, Color tint)
        {
            var root = VillageUiElements.Rect("Fortnight " + offset, choices, 0f,0f,432f,184f);
            root.gameObject.AddComponent<LayoutElement>().preferredHeight = 184f;
            var heading = VillageUiElements.Label("Fortnight heading", root, status, 6f,0f,420f,25f,17f,tint);
            for (int i=0;i<15;i++)
            {
                var background = VillageUiElements.Panel("Date " + (offset+i+1), root, 6f+i%5*85f,28f+i/5*51f,80f,46f,Cell);
                var number = VillageUiElements.Label("Day",background.transform,status,4f,2f,40f,40f,18f,Color.white,TextAlignmentOptions.Center);
                var iconRect = VillageUiElements.Rect("Festival icon",background.transform,48f,10f,26f,26f);
                var glyph = VillageUiElements.AddGraphic<CalendarGlyph>(iconRect);
                glyph.Configure(CalendarGlyph.Kind.Festival);
                glyph.raycastTarget=false;
                cells[offset+i]=new DateCell { Background=background,Number=number,Festival=glyph,
                    Hint=background.gameObject.AddComponent<UiHoverHint>() };
            }
            return heading;
        }

        private void Today()
        {
            var date = Game.State.Date;
            year = date.Year;
            month = date.Month;
            Refresh();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void Move(int delta)
        {
            int index = Mathf.Max(0, (year - 1) * SeasonalCalendarRules.MonthsPerYear + month - 1 + delta);
            year = index / SeasonalCalendarRules.MonthsPerYear + 1;
            month = index % SeasonalCalendarRules.MonthsPerYear + 1;
            Refresh();
        }

        private void Update()
        {
            if (IsOpen && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + .5f;
                Refresh();
            }
        }

        public override void Refresh()
        {
            if (Game == null || year < 1 || cells[0] == null)
                return;
            var state = Game.State;
            var calendar = state.Rules.Calendar;
            var today = state.Date;
            var first = new VillageDate(year,month,1);
            var second = new VillageDate(year,month,16);
            heading.text = $"{year}년 {month}월 · {first.HalfYearName} 반년";
            status.text = $"오늘: {today.Title} · {TitleSettingsView.Temperature(state.OutdoorTemperature)}";
            brightHeading.text = "밝은 보름 · " + first.SeasonName;
            darkHeading.text = "어두운 보름 · " + second.SeasonName;
            int start=calendar.MonthStart(year,month);
            for (int i=0;i<cells.Length;i++)
            {
                var date=new VillageDate(year,month,i+1);
                var cell=cells[i];
                bool current=today.Year==year && today.Month==month && today.DayOfMonth==i+1;
                cell.Background.color=current ? new Color(.25f,.43f,.49f) : Cell;
                cell.Number.text=date.DayOfSeason.ToString();
                cell.Number.color=current ? Bright : Color.white;
                cell.Festival.gameObject.SetActive(date.IsFestival);
                if(date.IsFestival)cell.Festival.Festival(date.Festival);
                var hint=new StringBuilder(date.Title).Append(" · ").Append(date.FortnightName);
                if(date.IsFestival)hint.AppendLine().Append(date.FestivalName);
                foreach(var entry in Game.Settings.CalendarEvents)
                    if(entry!=null && start+i>0 && entry.OccursOn(start+i,calendar) &&
                        !(date.IsFestival && entry.Title==date.SeasonName+" 축제"))
                        hint.AppendLine().Append(entry.Title);
                if (start+i>0 && calendar.IsFestivalDemandDay(start+i))hint.AppendLine().Append("축제 준비 물품 수요 증가");
                cell.Hint.Text=hint.ToString();
            }

            state.ReadNeeds(needs);
            var text=new StringBuilder("현재 욕구");
            foreach(var need in needs)
                text.AppendLine().Append(need.Satisfaction<need.Rule.complainBelow
                    ? $"<color=#F1AB89>{need.Rule.title}  {need.Satisfaction:P0}</color>"
                    : $"{need.Rule.title}  {need.Satisfaction:P0}");
            needsText.text=text.ToString();
            needsText.GetComponent<LayoutElement>().preferredHeight=needsText.GetPreferredValues(needsText.text).y+6f;
        }
    }
}
