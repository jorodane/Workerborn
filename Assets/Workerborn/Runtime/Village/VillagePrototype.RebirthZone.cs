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

            if (StillDeparting(life) && State.Departure == IncarnationDeparture.EditAppearance)
            {
                if (CharacterCreationFlow.Open(this, player.Appearance,
                    life > 1 ? CharacterCreationMode.Rebirth : CharacterCreationMode.FirstLife,
                    LegendPlayerName, look, life, result =>
                    {
                        if (result.HasValue)
                            look = result.Value.Look;
                    }))
                {
                    while (StillDeparting(life) && CharacterCreationFlow.IsOpen)
                        yield return null;
                }
                else
                    hud.ShowToast("편집 화면을 열지 못해 기존 모습으로 진행해요.");
            }

            // Both routes finish through the same command. The guide was
            // consulted when departing; it is not a condition for arrival.
            while (StillDeparting(life))
            {
                if (!IsWorldTransitioning && !AwaitingWorldCommand && !CharacterCreationFlow.IsOpen)
                    PerformWorld(CampaignAction.Incarnate, value: look.ToSelection());
                yield return null;
                if (StillDeparting(life) && !IsWorldTransitioning && !AwaitingWorldCommand)
                    yield return new WaitForSecondsRealtime(.25f);
            }
            incarnationDepartureRoutine = null;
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
