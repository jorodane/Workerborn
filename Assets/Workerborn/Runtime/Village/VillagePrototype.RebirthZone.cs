using System.Collections;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        [Header("Rebirth map")]
        [SerializeField] private RebirthZone rebirthZone;

        internal CharacterLook IncarnationLook { get; private set; }
        internal bool HasPreparedInitialLook => Session?.SelectedCharacter != null;
        private Coroutine incarnationDepartureRoutine;
        private bool incarnationCovered;

        public bool InRebirthZone { get; private set; }
        internal RebirthZone RebirthArea => rebirthZone;

        private void EnterClouds()
        {
            if (!State.AwaitingIncarnation)
                return;
            player.ShowEquipment(State.Equipment, settings);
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
            if (!Travel(spawnPoint.position, toClouds: false))
                Debug.LogError("The village arrival point must be on walkable ground.", this);
        }

        private bool CanChooseIncarnation => InRebirthZone && State.AwaitingIncarnation && !State.HasDepartedForIncarnation &&
            !IsWorldTransitioning && !AwaitingWorldCommand && hud.IsSpeakingWith(rebirthZone.Guide);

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

            if (StillDeparting(life) && !incarnationCovered)
            {
                yield return FadeWorld(0f, 1f, CoverDuration);
                incarnationCovered = StillDeparting(life);
                if (!incarnationCovered)
                    hud.SetWorldFade(0f, false);
            }

            bool returnToClouds = false;
            if (StillDeparting(life) && State.Departure == IncarnationDeparture.EditAppearance)
            {
                CharacterCreationResult? choice = null;
                if (CharacterCreationFlow.Open(this, player.Appearance,
                    life > 1 ? CharacterCreationMode.Rebirth : CharacterCreationMode.FirstLife,
                    LegendPlayerName, look, life, result => choice = result))
                {
                    while (StillDeparting(life) && CharacterCreationFlow.IsOpen)
                        yield return null;
                }
                else
                    hud.ShowToast("편집 화면을 열지 못했어요.");
                // No confirmed look means no incarnation. Discard the draft,
                // restore the visible cloud character and reveal the same map.
                returnToClouds = !choice.HasValue;
                if (choice.HasValue)
                    look = choice.Value.Look;
            }

            // Confirmed looks share the same arrival command. A cancelled
            // editor only clears the departure, leaving this life pending.
            var completion = returnToClouds ? CampaignAction.CancelIncarnationDeparture : CampaignAction.Incarnate;
            while (StillDeparting(life))
            {
                if (!IsWorldTransitioning && !AwaitingWorldCommand && !CharacterCreationFlow.IsOpen)
                    PerformWorld(completion, value: look.ToSelection());
                yield return null;
                if (StillDeparting(life) && !IsWorldTransitioning && !AwaitingWorldCommand)
                    yield return new WaitForSecondsRealtime(.25f);
            }
            incarnationDepartureRoutine = null;
        }

        private void FinishIncarnationReturn()
        {
            // Keep the existing cloud position and look. The common world
            // transition reveals the view again after clearing the cover.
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
