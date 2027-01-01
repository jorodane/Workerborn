using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class FrontEndMenu : MonoBehaviour
    {
        [SerializeField] private TitleAction singlePlayer;
        [SerializeField] private TitleAction multiplayer;
        [SerializeField] private TitleAction options;
        [SerializeField] private TitleAction quit;
        [SerializeField] private Button confirmQuit;
        [SerializeField] private Button cancelQuit;
        [SerializeField] private TitleAction host;
        [SerializeField] private TitleAction join;
        [SerializeField] private Button joinServer;
        [SerializeField] private Button back;
        [SerializeField] private Button refresh;
        [SerializeField] private Button next;
        [SerializeField] private Button connect;
        [SerializeField] private GameObject startPanel;
        [SerializeField] private GameObject multiplayerPanel;
        [SerializeField] private GameObject roomsPanel;
        [SerializeField] private GameObject serverPanel;
        [SerializeField] private GameObject quitPanel;
        [SerializeField] private TMP_Text quitQuestion;
        private MenuConfirmation confirmation;
        [SerializeField] private TitleListView roomList;
        [SerializeField] private TMP_InputField address;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text heading;
        [SerializeField] private LaunchSetupView setup;
        [SerializeField] private TitleSettingsView preferences;
        [SerializeField] private RectTransform settingsHolder;
        private TitleSettingsView settings;

        private VillageSession session;
        private TitleForest forest;
        private GameObject current, previous;
        private TitleAction homeFocus, multiplayerFocus;
        private LaunchDirectory directory;
        private List<SteamVillageRooms.Room> rooms;
        private SteamVillageRooms.Room? selectedRoom;
        private string message;
        private ulong invitation;
        private float inviteUntil;

        private void Awake()
        {
            session = VillageSession.Instance;
            if (session == null || session.IsDedicated)
            {
                gameObject.SetActive(false);
                return;
            }
            forest = FindFirstObjectByType<TitleForest>();
            directory = LaunchDirectory.Load();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AddQuickStart();
#endif
            Locale.BindLabels(gameObject);
            settings = Instantiate(preferences, settingsHolder);
            Locale.Changed += RefreshHeading;
            singlePlayer.onClick.AddListener(() =>
            {
                previous = startPanel;
                Show(setup.gameObject, "혼자서 플레이");
                setup.Open(directory, LaunchMode.Solo, session.SinglePlayer);
            });
            multiplayer.onClick.AddListener(() => Show(multiplayerPanel, "다 함께 플레이"));
            options.onClick.AddListener(() => Show(settings.gameObject, "환경설정"));
            var root = (RectTransform)transform;
            confirmation = new MenuConfirmation(root, root, startPanel, quitPanel, quitQuestion, confirmQuit, cancelQuit);
            quit.onClick.AddListener(() => confirmation.Open(JournalScene.QuitGame,
                "게임을 종료하시겠습니까?", "종료", MenuConfirmation.QuitGame));
            host.onClick.AddListener(() =>
            {
                previous = multiplayerPanel;
                Show(setup.gameObject, "방 만들기");
                setup.Open(directory, LaunchMode.Host, (world, character) => session.HostRoom(world, character, setup.PublicRoom));
            });
            join.onClick.AddListener(() => Browse());
            joinServer.onClick.AddListener(() => Show(serverPanel, "서버 주소로 입장"));
            back.onClick.AddListener(Back);
            refresh.onClick.AddListener(() => Browse());
            next.onClick.AddListener(() =>
            {
                if (selectedRoom.HasValue)
                    SelectGuest(selectedRoom.Value);
            });
            connect.onClick.AddListener(Connect);
            address.onSubmit.AddListener(_ => Connect());
            Show(startPanel);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void AddQuickStart()
        {
            // Reuse the solo row before binding its click and localization handlers.
            var frame = (RectTransform)singlePlayer.transform.parent;
            var quick = Instantiate(singlePlayer, frame);
            quick.name = "Quick start";
            quick.transform.SetSiblingIndex(singlePlayer.transform.GetSiblingIndex() + 1);
            quick.GetComponentInChildren<TMP_Text>().text = "빠른 시작 (테스트)";
            quick.GetComponentInChildren<TitleArtwork>().ShowQuickStart();
            quick.onClick.AddListener(QuickStart);

            var first = ((RectTransform)singlePlayer.transform).anchoredPosition;
            var step = ((RectTransform)multiplayer.transform).anchoredPosition - first;
            frame.sizeDelta -= step;
            frame.anchoredPosition -= step * .5f;
            var rows = new[] { singlePlayer, quick, multiplayer, options, quit };
            for (int i = 0; i < rows.Length; i++)
                ((RectTransform)rows[i].transform).anchoredPosition = first + step * i;
        }

        private void QuickStart()
        {
            if (current != startPanel || session.Busy || session.Online || CharacterCreationFlow.BlocksGameplay)
                return;

            var world = LocalWorld.New();
            var character = PortableCharacter.New();
            string suffix = " " + world.id.Substring(0, 6).ToUpperInvariant();
            world.name = Locale.Text("테스트 월드") + suffix;
            character.name = Locale.Text("일꾼") + suffix;
            character.look = CharacterLook.Randomized(new System.Random());
            session.SinglePlayer(world, character);
        }
#endif

        private void RefreshHeading()
        {
            if (current == settings.gameObject)
                heading.text = Locale.Text("환경설정");
        }

        private void Back()
        {
            if (CharacterCreationFlow.BlocksGameplay)
                return;
            if (session.Busy)
            {
                session.CancelConnection();
                return;
            }
            if (current == setup.gameObject)
            {
                if (setup.Back())
                    return;
                if (previous == roomsPanel)
                {
                    Browse();
                    return;
                }
                if (previous == serverPanel)
                {
                    Show(serverPanel, "서버 주소로 입장");
                    return;
                }
                if (previous == startPanel)
                {
                    Show(startPanel);
                    return;
                }
            }
            if (current == serverPanel)
                Browse();
            else if (current == roomsPanel || current == setup.gameObject)
                Show(multiplayerPanel, "다 함께 플레이");
            else
                Show(startPanel);
        }

        private void Show(GameObject panel, string title = "")
        {
            var focus = EventSystem.current?.currentSelectedGameObject;
            if (focus != null && focus.TryGetComponent<TitleAction>(out var action))
            {
                if (current == startPanel) homeFocus = action;
                if (current == multiplayerPanel) multiplayerFocus = action;
            }
            if (focus != null && focus.transform.IsChildOf(transform) && current != panel)
                EventSystem.current.SetSelectedGameObject(null);
            if (current != null)
                session.ClearMenuMessage();
            if (current == roomsPanel)
                session.StopBrowsing();
            current = panel;
            startPanel.SetActive(panel == startPanel);
            multiplayerPanel.SetActive(panel == multiplayerPanel);
            roomsPanel.SetActive(panel == roomsPanel);
            serverPanel.SetActive(panel == serverPanel);
            settings.gameObject.SetActive(panel == settings.gameObject);
            setup.gameObject.SetActive(panel == setup.gameObject);
            back.gameObject.SetActive(panel != startPanel);
            heading.gameObject.SetActive(panel != startPanel);
            if (panel != startPanel)
                heading.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, ((RectTransform)panel.transform).rect.width);
            heading.text = Locale.Text(title);
            message = "";
            invitation = 0;
            forest?.ShowGuest(null);
            var shot = panel == startPanel || panel == settings.gameObject
                ? TitleForest.Shot.Hearth
                : panel == setup.gameObject && previous == startPanel ? TitleForest.Shot.Workshop : TitleForest.Shot.Camp;
            forest?.LookAt(shot);
        }

        // Wait for panels to populate their lists and for the EventSystem to start.
        // Restore focus after returning, including when a selected row was removed.
        private void LateUpdate()
        {
            var events = EventSystem.current;
            if (events == null || current == null || CharacterCreationFlow.BlocksGameplay || GameplayBindings.Capturing)
                return;
            if (confirmation.Visible)
            {
                confirmation.Fit();
                return;
            }
            var focus = events.currentSelectedGameObject;
            if (focus != null && focus.activeInHierarchy &&
                (!focus.TryGetComponent<Selectable>(out var control) || control.IsInteractable()))
                return;
            if (current == startPanel)
                (homeFocus != null ? homeFocus : singlePlayer).Select();
            else if (current == multiplayerPanel)
                (multiplayerFocus != null ? multiplayerFocus : host).Select();
            else if (!session.Busy)
            {
                foreach (var button in current.GetComponentsInChildren<Button>())
                {
                    if (!button.IsInteractable()) continue;
                    // A saved selection can be several screens down the list.
                    var list = button.GetComponentInParent<TitleListView>();
                    (list != null && list.CurrentRow != null ? list.CurrentRow : button).Select();
                    break;
                }
            }
        }

        private void Browse(ulong invited = 0)
        {
            Show(roomsPanel, "입장하기");
            invitation = invited;
            inviteUntil = Time.unscaledTime + 8f;
            if (!session.BrowseRooms(RefreshRooms, invited))
                invitation = 0;
            RefreshRooms();
        }

        private void RefreshRooms()
        {
            if (current != roomsPanel)
                return;
            rooms = session.Rooms();
            if (invitation != 0 && rooms.Count > 0)
            {
                SelectGuest(rooms[0]);
                return;
            }
            string empty = invitation != 0 ? "초대받은 월드를 확인하는 중…" :
                session.SearchingRooms ? "친구와 공개 월드를 찾는 중…" : "현재 입장할 수 있는 월드가 없습니다.";
            roomList.Populate(rooms, r => r.Name, r => r.Detail, SelectRoom, Locale.Text(empty));
            int index = rooms.FindIndex(r => r.Lobby == selectedRoom?.Lobby);
            selectedRoom = index >= 0 ? rooms[index] : null;
            roomList.Highlight(index, true);
            next.interactable = selectedRoom.HasValue;
        }

        private void SelectRoom(SteamVillageRooms.Room room)
        {
            selectedRoom = room;
            roomList.Highlight(rooms.FindIndex(r => r.Lobby == room.Lobby), false);
            next.interactable = true;
        }

        private void SelectGuest(SteamVillageRooms.Room room)
        {
            previous = invitation == 0 ? roomsPanel : multiplayerPanel;
            Show(setup.gameObject, "캐릭터 선택");
            setup.Open(directory, LaunchMode.Join, (_, character) => session.JoinRoom(room, character), room.Name, room.Key);
        }

        private void Connect()
        {
            if (session.Busy || current != serverPanel)
                return;
            if (!VillageTcpPeer.TryEndpoint(address.text, out string server, out int port))
            {
                message = "서버 주소를 확인해 주십시오.   127.0.0.1:7777";
                return;
            }
            string endpoint = $"{server}:{port}";
            previous = serverPanel;
            Show(setup.gameObject, "캐릭터 선택");
            setup.Open(directory, LaunchMode.Join, (_, character) => session.JoinDedicated(endpoint, character), endpoint, "tcp:" + endpoint);
        }

        private void Update()
        {
            if (CharacterCreationFlow.BlocksGameplay)
                return;
            if (GameplayBindings.Capturing)
                return;
            bool cancel = EventSystem.current?.currentInputModule is InputSystemUIInputModule ui &&
                ui.cancel?.action?.WasPressedThisFrame() == true;
            if (confirmation.Visible)
            {
                if (cancel || Gamepad.current?.buttonEast.wasPressedThisFrame == true) confirmation.Close();
                return;
            }
            if (current != startPanel && cancel) Back();
            if (session.TryTakeInvite(out ulong lobby))
                Browse(lobby);
            if (invitation != 0 && Time.unscaledTime > inviteUntil)
            {
                Browse();
                message = "초대받은 방을 찾을 수 없습니다.";
            }
            if (current == setup.gameObject)
                setup.SetBusy(session.Busy);
            status.text = Locale.Text(string.IsNullOrEmpty(session.MenuMessage) ? message : session.MenuMessage);
        }

        private void OnDestroy()
        {
            Locale.Changed -= RefreshHeading;
            if (session != null && current == roomsPanel)
                session.StopBrowsing();
        }
    }
}
