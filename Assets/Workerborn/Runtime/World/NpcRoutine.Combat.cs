using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private readonly Dictionary<MonsterInteractable, float> avoidedAnimals = new Dictionary<MonsterInteractable, float>();
        private MonsterInteractable combatEnemy;
        private bool retreating, announcedCombat, announcedRetreat, injuryRecovery;
        private float nextRetreatCheck, nextCombatRemark, combatBeganAt, disengagedAt = -1f;
        private string lastCombatRemark;

        internal bool RecentlyDisengaged(MonsterInteractable enemy) =>
            enemy != null && avoidedAnimals.TryGetValue(enemy, out float until) && Time.time < until;

        private bool CanResumeHunting()
        {
            var resident = character.CharacterState;
            if (resident.Health <= resident.HealthLimit * .25f)
                injuryRecovery = true;
            if (!injuryRecovery)
                return true;
            if (resident.Health >= resident.HealthLimit * .5f)
            {
                injuryRecovery = false;
                return true;
            }
            // A wounded resident does not immediately re-engage after a
            // retreat. Use owned healing supplies or recover at bedtime.
            foreach (var entry in resident.Inventory.Entries)
                if (!entry.IsListed && entry.Spec.HealthRestore > 0 && resident.TryDrinkPotion(entry.Id))
                    break;
            return false;
        }

        // Immediate threats outrank appointments, meals and work orders.
        // A planned hunt is already a task, not a repeated surprise attack.
        private bool UpdateCombatReaction()
        {
            var enemy = character.CombatThreat;
            if (enemy == null)
            {
                if (state != RoutineState.Defending)
                    return false;
                if (character.IsFighting && character.Action == WorkerAction.Attacking)
                    return true;
                if (disengagedAt < 0f)
                    disengagedAt = Time.time;
                if (Time.time - disengagedAt < 1.75f)
                    return true;

                if (combatEnemy != null && !combatEnemy.IsDefeated)
                    avoidedAnimals[combatEnemy] = Time.time + 45f;
                ChangeState(RoutineState.Inactive);
                // Only an encounter which was announced as a concern has
                // a resolution line, and never on the very next frame.
                if ((announcedCombat || announcedRetreat) && Time.time - combatBeganAt >= 4f)
                    SpeakCombat(npc.Definition.CombatEnd, "당분간은 조용하겠지.", "휴, 이제 숨을 돌려도 되겠어.");
                combatEnemy = null;
                retreating = announcedCombat = announcedRetreat = false;
                disengagedAt = -1f;
                return false;
            }
            disengagedAt = -1f;

            if (state != RoutineState.Defending || combatEnemy != enemy)
            {
                bool plannedHunt = state == RoutineState.Scheduled && activeSchedule?.Production == NpcProductionMode.HuntInput &&
                    activeSchedule.SupplyItem == enemy.Combat?.Loot?.Id &&
                    (plannedHuntTarget.Target == enemy || character.IsInteractingWith(enemy));
                ChangeState(RoutineState.Defending, NpcActivity.Working, cancelAction: !character.IsInteractingWith(enemy));
                character.OutgoingConversation?.End();
                character.IncomingConversation?.End();
                combatEnemy = enemy;
                combatBeganAt = Time.time;
                retreating = announcedCombat = announcedRetreat = false;
                if (!plannedHunt && Time.time >= nextCombatRemark)
                {
                    announcedCombat = true;
                    nextCombatRemark = Time.time + 60f;
                    SpeakCombat(npc.Definition.CombatStart, "아직 위험하니 조심해야겠어.", "이대로 지나칠 수는 없겠네.");
                }
            }
            if (!character.EnsureNavigation() || character.IsStandingUp)
                return true;

            var resident = character.CharacterState;
            bool injured = resident.Health <= resident.HealthLimit * .25f;
            // Finish getting clear once committed to retreating. A few
            // regenerated stamina points must not reverse the decision
            // on each frame while the same opponent is still pursuing.
            // Decide whether to spend stamina on the next hit between swings.
            bool lowStamina = character.Action != WorkerAction.Attacking &&
                (resident.Stamina < Mathf.Min(8, resident.StaminaLimit) || character.AttackObstacle(enemy) != null);
            bool flee = retreating || injured || lowStamina;
            if (flee)
            {
                injuryRecovery |= injured;
                if (!retreating)
                {
                    retreating = true;
                    nextRetreatCheck = 0f;
                    character.Cancel();
                    if (!announcedRetreat && Time.time >= nextCombatRemark)
                    {
                        announcedRetreat = true;
                        nextCombatRemark = Time.time + 60f;
                        SpeakCombat(npc.Definition.CombatRetreat, "무리하지 말고 거리를 벌려야겠어.", "숨을 돌릴 곳을 찾아야지.");
                    }
                }
                if (Time.time >= nextRetreatCheck)
                {
                    nextRetreatCheck = Time.time + .8f;
                    Vector3 away = Vector3.ProjectOnPlane(character.StandingPosition - enemy.transform.position, Vector3.up);
                    if (away.sqrMagnitude < .001f)
                        away = character.transform.forward;
                    foreach (float angle in new[] { 0f, 45f, -45f, 90f, -90f })
                    {
                        Vector3 point = character.StandingPosition + Quaternion.Euler(0f, angle, 0f) * away.normalized * 10f;
                        if (!character.TryGetReachablePoint(point, 0f, out var destination))
                            continue;
                        character.CommandMove(destination);
                        break;
                    }
                }
                return true;
            }
            retreating = false;
            if (!character.IsInteractingWith(enemy) || character.Action == WorkerAction.Idle)
                enemy.RequestInteraction(character);
            return true;
        }

        private void SpeakCombat(string authored, string alternative, string third)
        {
            var lines = new[] { authored, alternative, third };
            int start = Random.Range(0, lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[(start + i) % lines.Length];
                if (string.IsNullOrWhiteSpace(line) || line == lastCombatRemark)
                    continue;
                lastCombatRemark = line;
                game.Hud.SayNearbyCharacter(character, line);
                return;
            }
        }
    }
}
