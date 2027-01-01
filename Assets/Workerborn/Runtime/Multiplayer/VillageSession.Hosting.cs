using System;
using UnityEngine;

namespace Workerborn
{
    internal interface ISteamRoomHost
    {
        bool Initialize(Action<ulong> invited);
        void Host(LocalWorld world, bool isPublic, Action<bool> completed);
        bool Publish(int version);
        void Leave();
    }

    internal sealed partial class VillageSession
    {
        // Creating a lobby must not put the live solo world in network mode.
        // The lobby stays closed until the saved world and its host are restored.
        private sealed class RoomOpening
        {
            internal ISteamRoomHost Lobby;
            internal bool Public;
            internal float Deadline;
            internal Action<string> Failed;
            internal bool Reloading;
        }

        private RoomOpening roomOpening;
        internal bool CloseSteamRoom() => SteamHost && !Submitting && !exitRequested && TryStopHostedWorld();

        internal bool CanOpenRoom => HasLocalWorld && SelectedCharacter != null && localIdentity != null &&
            authority != null && village != null && !Busy && !exitRequested && roomOpening == null;

        internal void OpenCurrentRoom(bool isPublic, Action<string> failed, ISteamRoomHost lobby = null)
        {
            if (!CanOpenRoom || !village.CanOpenRoom)
            {
                failed("지금은 이 월드를 멀티플레이로 열 수 없습니다.");
                return;
            }
            lobby ??= steam;
            if (!lobby.Initialize(RequestInvitation))
            {
                failed("Steam 연결이 필요합니다. Steam에서 게임을 실행한 뒤 다시 시도해 주십시오.");
                return;
            }
            var request = roomOpening = new RoomOpening
            {
                Lobby = lobby, Public = isPublic, Failed = failed, Deadline = Time.unscaledTime + ConnectionTimeout
            };
            lobby.Host(selectedWorld, isPublic, success =>
            {
                if (roomOpening != request || request.Reloading) return;
                if (!success)
                    CancelRoomOpening("Steam 방을 만들 수 없습니다.");
                else if (village == null || !village.BeginRoomTransition(() => roomOpening == request))
                    CancelRoomOpening("지금은 이 월드를 멀티플레이로 열 수 없습니다.");
            });
        }

        internal void CancelRoomOpening(string error = null)
        {
            if (roomOpening is not { Reloading: false } request) return;
            roomOpening = null;
            request.Lobby.Leave();
            if (error != null) request.Failed(error);
        }

        internal void PublishRestoredRoom(RebirthZone zone, ref string notice)
        {
            if (roomOpening is not { Reloading: true } request) return;
            roomOpening = null;
            ConfigureCloudArea(zone);
            // Called during scene initialization, before the next network poll.
            if (!request.Lobby.Publish(ProtocolVersion))
            {
                request.Lobby.Leave();
                notice = Locale.Text("Steam 방을 열지 못해 싱글플레이를 계속합니다.");
                return;
            }
            kind = SessionKind.SteamFriends;
            Status = authority.Status(localIdentity, true);
            inviteWhenReady = !request.Public;
            notice = Locale.Text(request.Public ? "Steam 공개 방을 열었습니다." : "Steam 친구 방을 열었습니다.");
        }
    }
}
