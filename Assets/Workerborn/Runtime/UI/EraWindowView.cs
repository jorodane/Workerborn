using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class EraWindowView : VillageWindowView
    {
        [SerializeField] private TMP_Text summary;
        [SerializeField] private TMP_Text voting;
        [SerializeField] private TMP_Text participation;
        [SerializeField] private TMP_Text countdown;
        [SerializeField] private Button vote;
        [SerializeField] private Button participate;
        [SerializeField] private Button announce;
        [SerializeField] private Button cancel;
        [SerializeField] private TMP_InputField days;
        [SerializeField] private TMP_Text roster;
        [SerializeField] private GameObject characterLimitControls;
        [SerializeField] private TMP_InputField characterLimit;
        [SerializeField] private Button applyCharacterLimit;
        private TMP_Text consent, operatorHint, participationHint;
        private RectTransform voteFill;
        private int lastCharacterLimit;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            JournalIllustration.Place(Rect, JournalScene.Dawn, 20, 110, 438, 152);
            VillageUiElements.Panel("Rule", Rect, 18, 97, 904, 1, TrailArt.Gold, false);
            TrailArt.Icon(Rect, "Diary", 22, 281, 26);
            Label("Roster heading", 56, 274, 394, 40, 20, TrailArt.Gold).text = "월드 현황";
            Label("Reset terms", 23, 382, 434, 72, 16, new Color32(255, 214, 149, 255)).text =
                "참여 여부와 관계없이 시대가 바뀌면 소지품, 장비, 골드와 마을 비축량이 초기화됩니다.";
            operatorHint = Label("Management hint", 23, 477, 434, 66, 16, UiActionView.Ink(false));
            operatorHint.text = "방장과 운영자는 전환을 예고하고 캐릭터 정원을 변경할 수 있습니다.";

            var ballot = VillageUiElements.Panel("Ballot", summary.transform.parent, 480, 110, 442, 444,
                new Color32(8, 30, 36, 160), false);
            ballot.transform.SetAsFirstSibling();
            TrailArt.Icon(Rect, "Star", 501, 132, 24);
            consent = Label("Consent", 533, 123, 368, 40, 20, TrailArt.Gold);
            VillageUiElements.Panel("Vote track", Rect, 500, 170, 402, 10, TrailArt.Ink, false);
            voteFill = VillageUiElements.Panel("Votes", Rect, 500, 170, 0, 10, TrailArt.Gold, false).rectTransform;
            VillageUiElements.Panel("Schedule rule", Rect, 500, 258, 402, 1, new Color32(183, 157, 105, 161), false);
            participationHint = Label("My choice", 500, 464, 402, 66, 16, TrailArt.Gold);
            countdown.color = TrailArt.Gold;
            Locale.BindLabels(gameObject);
            vote.onClick.AddListener(() =>
            {
                if (Game.EraStatus is { } status)
                    Game.PerformWorld(CampaignAction.VoteForEra, value: status.voted ? 0 : 1);
            });
            participate.onClick.AddListener(() =>
            {
                if (Game.EraStatus is { deadline: > 0 } status)
                    Game.PerformWorld(CampaignAction.ParticipateInEra, value: status.optedIn ? 0 : 1);
            });
            announce.onClick.AddListener(() =>
            {
                if (int.TryParse(days.text, out int duration) && duration >= 1 && duration <= 365)
                    Game.PerformWorld(CampaignAction.AnnounceEra, value: duration);
                else
                    Hud.ShowToast("예고 기간은 게임 내 시간으로 1일부터 365일까지 설정할 수 있습니다.");
            });
            cancel.onClick.AddListener(() => Game.PerformWorld(CampaignAction.CancelAnnouncement));
            applyCharacterLimit.onClick.AddListener(() =>
            {
                if (int.TryParse(characterLimit.text, out int limit) && WorldCapacity.IsValid(limit))
                    Game.PerformWorld(CampaignAction.SetCharacterLimit, value: limit);
                else
                    Hud.ShowToast(string.Format(Locale.Text("캐릭터 정원은 1명부터 {0}명까지 설정할 수 있습니다."), WorldCapacity.MaxCharacters));
            });
        }

        private TMP_Text Label(string name, float x, float y, float width, float height, float size, Color color) =>
            VillageUiElements.Label(name, Rect, summary, x, y, width, height, size, color, TextAlignmentOptions.Left, true);

        private float nextRefresh;

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
                return;
            nextRefresh = Time.unscaledTime + .25f;
            Refresh();
        }

        public override void Refresh()
        {
            if (Game == null)
                return;
            var s = Game.State;
            var status = Game.EraStatus;
            string blocked = status == null ? "아직 서버에서 시대 정보를 받지 못했습니다." :
                !s.CanAdvanceEra ? "먼저 시대 목표를 달성해야 합니다." : null;
            bool announced = status != null && status.deadline > 0;
            bool operatorControls = status?.canAnnounce == true;
            string progress = Locale.Text(s.CanAdvanceEra ? "시대 퀘스트 완료" : "시대 퀘스트 진행 중");
            summary.text = Locale.English ? $"Era {s.Era}   ›   Era {s.Era + 1}   ·   {progress}"
                : $"{s.Era}시대   ›   {s.Era + 1}시대   ·   {progress}";
            consent.text = Locale.Text("전환 동의") + $"   {status?.votes ?? 0} / {status?.connected ?? 0}";
            float ratio = status?.connected > 0 ? Mathf.Clamp01((float)status.votes / status.connected) : 0;
            voteFill.sizeDelta = new Vector2(402 * ratio, 10);
            bool voted = status?.voted == true;
            bool joined = announced && status.optedIn;
            voting.text = Locale.Text(voted ? "동의함  ·  동의 취소" : "전환에 동의");
            participation.text = Locale.Text(joined ? "참여 중  ·  참여 취소" : "예고된 환생에 참여");
            UiActionView.ShowChoice(vote, voting, Hud.Library.activeTab, voted);
            UiActionView.ShowChoice(participate, participation, Hud.Library.activeTab, joined);
            UiActionView.SetAvailability(vote, Locale.Text(blocked));
            UiActionView.SetAvailability(participate, Locale.Text(blocked ?? (announced ? null : "예고된 시대 전환이 없습니다.")));
            days.gameObject.SetActive(operatorControls);
            announce.gameObject.SetActive(operatorControls);
            UiActionView.SetAvailability(announce, Locale.Text(blocked));
            cancel.gameObject.SetActive(operatorControls);
            UiActionView.SetAvailability(cancel, announced ? null : Locale.Text("취소할 예고가 없습니다."));
            characterLimitControls.SetActive(operatorControls);
            operatorHint.gameObject.SetActive(!operatorControls);
            participationHint.gameObject.SetActive(!operatorControls);
            if (!operatorControls)
                participationHint.text = Locale.Text(blocked ?? (!announced ? "전환 예고가 올라오면 참여를 선택할 수 있습니다."
                    : joined ? "예고된 시각에 접속해 있어야 환생할 수 있습니다." : "예고된 환생에 참여하려면 위에서 참여를 선택하세요."));
            if (status != null)
            {
                roster.text = Locale.English
                    ? $"Characters {status.createdCharacters}/{status.characterLimit}   ·   {status.connected}/{WorldCapacity.MaxConnections} online\n" +
                        $"Era target based on {status.requirementCharacters} characters"
                    : $"생성된 캐릭터 {status.createdCharacters}/{status.characterLimit}명  ·  동시 접속 {status.connected}/{WorldCapacity.MaxConnections}명\n" +
                        $"현재 시대 요구량 기준 {status.requirementCharacters}명";
                if (!characterLimit.isFocused && lastCharacterLimit != status.characterLimit)
                {
                    lastCharacterLimit = status.characterLimit;
                    characterLimit.SetTextWithoutNotify(lastCharacterLimit.ToString());
                }
            }
            else
                roster.text = "";
            if (announced)
            {
                var date = TimeSpan.FromMinutes(Math.Max(0, Math.Ceiling(status.deadline - s.WorldMinute)));
                countdown.text = Locale.English ? $"Time left   {date.Days}d {date.Hours:00}h {date.Minutes:00}m"
                    : $"예고된 전환까지 {date.Days}일 {date.Hours:00}시간 {date.Minutes:00}분";
            }
            else
                countdown.text = Locale.Text("시대 전환 예고 없음");
        }
    }
}
