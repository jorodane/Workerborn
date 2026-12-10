using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private bool retreating;
        private float nextRetreatCheck;

        // Immediate threats outrank appointments, meals and work orders. The
        // ordinary schedule is resolved again once combat actually ends.
        private bool UpdateCombatReaction()
        {
            var enemy = character.CombatThreat;
            if (enemy == null)
            {
                if (state == RoutineState.Defending)
                {
                    if (character.IsFighting && character.Action == WorkerAction.Attacking)
                        return true;
                    ChangeState(RoutineState.Inactive);
                    game.Hud.SayNearbyCharacter(character, npc.Definition.CombatEnd);
                    retreating = false;
                }
                return false;
            }

            bool entered = state != RoutineState.Defending;
            if (entered)
            {
                ChangeState(RoutineState.Defending, NpcActivity.Working, cancelAction: !character.IsInteractingWith(enemy));
                character.OutgoingConversation?.End();
                character.IncomingConversation?.End();
                retreating = false;
                game.Hud.SayNearbyCharacter(character, npc.Definition.CombatStart);
            }
            if (!character.EnsureNavigation() || character.IsStandingUp)
                return true;

            var resident = character.CharacterState;
            bool flee = resident.Health <= resident.HealthLimit * .25f || resident.Stamina < Mathf.Min(8, resident.StaminaLimit);
            if (retreating && resident.Health > resident.HealthLimit * .25f && resident.Stamina < Mathf.Min(18, resident.StaminaLimit))
                flee = true;
            if (flee)
            {
                if (!retreating)
                {
                    retreating = true;
                    nextRetreatCheck = 0f;
                    character.Cancel();
                    game.Hud.SayNearbyCharacter(character, npc.Definition.CombatRetreat);
                }
                if (Time.time >= nextRetreatCheck)
                {
                    nextRetreatCheck = Time.time + .8f;
                    Vector3 away = Vector3.ProjectOnPlane(character.StandingPosition - enemy.transform.position, Vector3.up);
                    if (away.sqrMagnitude < .001f)
                        away = character.transform.forward;
                    // Try nearby reachable escape points instead of teleporting
                    // or standing still under repeated counterattacks.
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
    }
}
