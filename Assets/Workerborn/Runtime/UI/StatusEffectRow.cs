using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // Both the compact HUD and the character sheet use the same live effects.
    internal sealed class StatusEffectRow
    {
        private sealed class Slot
        {
            internal Image Disc, Ring;
            internal TMP_Text Seconds;
            internal UiHoverHint Hint;
        }

        private readonly RectTransform row;
        private readonly VillagePrototype game;
        private readonly Slot warmth, rest, burn, sinking;
        private readonly TMP_Text heading;

        internal StatusEffectRow(VillagePrototype game, RectTransform parent, TMP_Text style, bool detailed = false)
        {
            this.game = game;
            row = parent;
            if (detailed)
                heading = Label("Active effects", row, style, 0, 0, 200, 44, 18, style.color, TextAlignmentOptions.Left);
            warmth = Create("따뜻함", TrailArt.Get("Warmth"), true,
                $"생명력 회복 속도 +{VillageState.WarmHealth}/s\n스태미나 회복 속도 +{VillageState.WarmStamina}/s\n" +
                "불 옆에서 몸을 녹였다. 피로가 가시는 기분이다.");
            rest = Create("휴식함", TrailArt.Get("Rest"), true,
                $"불을 떠나도 따뜻함 유지 · {VillageState.RestDuration}초\n" +
                $"불 옆에 {VillageState.RestDelay}초간 앉아 쉬었다. 온기가 남아 있다.", timed: true);
            burn = Create("불이 붙음", TrailArt.Get("Flame"), false,
                $"생명력 -{VillageState.BurnDamage}/s\n따뜻함으로 인한 회복 중단\n" +
                $"불길을 벗어나면 {VillageState.BurnDuration}초 뒤에 꺼진다.", timed: true);

            sinking = Create("발 빠짐", TrailArt.Get("Boots"), false,
                $"달리기 불가  ·  최대 평균 속도 {SoftGround.MaxMeanSpeed:0.00}m/s\n" +
                "발이 무릎까지 빠져 한 걸음씩 멈춰 균형을 잡는다. 얕은 곳으로 나오면 풀린다.");

            Slot Create(string name, Sprite sprite, bool beneficial, string description, bool timed = false)
            {
                var disc = Panel(name, row, 0, 0, 44, 44, timed ? new Color(.42f, .42f, .50f) : Color.white);
                disc.sprite = TrailArt.Get(beneficial
                    ? (timed ? "Boon" : "LastingBoon")
                    : (timed ? "Bane" : "LastingBane"));
                var ring = Panel("Time remaining", disc.transform, 0, 0, 44, 44, Color.white, false);
                ring.sprite = disc.sprite;
                ring.enabled = timed;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillClockwise = true;
                var icon = Panel("Icon", disc.transform, 9, 9, 26, 26, Color.white, false);
                icon.sprite = sprite;
                icon.preserveAspect = true;
                var seconds = Label("Seconds", disc.transform, style, -1, 41, 46, 22, 18.75f, Color.white, TextAlignmentOptions.Center);
                TrailArt.Outline(seconds);
                var hint = disc.gameObject.AddComponent<UiHoverHint>();
                hint.EffectIcon = sprite;
                hint.EffectName = name;
                hint.Text = description;
                if (detailed)
                {
                    var title = Label("Name", disc.transform, style, 45, 0, 41, 44, 12, style.color, TextAlignmentOptions.Left);
                    title.enableAutoSizing = true;
                    title.fontSizeMin = 9;
                    title.fontSizeMax = 12;
                    title.text = name;
                    title.raycastTarget = true;
                }
                return new Slot { Disc = disc, Ring = ring, Seconds = seconds, Hint = hint };
            }
        }

        internal bool Refresh(VillageState state)
        {
            int count = 0;
            Show(warmth, state.Warm ? float.PositiveInfinity : 0, 0);
            Show(rest, state.RestedSeconds, VillageState.RestDuration);
            Show(burn, state.BurningSeconds, VillageState.BurnDuration);
            Show(sinking, game.Worker.FeetSinking ? float.PositiveInfinity : 0, 0);
            if (heading != null) heading.text = count == 0 ? "현재 효과 없음" : "현재 효과";
            else row.gameObject.SetActive(count > 0);
            return count > 0;

            void Show(Slot slot, float remaining, int duration)
            {
                slot.Disc.gameObject.SetActive(remaining > 0);
                if (remaining <= 0) return;
                slot.Disc.rectTransform.anchoredPosition = new Vector2(heading != null ? 82 + 86 * count : 51 * count, 0);
                count++;
                slot.Seconds.enabled = duration > 0;
                slot.Ring.fillAmount = duration > 0 ? Mathf.Clamp01(remaining / duration) : 1f;
                string time = VillageState.EffectTime(remaining);
                if (slot.Seconds.text == time && slot.Hint.EffectTime != null) return;
                slot.Seconds.text = time;
                slot.Hint.EffectTime = duration == 0 ? time : time + "초";
            }
        }
    }
}
