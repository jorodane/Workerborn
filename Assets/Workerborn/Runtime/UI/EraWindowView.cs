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
        private int lastCharacterLimit;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            vote.onClick.AddListener(() => Game.PerformWorld(CampaignAction.VoteForEra, value: Game.EraStatus.voted ? 0 : 1));
            participate.onClick.AddListener(() => Game.PerformWorld(CampaignAction.ParticipateInEra, value: Game.EraStatus.optedIn ? 0 : 1));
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
                    Hud.ShowToast($"캐릭터 정원은 1명부터 {WorldCapacity.MaxCharacters}명까지 설정할 수 있습니다.");
            });
        }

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
            string progress = s.CanAdvanceEra ? "시대 퀘스트 완료" : "시대 퀘스트 진행 중";
            summary.text = $"{s.Era}시대   ›   {s.Era + 1}시대   ·   {progress}\n환생 참여 여부와 관계없이 소지품·장비·골드와 마을 비축량이 초기화됩니다.";
            voting.text = status == null ? "전환에 동의" : $"전환 동의 {status.votes}/{status.connected}" + (status.voted ? " · 동의 취소" : "");
            UiActionView.SetAvailability(vote, blocked);
            UiActionView.SetAvailability(participate, blocked ?? (announced ? null : "예고된 시대 전환이 없습니다."));
            participation.text = status?.optedIn == true ? "예고된 환생에 참여 중" : "예고된 환생에 참여";
            days.gameObject.SetActive(operatorControls);
            announce.gameObject.SetActive(operatorControls);
            UiActionView.SetAvailability(announce, blocked);
            cancel.gameObject.SetActive(operatorControls);
            UiActionView.SetAvailability(cancel, announced ? null : "취소할 예고가 없습니다.");
            characterLimitControls.SetActive(operatorControls);
            if (status != null)
            {
                roster.text = $"생성된 캐릭터 {status.createdCharacters}/{status.characterLimit}명  ·  동시 접속 {status.connected}/{WorldCapacity.MaxConnections}명\n" +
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
                countdown.text = $"예고된 전환까지 {date.Days}일 {date.Hours:00}시간 {date.Minutes:00}분";
            }
            else
                countdown.text = "시대 전환 예고 없음";
        }
    }
}
