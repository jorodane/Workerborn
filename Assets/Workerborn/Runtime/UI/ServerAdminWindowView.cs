using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ServerAdminWindowView : VillageWindowView
    {
        [SerializeField] private TMP_Text overview;
        [SerializeField] private TMP_Text capacity;
        [SerializeField] private TMP_InputField characterLimit;
        [SerializeField] private Button applyLimit;
        [SerializeField] private Button era;
        [SerializeField] private Button save;
        [SerializeField] private Button stop;
        [SerializeField] private RectTransform roster;
        [SerializeField] private UiActionView rosterRow;
        [SerializeField] private TMP_Text player;
        [SerializeField] private UiActionView ban;
        [SerializeField] private UiActionView role;
        [SerializeField] private Button delete;
        [SerializeField] private ScrollRect logScroll;
        [SerializeField] private TMP_Text logText;
        private readonly Dictionary<string, UiActionView> rows = new Dictionary<string, UiActionView>();
        private DedicatedAdminStatus rendered;
        private string selected;
        private JournalWindowView journal;
        private float nextRequest;
        private int displayedLimit;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            journal = GetComponentInParent<JournalWindowView>(true);
            JournalIllustration.Place(Rect, JournalScene.Council, 510, 14, 266, 74);
            VillageUiElements.Panel("Rule", Rect, 18, 97, 904, 1, TrailArt.Gold, false);
            TrailArt.Icon(Rect, "Skills", 18, 161, 24);
            TrailArt.Icon(Rect, "Gear", 390, 161, 24);
            TrailArt.Icon(Rect, "Diary", 18, 433, 24);
            player.color = TrailArt.Ink;
            overview.richText = player.richText = logText.richText = false;
            Locale.BindLabels(gameObject);
            applyLimit.onClick.AddListener(ApplyLimit);
            era.onClick.AddListener(() => Hud.OpenWindow("era"));
            save.onClick.AddListener(() => Send(ServerAdminAction.Save));
            stop.onClick.AddListener(() => Confirm(ServerAdminAction.Stop));
            delete.onClick.AddListener(() => Confirm(ServerAdminAction.DeleteCharacter));
        }

        private void Update()
        {
            if (Game == null || !Game.CanManageServer || Time.unscaledTime < nextRequest)
                return;
            nextRequest = Time.unscaledTime + 1.2f;
            Game.SendAdministration(ServerAdminAction.Snapshot);
            Refresh();
        }

        private void OnDisable()
        {
            nextRequest = 0;
        }

        public override void Refresh()
        {
            if (Game == null)
                return;
            if (!Game.CanManageServer)
            {
                journal.Confirmation.Close();
                Hud.CloseWindow(Id);
                return;
            }
            var status = Game.ServerAdministration;
            applyLimit.interactable = status != null;
            if (status == null)
            {
                overview.text = Locale.Text("서버 정보를 불러오는 중입니다.");
                capacity.text = "";
                SetLog("");
                rendered = null;
                UpdateRoster(Array.Empty<DedicatedAdminCharacter>());
                return;
            }
            if (!characterLimit.isFocused && displayedLimit != status.characterLimit)
            {
                displayedLimit = status.characterLimit;
                characterLimit.SetTextWithoutNotify(displayedLimit.ToString());
            }
            if (ReferenceEquals(status, rendered))
                return;
            rendered = status;
            string endpoint = status.port > 0 ? $"TCP {status.bind}:{status.port}" : Locale.Text(Game.SessionName);
            var samples = status.characters.Where(character => character.online && character.pingMilliseconds >= 0).ToArray();
            string rtt = samples.Length == 0 ? "—" : $"{samples.Average(character => character.pingMilliseconds):0} ms";
            overview.text = Locale.English
                ? $"{endpoint}   ·   {status.connected}/{WorldCapacity.MaxConnections} online   ·   Avg. ping {rtt}"
                : $"{endpoint}   ·   동시 접속 {status.connected}/{WorldCapacity.MaxConnections}명   ·   평균 지연 {rtt}";
            capacity.text = Locale.English
                ? $"Characters {status.characters.Length}/{status.characterLimit}   ·   Era target based on {status.requirementCharacters}"
                : $"캐릭터 {status.characters.Length}/{status.characterLimit}명   ·   현재 시대 기준 {status.requirementCharacters}명";
            UpdateRoster(status.characters);
            SetLog(status.recentLog.Length == 0 ? Locale.Text("아직 운영 기록이 없습니다.") : string.Join("\n", status.recentLog));
        }

        private void UpdateRoster(DedicatedAdminCharacter[] characters)
        {
            var active = new HashSet<string>(characters.Select(character => character.id), StringComparer.OrdinalIgnoreCase);
            foreach (string id in rows.Keys.Where(id => !active.Contains(id)).ToArray())
            {
                rows[id].gameObject.SetActive(false);
                Destroy(rows[id].gameObject);
                rows.Remove(id);
            }
            if (selected == null || !active.Contains(selected))
                selected = characters.FirstOrDefault()?.id;
            foreach (var character in characters)
            {
                if (!rows.TryGetValue(character.id, out var row))
                {
                    row = Instantiate(rosterRow, roster);
                    row.GetComponentInChildren<TMP_Text>(true).richText = false;
                    rows.Add(character.id, row);
                }
                row.Bind($"{character.name}  ·  {Locale.Text(character.RoleLabel)}  ·  {Locale.Text(character.Presence)}", () =>
                {
                    selected = character.id;
                    RefreshSelected();
                });
            }
            RefreshSelected();
        }

        private DedicatedAdminCharacter SelectedCharacter => rendered?.characters.FirstOrDefault(character => character.id == selected);
        private static bool CanChange(DedicatedAdminCharacter character) => character != null && !character.host;

        private void RefreshSelected()
        {
            var character = SelectedCharacter;
            foreach (var row in rows) row.Value.ShowChoice(row.Key == selected, Hud.Library.activeTab);
            string reason = CanChange(character) ? null : character == null
                ? "먼저 캐릭터를 선택해 주십시오." : "방장 캐릭터는 변경할 수 없습니다.";
            ban.Bind(Locale.Text(character?.banned == true ? "차단 해제" : "차단"), ToggleBan, Locale.Text(reason));
            role.Bind(Locale.Text(character?.canManage == true ? "운영 권한 해제" : "운영 권한 부여"), ToggleRole, Locale.Text(reason));
            UiActionView.SetAvailability(delete, Locale.Text(reason));
            if (character == null)
            {
                player.text = Locale.Text("캐릭터를 선택해 주십시오.");
                return;
            }
            player.text = $"{character.name}  ·  {Locale.Text(character.RoleLabel)}  ·  {Locale.Text(character.Presence)}\n{Locale.Text("플레이어 ID")}  {character.id}\n\n" +
                $"{Locale.Text("생성")}  {DedicatedAdminCharacter.FormatDate(character.createdUtc)}\n{Locale.Text("최근 접속")}  {DedicatedAdminCharacter.FormatDate(character.lastConnectedUtc)}\n" +
                $"{Locale.Text("마지막 종료")}  {DedicatedAdminCharacter.FormatDate(character.lastDisconnectedUtc)}\n{Locale.Text("접속 시간")}  {character.SessionDuration}   ·   {Locale.Text("지연")} {character.Latency}";
        }

        private void SetLog(string text)
        {
            if (logText.text == text)
                return;
            bool follow = logScroll.content.rect.height <= logScroll.viewport.rect.height + 1 ||
                logScroll.verticalNormalizedPosition <= .05f;
            logText.text = text;
            float height = logText.GetPreferredValues(text, logText.rectTransform.rect.width, Mathf.Infinity).y;
            logText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            logScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(height + 12, logScroll.viewport.rect.height));
            if (follow)
                logScroll.verticalNormalizedPosition = 0;
        }

        private void ApplyLimit()
        {
            if (int.TryParse(characterLimit.text, out int limit) && WorldCapacity.IsValid(limit))
                Send(ServerAdminAction.SetCharacterLimit, value: limit);
            else
                Hud.ShowToast(string.Format(Locale.Text("캐릭터 정원은 1명부터 {0}명까지 설정할 수 있습니다."), WorldCapacity.MaxCharacters));
        }

        private void ToggleBan() =>
            Confirm(SelectedCharacter?.banned == true ? ServerAdminAction.Unban : ServerAdminAction.Ban);

        private void ToggleRole() =>
            Confirm(SelectedCharacter?.canManage == true ? ServerAdminAction.RevokeOperator : ServerAdminAction.GrantOperator);

        private void Send(ServerAdminAction action, string target = null, int value = 0)
        {
            if (!Game.SendAdministration(action, target, value))
                Hud.ShowToast("서버에 운영 명령을 보내지 못했습니다.");
            Refresh();
        }

        private void Confirm(ServerAdminAction command)
        {
            var character = command == ServerAdminAction.Stop ? null : SelectedCharacter;
            if (command != ServerAdminAction.Stop && !CanChange(character)) return;

            // Keep the picture and the prompt tied to the exact operation, even when the roster refreshes.
            var (scene, caption, question) = command switch
            {
                ServerAdminAction.Ban => (JournalScene.Ban, "차단", "‘{0}’의 월드 접속을 차단할까요?"),
                ServerAdminAction.Unban => (JournalScene.Unban, "차단 해제", "‘{0}’의 차단을 해제할까요?"),
                ServerAdminAction.GrantOperator => (JournalScene.GrantOperator, "운영 권한 부여",
                    "‘{0}’에게 운영 권한을 줄까요?\n캐릭터·권한 관리와 서버 종료가 가능해집니다."),
                ServerAdminAction.RevokeOperator => (JournalScene.RevokeOperator, "운영 권한 해제", "‘{0}’의 운영 권한을 해제할까요?"),
                ServerAdminAction.DeleteCharacter => (JournalScene.DeleteCharacter, "캐릭터 삭제",
                    "‘{0}’ 캐릭터를 삭제할까요?\n소지품과 성장 기록이 모두 사라집니다."),
                ServerAdminAction.Stop => (JournalScene.StopServer, "저장 후 서버 종료",
                    "월드를 저장하고 서버를 종료할까요?\n모든 참가자의 연결이 끊깁니다."),
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            };
            string message = character == null ? question : string.Format(Locale.Text(question), character.name);
            string target = character?.id;
            journal.Confirmation.Begin(scene, message, caption, () =>
            {
                journal.Confirmation.Close();
                if (Game.CanManageServer) Send(command, target);
            });
        }
    }
}
