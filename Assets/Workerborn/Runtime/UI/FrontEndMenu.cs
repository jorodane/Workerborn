using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class FrontEndMenu : MonoBehaviour
    {
        [SerializeField] private Button singlePlayer;
        [SerializeField] private Button multiplayer;
        [SerializeField] private Button options;
        [SerializeField] private Button quit;
        [SerializeField] private Button confirmQuit;
        [SerializeField] private Button cancelQuit;
        [SerializeField] private Button host;
        [SerializeField] private Button join;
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
            quit.onClick.AddListener(() => Show(quitPanel, "게임 종료"));
            confirmQuit.onClick.AddListener(Quit);
            cancelQuit.onClick.AddListener(Back);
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
            var quick = Instantiate(singlePlayer, startPanel.transform);
            quick.name = "Quick start";
            quick.transform.SetSiblingIndex(singlePlayer.transform.GetSiblingIndex() + 1);
            quick.GetComponentInChildren<TMP_Text>().text = "빠른 시작 (테스트)";
            quick.onClick.AddListener(QuickStart);

            var first = ((RectTransform)singlePlayer.transform).anchoredPosition;
            var step = ((RectTransform)multiplayer.transform).anchoredPosition - first;
            // The title leaves a quarter row above Play Solo and the rest below Quit.
            var rows = new[] { singlePlayer, quick, multiplayer, options, quit };
            for (int i = 0; i < rows.Length; i++)
                ((RectTransform)rows[i].transform).anchoredPosition = first + step * (i - .25f);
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

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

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
            quitPanel.SetActive(panel == quitPanel);
            setup.gameObject.SetActive(panel == setup.gameObject);
            back.gameObject.SetActive(panel != startPanel && panel != quitPanel);
            heading.text = Locale.Text(title);
            message = "";
            invitation = 0;
            forest?.ShowGuest(null);
            var shot = panel == startPanel || panel == settings.gameObject || panel == quitPanel
                ? TitleForest.Shot.Hearth
                : panel == setup.gameObject && previous == startPanel ? TitleForest.Shot.Workshop : TitleForest.Shot.Camp;
            forest?.LookAt(shot);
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
            if (current != startPanel && EventSystem.current?.currentInputModule is InputSystemUIInputModule ui &&
                ui.cancel?.action?.WasPressedThisFrame() == true)
                Back();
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
