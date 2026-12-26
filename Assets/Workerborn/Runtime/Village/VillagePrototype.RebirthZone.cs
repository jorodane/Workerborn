using System.Collections;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        [Header("Rebirth map")]
        [SerializeField] private RebirthZone rebirthZone;

        internal CharacterLook IncarnationLook { get; private set; }
        private Coroutine incarnationDepartureRoutine;
        private bool incarnationCovered;

        public bool InRebirthZone { get; private set; }
        internal RebirthZone RebirthArea => rebirthZone;

        private void EnterClouds()
        {
            if (!State.AwaitingIncarnation)
                return;
            player.ShowEquipment(State, settings);
            IncarnationLook = (State.LifeLook ?? player.CurrentLook).Validated();
            if (rebirthZone != null && rebirthZone.Spawn != null && Travel(rebirthZone.Spawn.position, toClouds: true))
            {
                SaveGame(false);
                ResumeIncarnationDeparture();
                return;
            }
            Debug.LogError("The rebirth area needs a walkable cloud surface and an arrival point.", this);
        }

        private void EnterVillage()
        {
            if (State.AwaitingIncarnation)
                return;
            player.ApplyProfileLook(State.LifeLook ?? IncarnationLook);
            if (!Travel(State.ExtendedCamp && State.HasStartedJourney ? CampPoint(0, -1.9f) : spawnPoint.position, toClouds: false))
                Debug.LogError("The village arrival point must be on walkable ground.", this);
        }

        private bool CanChooseIncarnation => InRebirthZone && State.AwaitingIncarnation && !State.HasDepartedForIncarnation &&
            !State.NeedsEraGoalFromGuide && !IsWorldTransitioning && !AwaitingWorldCommand && hud.IsSpeakingWith(rebirthZone.Guide);

        internal void OpenIncarnationEditor() =>
            PerformWorld(CampaignAction.DepartIncarnation, value: (int)IncarnationDeparture.EditAppearance);

        internal void ConfirmIncarnation() =>
            PerformWorld(CampaignAction.DepartIncarnation, value: (int)IncarnationDeparture.KeepAppearance);

        private void ResumeIncarnationDeparture()
        {
            if (!State.HasDepartedForIncarnation || incarnationDepartureRoutine != null)
                return;
            worker.Cancel();
            hud.CloseDialogue();
            hud.CloseWorldContext();
            incarnationDepartureRoutine = StartCoroutine(CompleteIncarnationDeparture());
        }

        private bool StillDeparting(int life) => State.HasDepartedForIncarnation && State.Life == life;

        private IEnumerator CompleteIncarnationDeparture()
        {
            int life = State.Life;
            var look = (State.LifeLook ?? IncarnationLook).Validated();
            // Let the departure response and invisible roster be published
            // before completing even the immediate keep-look route.
            yield return null;
            while (StillDeparting(life) && (IsWorldTransitioning || AwaitingWorldCommand))
                yield return null;

            bool returnToClouds = false;
            if (StillDeparting(life) && State.Departure == IncarnationDeparture.EditAppearance)
            {
                var original = look;
                yield return EnterAppearancePresentation();
                CharacterCreationResult? choice = null;
                if (StillDeparting(life) && CharacterCreationFlow.Open(this,
                    life > 1 ? CharacterCreationMode.Rebirth : CharacterCreationMode.FirstLife,
                    LegendPlayerName, look, life, result => choice = result))
                {
                    while (StillDeparting(life) && CharacterCreationFlow.IsOpen)
                        yield return null;
                }
                else
                    hud.ShowToast("편집 화면을 열지 못했다.");
                worker.Cancel();
                if (!StillDeparting(life))
                {
                    if (player != null && InRebirthZone)
                        player.ApplyProfileLook(State.LifeLook ?? original);
                    EndAppearancePresentation();
                    incarnationDepartureRoutine = null;
                    yield break;
                }
                returnToClouds = !choice.HasValue;
                if (returnToClouds)
                {
                    // The real player was edited in place. Undo only the draft
                    // and reverse the presentation; keep the current position.
                    player.ApplyProfileLook(original);
                    yield return LeaveAppearancePresentation();
                }
                else
                {
                    look = choice.Value.Look;
                    // Restore the ordinary camera/HUD behind the arrival
                    // fade, so the cloud map never flashes between lives.
                    yield return FadeWorld(0f, 1f, CoverDuration);
                    incarnationCovered = StillDeparting(life);
                    EndAppearancePresentation();
                }
            }
            else if (StillDeparting(life) && !incarnationCovered)
            {
                yield return FadeWorld(0f, 1f, CoverDuration);
                incarnationCovered = StillDeparting(life);
            }
            if (!StillDeparting(life) && !incarnationCovered)
                hud.SetWorldFade(0f, false);

            // Confirmed looks share the same arrival command. A cancelled
            // editor only clears the departure, leaving this life pending.
            var completion = returnToClouds ? CampaignAction.CancelIncarnationDeparture : CampaignAction.Incarnate;
            while (StillDeparting(life))
            {
                if (!IsWorldTransitioning && !AwaitingWorldCommand && !CharacterCreationFlow.IsOpen)
                    PerformWorld(completion, incarnationLook: returnToClouds ? (CharacterLook?)null : look);
                yield return null;
                if (StillDeparting(life) && !IsWorldTransitioning && !AwaitingWorldCommand)
                    yield return new WaitForSecondsRealtime(.25f);
            }
            incarnationDepartureRoutine = null;
        }

        private void FinishIncarnationReturn()
        {
            // The in-place editor already restored the scenery and camera.
            incarnationCovered = false;
            hud.SetIncarnationPresentation();
            hud.RefreshWindows();
            SaveGame(false);
        }

        private bool Travel(Vector3 destination, bool toClouds)
        {
            if (State.AwaitingIncarnation != toClouds)
                return false;
            if (!TryWarpToMap(destination, toClouds: toClouds))
                return false;
            if (toClouds)
                worker.transform.rotation = rebirthZone.Spawn.rotation;
            RefreshAfterTravel();
            return true;
        }

        private void RefreshAfterTravel(ConversationInteraction keepDialogue = null)
        {
            if (!hud.IsCurrentDialogue(keepDialogue))
                hud.CloseDialogue();
            hud.CloseWorldContext();
            hud.CancelItemDrag();
            hud.HideItemTooltip();
            hud.SetIncarnationPresentation();
            targeting?.RefreshStaticGeometry();
            RefreshSharedGroundPickups();
            cameraRig.SnapToTarget();
        }
    }
}
