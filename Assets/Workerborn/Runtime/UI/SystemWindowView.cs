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
        private TMP_Text date, saveHint;
        internal MenuConfirmation Confirmation { get; private set; }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var journal = GetComponentInParent<JournalWindowView>(true);
            var owner = journal != null ? journal.Rect : Rect;
            var page = journal != null ? journal.Artwork : (RectTransform)session.transform.parent;
            Confirmation = new MenuConfirmation(owner, hud.CanvasRect, page.gameObject, loadConfirmation,
                loadQuestion, confirmLoad, cancelLoad);
            JournalIllustration.Place(session.transform.parent, JournalScene.Camp, 4, 7, 184, 64);
            date = VillageUiElements.Label("World date", session.transform.parent, session, 0, 108, 192, 26,
                14, TrailArt.Gold, TextAlignmentOptions.Center);
            saveHint = VillageUiElements.Label("Saving solo", session.transform.parent, session, 6, 262, 180, 120,
                15, UiActionView.Ink(false), TextAlignmentOptions.TopLeft, true);
            save.onClick.AddListener(() => { if (game.SaveGame(true)) Refresh(); });
            load.onClick.AddListener(() => Confirmation.Open(
                "마지막 저장 기록을 불러오시겠습니까?\n저장하지 않은 진행 상황은 사라집니다.", "불러오기", () =>
                {
                    game.ReloadSavedGame();
                    return true;
                }));
            quit.onClick.AddListener(() => Confirmation.Open("진행 상황을 저장하고 게임을 종료하시겠습니까?", "저장하고 게임 종료",
                () => game.SaveGame(true) && MenuConfirmation.QuitGame()));
            era.onClick.AddListener(() => hud.ToggleWindow("era"));
            administration.onClick.AddListener(() => hud.ToggleWindow("server-admin"));
            invite.onClick.AddListener(game.InviteFriends);
            title.onClick.AddListener(game.ReturnToMenu);
            menuButtons = new[] { save, load, era, administration, invite };
        }

        private void OnDisable() => Confirmation?.Close();

        internal void RefreshSession()
        {
            session.text = Locale.Text(Game.SessionName);
            saveHint.gameObject.SetActive(!Game.IsOnline);
            saveHint.text = Locale.English ? "Save before returning to the title screen to keep your progress."
                : "시작 화면으로 돌아가기 전에 진행 상황을 직접 저장해 주세요.";
            date.text = Game.State.Rules.Calendar.DateAt(Game.State.Day).Title + "  ·  " +
                VillageClockView.TimeLabel(Mathf.FloorToInt(Game.State.Minute / 10f) * 10);
        }

        public override void Refresh()
        {
            RefreshSession();
            save.GetComponentInChildren<TMP_Text>(true).text = Locale.Text(
                Game.NeedsLocalRecord ? "새로 저장" : "저장");
            UiActionView.SetAvailability(load, Game.CanReloadSavedGame ? null : "불러올 수 있는 저장 기록이 없습니다.");
            era.gameObject.SetActive(Game.IsOnline);
            administration.gameObject.SetActive(Game.CanManageServer);
            invite.gameObject.SetActive(Game.CanInviteFriends);
            int row = 0;
            foreach (var button in menuButtons)
            {
                if (!button.gameObject.activeSelf) continue;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(0, -151f - 48f * row++);
            }
        }
    }
}
