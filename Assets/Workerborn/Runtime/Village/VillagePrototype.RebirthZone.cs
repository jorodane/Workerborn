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

        private bool CanChooseIncarnation => InRebirthZone && State.AwaitingIncarnation &&
            !IsWorldTransitioning && !AwaitingWorldCommand && hud.IsSpeakingWith(rebirthZone.Guide);

        internal void OpenIncarnationEditor()
        {
            if (!CanChooseIncarnation)
                return;
            int life = State.Life;
            var look = (State.LifeLook ?? IncarnationLook).Validated();
            if (!CharacterCreationFlow.Open(this, player.Appearance,
                life > 1 ? CharacterCreationMode.Rebirth : CharacterCreationMode.FirstLife,
                LegendPlayerName, look, life, result =>
                {
                    if (!result.HasValue)
                        return;
                    StartCoroutine(CompleteEditedIncarnation(life, result.Value.Look));
                }))
                hud.ShowToast("캐릭터 편집 화면을 열지 못했어요.");
        }

        private IEnumerator CompleteEditedIncarnation(int life, CharacterLook look)
        {
            // A day or network update may have started a world fade while
            // the separate editor was open. Do not lose a confirmed draft
            // merely because that transition has not finished.
            while (State.AwaitingIncarnation && State.Life == life && (IsWorldTransitioning || AwaitingWorldCommand))
                yield return null;
            if (!State.AwaitingIncarnation || State.Life != life)
                yield break;
            if (CanChooseIncarnation)
                PerformWorld(CampaignAction.Incarnate, value: look.ToSelection());
            else
                hud.ShowToast("운명의 인도자와 다시 이야기해 주세요.");
        }

        internal void ConfirmIncarnation() =>
            PerformWorld(CampaignAction.Incarnate, value: (State.LifeLook ?? IncarnationLook).ToSelection());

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
