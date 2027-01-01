using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class SystemWindowView : VillageWindowView
    {
        [SerializeField] private TMP_Text session;
        [SerializeField] private Button save;
        [SerializeField] private Button load;
        [SerializeField] private Button quit;
        [SerializeField] private Button era;
        [SerializeField] private Button administration;
        [SerializeField] private Button invite;
        [SerializeField] private Button title;
        [SerializeField] private GameObject loadConfirmation;
        [SerializeField] private TMP_Text loadQuestion;
        [SerializeField] private Button confirmLoad;
        [SerializeField] private Button cancelLoad;
        private Button[] menuButtons;
        private Button openRoom;
        private TMP_Text date, saveHint;
        private CanvasGroup visibility;
        private UiActionView friends, everyone;
        private bool publicRoom;
        private JournalWindowView journal;
        internal MenuConfirmation Confirmation { get; private set; }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            journal = GetComponentInParent<JournalWindowView>(true);
            Confirmation = new MenuConfirmation(journal.Rect, hud.CanvasRect, journal.Artwork.gameObject,
                loadConfirmation, loadQuestion, confirmLoad, cancelLoad);
            JournalIllustration.Place(session.transform.parent, JournalScene.Camp, 4, 7, 184, 64);
            date = VillageUiElements.Label("World date", session.transform.parent, session, 0, 108, 192, 26,
                14, TrailArt.Gold, TextAlignmentOptions.Center);
            saveHint = VillageUiElements.Label("Saving solo", session.transform.parent, session, 6, 305, 180, 96,
                15, UiActionView.Ink(false), TextAlignmentOptions.TopLeft, true);
            openRoom = Instantiate(era, era.transform.parent);
            openRoom.name = "Open multiplayer";
            openRoom.GetComponentInChildren<TMP_Text>(true).text = "멀티플레이로 열기";
            openRoom.onClick.AddListener(ChooseRoom);
            save.onClick.AddListener(() => { if (game.SaveGame(true)) Refresh(); });
            load.onClick.AddListener(() => Confirmation.Open(JournalScene.LoadGame,
                "마지막 저장 기록을 불러오시겠습니까?\n저장하지 않은 진행 상황은 사라집니다.", "불러오기", () =>
                {
                    game.ReloadSavedGame();
                    return true;
                }));
            quit.onClick.AddListener(() =>
            {
                if (Game.IsSteamHost) CloseRoom(true);
                else Confirmation.Open(JournalScene.QuitGame, "진행 상황을 저장하고 게임을 종료하시겠습니까?", "저장하고 게임 종료",
                    () => game.SaveGame(true) && MenuConfirmation.QuitGame());
            });
            era.onClick.AddListener(() => hud.ToggleWindow("era"));
            administration.onClick.AddListener(() => hud.ToggleWindow("server-admin"));
            invite.onClick.AddListener(game.InviteFriends);
            title.onClick.AddListener(() =>
            {
                if (Game.IsSteamHost) CloseRoom(false);
                else game.ReturnToMenu();
            });
            menuButtons = new[] { save, load, openRoom, era, administration, invite };
        }

        private void CloseRoom(bool quitGame)
        {
            Confirmation.Open(quitGame ? JournalScene.QuitGame : JournalScene.ReturnToTitle,
                quitGame ? "월드를 저장하고 게임을 종료할까요?\n방이 닫히고 모두의 연결이 끊깁니다."
                : "월드를 저장하고 시작 화면으로 돌아갈까요?\n방이 닫히고 모두의 연결이 끊깁니다.",
                quitGame ? "저장하고 게임 종료" : "저장하고 방 닫기",
                () => VillageSession.Instance.CloseSteamRoom() && (!quitGame || MenuConfirmation.QuitGame()));
        }

        private void ChooseRoom()
        {
            if (visibility == null)
            {
                visibility = VillageUiElements.Rect("Room visibility", Rect, 0, 0, 414, 42).gameObject.AddComponent<CanvasGroup>();
                friends = VillageUiElements.Button(Hud, visibility.transform, "Friends only", 0, 0, 200, 42);
                everyone = VillageUiElements.Button(Hud, visibility.transform, "Public room", 214, 0, 200, 42);
            }
            friends.Bind(Locale.Text("친구만"), () => SelectVisibility(false));
            everyone.Bind(Locale.Text("공개"), () => SelectVisibility(true));
            var world = VillageSession.Instance;
            Confirmation.Begin(JournalScene.OpenRoom, "", "저장하고 방 열기", () =>
            {
                Confirmation.SetPending(true, "Steam 방을 여는 중…");
                world.OpenCurrentRoom(publicRoom, error => Confirmation.SetPending(false, error));
            }, visibility, () => world.CancelRoomOpening());
            SelectVisibility(false);
        }

        private void SelectVisibility(bool isPublic)
        {
            publicRoom = isPublic;
            friends.ShowChoice(!isPublic, Hud.Library.activeTab);
            everyone.ShowChoice(isPublic, Hud.Library.activeTab);
            Confirmation.SetPending(false, isPublic
                ? "저장 후 같은 월드를 다시 엽니다.\n공개 목록에서 누구나 참가할 수 있습니다."
                : "저장 후 같은 월드를 다시 엽니다.\nSteam 친구만 참가할 수 있습니다.");
        }

        private void OnDisable() => Confirmation?.Close();

        internal void RefreshSession()
        {
            session.text = Locale.Text(Game.SessionName);
            date.text = Game.State.Rules.Calendar.DateAt(Game.State.Day).Title + "  ·  " +
                VillageClockView.TimeLabel(Mathf.FloorToInt(Game.State.Minute / 10f) * 10);
            saveHint.gameObject.SetActive(!Game.IsOnline);
            saveHint.text = Locale.English ? "Save before returning to the title screen to keep your progress."
                : "시작 화면으로 돌아가기 전에 진행 상황을 직접 저장해 주세요.";
            if (!Game.IsOnline)
                UiActionView.SetAvailability(openRoom, Game.CanOpenRoom ? null : Locale.Text("지금은 이 월드를 멀티플레이로 열 수 없습니다."));
            era.gameObject.SetActive(Game.IsOnline);
            administration.gameObject.SetActive(Game.CanManageServer);
            invite.gameObject.SetActive(Game.CanInviteFriends);
            openRoom.gameObject.SetActive(!Game.IsOnline);
            int row = 0;
            foreach (var button in menuButtons)
            {
                if (!button.gameObject.activeSelf) continue;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(0, -151f - 48f * row++);
            }
            Mark(era, journal.SystemPage == "era");
            Mark(administration, journal.SystemPage == "server-admin");
        }

        private void Mark(Button button, bool selected) =>
            UiActionView.ShowChoice(button, button.GetComponentInChildren<TMP_Text>(true), Hud.Library.activeTab, selected);

        public override void Refresh()
        {
            RefreshSession();
            save.GetComponentInChildren<TMP_Text>(true).text = Locale.Text(
                Game.NeedsLocalRecord ? "새로 저장" : "저장");
            UiActionView.SetAvailability(load, Game.CanReloadSavedGame ? null : "불러올 수 있는 저장 기록이 없습니다.");
        }
    }
}
