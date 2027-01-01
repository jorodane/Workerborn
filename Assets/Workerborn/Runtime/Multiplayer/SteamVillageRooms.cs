using System;
using System.Collections.Generic;

#if UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID
using System.Runtime.InteropServices;
using Steamworks;
#endif

namespace Workerborn
{
    internal sealed class SteamVillageRooms : IDisposable, ISteamRoomHost
    {
        internal readonly struct Room
        {
            internal readonly ulong Lobby;
            internal readonly string Key, Name, Detail;
            internal Room(ulong lobby, string key, string name, string detail)
            {
                Lobby = lobby;
                Key = key;
                Name = name;
                Detail = detail;
            }
        }

        // Friends-only lobbies are absent from Steam's public search. Merge
        // the two asynchronous sources by lobby ID, preferring a friend's name.
        private readonly Dictionary<ulong, string> friends = new Dictionary<ulong, string>();
        private readonly List<ulong> publicLobbies = new List<ulong>();
        private Action roomsChanged;
        public bool Searching { get; private set; }
        internal void StopBrowsing()
        {
            roomsChanged = null;
            Searching = false;
            friends.Clear();
            publicLobbies.Clear();
        }

#if UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID
        private readonly IntPtr[] buffer = new IntPtr[16];
        private const int Channel = 25;
        private const string GameKey = "workerborn_protocol";
        private const string WorldKey = "workerborn_world";
        private const string TitleKey = "workerborn_title";
        private const string MembersKey = "workerborn_members";
        private Callback<LobbyDataUpdate_t> lobbyUpdated;
        private Callback<LobbyChatUpdate_t> membersChanged;
        private CallResult<LobbyMatchList_t> found;
        private bool ready;
        private Callback<GameLobbyJoinRequested_t> invitation;
        private Callback<SteamNetworkingMessagesSessionRequest_t> networkingRequest;
        private CallResult<LobbyCreated_t> created;
        private CallResult<LobbyEnter_t> entered;
        private CSteamID lobby;
        private int roomRequest;
        public ulong User => SteamUser.GetSteamID().m_SteamID;
        public ulong Owner => lobby.IsValid() ? SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID : 0;
        public string PlayerName => SteamFriends.GetPersonaName();

        public bool Initialize(Action<ulong> invited)
        {
            if (ready)
                return true;
            try
            {
                ready = SteamAPI.Init();
                if (!ready)
                    return false;
                invitation = Callback<GameLobbyJoinRequested_t>.Create(value => invited(value.m_steamIDLobby.m_SteamID));
                networkingRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(value =>
                {
                    var remote = value.m_identityRemote;
                    if (IsInRoom(remote.GetSteamID64()))
                        SteamNetworkingMessages.AcceptSessionWithUser(ref remote);
                });
                found = CallResult<LobbyMatchList_t>.Create();
                lobbyUpdated = Callback<LobbyDataUpdate_t>.Create(value =>
                {
                    if (value.m_ulSteamIDMember == value.m_ulSteamIDLobby && friends.ContainsKey(value.m_ulSteamIDLobby))
                        roomsChanged?.Invoke();
                });
                membersChanged = Callback<LobbyChatUpdate_t>.Create(value =>
                {
                    if (value.m_ulSteamIDLobby == lobby.m_SteamID && Owner == User)
                        PublishMembers();
                });
                created = CallResult<LobbyCreated_t>.Create();
                entered = CallResult<LobbyEnter_t>.Create();
                SteamNetworkingUtils.InitRelayNetworkAccess();
                return true;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is InvalidOperationException)
            {
                Dispose();
                return false;
            }
        }

        public void Host(LocalWorld world, bool isPublic, Action<bool> completed)
        {
            if (created.IsActive() || entered.IsActive())
            {
                completed(false);
                return;
            }
            int request = ++roomRequest;
            var visibility = isPublic ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
            created.Set(SteamMatchmaking.CreateLobby(visibility, WorldCapacity.MaxConnections), (value, failed) =>
            {
                bool joined = !failed && value.m_eResult == EResult.k_EResultOK;
                if (request != roomRequest)
                {
                    if (joined)
                        SteamMatchmaking.LeaveLobby(new CSteamID(value.m_ulSteamIDLobby));
                    return;
                }
                if (!joined)
                {
                    completed(false);
                    return;
                }
                lobby = new CSteamID(value.m_ulSteamIDLobby);
                // Don't advertise a session until the host has loaded the save
                // and the village is ready to receive the first guest.
                if (!SteamMatchmaking.SetLobbyJoinable(lobby, false) ||
                    !SteamMatchmaking.SetLobbyData(lobby, WorldKey, world.id) ||
                    !SteamMatchmaking.SetLobbyData(lobby, TitleKey, world.name))
                {
                    Leave();
                    completed(false);
                    return;
                }
                completed(true);
            });
        }

        private bool PublishMembers() => SteamMatchmaking.SetLobbyData(lobby, MembersKey,
            SteamMatchmaking.GetNumLobbyMembers(lobby).ToString());

        public bool Publish(int version) => lobby.IsValid() && Owner == User && PublishMembers() &&
            SteamMatchmaking.SetLobbyData(lobby, GameKey, version.ToString()) &&
            SteamMatchmaking.SetLobbyJoinable(lobby, true);

        public void Join(ulong id, int version, Action<bool> completed)
        {
            if (created.IsActive() || entered.IsActive())
            {
                completed(false);
                return;
            }
            int request = ++roomRequest;
            entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(id)), (value, failed) =>
            {
                bool joined = !failed && value.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
                if (request != roomRequest)
                {
                    if (joined)
                        SteamMatchmaking.LeaveLobby(new CSteamID(value.m_ulSteamIDLobby));
                    return;
                }
                if (!joined)
                {
                    completed(false);
                    return;
                }
                lobby = new CSteamID(value.m_ulSteamIDLobby);
                if (SteamMatchmaking.GetLobbyData(lobby, GameKey) != version.ToString())
                {
                    Leave();
                    completed(false);
                    return;
                }
                completed(true);
            });
        }

        public void Browse(int version, Action changed, ulong invitation)
        {
            StopBrowsing();
            found.Cancel();
            roomsChanged = changed;
            if (invitation != 0)
            {
                friends.Add(invitation, "초대받은 월드");
                SteamMatchmaking.RequestLobbyData(new CSteamID(invitation));
                return;
            }
            var flags = EFriendFlags.k_EFriendFlagImmediate;
            for (int i = 0, count = SteamFriends.GetFriendCount(flags); i < count; i++)
            {
                var friend = SteamFriends.GetFriendByIndex(i, flags);
                if (SteamFriends.GetFriendGamePlayed(friend, out var game) && game.m_gameID.AppID() == SteamUtils.GetAppID() &&
                    game.m_steamIDLobby.IsValid() && !friends.ContainsKey(game.m_steamIDLobby.m_SteamID))
                {
                    friends.Add(game.m_steamIDLobby.m_SteamID, PortableCharacter.CleanName(SteamFriends.GetFriendPersonaName(friend), "친구"));
                    SteamMatchmaking.RequestLobbyData(game.m_steamIDLobby);
                }
            }
            SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, version.ToString(), ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(1);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            var request = SteamMatchmaking.RequestLobbyList();
            if (request == SteamAPICall_t.Invalid)
                return;
            Searching = true;
            found.Set(request, (list, failed) =>
            {
                if (roomsChanged == null)
                    return;
                Searching = false;
                if (!failed)
                    for (int i = 0; i < list.m_nLobbiesMatching; i++)
                        publicLobbies.Add(SteamMatchmaking.GetLobbyByIndex(i).m_SteamID);
                roomsChanged.Invoke();
            });
        }

        public List<Room> Rooms(int version)
        {
            var rooms = new List<Room>();
            foreach (var friend in friends)
                Add(friend.Key, friend.Value);
            foreach (ulong id in publicLobbies)
                if (!friends.ContainsKey(id))
                    Add(id, null);
            return rooms;

            void Add(ulong id, string friend)
            {
                var room = new CSteamID(id);
                if (SteamMatchmaking.GetLobbyData(room, GameKey) != version.ToString())
                    return;
                // Steam only supplies the full member list to joined users.
                int.TryParse(SteamMatchmaking.GetLobbyData(room, MembersKey), out int count);
                if (count >= WorldCapacity.MaxConnections)
                    return;
                string world = SteamMatchmaking.GetLobbyData(room, WorldKey);
                string name = PortableCharacter.CleanName(SteamMatchmaking.GetLobbyData(room, TitleKey), friend ?? "공개 월드");
                string detail = friend == null ? "공개" : $"친구 · {friend}";
                if (count > 0)
                    detail += $"    {count} / {WorldCapacity.MaxConnections}";
                // A new lobby is created every time the same saved world opens.
                string key = PortableCharacter.ValidId(world) ? "steam:" + world : "lobby:" + id;
                rooms.Add(new Room(id, key, name, detail));
            }
        }

        public bool Invite()
        {
            if (!ready || !lobby.IsValid() || !SteamUtils.IsOverlayEnabled())
                return false;
            SteamFriends.ActivateGameOverlayInviteDialog(lobby);
            return true;
        }

        public bool IsInRoom(ulong user)
        {
            if (!ready || !lobby.IsValid() || user == 0 || user == User)
                return false;
            for (int i = 0, count = SteamMatchmaking.GetNumLobbyMembers(lobby); i < count; i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == user)
                    return true;
            return false;
        }

        public string NameOf(ulong user) => SteamFriends.GetFriendPersonaName(new CSteamID(user));

        public void Poll(Action<ulong, byte[]> received)
        {
            if (!ready)
                return;
            SteamAPI.RunCallbacks();
            int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, buffer, buffer.Length);
            for (int i = 0; i < count; i++)
                try
                {
                    var message = SteamNetworkingMessage_t.FromIntPtr(buffer[i]);
                    ulong sender = message.m_identityPeer.GetSteamID64();
                    if (!IsInRoom(sender) || message.m_cbSize < 1 || message.m_cbSize > VillageTcpPeer.MaxPayload)
                        continue;
                    var data = new byte[message.m_cbSize];
                    Marshal.Copy(message.m_pData, data, 0, data.Length);
                    received(sender, data);
                }
                finally { SteamNetworkingMessage_t.Release(buffer[i]); }
        }

        public bool Send(ulong user, byte[] data)
        {
            if (!IsInRoom(user) || data.Length > VillageTcpPeer.MaxPayload)
                return false;
            var remote = new SteamNetworkingIdentity();
            remote.SetSteamID64(user);
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                return SteamNetworkingMessages.SendMessageToUser(ref remote, handle.AddrOfPinnedObject(), (uint)data.Length,
                    Constants.k_nSteamNetworkingSend_Reliable | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession,
                    Channel) == EResult.k_EResultOK;
            }
            finally { handle.Free(); }
        }

        public void Leave()
        {
            if (!ready)
                return;
            roomRequest++;
            if (lobby.IsValid())
            {
                if (Owner == User)
                {
                    SteamMatchmaking.SetLobbyJoinable(lobby, false);
                    SteamMatchmaking.DeleteLobbyData(lobby, GameKey);
                }
                for (int i = 0, count = SteamMatchmaking.GetNumLobbyMembers(lobby); i < count; i++)
                {
                    var member = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i);
                    if (member.m_SteamID == User)
                        continue;
                    var remote = new SteamNetworkingIdentity();
                    remote.SetSteamID(member);
                    SteamNetworkingMessages.CloseSessionWithUser(ref remote);
                }
                SteamMatchmaking.LeaveLobby(lobby);
            }
            lobby = CSteamID.Nil;
        }

        public void Dispose()
        {
            if (!ready)
                return;
            Leave();
            StopBrowsing();
            found?.Dispose();
            lobbyUpdated?.Dispose();
            membersChanged?.Dispose();
            invitation?.Dispose();
            networkingRequest?.Dispose();
            created?.Dispose();
            entered?.Dispose();
            SteamAPI.Shutdown();
            ready = false;
        }
#else
        public ulong User => 0;
        public ulong Owner => 0;
        public string PlayerName => "";
        public bool Initialize(Action<ulong> invited) => false;
        public void Host(LocalWorld world, bool isPublic, Action<bool> completed) => completed(false);
        public bool Publish(int version) => false;
        public void Join(ulong id, int version, Action<bool> completed) => completed(false);
        public void Browse(int version, Action changed, ulong invitation) { }
        public List<Room> Rooms(int version) => new List<Room>();
        public bool Invite() => false;
        public bool IsInRoom(ulong user) => false;
        public string NameOf(ulong user) => "";
        public void Poll(Action<ulong, byte[]> received) { }
        public bool Send(ulong user, byte[] data) => false;
        public void Leave() { }
        public void Dispose() { }
#endif
    }
}
