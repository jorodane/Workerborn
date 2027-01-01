using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Workerborn
{
    internal enum SessionMessage
    {
        Hello = 1, Welcome, Checkpoint, Move, Command, World, Profile, Error, Leave, Chat, Ping, Pong,
        RemoveClient, DiscoverWorld, Administration, GroundTransfer, GatheredDrops, GroundItems, TimberWork, TimberImpact, TimberLanding, Mount, Conversation, ItemHandoff, ItemHandoffOffer, ItemHandoffReady, HarvestLease, Carry
    }

    [Serializable]
    internal sealed class SessionPacket
    {
        public int version = VillageSession.ProtocolVersion;
        public SessionKind kind;
        public SessionMessage type;
        public string message, token, player, name, argument, worldId;
        public int request, value;
        public CampaignAction action;
        public IgnitionCommand ignition;
        public KitchenCommand kitchen;
        public VesselCommand vessel;
        public VillageSave character;
        public bool firstWorldArrival;
        public VillageWorldRecord world;
        public WoodlandSave woodland;
        public MountSave[] mounts;
        public CarryLanding landing;
        public TimberOrder timberOrder;
        public TimberResult timberResult;
        public int timberCutProgress;
        public TimberYield[] timberAcquired;
        public Vector3 timberContact;
        public CampaignStatus status;
        public PortableCharacter appearance;
        public bool hasIncarnationLook;
        public CharacterLook incarnationLook;
        public SessionAvatar avatar;
        public SessionAvatar[] avatars;
        public ConversationSnapshot[] conversations;
        public ConversationCommand conversationCommand;
        public string handoffId;
        public ItemHandoffReceipt itemHandoff;
        public GroundDropSave groundDrop;
        public GroundDropSave[] groundDrops;
        public string[] removedGroundDrops;
        public bool automaticHarvest;
        public string[] automaticHarvestIds;
        public HarvestPickupResult[] automaticHarvests;
        public string collectedDropId;
        public int collectedQuantity;
        public long pickupUtc;
        public int groundEra;
        public HarvestClaim[] harvestClaims;
        public HarvestSiteStatus[] harvestGrants, harvestSites;
        public int harvestEra, harvestDay, harvestRevision;
        public bool harvestCommit;
        public ServerAdminAction adminAction;
        public DedicatedAdminStatus adminStatus;
    }

    [DefaultExecutionOrder(-200)]
    internal sealed partial class VillageSession : MonoBehaviour
    {
        public const int ProtocolVersion = 52;
        public const string MenuScene = "MainMenu";
        private const float ConnectionTimeout = 15f;
        private const float WorldInterval = .15f;
        private const float SaveInterval = 15f;
        private const float ChatInterval = .35f;
        private const float PingInterval = 4f;
        private static readonly Encoding WireEncoding = new UTF8Encoding(false, true);

        private sealed class Connection
        {
            public VillageTcpPeer Tcp;
            public ulong Steam;
            public string Identity;
            public float LastSeen;
            public bool Leaving;
            public float CloseAfter;
            public float NextChat;
            public int PendingPing;
            public float PingSentAt;
            public int PingMilliseconds = -1;
            public float NextAdminSnapshot;
            public int TimberRevision = -1, HarvestRevision = -1;
            public readonly HashSet<string> PendingGroundDrops = new HashSet<string>();
        }

        public static VillageSession Instance { get; private set; }
        public static bool BootDedicated
        {
            get
            {
#if UNITY_SERVER
                return true;
#else
                return Array.IndexOf(Environment.GetCommandLineArgs(), "-workerborn-server") >= 0;
#endif
            }
        }
        public bool IsDedicated { get; private set; }
        public bool Online => kind.HasValue;
        public bool HasLocalWorld => selectedWorld != null && !Online;
        public bool HasLocalSave => HasLocalWorld && selectedWorld.HasSave;
        internal bool NeedsLocalRecord => HasLocalWorld && !File.Exists(selectedWorld.FilePath);
        public PortableCharacter SelectedCharacter { get; private set; }
        public bool SteamHost => kind == SessionKind.SteamFriends && authority != null;
        public bool Busy { get; private set; }
        public string MenuMessage { get; private set; }
        public string LocalPlayerId { get; private set; }
        public string LocalPlayerName => joinName;
        public VillageSave InitialCharacter { get; private set; }
        internal bool FirstWorldArrival { get; private set; }
        public CampaignStatus Status { get; private set; }
        public bool Submitting => waitingForRequest != 0 || leaveBy > 0;
        internal bool AwaitingAutomaticHarvest => waitingForRequest != 0 && waitingForAutomaticHarvest;
        public string SessionLabel => kind switch
        {
            SessionKind.SteamFriends => "Steam 방",
            SessionKind.Dedicated => "데디케이티드 서버",
            _ => "싱글플레이"
        };

        private readonly SteamVillageRooms steam = new SteamVillageRooms();
        private readonly List<Connection> connections = new List<Connection>();
        private readonly ConcurrentQueue<string> console = new ConcurrentQueue<string>();
        private DedicatedAdminPipe admin;
        private bool adminStopFailed;
        private float nextAdminStopAttempt;
        private float nextPing;
        private int pingSequence;
        private VillagePrototype village;
        private VillageCampaign authority;
        internal WorldClockPauses AuthorityClock => authority?.ClockPauses;
        private SessionKind? kind;
        private Connection host;
        private TcpListener listener;
        private TcpClient dialingClient;
        private Task dialing;
        private FileStream saveLock;
        private string savePath, dedicatedWorldKey, joinName, localIdentity, visitKey;
        private LocalWorld selectedWorld;
        private float lastHostMessage, nextNetwork, nextSave, connectBy, requestBy, nextHello, leaveBy;
        private int requestSequence, waitingForRequest, operationGeneration;
        private bool waitingForAutomaticHarvest;
        private bool inviteWhenReady, exitRequested;
        private string exitMessage;
        private ulong pendingInvite;
        private float nextLocalChat;
        private VillageSave pendingSoloReload;
        private string reloadNotice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Application.runInBackground = true;
            if (Instance != null)
                return;
            var root = new GameObject("Workerborn Session");
            DontDestroyOnLoad(root);
            Instance = root.AddComponent<VillageSession>();
            Instance.IsDedicated = BootDedicated;
            if (Instance.IsDedicated)
                Instance.kind = SessionKind.Dedicated;
        }

        private void Start()
        {
            if (IsDedicated)
            {
                Application.targetFrameRate = 30;
                if (!TryEntryMap(out string path, out int index))
                {
                    Debug.LogError("The dedicated world requires a current save and a registered map, or a configured entry map for a new world.");
                    Application.Quit(1);
                    return;
                }
                if (SceneManager.GetActiveScene().path != path)
                    SceneManager.LoadScene(index);
                return;
            }
            var args = Environment.GetCommandLineArgs();
            if (ulong.TryParse(Option(args, "+connect_lobby"), out ulong lobby) && lobby != 0)
                pendingInvite = lobby;
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")))
                steam.Initialize(RequestInvitation);
        }

        public void SinglePlayer(LocalWorld world, PortableCharacter character)
        {
            if (Busy || Online || world == null || character == null)
                return;
            Select(world, character);
            OpenVillage();
        }

        private void Select(LocalWorld world, PortableCharacter character)
        {
            selectedWorld = world;
            SelectedCharacter = character;
            joinName = character.name;
        }

        public void ClearMenuMessage() => MenuMessage = "";

        public void CancelConnection()
        {
            if (Busy && Online && LocalPlayerId == null)
                FailConnect("접속을 취소했습니다.");
        }

        public void HostRoom(LocalWorld world, PortableCharacter character, bool isPublic)
        {
            if (Busy || Online || world == null || character == null || !RequireSteam())
                return;
            Select(world, character);
            BeginConnect(SessionKind.SteamFriends, isPublic ? "공개 방을 여는 중…" : "친구 방을 여는 중…");
            int generation = operationGeneration;
            steam.Host(world, isPublic, success =>
            {
                if (generation != operationGeneration)
                    return;
                if (!success)
                {
                    FailConnect("Steam 방을 만들 수 없습니다.");
                    return;
                }
                inviteWhenReady = !isPublic;
                OpenVillage();
            });
        }

        internal bool BrowseRooms(Action changed, ulong invitation = 0)
        {
            if (Busy || Online || !RequireSteam())
                return false;
            MenuMessage = "";
            steam.Browse(ProtocolVersion, changed, invitation);
            return true;
        }

        internal bool SearchingRooms => steam.Searching;
        internal List<SteamVillageRooms.Room> Rooms() => steam.Rooms(ProtocolVersion);
        internal void StopBrowsing() => steam.StopBrowsing();

        public void JoinRoom(SteamVillageRooms.Room room, PortableCharacter character)
        {
            if (Busy || Online || room.Lobby == 0 || character == null || !RequireSteam())
                return;
            Select(null, character);
            visitKey = room.Key;
            BeginConnect(SessionKind.SteamFriends, "Steam 방에 접속하는 중…");
            int generation = operationGeneration;
            steam.Join(room.Lobby, ProtocolVersion, success =>
            {
                if (generation != operationGeneration)
                    return;
                if (!success || steam.Owner == 0 || steam.Owner == steam.User)
                {
                    FailConnect("방에 입장할 수 없습니다. 게임 버전과 방 상태를 확인해 주십시오.");
                    return;
                }
                host = new Connection { Steam = steam.Owner };
                nextHello = Time.unscaledTime;
            });
        }

        public void JoinDedicated(string address, PortableCharacter character)
        {
            if (Busy || Online || character == null)
                return;
            if (!VillageTcpPeer.TryEndpoint(address, out string server, out int port))
            {
                MenuMessage = "서버 주소를 확인해 주십시오.   127.0.0.1:7777";
                return;
            }
            Select(null, character);
            visitKey = $"tcp:{server}:{port}";
            BeginConnect(SessionKind.Dedicated, "데디케이티드 서버에 접속하는 중…");
            dialingClient = new TcpClient(AddressFamily.InterNetwork);
            try { dialing = dialingClient.ConnectAsync(server, port); }
            catch (SocketException) { FailConnect("서버에 연결할 수 없습니다."); }
        }

        private void BeginConnect(SessionKind session, string message)
        {
            operationGeneration++;
            kind = session;
            SessionMessageText(message, true);
            connectBy = Time.unscaledTime + ConnectionTimeout;
            lastHostMessage = Time.unscaledTime;
        }

        private bool RequireSteam()
        {
            if (steam.Initialize(RequestInvitation))
                return true;
            MenuMessage = "Steam 연결이 필요합니다. Steam에서 게임을 실행한 뒤 다시 시도해 주십시오.";
            return false;
        }

        private void RequestInvitation(ulong lobby)
        {
            pendingInvite = lobby;
            if (village != null)
                village.Hud.ShowToast("친구 방에 입장하려면 시작 화면으로 돌아가야 합니다.");
        }

        public bool TryTakeInvite(out ulong lobby)
        {
            lobby = 0;
            if (pendingInvite == 0 || Busy || Online || village != null)
                return false;
            lobby = pendingInvite;
            pendingInvite = 0;
            return true;
        }

        private void OpenVillage()
        {
            if (!TryEntryMap(out _, out int index))
            {
                FailConnect(selectedWorld?.HasSave == true ? "선택한 월드의 기록이나 지역을 열 수 없습니다." : "시작 지역을 열 수 없습니다.");
                return;
            }
            Busy = true;
            SceneManager.LoadScene(index);
        }

        private void ConfigureCloudArea(RebirthZone zone)
        {
            if (zone == null || zone.Floor == null || zone.Spawn == null)
            {
                authority.ConfigureCloudArea(null, null);
                return;
            }
            Bounds area = zone.Area;
            Transform spawn = zone.Spawn;
            Vector3 position = spawn.position;
            authority.ConfigureCloudArea((x, z) => area.Contains(new Vector3(x, area.center.y, z)),
                new SessionAvatar { x = position.x, y = position.y, z = position.z, yaw = spawn.eulerAngles.y });
        }

        public bool InitializeAuthority(VillageRules rules, IReadOnlyDictionary<string, string> sites, Vector3 spawn, RebirthZone cloudArea)
        {
            try
            {
                if (IsDedicated)
                {
                    var args = Environment.GetCommandLineArgs();
                    string bind = Option(args, "-bind") ?? DedicatedAdminProtocol.DefaultBind;
                    string portText = Option(args, "-port") ?? VillageTcpPeer.DefaultPort.ToString();
                    if (!IPAddress.TryParse(bind, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
                        !int.TryParse(portText, out int port) || port < 1 || port > 65535)
                        throw new ArgumentException("Use an IPv4 -bind and a -port between 1 and 65535.");
                    string limitText = Option(args, "-character-limit");
                    int characterLimit = 0;
                    if (Array.IndexOf(args, "-character-limit") >= 0 &&
                        (!int.TryParse(limitText, out characterLimit) || !WorldCapacity.IsValid(characterLimit)))
                        throw new ArgumentException($"Use -character-limit between 1 and {WorldCapacity.MaxCharacters}.");
                    string path = DedicatedWorldPath();
                    if (Array.IndexOf(args, DedicatedAdminProtocol.PipeOption) >= 0)
                    {
                        if (!Guid.TryParseExact(Option(args, DedicatedAdminProtocol.PipeOption), "N", out var pipeId))
                            throw new ArgumentException("Invalid server manager instance ID.");
                        admin = new DedicatedAdminPipe(pipeId, console);
                    }
                    OpenCampaign(path, rules, sites, spawn, initialCharacterLimit: characterLimit, requireCharacterLimit: true);
                    ConfigureCloudArea(cloudArea);
                    listener = new TcpListener(ip, port);
                    listener.Start(16);
                    if (!SaveWorld())
                        throw new IOException("The server world could not be saved.");
                    if (admin == null)
                        _ = Task.Run(ReadConsole);
                    Debug.Log($"Workerborn dedicated server listening on {ip}:{port}. World: {savePath}. Characters: {authority.CreatedCharacters}/{authority.CharacterLimit}.");
                }
                else if (selectedWorld != null && SelectedCharacter != null)
                {
                    localIdentity = "local:" + SelectedCharacter.id;
                    string path = selectedWorld.FilePath;
                    OpenCampaign(path, rules, sites, spawn, Online ? selectedWorld.initialCharacterLimit : 0,
                        requireCharacterLimit: Online);
                    ConfigureCloudArea(cloudArea);
                    bool newCharacter = !authority.HasIdentity(localIdentity);
                    if (!authority.Connect(localIdentity, joinName, out var profile, SelectedCharacter.look))
                    {
                        QueueExit(JoinFailure(localIdentity));
                        Shutdown(save: false);
                        return false;
                    }
                    if (Online && !SaveWorld())
                    {
                        if (newCharacter)
                            authority.DiscardUnstoredCharacter(profile);
                        throw new IOException("The selected world could not be saved.");
                    }
                    CommitInitial(profile, Online ? authority.Status(localIdentity, true) : null);
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is UnauthorizedAccessException ||
                ex is SocketException || ex is InvalidOperationException || ex is TimeoutException)
            {
                Debug.LogError("Workerborn could not start the session: " + ex.Message);
                Shutdown(save: false);
                if (IsDedicated)
                    Application.Quit(1);
                else
                    QueueExit("선택한 월드의 저장 기록을 열 수 없습니다.");
                return false;
            }
        }

        private bool loadedBackup;

        private void LockWorld()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(savePath));
            saveLock ??= new FileStream(savePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private void OpenCampaign(string path, VillageRules rules, IReadOnlyDictionary<string, string> sites, Vector3 spawn,
            int initialCharacterLimit = 0, bool requireCharacterLimit = false)
        {
            savePath = Path.GetFullPath(path);
            // A new solo game (including Quick Start) has no on-disk slot until Save.
            loadedBackup = false;
            if (Online || IsDedicated || VillageSaveStore.HasSaveAt(savePath))
                LockWorld();
            authority = ReadCampaign(rules, sites, spawn);
            if (authority == null)
            {
                if (requireCharacterLimit && initialCharacterLimit == 0)
                    throw new ArgumentException($"Choose -character-limit 1 to {WorldCapacity.MaxCharacters} when creating a server world.");
                authority = new VillageCampaign(rules, sites, spawn.x, spawn.z, initialCharacterLimit: initialCharacterLimit);
            }
            nextSave = Time.unscaledTime + SaveInterval;
        }

        private VillageCampaign ReadCampaign(VillageRules rules, IReadOnlyDictionary<string, string> sites, Vector3 spawn)
        {
            foreach (string candidate in new[] { savePath, savePath + ".bak" })
            {
                if (!File.Exists(candidate))
                    continue;
                try
                {
                    if (new FileInfo(candidate).Length > CampaignRecord.MaxBytes)
                        throw new InvalidDataException("World save exceeds the size limit.");
                    var record = JsonUtility.FromJson<CampaignRecord>(File.ReadAllText(candidate));
                    if (record == null)
                        throw new InvalidDataException("Invalid world save.");
                    if (!IsDedicated && selectedWorld != null)
                        LaunchDirectory.Load().RemoveRetiredProfiles(record);
                    var restored = new VillageCampaign(rules, sites, spawn.x, spawn.z, record);
                    // Reading a fallback is not permission to modify either record.
                    loadedBackup = candidate != savePath;
                    return restored;
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Workerborn could not read a world record: " + e.Message);
                }
            }
            if (File.Exists(savePath) || File.Exists(savePath + ".bak"))
                throw new InvalidDataException("Both world records are unreadable.");
            return null;
        }

        public bool SaveSolo(VillageWorldRecord world, VillageSave character)
        {
            if (!HasLocalWorld || authority == null || SelectedCharacter == null)
                return false;
            authority.StoreSolo(localIdentity, world, character);
            return SaveWorld(manualSolo: true);
        }

        internal bool TryReloadSolo(VillageRules rules, IReadOnlyDictionary<string, string> sites, Vector3 spawn,
            bool openingRoom = false)
        {
            if (openingRoom != (roomOpening != null)) return false;
            if (Busy || Online || exitRequested || !HasLocalWorld || localIdentity == null || savePath == null || SelectedCharacter == null)
                return false;
            if (!TryReadSavedMap(savePath, out string mapId) || !TryResolveMap(mapId, out string path, out int index))
                return false;
            if (path != SceneManager.GetActiveScene().path)
            {
                if (roomOpening != null) return false;
                saveLock?.Dispose();
                saveLock = null;
                authority = null;
                Busy = true;
                SceneManager.LoadScene(index);
                return true;
            }
            VillageCampaign restored;
            try { restored = ReadCampaign(rules, sites, spawn); }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                error is UnauthorizedAccessException || error is ArgumentException)
            {
                Debug.LogWarning("Workerborn could not reload the world: " + error.Message);
                return false;
            }
            // Hosting must use the snapshot just saved, never a previous backup.
            if (roomOpening != null && loadedBackup) return false;
            if (restored == null || !restored.Connect(localIdentity, joinName, out var profile, SelectedCharacter.look))
                return false;
            authority = restored;
            CommitInitial(profile, null);
            if (roomOpening != null)
            {
                roomOpening.Reloading = true;
                roomOpening.Failed = null;
            }
            pendingSoloReload = profile.character;
            reloadNotice = "저장한 월드를 불러왔습니다.";
            Busy = true;
            SceneManager.LoadScene(index);
            return true;
        }

        internal bool TakeSoloReload(out VillageSave save, out string notice)
        {
            save = pendingSoloReload;
            notice = reloadNotice;
            pendingSoloReload = null;
            reloadNotice = null;
            return save != null;
        }

        private void CommitInitial(CampaignProfile profile, CampaignStatus status)
        {
            LocalPlayerId = profile.id;
            InitialCharacter = profile.character;
            FirstWorldArrival = profile.FirstWorldArrival;
            Status = status;
        }

        public void Attach(VillagePrototype game, bool lobbyPublished = false)
        {
            village = game;
            if (SteamHost && !lobbyPublished && !steam.Publish(ProtocolVersion))
            {
                QueueExit("Steam에 방을 열 수 없습니다. 연결 상태를 확인해 주십시오.");
                return;
            }
            string key = selectedWorld?.Key ?? visitKey;
            if (Online && SelectedCharacter != null && key != null &&
                !LaunchDirectory.Load().Store(selectedWorld, SelectedCharacter, out var error, false, key))
                Debug.LogWarning("Workerborn could not remember this world selection: " + error);
            InitialCharacter = null;
            FirstWorldArrival = false;
            Busy = false;
            if (Online)
            {
                game.RefreshSharedGroundPickups();
                game.PresentWoodland(StartingWoodland);
                SeedHarvestSites(game.HarvestTargets);
                RefreshHostHarvestStock();
                PresentHarvestStock();
            }
            initialWoodland = null;
            initialMounts = null;
            if (inviteWhenReady)
            {
                inviteWhenReady = false;
                InviteFriends();
            }
        }

        public void Detach(VillagePrototype game)
        {
            if (village == game)
                village = null;
        }

        public void InviteFriends()
        {
            if (!SteamHost || !steam.Invite())
                village?.Hud.ShowToast("Steam 오버레이에서 친구를 초대할 수 있습니다. 오버레이 설정을 확인해 주십시오.");
        }

        public bool Checkpoint(VillageSave character)
        {
            if (Submitting || !Online || character == null)
                return false;
            if (pendingGatheredDrops.Count > 0)
                return FlushGatheredDrops(character);
            if (authority != null && localIdentity != null)
                return authority.Checkpoint(localIdentity, character);
            return host != null && Send(host, new SessionPacket { type = SessionMessage.Checkpoint, character = character });
        }

        public bool SendChat(string message)
        {
            float now = Time.unscaledTime;
            if (!Online || village == null || leaveBy > 0f || now < nextLocalChat)
                return false;
            bool sent = authority != null && localIdentity != null ? RelayChat(localIdentity, message)
                : host != null && Send(host, new SessionPacket { type = SessionMessage.Chat, message = message });
            if (sent)
                nextLocalChat = now + ChatInterval;
            return sent;
        }

        private bool RelayChat(string identity, string message)
        {
            if (!VillageChatText.TryNormalize(message, out string text))
                return false;
            var sender = authority.Profile(identity);
            var packet = new SessionPacket { type = SessionMessage.Chat, player = sender.id, name = sender.name, message = text };
            foreach (var connection in connections)
                if (connection.Identity != null && !connection.Leaving)
                    Send(connection, packet);
            village?.ReceiveChat(sender.id, sender.name, text);
            return true;
        }

        internal bool SendConversation(ConversationCommand action, string target, string text = null, bool share = false)
        {
            if (!Online || village == null || leaveBy > 0f)
                return false;
            if (action == ConversationCommand.Start)
                PublishLocalPresence();
            var packet = new SessionPacket
            {
                type = SessionMessage.Conversation, conversationCommand = action,
                argument = target, message = text, value = share ? 1 : 0
            };
            if (authority != null && localIdentity != null)
                return ApplyConversationCommand(localIdentity, packet, null);
            return host != null && Send(host, packet);
        }

        private bool ApplyConversationCommand(string identity, SessionPacket packet, Connection connection)
        {
            bool speaking = packet.conversationCommand == ConversationCommand.Speak;
            float now = Time.unscaledTime;
            if (speaking && now < (connection?.NextChat ?? nextLocalChat))
                return false;
            bool changed = authority.ChangeConversation(identity, packet.conversationCommand, packet.argument, packet.message, packet.value != 0);
            if (!changed && packet.conversationCommand == ConversationCommand.Start)
            {
                const string unavailable = "지금은 이 캐릭터와 대화할 수 없다.";
                if (connection != null)
                    Send(connection, new SessionPacket { type = SessionMessage.Conversation, message = unavailable });
                else
                    village?.Hud.ShowToast(unavailable);
            }
            if (speaking && changed)
            {
                if (connection != null)
                    connection.NextChat = now + ChatInterval;
                else
                    nextLocalChat = now + ChatInterval;
            }
            return changed;
        }

        private void PublishLocalPresence()
        {
            // The host drives a passenger until they finish landing. Don't
            // publish interpolated poses over the confirmed destination.
            if (village.Worker.RidingPerson) return;
            var pose = village.CaptureAvatar();
            var conversations = village.CaptureObservedConversations();
            if (authority != null && localIdentity != null)
            {
                authority.Move(localIdentity, pose);
                authority.PublishNpcConversations(localIdentity, conversations);
            }
            else if (host != null)
                Send(host, new SessionPacket { type = SessionMessage.Move, avatar = pose, conversations = conversations });
        }

        public bool Submit(CampaignAction action, string argument = null, int value = 1, CharacterLook? incarnationLook = null, IgnitionCommand ignition = null, KitchenCommand kitchen = null, VesselCommand vessel = null) =>
            SubmitCommand(new SessionPacket
            {
                type = SessionMessage.Command, action = action, argument = argument, value = value, ignition = ignition, kitchen = kitchen, vessel = vessel,
                hasIncarnationLook = incarnationLook.HasValue, incarnationLook = incarnationLook.GetValueOrDefault()
            });

        private bool SubmitCommand(SessionPacket packet)
        {
            if (!Online || village == null || Submitting)
                return false;
            packet.request = ++requestSequence;
            packet.character = village.CaptureSave();
            if (!FlushGatheredDrops(packet.character))
                return false;
            if (authority != null && localIdentity != null)
            {
                if (packet.type == SessionMessage.GroundTransfer)
                    GroundTransfer(localIdentity, packet, null);
                else if (packet.type == SessionMessage.TimberWork)
                    TimberCommand(localIdentity, packet, null);
                else if (packet.type == SessionMessage.Mount)
                    MountCommand(localIdentity, packet, null);
                else if (packet.type == SessionMessage.ItemHandoff)
                {
                    WaitForHandoff(packet.request);
                    BeginItemHandoff(localIdentity, packet, null);
                }
                else
                    CampaignCommand(localIdentity, packet, null);
                PublishWorld();
                return true;
            }
            if (host == null || !Send(host, packet))
            {
                village.Hud.ShowToast("서버에 요청을 보내지 못했습니다.");
                return false;
            }
            waitingForRequest = packet.request;
            waitingForAutomaticHarvest = packet.automaticHarvest;
            waitingForItemHandoff = packet.type == SessionMessage.ItemHandoff;
            requestBy = Time.unscaledTime + ConnectionTimeout;
            return true;
        }

        public void ReturnToMenu()
        {
            if (leaveBy > 0 || waitingForRequest != 0)
                return;
            if (host != null && village != null)
            {
                var character = village.CaptureSave();
                if (!FlushGatheredDrops(character))
                {
                    village.Hud.ShowToast("채집 결과를 서버에 전송 중입니다. 잠시 후 다시 시도해 주십시오.");
                    return;
                }
                if (Send(host, new SessionPacket { type = SessionMessage.Leave, character = character }))
                {
                    leaveBy = Time.unscaledTime + 1.5f;
                    village.Worker.Cancel();
                    return;
                }
            }
            village?.SaveGame(false);
            QueueExit("");
        }

        private void QueueExit(string message)
        {
            exitRequested = true;
            exitMessage = message;
        }

        private void Update()
        {
            if (exitRequested)
            {
                exitRequested = false;
                if (IsDedicated)
                {
                    Shutdown(save: false);
                    Application.Quit();
                    return;
                }
                Shutdown();
                SessionMessageText(exitMessage, false);
                SceneManager.LoadScene(MenuScene);
                return;
            }
            steam.Poll(ReceiveSteam);
            float now = Time.unscaledTime;
            if (roomOpening is { Reloading: false } opening && now >= opening.Deadline)
                CancelRoomOpening("방을 여는 시간이 초과되었습니다. 다시 시도해 주세요.");
            if (leaveBy > 0 && now >= leaveBy)
            {
                QueueExit("");
                return;
            }
            if (dialing?.IsCompleted == true)
            {
                if (dialing.IsFaulted || !dialingClient.Connected)
                {
                    _ = dialing.Exception;
                    FailConnect("서버에 연결할 수 없습니다. 주소와 서버 상태를 확인해 주십시오.");
                    return;
                }
                host = new Connection { Tcp = new VillageTcpPeer(dialingClient) };
                dialing = null;
                dialingClient = null;
                if (!Send(host, new SessionPacket { type = SessionMessage.DiscoverWorld }))
                {
                    FailConnect("서버에 연결할 수 없습니다.");
                    return;
                }
            }
            if (Busy && Online && LocalPlayerId == null && now >= connectBy)
            {
                FailConnect("접속 대기 시간이 초과되었습니다.");
                return;
            }
            if (host != null)
            {
                if (host.Tcp != null)
                    ReadTcp(host, FromHost);
                else if (LocalPlayerId == null && now >= nextHello)
                {
                    nextHello = now + 1f;
                    Send(host, new SessionPacket { type = SessionMessage.Hello, appearance = SelectedCharacter });
                }

                if (host != null && (host.Tcp?.Closed == true || now - lastHostMessage >= ConnectionTimeout ||
                    host.Steam != 0 && !steam.IsInRoom(host.Steam)))
                {
                    if (village == null && LocalPlayerId == null)
                        FailConnect("방 또는 서버와의 연결이 끊어졌습니다.");
                    else
                        QueueExit(leaveBy > 0 ? "" : "방 또는 서버와의 연결이 끊어졌습니다.");
                    return;
                }
            }

            if (waitingForRequest != 0 && now >= requestBy)
            {
                waitingForRequest = 0;
                QueueExit("서버 응답 시간이 초과되었습니다. 방에 다시 입장해 주십시오.");
                return;
            }
            UpdateHarvestRequests();
            if (now >= nextNetwork && village != null && !village.HasLuckyHarvests && !Submitting && pendingGatheredDrops.Count > 0)
                FlushGatheredDrops(village.CaptureSave());
            if (authority != null && Online)
            {
                PollAuthority(now);
                if (authority == null || exitRequested)
                    return;
                ExpireItemHandoffs(now);
                if (authority.WillAdvance(Time.unscaledDeltaTime) && village != null)
                    Checkpoint(village.CaptureSave());
                if (authority.Tick(Time.unscaledDeltaTime))
                {
                    ObserveGroundEra(authority.World.era);
                    pendingGatheredDrops.Clear();
                    foreach (var connection in connections)
                        connection.PendingGroundDrops.Clear();
                    headlessTimber?.ApplyHeadlessEra(AuthorityEra);
                    foreach (var connection in connections)
                        if (connection.Identity != null && !connection.Leaving)
                            SendProfile(connection.Identity, connection, null, 0, true, transition: true);
                    if (localIdentity != null)
                        SendProfile(localIdentity, null, null, 0, true, transition: true);
                    SaveWorld();
                }
                ObserveGroundEra(authority.World.era);
                if (now >= nextSave)
                    SaveWorld();
            }
            if (now < nextNetwork)
                return;
            nextNetwork = now + WorldInterval;
            if (village != null && Online)
                PublishLocalPresence();
            if (authority != null && Online)
                PublishWorld();
        }

        private void PollAuthority(float now)
        {
            if (exitRequested)
                return;
            if (listener != null)
                for (int i = 0; i < 4 && listener.Pending(); i++)
                {
                    var client = listener.AcceptTcpClient();
                    if (connections.Count < 16)
                        connections.Add(new Connection { Tcp = new VillageTcpPeer(client), LastSeen = now });
                    else
                        client.Dispose();
                }

            for (int i = connections.Count - 1; i >= 0; i--)
            {
                var connection = connections[i];
                if (connection.Tcp != null)
                    ReadTcp(connection, FromClient);
                if (exitRequested)
                    return;
                if (connection.Leaving && now < connection.CloseAfter && connection.Tcp?.Closed != true)
                    continue;
                if (!connection.Leaving && connection.Tcp?.Closed != true && now - connection.LastSeen < ConnectionTimeout &&
                    (connection.Steam == 0 || steam.IsInRoom(connection.Steam)))
                    continue;
                connection.Tcp?.Dispose();
                if (connection.Identity != null)
                    authority.Disconnect(connection.Identity);
                connections.RemoveAt(i);
            }

            for (int i = 0; i < 16 && !exitRequested && console.TryDequeue(out string command); i++)
                RunConsoleCommand(command);
            if (exitRequested)
                return;
            if (IsDedicated && admin?.Closed == true && now >= nextAdminStopAttempt)
            {
                nextAdminStopAttempt = now + SaveInterval;
                if (TryStopHostedWorld())
                    return;
            }
            if (now >= nextPing)
                ProbeClientLatency(now);
        }

        private void ProbeClientLatency(float now)
        {
            nextPing = now + PingInterval;
            if (++pingSequence == 0)
                pingSequence = 1;
            foreach (var connection in connections)
            {
                if (connection.Identity == null || connection.Leaving)
                    continue;
                if (connection.PendingPing != 0)
                    connection.PingMilliseconds = -1;
                if (Send(connection, new SessionPacket { type = SessionMessage.Ping, request = pingSequence }))
                {
                    connection.PendingPing = pingSequence;
                    connection.PingSentAt = now;
                }
            }
        }

        private static void ReadTcp(Connection connection, Action<Connection, SessionPacket> consume)
        {
            for (int i = 0; i < 24 && !connection.Leaving && connection.Tcp.TryRead(out var data); i++)
            {
                if (!TryPacket(data, out var packet))
                {
                    connection.Leaving = true;
                    connection.Tcp.Dispose();
                    break;
                }
                consume(connection, packet);
            }
        }

        private void ReceiveSteam(ulong sender, byte[] data)
        {
            if (!TryPacket(data, out var packet) || kind != SessionKind.SteamFriends)
                return;
            if (authority != null)
            {
                var connection = connections.Find(candidate => candidate.Steam == sender);
                if (connection == null)
                {
                    if (packet.type != SessionMessage.Hello || connections.Count >= WorldCapacity.MaxConnections)
                        return;
                    connection = new Connection { Steam = sender, LastSeen = Time.unscaledTime };
                    connections.Add(connection);
                }
                FromClient(connection, packet);
            }
            else if (host?.Steam == sender)
                FromHost(host, packet);
        }

        private static bool TryPacket(byte[] data, out SessionPacket packet)
        {
            packet = null;
            try
            {
                packet = JsonUtility.FromJson<SessionPacket>(WireEncoding.GetString(data));
                return packet != null;
            }
            catch (ArgumentException) { return false; }
        }

        private bool Send(Connection connection, SessionPacket packet)
        {
            packet.kind = kind.GetValueOrDefault();
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(packet));
            if (data.Length > VillageTcpPeer.MaxPayload)
                return false;
            return connection.Tcp != null ? connection.Tcp.Send(data) : steam.Send(connection.Steam, data);
        }

        private void FromClient(Connection connection, SessionPacket packet)
        {
            if (connection.Leaving || exitRequested)
                return;
            if (packet.version != ProtocolVersion || packet.kind != kind)
            {
                Send(connection, new SessionPacket { type = SessionMessage.Error, message = "서버와 게임 버전이 다릅니다." });
                return;
            }
            connection.LastSeen = Time.unscaledTime;
            if (packet.type == SessionMessage.DiscoverWorld && connection.Tcp != null && connection.Identity == null)
            {
                Send(connection, new SessionPacket { type = SessionMessage.DiscoverWorld, worldId = authority.WorldId });
                return;
            }
            if (packet.type == SessionMessage.Hello)
            {
                Welcome(connection, packet);
                return;
            }
            if (connection.Identity == null || connection.Leaving)
                return;
            switch (packet.type)
            {
                case SessionMessage.Pong when packet.request != 0 && packet.request == connection.PendingPing:
                    connection.PingMilliseconds = Mathf.RoundToInt((Time.unscaledTime - connection.PingSentAt) * 1000f);
                    connection.PendingPing = 0;
                    break;
                case SessionMessage.Checkpoint:
                    authority.Checkpoint(connection.Identity, packet.character);
                    break;
                case SessionMessage.Move:
                    authority.Move(connection.Identity, packet.avatar);
                    authority.PublishNpcConversations(connection.Identity, packet.conversations);
                    break;
                case SessionMessage.Conversation:
                    ApplyConversationCommand(connection.Identity, packet, connection);
                    break;
                case SessionMessage.Command:
                    CampaignCommand(connection.Identity, packet, connection);
                    break;
                case SessionMessage.GroundTransfer:
                    GroundTransfer(connection.Identity, packet, connection);
                    break;
                case SessionMessage.ItemHandoff:
                    BeginItemHandoff(connection.Identity, packet, connection);
                    break;
                case SessionMessage.ItemHandoffReady:
                    CompleteItemHandoff(connection.Identity, packet, connection);
                    break;
                case SessionMessage.TimberWork:
                    TimberCommand(connection.Identity, packet, connection);
                    break;
                case SessionMessage.Carry:
                    authority.RequestCarry(connection.Identity, (CarryRequest)packet.value, packet.argument, packet.landing);
                    break;
                case SessionMessage.Mount:
                    MountCommand(connection.Identity, packet, connection);
                    break;
                case SessionMessage.HarvestLease:
                    ProcessHarvestLease(connection, packet);
                    break;
                case SessionMessage.GatheredDrops:
                    PublishGatheredDrops(connection.Identity, packet.character, packet.groundDrops);
                    break;
                case SessionMessage.Administration:
                    AdministrationCommand(connection.Identity, packet, connection);
                    break;
                case SessionMessage.Chat:
                    if (Time.unscaledTime >= connection.NextChat && RelayChat(connection.Identity, packet.message))
                        connection.NextChat = Time.unscaledTime + ChatInterval;
                    break;
                case SessionMessage.Leave:
                    authority.Checkpoint(connection.Identity, packet.character);
                    authority.Disconnect(connection.Identity);
                    connection.Identity = null;
                    SaveWorld();
                    Send(connection, new SessionPacket { type = SessionMessage.Leave });
                    connection.Leaving = true;
                    connection.CloseAfter = Time.unscaledTime + 1.5f;
                    break;
            }
        }

        private void Welcome(Connection connection, SessionPacket packet)
        {
            string token = null;
            if (connection.Identity == null)
            {
                var appearance = packet.appearance;
                if (appearance == null || !PortableCharacter.ValidId(appearance.id))
                {
                    Send(connection, new SessionPacket { type = SessionMessage.Error, message = "입장할 캐릭터를 선택해 주십시오." });
                    return;
                }
                string name = PortableCharacter.CleanName(appearance.name, "일꾼");
                string identity;
                if (connection.Steam != 0)
                    identity = "steam:" + connection.Steam + ":" + appearance.id;
                else if (string.IsNullOrEmpty(packet.token))
                    identity = "tcp:" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                else if (packet.token.Length == 68 && packet.token.StartsWith("tcp:", StringComparison.Ordinal) &&
                    authority.MatchesPortableCharacter(packet.token, appearance.id))
                    identity = packet.token;
                else
                {
                    Send(connection, new SessionPacket { type = SessionMessage.Error, value = 1, message = "이 서버에 이전 접속 기록이 없습니다. 다시 입장해 주십시오." });
                    return;
                }
                string portableId = connection.Tcp == null ? null : appearance.id;
                if (authority.IsBanned(identity, portableId))
                {
                    Send(connection, new SessionPacket { type = SessionMessage.Error, message = "서버에서 차단된 캐릭터입니다." });
                    return;
                }
                if (connection.Tcp != null && string.IsNullOrEmpty(packet.token) && authority.HasPortableCharacter(portableId))
                {
                    Send(connection, new SessionPacket { type = SessionMessage.Error, message = "이 월드에서 사용하던 캐릭터입니다. 기존 접속 기록으로 입장해 주십시오." });
                    return;
                }
                bool newDedicatedCharacter = connection.Tcp != null && string.IsNullOrEmpty(packet.token);
                if (!authority.Connect(identity, name, out var joined, appearance.look, portableId))
                {
                    Send(connection, new SessionPacket { type = SessionMessage.Error, message = JoinFailure(identity) });
                    return;
                }
                if (newDedicatedCharacter && !SaveWorld())
                {
                    authority.DiscardUnstoredCharacter(joined);
                    Send(connection, new SessionPacket { type = SessionMessage.Error, message = "월드에 새 캐릭터를 저장할 수 없습니다." });
                    return;
                }
                connection.Identity = identity;
                foreach (var drop in authority.SharedGroundDrops)
                    connection.PendingGroundDrops.Add(drop.id);
            }
            if (connection.Steam == 0)
                token = connection.Identity;
            var profile = authority.Profile(connection.Identity);
            Send(connection, new SessionPacket
            {
                type = SessionMessage.Welcome, character = profile.character, player = profile.id, token = token, woodland = authority.Woodland,
                firstWorldArrival = profile.FirstWorldArrival,
                mounts = authority.Mounts(), harvestSites = authority.HarvestSites(),
                harvestRevision = authority.HarvestRevision, harvestEra = authority.World.era, harvestDay = authority.World.day,
                status = authority.Status(connection.Identity, CanManageProfile(connection.Identity)), name = profile.name
            });
        }

        private string JoinFailure(string identity) => !authority.HasIdentity(identity) && !authority.HasFreeCharacterSlot
            ? $"월드 캐릭터 정원 {authority.CharacterLimit}명이 찼습니다. 이 월드에서 사용하던 캐릭터로 입장해 주십시오."
            : "방이 가득 찼거나 이 캐릭터가 이미 접속 중입니다.";

        private void CampaignCommand(string identity, SessionPacket packet, Connection connection)
        {
            if (packet.action == CampaignAction.SetCharacterLimit)
            {
                string feedback = CanManageProfile(identity) ? ExecuteAdministration(ServerAdminAction.SetCharacterLimit, null, packet.value)
                    : "월드 캐릭터 정원을 변경하려면 운영 권한이 필요합니다.";
                SendProfile(identity, connection, feedback, packet.request, includeCharacter: false, transition: false);
                return;
            }
            string message = "시대 정보가 변경되었습니다. 다시 시도해 주십시오.";
            bool success = authority.Checkpoint(identity, packet.character) &&
                authority.Perform(identity, packet.action, packet.argument, packet.value, CanManageProfile(identity), out message,
                    packet.hasIncarnationLook ? packet.incarnationLook : (CharacterLook?)null, packet.ignition, packet.kitchen, packet.vessel);
            bool characterChanged = success && packet.action != CampaignAction.VoteForEra && packet.action != CampaignAction.AnnounceEra &&
                packet.action != CampaignAction.CancelAnnouncement && packet.action != CampaignAction.ParticipateInEra && packet.action != CampaignAction.ObserveCampShortage;
            SendProfile(identity, connection, message, packet.request, characterChanged, transition: false);
            if (success)
            {
                if (packet.action == CampaignAction.AnnounceEra || packet.action == CampaignAction.CancelAnnouncement)
                    RecordAdminOperation(message);
                SaveWorld();
                // Publish the departure before a quick keep-look arrival can
                // put the same character back in the visible roster.
                if (connection != null && packet.action is (CampaignAction.DepartIncarnation or CampaignAction.CancelIncarnationDeparture))
                    PublishWorld();
            }
        }

        private void SendProfile(string identity, Connection connection, string message, int request, bool includeCharacter, bool transition,
            string collectedDropId = null, int collectedQuantity = 0, GroundDropSave remainder = null,
            HarvestPickupResult[] automaticHarvests = null, TimberYield[] timberAcquired = null, MountSave[] mounts = null,
            TimberResult timberResult = default, int timberCutProgress = 0, ItemHandoffReceipt itemHandoff = null)
        {
            var packet = new SessionPacket
            {
                type = SessionMessage.Profile, character = includeCharacter ? authority.Profile(identity).character : null,
                status = authority.Status(identity, CanManageProfile(identity)), world = authority.World, message = message,
                request = request, value = transition ? 1 : 0, collectedDropId = collectedDropId,
                collectedQuantity = collectedQuantity, groundDrop = remainder,
                automaticHarvest = automaticHarvests != null, automaticHarvests = automaticHarvests,
                timberAcquired = timberAcquired, timberResult = timberResult, timberCutProgress = timberCutProgress, mounts = mounts,
                itemHandoff = itemHandoff
            };
            if (connection == null)
                ApplyProfile(packet);
            else
                Send(connection, packet);
        }

        private void PublishWorld()
        {
            var avatars = authority.Avatars();
            var woodland = authority.Woodland;
            var mounts = authority.Mounts();
            int harvestRevision = authority.HarvestRevision;
            var harvestSites = authority.HarvestSites();
            headlessTimber?.PresentTimberMotions(woodland);
            long now = GroundDropSave.UtcNow;
            authority.ReleaseExpiredDrops(now, SyncGroundChange);
            foreach (var connection in connections)
            {
                if (connection.Identity == null || connection.Leaving)
                    continue;
                bool receiveTimber = woodland != null && woodland.revision != connection.TimberRevision;
                bool sent = Send(connection, new SessionPacket
                {
                    type = SessionMessage.World, world = authority.World, avatars = avatars, pickupUtc = now,
                    conversations = authority.ConversationsFor(connection.Identity),
                    woodland = receiveTimber ? woodland : null,
                    mounts = mounts, harvestRevision = harvestRevision,
                    harvestSites = connection.HarvestRevision != harvestRevision ? harvestSites : null,
                    harvestEra = authority.World.era, harvestDay = authority.World.day,
                    status = authority.Status(connection.Identity, CanManageProfile(connection.Identity))
                });
                if (sent)
                    connection.HarvestRevision = harvestRevision;
                if (sent && receiveTimber)
                    connection.TimberRevision = woodland.revision;
                SendGroundChanges(connection);
            }
            if (village != null && localIdentity != null)
            {
                UpdateStatus(authority.Status(localIdentity, CanManageProfile(localIdentity)));
                village.ApplySharedWorld(authority.World, avatars, authority.ConversationsFor(localIdentity));
                village.PresentWoodland(woodland);
                village.PresentMounts(mounts);
                RefreshHostHarvestStock();
            }
        }

        private void FromHost(Connection connection, SessionPacket packet)
        {
            if (packet.version != ProtocolVersion || packet.kind != kind)
            {
                if (LocalPlayerId == null)
                    FailConnect("서버와 게임 버전이 다릅니다.");
                return;
            }
            lastHostMessage = Time.unscaledTime;
            if (packet.world != null)
                ObserveGroundEra(packet.world.era);
            if (packet.type == SessionMessage.DiscoverWorld && connection.Tcp != null && dedicatedWorldKey == null &&
                Guid.TryParseExact(packet.worldId, "N", out var worldId))
            {
                dedicatedWorldKey = "workerborn.world." + worldId.ToString("N") + "." + SelectedCharacter.id;
                SendDedicatedHello(connection, PlayerPrefs.GetString(dedicatedWorldKey, ""));
            }
            else if (packet.type == SessionMessage.Welcome && LocalPlayerId == null && packet.character != null && !string.IsNullOrEmpty(packet.player) &&
                (connection.Tcp == null || dedicatedWorldKey != null))
            {
                LocalPlayerId = packet.player;
                joinName = packet.name;
                InitialCharacter = packet.character;
                FirstWorldArrival = packet.firstWorldArrival;
                initialWoodland = packet.woodland;
                ReceiveHarvestStock(packet.harvestSites, packet.harvestRevision, packet.harvestEra, packet.harvestDay);
                initialMounts = packet.mounts;
                Status = packet.status;
                if (connection.Tcp != null && !string.IsNullOrEmpty(packet.token))
                {
                    PlayerPrefs.SetString(dedicatedWorldKey, packet.token);
                    PlayerPrefs.Save();
                }
                OpenVillage();
            }
            else if (packet.type == SessionMessage.Error && LocalPlayerId == null)
            {
                if (packet.value == 1)
                    ForgetDedicatedToken();
                FailConnect(packet.message);
            }
            else if (packet.type == SessionMessage.Leave && leaveBy > 0)
                QueueExit("");
            else if (packet.type == SessionMessage.Ping && LocalPlayerId != null)
                Send(connection, new SessionPacket { type = SessionMessage.Pong, request = packet.request });
            else if (packet.type == SessionMessage.RemoveClient && LocalPlayerId != null)
            {
                if (packet.value == 1 && connection.Tcp != null)
                    ForgetDedicatedToken();
                QueueExit(packet.message);
            }
            else if (packet.type == SessionMessage.Administration && LocalPlayerId != null)
                ApplyAdministrationReply(packet);
            else if (packet.type == SessionMessage.HarvestLease)
                ReceiveHarvestLease(packet);
            else if (packet.type == SessionMessage.Profile)
                ApplyProfile(packet);
            else if (packet.type == SessionMessage.ItemHandoffOffer && LocalPlayerId != null)
                PrepareItemHandoff(packet);
            else if (packet.type == SessionMessage.ItemHandoff && packet.itemHandoff != null)
                village?.PresentItemHandoff(packet.itemHandoff);
            else if (packet.type == SessionMessage.TimberImpact && LocalPlayerId != null)
                village?.PlayRemoteTimberImpact(packet.timberOrder);
            else if (packet.type == SessionMessage.TimberLanding && LocalPlayerId != null)
            {
                village?.PlayTimberLanding(packet.timberContact);
                ReceiveGroundChanges(packet);
            }
            else if (packet.type == SessionMessage.Chat && village != null && !string.IsNullOrEmpty(packet.player) &&
                VillageChatText.TryNormalize(packet.message, out string text))
                village.ReceiveChat(packet.player, PortableCharacter.CleanName(packet.name, "일꾼"), text);
            else if (packet.type == SessionMessage.Conversation && !string.IsNullOrEmpty(packet.message))
                village?.Hud.ShowToast(packet.message);
            else if (packet.type == SessionMessage.World)
            {
                SynchronizePickupClock(packet.pickupUtc);
                UpdateStatus(packet.status);
                if (village != null)
                {
                    village.ApplySharedWorld(packet.world, packet.avatars, packet.conversations);
                    village.PresentWoodland(packet.woodland);
                    village.PresentMounts(packet.mounts);
                }
                ReceiveHarvestStock(packet.harvestSites, packet.harvestRevision, packet.harvestEra, packet.harvestDay);
                if (village == null)
                {
                    if (packet.woodland != null)
                        initialWoodland = packet.woodland;
                    if (packet.mounts != null)
                        initialMounts = packet.mounts;
                }
            }
            else if (packet.type == SessionMessage.GroundItems && LocalPlayerId != null)
                ReceiveGroundChanges(packet);
        }

        private void SendDedicatedHello(Connection connection, string token)
        {
            if (!Send(connection, new SessionPacket { type = SessionMessage.Hello, appearance = SelectedCharacter, token = token }))
                FailConnect("서버에 접속 기록을 보내지 못했습니다.");
        }

        private void ForgetDedicatedToken()
        {
            if (dedicatedWorldKey == null)
                return;
            PlayerPrefs.DeleteKey(dedicatedWorldKey);
            PlayerPrefs.Save();
        }

        private void ApplyProfile(SessionPacket packet)
        {
            if (packet.world != null)
                ObserveGroundEra(packet.world.era);
            bool currentGroundEra = packet.world?.era >= groundDropEra;
            UpdateStatus(packet.status);
            Action<int> handoffCompletion = null;
            bool handoffReply = false;
            if (packet.request != 0 && packet.request == waitingForRequest)
            {
                waitingForRequest = 0;
                waitingForAutomaticHarvest = false;
                if (waitingForItemHandoff)
                {
                    handoffReply = true;
                    handoffCompletion = outgoingHandoffCompletion;
                    outgoingHandoffCompletion = null;
                    waitingForItemHandoff = false;
                }
            }
            if (village != null)
            {
                var harvests = packet.automaticHarvest ? packet.automaticHarvests ?? Array.Empty<HarvestPickupResult>() : null;
                if (harvests != null && currentGroundEra)
                    ApplyAutomaticHarvestLedger(harvests);
                bool dismountedForWork = packet.mounts != null && village.Worker.WaitingForWorkDismount &&
                    !Array.Exists(packet.mounts, row => row?.rider == LocalPlayerId);
                village.ApplySessionProfile(packet.character, packet.world, dismountedForWork ? null : packet.message, packet.value == 1, harvests,
                    handoff: packet.itemHandoff != null);
                if (packet.itemHandoff != null)
                    village.PresentItemHandoff(packet.itemHandoff);
                village.PresentMounts(packet.mounts);
                if (packet.timberAcquired is { Length: > 0 })
                    village.PlayTimberAcquisitions(village.Worker, packet.timberAcquired);
                ReceiveTimberWorkReply(packet);
                if (currentGroundEra && !string.IsNullOrEmpty(packet.collectedDropId))
                    ApplyGroundPickupReply(packet);
                if (!packet.automaticHarvest && !handoffReply && packet.request != 0 && packet.request == requestSequence)
                {
                    village.Hud.FinishDialogueWorldReply(packet.character != null, packet.message);
                    village.IgnitionReply(packet.character != null);
                }
            }
            else if (InitialCharacter != null && packet.character != null)
                InitialCharacter = packet.character;
            handoffCompletion?.Invoke(packet.itemHandoff?.quantity ?? 0);
        }

        private void UpdateStatus(CampaignStatus status)
        {
            if (status == null)
                return;
            if (status.deadline > 0 && status.deadline != Status?.deadline)
                village?.Hud.ShowToast("시대 전환이 예고되었습니다. 메뉴의 공동 환생 창에서 참여 여부를 선택할 수 있습니다.");
            bool changed = Status?.canAnnounce != status.canAnnounce;
            Status = status;
            if (!status.canAnnounce)
                Administration = null;
            if (changed)
                village?.Hud.RefreshWindows();
        }

        private void ReadConsole()
        {
            try
            {
                while (true)
                {
                    string command = Console.ReadLine();
                    if (command == null)
                        break;
                    if (command.Length <= DedicatedAdminProtocol.MaxCommandLength && console.Count < 16)
                        console.Enqueue(command);
                }
            }
            catch (IOException) { }
        }

        private void RunConsoleCommand(string command)
        {
            string[] words = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return;
            switch (words[0].ToLowerInvariant())
            {
                case "save":
                    ExecuteAdministration(ServerAdminAction.Save, null, 0);
                    break;
                case "stop":
                    adminStopFailed = !TryStopHostedWorld();
                    if (adminStopFailed)
                        PublishAdminStatus();
                    break;
                case "status": PublishAdminStatus(); break;
                case "cancel": authority.Announce(CampaignAction.CancelAnnouncement, 0, out string canceled); RecordAdminOperation(canceled); SaveWorld(); break;
                case "announce" when words.Length == 2 && int.TryParse(words[1], out int days):
                    authority.Announce(CampaignAction.AnnounceEra, days, out string announced);
                    RecordAdminOperation(announced); SaveWorld(); break;
                case "character-limit" when words.Length == 1:
                    Debug.Log($"Characters: {authority.CreatedCharacters}/{authority.CharacterLimit}. Current quest scale: {authority.World.requirementCharacters}.");
                    break;
                case "character-limit" when words.Length == 2 && int.TryParse(words[1], out int limit):
                    ExecuteAdministration(ServerAdminAction.SetCharacterLimit, null, limit);
                    break;
                case "ban" when words.Length == 2: ExecuteAdministration(ServerAdminAction.Ban, words[1], 0); break;
                case "unban" when words.Length == 2: ExecuteAdministration(ServerAdminAction.Unban, words[1], 0); break;
                case "delete-character" when words.Length == 2: ExecuteAdministration(ServerAdminAction.DeleteCharacter, words[1], 0); break;
                case "grant-operator" when words.Length == 2: ExecuteAdministration(ServerAdminAction.GrantOperator, words[1], 0); break;
                case "revoke-operator" when words.Length == 2: ExecuteAdministration(ServerAdminAction.RevokeOperator, words[1], 0); break;
                default:
                    Debug.Log("Workerborn server commands: character-limit [count], announce <days>, cancel, save, stop, ban <id>, unban <id>, delete-character <id>, grant-operator <id>, revoke-operator <id>");
                    break;
            }
        }

        private void PublishAdminStatus()
        {
            if (admin == null || listener == null)
                return;
            var status = CaptureAdministration();
            status.stopFailed = adminStopFailed;
            adminStopFailed = false;
            admin.Publish(JsonUtility.ToJson(status));
        }

        private void RemoveClient(string identity, string message, bool deleted)
        {
            var connection = connections.Find(candidate => candidate.Identity == identity && !candidate.Leaving);
            if (connection == null)
                return;
            Send(connection, new SessionPacket { type = SessionMessage.RemoveClient, message = message, value = deleted ? 1 : 0 });
            connection.Identity = null;
            connection.Leaving = true;
            connection.CloseAfter = Time.unscaledTime + 1.5f;
        }

        private bool TryStopHostedWorld()
        {
            CheckpointLocalHost();
            var connected = authority.Profiles.Where(profile => authority.IsConnected(profile.identity))
                .Select(profile => (profile, previousEnd: profile.lastDisconnectedUtc)).ToArray();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var entry in connected)
                entry.profile.lastDisconnectedUtc = now;
            if (!SaveWorld())
            {
                foreach (var entry in connected)
                    entry.profile.lastDisconnectedUtc = entry.previousEnd;
                return false;
            }
            Debug.Log("월드를 저장하고 서버를 종료한다.");
            QueueExit(IsDedicated ? "" : "월드를 저장하고 Steam 방을 닫았습니다.");
            return true;
        }

        private bool TrySaveCharacterLimit(int limit, out string message)
        {
            int previousLimit = authority.World.characterLimit;
            int previousRequirements = authority.World.requirementCharacters;
            if (!authority.TrySetCharacterLimit(limit, out message))
                return false;
            if (SaveWorld())
                return true;

            authority.World.characterLimit = previousLimit;
            authority.World.requirementCharacters = previousRequirements;
            message = "캐릭터 정원 변경을 저장하지 못했습니다.";
            return false;
        }

        private void RegisterSolo()
        {
            // Reuse the live identities even if the launcher list disappeared during play.
            if (!LaunchDirectory.Load().Store(selectedWorld, SelectedCharacter, out var error,
                selectSolo: true, visitedWorld: selectedWorld.Key))
                throw new IOException("Could not register the saved world: " + error);
        }

        private bool SaveWorld(bool manualSolo = false)
        {
            if (authority == null || savePath == null || HasLocalWorld && !manualSolo)
                return false;
            nextSave = Time.unscaledTime + SaveInterval;
            try
            {
                if (manualSolo)
                {
                    bool firstWrite = saveLock == null;
                    LockWorld();
                    if (firstWrite && VillageSaveStore.HasSaveAt(savePath))
                    {
                        // A different session claimed this unsaved slot.
                        saveLock.Dispose();
                        saveLock = null;
                        return false;
                    }
                }
                WorldRecordFile.Write(savePath, JsonUtility.ToJson(authority.Export()), loadedBackup,
                    manualSolo ? RegisterSolo : null);
                loadedBackup = false;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogError("Workerborn could not save the world: " + e.Message);
                return false;
            }
        }

        private void FailConnect(string message)
        {
            Shutdown(save: false);
            SessionMessageText(message, false);
        }

        private void SessionMessageText(string message, bool busy)
        {
            MenuMessage = message;
            Busy = busy;
        }

        private void Shutdown(bool save = true)
        {
            if (save && (Online || IsDedicated))
                SaveWorld();
            operationGeneration++;
            listener?.Stop();
            listener = null;
            admin?.Dispose();
            admin = null;
            foreach (var connection in connections)
                connection.Tcp?.Dispose();
            connections.Clear();
            host?.Tcp?.Dispose();
            host = null;
            dialingClient?.Dispose();
            dialingClient = null;
            if (dialing != null)
                _ = dialing.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            dialing = null;
            roomOpening = null;
            steam.Leave();
            saveLock?.Dispose();
            saveLock = null;
            authority = null;
            localIdentity = null;
            selectedWorld = null;
            visitKey = null;
            SelectedCharacter = null;
            joinName = null;
            dedicatedWorldKey = null;
            LocalPlayerId = null;
            InitialCharacter = null;
            FirstWorldArrival = false;
            Status = null;
            initialWoodland = null;
            initialMounts = null;
            ClearTimberWorkReply();
            ClearHarvestNetwork();
            pendingSoloReload = null;
            reloadNotice = null;
            Administration = null;
            adminLog.Clear();
            village = null;
            kind = null;
            Busy = false;
            waitingForRequest = 0;
            waitingForAutomaticHarvest = false;
            waitingForItemHandoff = false;
            pendingHandoffs.Clear();
            outgoingHandoffCompletion = null;
            receivedGroundDrops.Clear();
            pendingGatheredDrops.Clear();
            pickupClockAtSync = 0;
            groundDropEra = 0;
            leaveBy = 0;
            nextLocalChat = 0;
            inviteWhenReady = false;
        }

        private void OnApplicationQuit()
        {
            if (village != null && Online)
                village.SaveGame(false);
            Shutdown();
            steam.Dispose();
        }

        private static string Option(string[] args, string option)
        {
            int index = Array.IndexOf(args, option);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

    }
}
