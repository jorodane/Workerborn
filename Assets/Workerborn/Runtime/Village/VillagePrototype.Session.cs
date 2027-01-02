using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly HashSet<string> currentPeers = new HashSet<string>();
        private readonly List<string> departedPeers = new List<string>();
        private readonly Dictionary<string, RemoteVillagePlayer> peers = new Dictionary<string, RemoteVillagePlayer>();
        private readonly Dictionary<string, ConversationInteraction> observedConversations = new Dictionary<string, ConversationInteraction>();
        private readonly HashSet<string> receivedConversations = new HashSet<string>();
        private readonly List<string> endedConversations = new List<string>();
        private readonly Dictionary<string, (string Text, float Until)> pendingSpeech = new Dictionary<string, (string, float)>();
        private VillageSession Session => VillageSession.Instance;
        private bool wasOnline;
        public bool IsOnline => wasOnline || Session?.Online == true;
        public bool AwaitingWorldCommand => IsOnline && Session?.Submitting == true;
        internal bool AwaitingItemHandoff => IsOnline && Session?.AwaitingItemHandoff == true;
        internal bool AwaitingAutomaticHarvest => IsOnline && Session?.AwaitingAutomaticHarvest == true;
        internal bool IsSteamHost => Session?.SteamHost == true;
        public bool CanInviteFriends => IsSteamHost;
        public bool CanManageServer => Session?.CanManage == true;
        internal DedicatedAdminStatus ServerAdministration => Session?.Administration;
        public string SessionName => Session?.SessionLabel ?? "싱글플레이";
        public CampaignStatus EraStatus => Session?.Status;
        public string LegendPlayerId => Session?.LocalPlayerId ?? "single-player";
        public string LegendPlayerName => Session?.LocalPlayerName ?? "일꾼";

        internal ConversationSnapshot[] CaptureObservedConversations()
        {
            List<ConversationSnapshot> current = null;
            Capture(worker.IncomingConversation);
            Capture(worker.OutgoingConversation);
            Capture(worker.ShoppingConversation);
            return current?.ToArray();

            void Capture(ConversationInteraction conversation)
            {
                if (conversation is { IsPeer: false } && conversation.Snapshot() is { } snapshot)
                    (current ??= new List<ConversationSnapshot>(ConversationSnapshot.MaximumNpcConversations)).Add(snapshot);
            }
        }

        internal bool SendConversation(ConversationCommand command, string target, string text = null, bool share = false) =>
            IsOnline && Session?.SendConversation(command, target, text, share) == true;

        private void ReceiveConversations(ConversationSnapshot[] snapshots)
        {
            if (snapshots == null)
                return;
            receivedConversations.Clear();
            ConversationInteraction peerDialogue = null;
            foreach (var snapshot in snapshots)
            {
                if (snapshot == null || string.IsNullOrEmpty(snapshot.id) || !snapshot.peer && snapshot.Includes(LegendPlayerId))
                    continue;
                var initiator = ResolveConversationActor(snapshot.initiator);
                var recipient = ResolveConversationActor(snapshot.recipient);
                if (initiator == null || recipient == null)
                {
                    if (snapshot.peer && snapshot.Includes(LegendPlayerId))
                        SendConversation(ConversationCommand.End, snapshot.id);
                    continue;
                }
                if (!receivedConversations.Add(snapshot.id))
                    continue;
                if (!observedConversations.TryGetValue(snapshot.id, out var current))
                {
                    var target = initiator == worker ? recipient : initiator;
                    current = new ConversationInteraction(this, initiator, recipient, target.GetComponent<VillageInteractable>(), snapshot);
                    observedConversations.Add(snapshot.id, current);
                    hud.TrackConversation(current);
                }
                else
                    current.ApplySnapshot(snapshot);
                if (current.IsPeer && snapshot.Includes(LegendPlayerId))
                    peerDialogue = current;
            }
            endedConversations.Clear();
            foreach (var (id, current) in observedConversations)
                if (!receivedConversations.Contains(id))
                {
                    current.End();
                    endedConversations.Add(id);
                }
            foreach (string id in endedConversations)
                observedConversations.Remove(id);
            hud.ReceivePeerDialogue(peerDialogue);
        }

        internal string[] PresentPlayerNames()
        {
            var names = new List<string> { LegendPlayerName };
            foreach (var peer in peers.Values)
                if (peer != null && peer.Character != null && peer.Character.TryGetComponent<VillageInteractable>(out var npc))
                    names.Add(npc.DisplayName);
            return names.ToArray();
        }

        internal HarvestWorker ResolveConversationActor(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            if (id == LegendPlayerId)
                return worker;
            if (id.StartsWith(ConversationSnapshot.NpcPrefix, StringComparison.Ordinal))
                return villageCharacters.TryGetValue(id.Substring(ConversationSnapshot.NpcPrefix.Length), out var resident) ? resident : null;
            return peers.TryGetValue(id, out var peer) ? peer.Character : null;
        }

        internal bool SendAdministration(ServerAdminAction action, string target = null, int value = 0) =>
            Session?.SendAdministration(action, target, value) == true;

        internal bool TrySendChat(string input)
        {
            if (!VillageChatText.TryNormalize(input, out var text))
                return false;
            if (IsOnline)
                return Session?.SendChat(text) == true;
            ReceiveChat(LegendPlayerId, LegendPlayerName, text);
            return true;
        }

        internal void ReceiveChat(string playerId, string sender, string text)
        {
            bool local = playerId == LegendPlayerId;
            hud.ShowChat(playerId, sender, text, local);
            if (local)
                return;
            if (peers.TryGetValue(playerId, out var peer))
                peer.Say(text);
            else if (pendingSpeech.Count < 12 || pendingSpeech.ContainsKey(playerId))
                pendingSpeech[playerId] = (text, Time.unscaledTime + 2f);
        }

        private void StartHeadless()
        {
            if (settings == null || mapRoot == null || spawnPoint == null)
            {
                Debug.LogError("The dedicated server needs VillageSettings, Map Root and a Spawn Point.");
                Application.Quit(1);
                return;
            }
            farmSites = mapRoot.GetComponentsInChildren<VillageFarmSite>(true);
            npcs.AddRange(mapRoot.GetComponentsInChildren<VillageInteractable>(true));
            if (!Session.InitializeAuthority(CreateVillageRules(), AuthoredSites(), spawnPoint.position, rebirthZone))
                return;
            CreateHarbourFishing();
            ApplyMapEra(Session.AuthorityEra);
            Session.SeedHarvestSites(mapRoot.GetComponentsInChildren<HarvestableCrop>(true));
            InitializeMounts(headless: true);
            Session.ConfigureTimber(TimberSites(), IsTimberGround, TimberSurfaceHeight, IsStandingTimberAvailable, this);
            var roots = gameObject.scene.GetRootGameObjects();
            StartHeadlessTimberPhysics();
            foreach (var root in roots)
                root.SetActive(false);
        }

        private Dictionary<string, string> AuthoredSites()
        {
            var catalog = new Dictionary<string, string>();
            foreach (var site in farmSites)
                if (!string.IsNullOrWhiteSpace(site.SiteId))
                    catalog[site.SiteId] = site.DisplayName;
            return catalog;
        }

        public bool PerformWorld(CampaignAction action, string argument = null, int value = 1, CharacterLook? incarnationLook = null,
            bool interruptPlayer = true)
        {
            if (CharacterCreationFlow.IsOpen || IsWorldTransitioning)
                return false;
            bool incarnate = action == CampaignAction.Incarnate;
            bool departing = action == CampaignAction.DepartIncarnation;
            bool returning = action == CampaignAction.CancelIncarnationDeparture;
            bool wish = action == CampaignAction.MakeWish;
            bool guidance = action == CampaignAction.ReceiveEraGoal;
            bool eraChoice = IsOnline && action is (CampaignAction.VoteForEra or CampaignAction.AnnounceEra or
                CampaignAction.ParticipateInEra or CampaignAction.CancelAnnouncement);
            if (departing && !CanChooseIncarnation || incarnate && !State.HasDepartedForIncarnation ||
                returning && (!InRebirthZone || State.Departure != IncarnationDeparture.EditAppearance))
                return false;
            if (State.AwaitingIncarnation && !incarnate && !departing && !returning && !eraChoice && !guidance)
                return false;
            if (guidance && (!InRebirthZone || !hud.IsSpeakingWith(rebirthZone.Guide)))
                return false;
            if (wish && (!State.CanMakeWish || (State.ExtendedCamp ? !ambushRunning : !hud.IsSpeakingWith(StoryRelic))))
                return false;
            if (IsOnline)
            {
                bool submitted = Session.Submit(action, argument, value, incarnationLook);
                if (submitted && Session.Submitting && interruptPlayer)
                    worker.Cancel();
                return submitted;
            }
            if (departing)
            {
                if (!State.TryDepartIncarnation((IncarnationDeparture)value))
                    return false;
                ResumeIncarnationDeparture();
                SaveGame(false);
                return true;
            }
            if (returning)
            {
                if (incarnationCovered)
                    return TryWorldTransition(() =>
                    {
                        if (State.TryCancelIncarnationDeparture())
                            FinishIncarnationReturn();
                        hud.ShowToast(State.LastMessage);
                    });
                if (!State.TryCancelIncarnationDeparture())
                    return false;
                FinishIncarnationReturn();
                hud.ShowToast(State.LastMessage);
                return true;
            }
            if (wish)
            {
                effects?.PlayLevelUp(worker.StandingPosition + Vector3.up);
                hud.SetWorldFadeTint(Color.white);
                return TryWorldTransition(() =>
                {
                    if (State.TryMakeWish(argument))
                    {
                        FinishTransition(reborn: true, eraChanged: false);
                        SaveGame(false);
                    }
                    hud.ShowToast(State.LastMessage);
                }, coverDelay: .35f);
            }
            if (incarnate || action == CampaignAction.Rebirth)
            {
                Func<bool> changeLife = incarnate ? () => incarnationLook.HasValue
                    ? State.TryIncarnate(incarnationLook.Value) : State.TryIncarnate(value) : State.TryRebirth;
                if (incarnate ? (incarnationLook.HasValue ? !State.CanIncarnate(incarnationLook.Value) : !State.CanIncarnate(value)) : !State.CanRebirth)
                {
                    changeLife();
                    hud.ShowToast(State.LastMessage);
                    return false;
                }
                return TryWorldTransition(() =>
                {
                    bool changed = changeLife();
                    if (changed)
                        FinishTransition(reborn: !incarnate, eraChanged: false);
                    hud.ShowToast(State.LastMessage);
                    if (changed)
                        SaveGame(false);
                });
            }
            switch (action)
            {
                case CampaignAction.AcceptFoundation: return Perform(State.TryAcceptFoundation);
                case CampaignAction.DeliverTimber: return Perform(State.TryDeliverTimber);
                case CampaignAction.SelectFarmSite:
                    var site = FindFarmSite(argument);
                    return site != null && Perform(() => State.TryChooseFarmSite(site.SiteId, site.DisplayName));
                case CampaignAction.DonateGold: return Perform(State.TryDonateGold);
                case CampaignAction.DonateItems: return Perform(State.TryDonatePotatoes);
                case CampaignAction.RecordLegend: return Perform(() => State.TryRecordLegend(LegendPlayerId, LegendPlayerName));
                case CampaignAction.ProveLegend: return Perform(() => State.TryProveLegend(LegendPlayerId));
                case CampaignAction.BuildFacility: return InstallLocalFacility(argument, value);
                case CampaignAction.HelpCamp: return Perform(() => State.TryCampAction(argument, value, PlayerPoint, LegendPlayerId, LegendPlayerName, true));
                case CampaignAction.SetCookingPot: return Perform(State.TrySetCookingPot);
                case CampaignAction.ReclaimFire: return Perform(() => State.TryReclaimFire(argument));
                case CampaignAction.DeferSupper:
                    UpdateSupperStock();
                    return Perform(() => State.TryDeferSupper(argument));
                case CampaignAction.ReportCampFire: return Perform(() => State.TryReportCampFire(argument));
                case CampaignAction.ServeSupper: return Perform(() => State.TryServeSupper(argument));
                case CampaignAction.WakeAtHearth: return Perform(() => State.TryWakeAtHearth(new FirePoint(worker.transform.position.x, worker.transform.position.z)));
                case CampaignAction.LearnIgnition: return Perform(() => State.TryLearnIgnition(argument));
                case CampaignAction.AcceptCampWork:
                    return Perform(() =>
                    {
                        if (!State.TryAcceptCampWork(argument))
                            return false;
                        RefreshBuiltPlots();
                        return true;
                    });
                case CampaignAction.ObserveCampShortage: return Perform(() => State.TryObserveCampShortage(HungryRefugees()));
                case CampaignAction.ReceiveEraGoal: return ApplyLocalAction(State.TryReceiveEraGoal);
                case CampaignAction.ContributeEraGoal: return Perform(() => State.TryContributeEraGoal(argument));
                case CampaignAction.CommissionWorks: return Perform(() => State.TryCommissionWorks(argument));
                case CampaignAction.ProposeEraGoal: return Perform(() => State.TryProposeEraGoal(argument));
                case CampaignAction.ClaimHomeBed: return Perform(() => State.TryClaimHomeBed(BedOwnerId(worker), LegendPlayerName, argument));
                default: return false;
            }
        }

        internal SessionAvatar CaptureAvatar()
        {
            var pose = worker.transform;
            var animation = player.GetComponent<WorkerAnimation>();
            var seat = worker.OccupiedSeat;
            var cast = worker.FishingPoint;
            var aim = cast.GetValueOrDefault();
            Vector3 seatPoint = seat != null ? seat.Position : pose.position;
            return new SessionAvatar { x = pose.position.x, y = pose.position.y, z = pose.position.z,
                mapId = State.Rules.MapId, era = State.Era,
                yaw = pose.eulerAngles.y, motion = animation.CurrentAction,
                mountId = worker.CurrentMount != null ? worker.CurrentMount.PersistentId : null, parkedMountId = ParkedMountId,
                hasSeat = seat != null, seatX = seatPoint.x, seatY = seatPoint.y, seatZ = seatPoint.z, seatLift = worker.SeatLift,
                gesture = (int)animation.Gesture, gestureProgress = animation.GestureProgress, foodItem = worker.EatingItemId,
                restPose = (int)animation.RestPose, restProgress = animation.RestProgress,
                gaze = animation.Gaze, emote = animation.CurrentEmote,
                standingTurnAngle = animation.StandingTurnAngle, standingTurnProgress = animation.StandingTurnProgress,
                timberSwing = (int)worker.CurrentTimberSwing, timberProgress = worker.CurrentTimberProgress,
                punchVariant = worker.PunchVariant,
                workshop = hud != null ? hud.WorkshopSample : null,
                workTarget = worker.PresentedWorkTarget, workPhase = worker.HarvestProgress,
                hasCast = cast.HasValue, castX = aim.x, castY = aim.y, castZ = aim.z,
                luckyStep = worker.LuckyStepSerial, luckyTarget = worker.LuckyWorkTarget,
                luckyPhase = worker.LuckyWorkPhase, luckySeconds = worker.LuckyWorkSeconds,
                overeating = worker.CharacterState.Overeating };
        }

        internal bool BedInUse(VillageBed bed, HarvestWorker excluding = null)
        {
            if (bed == null)
                return false;
            if (worker != null && worker != excluding && worker.OccupiesBed(bed))
                return true;
            foreach (var resident in villageCharacters.Values)
                if (resident != null && resident != excluding && resident.isActiveAndEnabled &&
                    (resident.OccupiesBed(bed) || resident.TryGetComponent<NpcRoutine>(out var routine) &&
                     routine.isActiveAndEnabled && routine.ReservesBed(bed)))
                    return true;
            foreach (var peer in peers.Values)
                if (peer != null && peer.Character != null && peer.Character != excluding && peer.Character.IsResting &&
                    peer.Character.InReach(bed.Approach.position, .2f))
                    return true;
            return false;
        }

        internal void ApplySharedWorld(VillageWorldRecord world, SessionAvatar[] avatars, ConversationSnapshot[] conversations = null)
        {
            if (!initialized || world?.legend == null || world.era < State.Era)
                return;
            if (IsWorldTransitioning || ChangesEra(world))
                PresentWorldUpdate(() => ChangesEra(world), () => ApplySharedWorldNow(world, avatars, conversations));
            else
                ApplySharedWorldNow(world, avatars, conversations);
        }

        private bool ChangesEra(VillageWorldRecord world) =>
            !InRebirthZone && world.era > State.Era;

        private void ApplySharedWorldNow(VillageWorldRecord world, SessionAvatar[] avatars, ConversationSnapshot[] conversations)
        {
            if (world.era < State.Era)
                return;
            int era = State.Era;
            int day = State.Day;
            State.ApplyWorld(world);
            if (era != State.Era)
                FinishTransition(reborn: false, eraChanged: true, dayChanged: day != State.Day);
            else
            {
                RefreshBuiltPlots();
                if (day != State.Day)
                    ResetDailyResources();
            }
            if (avatars != null)
                SetPeers(avatars);
            ReceiveConversations(conversations);
        }

        internal void ApplySessionProfile(VillageSave save, VillageWorldRecord world, string message, bool transition,
            HarvestPickupResult[] harvests = null, bool handoff = false)
        {
            if (!initialized || world?.legend == null)
                return;
            if (save != null && save.awaitingIncarnation &&
                (State.IsPrologue && save.journey == SoulJourney.AwaitingGuide || State.HasJourneyStory && save.era > State.Era))
                hud.SetWorldFadeTint(Color.white);
            PresentWorldUpdate(() => ChangesEra(world) || save != null &&
                (save.life != State.Life || save.awaitingIncarnation != State.AwaitingIncarnation ||
                    incarnationCovered && State.HasDepartedForIncarnation && save.awaitingIncarnation &&
                    save.incarnationDeparture == IncarnationDeparture.None),
                () => ApplySessionProfileNow(save, world, message, transition, harvests, handoff));
        }

        private void ApplySessionProfileNow(VillageSave save, VillageWorldRecord world, string message, bool transition,
            HarvestPickupResult[] harvests, bool handoff)
        {
            if (world.era < State.Era)
                return;
            int era = State.Era;
            int life = State.Life;
            bool wasAwaitingIncarnation = State.AwaitingIncarnation;
            var previousDeparture = State.Departure;
            int level = State.Level;
            int day = State.Day;
            if (save != null && (!transition || save.life != life || save.awaitingIncarnation != wasAwaitingIncarnation ||
                save.incarnationDeparture != previousDeparture))
            {
                if (handoff && save.life == life && save.awaitingIncarnation == wasAwaitingIncarnation)
                    State.ApplyHandoffInventory(VillageState.Restore(save, State.Rules));
                else if (harvests != null && save.life == life && save.awaitingIncarnation == wasAwaitingIncarnation)
                    State.Inventory.ReplaceWith(GridInventory.Restore(save.inventoryColumns, save.inventoryRows, save.inventory));
                else
                {
                    var torch = State.CampTorchProgress;
                    State = VillageState.Restore(save, State.Rules);
                    State.CampTorchProgress = torch;
                    worker.SetCharacterState(State);
                }
            }
            State.ApplyWorld(world);
            RefreshDialogueEvent();
            bool reborn = life != State.Life;
            bool eraChanged = era != State.Era;
            bool returnedToClouds = !reborn && previousDeparture != IncarnationDeparture.None &&
                State.AwaitingIncarnation && !State.HasDepartedForIncarnation;
            if (reborn || eraChanged || State.AwaitingIncarnation != wasAwaitingIncarnation)
            {
                FinishTransition(reborn, eraChanged, dayChanged: day != State.Day);
                SaveGame(false);
                if (string.IsNullOrEmpty(message) && eraChanged)
                    message = $"{State.Era}시대가 시작됐다.";
            }
            else
            {
                RefreshBuiltPlots();
                if (day != State.Day)
                    ResetDailyResources();
                ShowLevelUp(level);
                hud.RefreshWindows();
                if (returnedToClouds)
                    FinishIncarnationReturn();
            }
            if (harvests is { Length: > 0 } && save?.life == State.Life && !State.AwaitingIncarnation)
                FinishAutomaticHarvestPickup(harvests);
            ResumeIncarnationDeparture();
            if (!hud.AwaitingDialogueReply) hud.ShowToast(message);
        }

        private void SetPeers(IEnumerable<SessionAvatar> avatars)
        {
            var prefab = settings.RemotePlayerPrefab;
            if (prefab == null)
                return;
            currentPeers.Clear();
            foreach (var avatar in avatars)
            {
                if (avatar == null || string.IsNullOrEmpty(avatar.id) || avatar.id == Session.LocalPlayerId)
                    continue;
                if (InteriorAt(avatar.x, avatar.z)?.Lobby != null)
                    continue;
                currentPeers.Add(avatar.id);
                if (!peers.TryGetValue(avatar.id, out var peer))
                {
                    peer = Instantiate(prefab, SurfacePosition(avatar.x, avatar.z), Quaternion.identity);
                    peer.Bind(this, avatar.id, avatar.name, avatar.look);
                    peers.Add(avatar.id, peer);
                    if (pendingSpeech.Remove(avatar.id, out var speech) && Time.unscaledTime < speech.Until)
                        peer.Say(speech.Text);
                }
                peer.ShowTimberCarry(settings.Timber, CarriedLogCount(avatar.id) > 0);
                peer.SetPose(avatar, SurfacePosition(avatar.x, avatar.z).y);
            }
            PresentPassengers(avatars);
            departedPeers.Clear();
            foreach (var pair in peers)
                if (!currentPeers.Contains(pair.Key))
                    departedPeers.Add(pair.Key);
            foreach (string id in departedPeers)
            {
                Destroy(peers[id].gameObject);
                peers.Remove(id);
            }
            departedPeers.Clear();
            foreach (var speech in pendingSpeech)
                if (Time.unscaledTime >= speech.Value.Until)
                    departedPeers.Add(speech.Key);
            foreach (string id in departedPeers)
                pendingSpeech.Remove(id);
        }

        public void InviteFriends() => Session?.InviteFriends();
        public void ReturnToMenu() => Session?.ReturnToMenu();

        // Session shutdown saves before releasing ownership. The old scene may still update in that frame.
        internal void MarkOnline() => wasOnline = true;
    }
}
