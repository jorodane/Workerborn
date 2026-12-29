using System;
using UnityEngine;

namespace Workerborn
{
    public class MonsterInteractable : WorldInteractable
    {
        [SerializeField]
        private string displayName = "몬스터";
        [SerializeField, Min(.5f)]
        private float reach = 1.8f;
        [SerializeField] private AnimalCombatProfile combat;
        [SerializeField] private string idleState = "Base Layer.Idle_A";
        [SerializeField] private string attackState = "Base Layer.Attack";
        [SerializeField] private string defeatedState = "Base Layer.Death";
        private const float VisibleHealthSeconds = 60f;
        private const float PursuitUpdateSeconds = .18f;
        private Animator animator;
        private AnimalWander wander;
        private Collider[] livingColliders = Array.Empty<Collider>();
        private HarvestWorker opponent;
        private VillagePrototype corpseVillage;
        private float nextCounterAt;
        private float nextPursuitAt;
        private float despawnAt;
        private const float WindupSeconds = .215f;
        private const string HitState = "Base Layer.Hit";
        private bool counterAnimation, flinching;
        private bool lootTaken;
        internal string LootOwnerCharacterId { get; private set; }
        private bool corpseHidden;
        private bool returning;
        private Vector3 home;

        public override string DisplayName => displayName;
        public override bool CanTarget => !IsDefeated;
        public override bool ShowNameByDefault => combat != null;
        public override float InteractionDistance => reach;
        public override bool CanInteract => base.CanInteract && !IsDefeated;
        public override string InteractionVerb => combat == null ? "다가가기" : "공격하기";
        public override string InteractionVerbFor(HarvestWorker worker) => combat != null && worker?.CurrentMount is { CanAttack: false }
            ? "내린 뒤 공격하기" : InteractionVerb;
        internal override InteractionCursor CursorFor(HarvestWorker worker) =>
            combat == null ? InteractionCursor.Inspect : InteractionCursor.Attack;
        public AnimalCombatProfile Combat => combat;
        public int Health { get; private set; }
        public bool IsDefeated => combat != null && Health == 0;
        public bool LootTaken => lootTaken;
        internal float HealthVisibleUntil { get; private set; }
        internal bool WasRecentlyHit => Time.unscaledTime < HealthVisibleUntil;
        internal override bool CanReceiveStrike => combat != null && CanInteract;
        internal bool Threatens(HarvestWorker worker) => worker != null && opponent == worker && CanReceiveStrike;
        internal bool CanBeHuntedBy(HarvestWorker worker) => worker != null && CanReceiveStrike && !returning &&
            (opponent == null || opponent == worker) && WithinHome(transform.position, Mathf.Max(.5f, combat.ChaseRadius - reach));

        internal void SetupHunt(string title, string id, AnimalCombatProfile profile)
        {
            displayName = title;
            AssignPersistentId(id);
            combat = profile;
            Health = profile.Health;
        }

        private void Awake()
        {
            CharacterActor.SuppressBodyCollision(gameObject);
            if (combat == null)
                return;
            animator = GetComponentInChildren<Animator>(true);
            wander = GetComponent<AnimalWander>();
            home = wander != null ? wander.Home : transform.position;
            livingColliders = Array.FindAll(GetComponentsInChildren<Collider>(true), collider => collider.enabled);
            if (animator != null)
                animator.applyRootMotion = false;
            // The disabled herd can receive its saved health before its first activation.
            RestoreEncounter(Health > 0 ? Health : combat.Health, false);
        }

        public void ResetEncounter()
        {
            if (combat == null)
                return;
            RestoreEncounter(combat.Health, false);
        }

        internal void RestoreEncounter(int health, bool gathered, string lootOwner = null)
        {
            if (combat == null)
                return;
            Health = Mathf.Clamp(health, 0, combat.Health);
            HealthVisibleUntil = 0f;
            lootTaken = IsDefeated && gathered;
            LootOwnerCharacterId = IsDefeated ? lootOwner : null;
            opponent = null;
            returning = false;
            wander?.StopCombatMovement();
            counterAnimation = flinching = false;
            corpseVillage = null;
            SetBodyAlive(!IsDefeated);
            if (IsDefeated)
            {
                HideCorpse();
                return;
            }
            if (corpseHidden)
            {
                corpseHidden = false;
                gameObject.SetActive(true);
            }
            Play(idleState);
        }

        private void SetBodyAlive(bool alive)
        {
            if (alive)
                wander?.SetSuspended(false);
            else
                wander?.StopForDefeat();
            foreach (var collider in livingColliders)
                if (collider != null)
                    collider.enabled = alive;
        }

        private void HideCorpse()
        {
            if (!gameObject.activeSelf)
                return;
            corpseHidden = true;
            gameObject.SetActive(false);
        }

        protected override void Interact(HarvestWorker worker)
        {
            if (combat == null)
                worker.CommandApproach(this);
            else
                worker.CommandAttack(this);
        }

        internal bool TryDropLoot(VillagePrototype village, HarvestWorker source = null)
        {
            if (!IsDefeated || lootTaken || village == null)
                return false;
            source ??= string.IsNullOrEmpty(LootOwnerCharacterId) ? village.Worker : village.FindCharacter(LootOwnerCharacterId);
            if (source == null)
                return false;
            int count = source.CharacterState.ScaledYield(SkillId.Carving, combat.LootCount);
            lootTaken = village.DropStrikeLoot(transform, combat.Loot, count, source);
            return lootTaken;
        }

        internal override void ReceiveStrike(HarvestWorker worker, int damage)
        {
            if (!CanReceiveStrike || worker.Village == null)
                return;
            int resolvedDamage = worker.CharacterState.ResolveCombatDamage(damage, UnityEngine.Random.value, out bool critical);
            if (combat == worker.Village.Settings.hillDeer && worker.CharacterState.HasTool(CampProjects.Dagger))
                resolvedDamage += 8;
            ApplyStrike(worker, resolvedDamage, critical);
        }

        internal void ReceiveMountedStrike(HarvestWorker rider, int damage)
        {
            if (CanReceiveStrike && rider.Village != null)
                ApplyStrike(rider, damage, critical: false);
        }

        private void ApplyStrike(HarvestWorker worker, int damage, bool critical)
        {
            int applied = Mathf.Min(Health, damage);
            if (applied == 0)
                return;
            Health -= applied;
            worker.Village.ShowCombatHit(transform, TargetCenter);
            worker.Village.Hud.ShowFloatingText(NamePosition + Vector3.up * .2f,
                critical ? $"치명타 -{applied:N0}" : $"-{applied:N0}",
                critical ? new Color(1f, .61f, .24f) : new Color(1f, .85f, .56f));
            if (IsDefeated)
            {
                opponent = null;
                counterAnimation = false;
                SetBodyAlive(false);
                Play(defeatedState);
                corpseVillage = worker.Village;
                despawnAt = Time.time + combat.CorpseSeconds;
                LootOwnerCharacterId = worker.CharacterId;
                TryDropLoot(worker.Village, worker);
                worker.Village.SaveGame(false);
            }
            else if (opponent != worker)
            {
                opponent = worker;
                worker.RegisterCombatThreat(this);
                returning = false;
                wander?.SetSuspended(true);
                nextCounterAt = Time.time + combat.CounterDelay;
                nextPursuitAt = 0f;
            }
            if (!IsDefeated && !counterAnimation && nextCounterAt - Time.time > .38f && wander?.Pursuing != true)
                flinching = Play(HitState);
            HealthVisibleUntil = Time.unscaledTime + VisibleHealthSeconds;
            worker.Village.Hud.ShowPlayerHealthUntil(HealthVisibleUntil);
        }

        private void Update()
        {
            if (IsDefeated)
            {
                if (Time.time >= despawnAt)
                {
                    corpseVillage?.PlayCorpseDespawn(transform.position);
                    corpseVillage = null;
                    HideCorpse();
                }
                return;
            }
            if ((counterAnimation || flinching) && animator != null)
            {
                var playing = animator.GetCurrentAnimatorStateInfo(0);
                if (playing.IsName(flinching ? HitState : attackState) && playing.normalizedTime >= .97f)
                {
                    counterAnimation = flinching = false;
                    Play(idleState);
                }
            }
            if (combat == null)
                return;
            if (opponent == null)
            {
                if (returning && (WithinHome(transform.position, .55f) || wander.CombatMovementComplete))
                    FinishReturn();
                return;
            }

            var village = opponent.Village;
            Vector3 destination = opponent.StandingPosition;
            if (village == null || !opponent.SharesMap(transform.position) || opponent.CharacterState.AwaitingIncarnation ||
                opponent.CharacterState.Health <= 0 ||
                !WithinHome(destination, combat.ChaseRadius) || !WithinHome(transform.position, combat.ChaseRadius + .2f))
            {
                ReturnHome();
                return;
            }
            if (!opponent.InReach(transform.position, InteractionDistance))
            {
                if (Time.time < nextPursuitAt)
                    return;
                nextPursuitAt = Time.time + PursuitUpdateSeconds;
                counterAnimation = flinching = false;
                if (wander != null && !wander.MoveForCombat(destination, combat.ChaseSpeed, InteractionDistance * .75f))
                    ReturnHome();
                return;
            }

            wander?.StopCombatMovement();
            float remaining = nextCounterAt - Time.time;
            if (remaining > WindupSeconds || !opponent.AcceptsMovementCommands) return;
            Vector3 facing = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up);
            if (facing.sqrMagnitude > .001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(facing),
                    remaining <= 0 ? 180f : 840f * Time.deltaTime);
            flinching = false;
            // Only anticipate while the opponent is still in range. The old
            // combat deadline remains authoritative even after a late pursuit.
            counterAnimation = Play(attackState, MotionKeys.Windup(1 - remaining / WindupSeconds));
            if (remaining > 0) return;
            nextCounterAt = Time.time + combat.CounterDelay;
            village.ReceiveAnimalHit(opponent, combat.CounterDamage, this);
        }

        private bool WithinHome(Vector3 point, float radius)
        {
            Vector3 delta = point - home;
            delta.y = 0f;
            return delta.sqrMagnitude <= radius * radius;
        }

        private void ReturnHome()
        {
            opponent = null;
            counterAnimation = flinching = false;
            returning = !WithinHome(transform.position, .55f) &&
                wander?.MoveForCombat(home, combat.ChaseSpeed, .2f) == true;
            if (!returning)
                FinishReturn();
        }

        private void FinishReturn()
        {
            returning = false;
            wander?.SetSuspended(false);
            Play(idleState);
        }

        private bool Play(string state, float normalizedTime = 0)
        {
            if (animator == null || animator.runtimeAnimatorController == null || !animator.isActiveAndEnabled)
                return false;
            int hash = Animator.StringToHash(state);
            if (!animator.HasState(0, hash))
                return false;
            animator.Play(hash, 0, normalizedTime);
            return true;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            opponent = null;
            returning = false;
        }
    }
}
