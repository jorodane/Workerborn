using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed class CharacterWindowView : VillageWindowView
    {
        private StatusEffectRow effects;
        [SerializeField] private TMP_Text identity;
        [SerializeField] private TMP_Text level;
        [SerializeField] private TMP_Text health;
        [SerializeField] private TMP_Text stamina;
        [SerializeField] private TMP_Text gold;
        [SerializeField] private TMP_Text statistics;
        [SerializeField] private TMP_Text attributes;
        [SerializeField] private Image staminaBar;
        [SerializeField] private Image experienceBar;
        [SerializeField] private HealthBarView healthBar;
        [SerializeField] private Button strength;
        [SerializeField] private Button dexterity;
        [SerializeField] private Button knowledge;
        [SerializeField] private Button grit;
        [SerializeField] private Button digestion;

        private readonly TMP_Text[] values = new TMP_Text[5];
        private readonly List<CharacterNeed> needs = new();
        private readonly List<TMP_Text> needLabels = new();
        private TMP_Text life, levelLabel, fullness, total;
        private Image foodBar, overflow;
        private RectTransform body;
        private Button[] buttons;
        private float nextNeedsUpdate;
        private int vision = -1;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var card = hud.StatusCard;
            Rect.sizeDelta = new Vector2(340, 574);
            GetComponent<Image>().sprite = card.GetComponent<Image>().sprite;
            transform.Find("Title bar").gameObject.SetActive(false);
            body = (RectTransform)identity.transform.parent;
            Place(body, 13, 8, 314, 558);
            Format(identity, 0, 0, 314, 27, 20, TextAlignmentOptions.Left);
            identity.fontStyle |= FontStyles.Bold;
            life = Text("Life", 0, 26, 314, 21, 14);
            Divider(50);

            levelLabel = Meter("Star", "Lv.1", "경험치", 57, level, experienceBar);
            Meter("Heart", "HP", "생명력", 83, health, null);
            Meter("Energy", "SP", "스태미나", 109, stamina, staminaBar);
            fullness = Text("Fullness", 0, 0, 220, 22, 15);
            foodBar = Panel("Fullness bar", body, 0, 0, 0, 0, Color.white, false);
            Meter("Bread", "FOOD", "포만도", 135, fullness, foodBar);
            overflow = Panel("Fullness overflow bar", foodBar.transform.parent, 0, 0, 0, 0, Color.white, false);
            card.StyleMeter(overflow, "Overflow");
            TrailArt.Stretch(overflow.rectTransform, 1);

            // AP belongs to skill upgrades. The plus buttons spend attribute points.
            TrailArt.Icon(body, "Coin", 0, 164, 21);
            Format(gold, 25, 161, 153, 26, 16, TextAlignmentOptions.Left);
            gold.color = TrailArt.Gold;
            total = Text("Total level", 178, 161, 136, 26, 14, TextAlignmentOptions.Right);
            Divider(191);
            Text("Attributes heading", 0, 194, 125, 27, 17).text = "능력치";
            Format(attributes, 125, 194, 189, 27, 16, TextAlignmentOptions.Right);
            attributes.color = TrailArt.Gold;
            buttons = new[] { strength, dexterity, knowledge, grit, digestion };
            Attribute(0, LifeAttribute.Strength, "힘", "힘 1당 공격 피해가 1 증가합니다.");
            Attribute(1, LifeAttribute.Dexterity, "솜씨", "솜씨 5당 채집에 필요한 스태미나가 1 감소합니다.");
            Attribute(2, LifeAttribute.Knowledge, "지능", "지능 5당 채집 경험치가 1 증가합니다.");
            Attribute(3, LifeAttribute.Grit, "근성", "배가 고파도 유지되는 최소 스태미나 한도가 늘어납니다.");
            Attribute(4, LifeAttribute.Digestion, "소화", "소화 1당 음식 소화 속도가 2% 증가합니다.");

            Divider(381);
            var row = VillageUiElements.Rect("Status effects", body, 0, 388, 428, 63);
            row.localScale = Vector3.one * (314f / 428f);
            effects = new StatusEffectRow(game, row, statistics, detailed: true);
            Divider(436);
            Text("Needs heading", 0, 439, 314, 23, 16).text = "현재 욕구";
            Format(statistics, 0, 522, 314, 36, 13, TextAlignmentOptions.Left);

            TMP_Text Meter(string icon, string caption, string hint, int y, TMP_Text value, Image fill)
            {
                var badge = TrailArt.Icon(body, icon, 0, y, 22);
                if (icon == "Star") badge.sprite = card.LevelStar;
                var label = Text(caption + " label", 29, y, 60, 22, 15);
                label.text = caption;
                label.color = TrailArt.Gold;
                if (fill == null)
                    Place((RectTransform)healthBar.transform, 88, y, 226, 22);
                else
                {
                    var back = Panel(caption + " track", body, 88, y, 226, 22, Color.white, false);
                    back.sprite = card.MeterBackground.sprite;
                    back.type = card.MeterBackground.type;
                    fill.transform.SetParent(back.transform, false);
                    card.StyleMeter(fill, caption);
                    TrailArt.Stretch(fill.rectTransform, 1);
                }
                Format(value, 88, y, 226, 22, 15, TextAlignmentOptions.Center);
                value.transform.SetAsLastSibling();
                foreach (Graphic target in new Graphic[] { badge, label, value })
                {
                    target.raycastTarget = true;
                    TrailArt.Hint(target, hint);
                }
                return label;
            }

            void Attribute(int i, LifeAttribute stat, string caption, string hint)
            {
                float y = 224 + i * 31;
                var strip = Panel(stat + " row", body, 0, y, 228, 29, new Color(0, .06f, .08f, i % 2 == 0 ? .20f : .08f));
                TrailArt.Hint(strip, hint);
                TrailArt.Icon(strip.transform, stat.ToString(), 4, 2, 25);
                Label("Name", strip.transform, identity, 39, 0, 105, 29, 16, Color.white, TextAlignmentOptions.Left).text = caption;
                values[i] = Label("Value", strip.transform, identity, 146, 0, 70, 29, 17, TrailArt.Gold, TextAlignmentOptions.Right);
                var button = buttons[i];
                Place((RectTransform)button.transform, 235, y, 79, 29);
                var label = button.GetComponentInChildren<TMP_Text>(true);
                TrailArt.Stretch(label.rectTransform);
                label.text = "+1";
                label.alignment = TextAlignmentOptions.Center;
                button.onClick.AddListener(() => { game.Perform(() => game.State.TrySpendAttribute(stat)); Refresh(); });
            }
        }

        private void Divider(float y) => Panel("Rule", body, 0, y, 314, 1, new Color(.95f, .76f, .41f, .56f), false);
        private TMP_Text Text(string id, float x, float y, float width, float height, float size,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left) =>
            Label(id, body, identity, x, y, width, height, size, Color.white, alignment);

        private static void Format(TMP_Text label, float x, float y, float width, float height, float size, TextAlignmentOptions align)
        {
            Place(label.rectTransform, x, y, width, height);
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 11;
            label.enableAutoSizing = true;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = align;
        }

        public override void Refresh()
        {
            var s = Game.State;
            identity.text = Game.LegendPlayerName;
            life.text = $"{s.Era}시대  ·  {s.Life}번째 생  ·  {s.LifeDay}일째";
            levelLabel.text = $"Lv.{s.Level}";
            bool atLimit = s.Level == VillageState.LevelLimit;
            level.text = atLimit ? "최고 레벨" : $"{s.Experience:N0} / {s.NextLevelExperience:N0}";
            total.text = $"누적 레벨  {s.TotalLevel:N0}";
            gold.text = $"{s.Money} Gold";
            experienceBar.fillAmount = atLimit ? 1f : (float)s.Experience / s.NextLevelExperience;
            attributes.text = $"배분 가능  {s.AttributePoints}";
            values[0].SetText("{0:0}", s.Strength);
            values[1].SetText("{0:0}", s.Dexterity);
            values[2].SetText("{0:0}", s.Knowledge);
            values[3].SetText("{0:0}", s.Grit);
            values[4].SetText("{0:0}", s.Digestion);
            foreach (var button in buttons)
                UiActionView.SetAvailability(button, s.AttributePoints > 0 ? null : "배분할 능력치 포인트가 없습니다.");
            string farm = s.FarmAvailable ? $"{s.FarmLevel}단계" : "건설 예정";
            statistics.text = $"채집 경력  {s.LifetimeHarvests:N0}회    ·    아르바이트  {s.Career:N0}회\n마을 농장  {farm}    ·    최대 스태미나  {s.WellFedStaminaLimit}";
            RefreshVitals(s);
            RefreshNeeds(s);
        }

        private void LateUpdate()
        {
            if (!IsOpen || Game == null || Game.State == null) return;
            RefreshVitals(Game.State);
            if (Time.unscaledTime >= nextNeedsUpdate) RefreshNeeds(Game.State);
        }

        private void RefreshVitals(VillageState state)
        {
            if (vision != VideoPreferences.VisionMode)
            {
                vision = VideoPreferences.VisionMode;
                Hud.StatusCard.StyleMeter(staminaBar, "SP");
            }
            effects.Refresh(state);
            healthBar.SetValue(state.Health, state.HealthLimit);
            health.SetText("{0:0} / {1:0}", state.Health, state.HealthLimit);
            stamina.SetText("{0:0} / {1:0}", state.Energy, state.StaminaLimit);
            staminaBar.fillAmount = state.StaminaFill;
            fullness.SetText("{0:0} / {1:0}", state.Fullness, state.FullnessLimit);
            foodBar.fillAmount = state.NormalFullnessFill;
            overflow.fillAmount = state.Overeating;
        }

        private void RefreshNeeds(VillageState state)
        {
            nextNeedsUpdate = Time.unscaledTime + .5f;
            state.ReadNeeds(needs);
            int rows = Mathf.Max(3, (needs.Count + 1) / 2);
            for (int i = 0; i < needs.Count; ++i)
            {
                if (i == needLabels.Count) needLabels.Add(Text("Need", 0, 0, 150, 20, 14));
                var need = needs[i];
                var label = needLabels[i];
                Format(label, i % 2 * 157, 462 + i / 2 * (59f / rows), 155, 59f / rows, 14, TextAlignmentOptions.Left);
                label.color = need.Satisfaction < need.Rule.complainBelow ? new Color32(255, 172, 134, 255) : Color.white;
                label.text = $"{need.Rule.title}  {need.Satisfaction:P0}";
            }
            for (int i = 0; i < needLabels.Count; ++i) needLabels[i].gameObject.SetActive(i < needs.Count);
        }

        private void OnDisable() => healthBar.ClearValue();
    }
}
