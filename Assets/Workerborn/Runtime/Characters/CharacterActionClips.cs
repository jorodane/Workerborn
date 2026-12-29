using System.Linq;
using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Characters/Action Clips", fileName = "Actions")]
    public sealed class CharacterActionClips : ScriptableObject
    {
        [Header("Piggyback (sample both roles at the same phase)")]
        [SerializeField] internal AnimationClip liftCarrier, liftPassenger, liftCarrierLimp, liftPassengerLimp;
        [Header("At camp")]
        [SerializeField] internal AnimationClip fanEmbers, tendLeft, tendRight, point;
        [Header("Combat")]
        [SerializeField] private AnimationClip[] punches = System.Array.Empty<AnimationClip>();
        [SerializeField] private AnimationClip[] combatOnlyPunches = System.Array.Empty<AnimationClip>();
        [SerializeField] internal AnimationClip daggerThrust;
        [Header("Vessels")]
        [SerializeField] internal AnimationClip vesselHold, scoopSnow, vesselDip, vesselPour, drink;
        [Header("Workshop")]
        [SerializeField] internal AnimationClip stitch, spinThread, weave, hone, washCloth, stirPot;
        [SerializeField] internal AnimationClip workBellows, tipCrucible;
        [SerializeField] internal AnimationClip hammerAnvil, hammerWall, hammerGround, hammerTable;
        [SerializeField] internal AnimationClip sow, water, gather, mine, mineWall;

        [Header("Workshop props")]
        [SerializeField] internal GameObject hammer, pickaxe, wateringCan;
        [SerializeField] internal Material toolMaterial;
        [SerializeField] internal CharacterPartDefinition splittingAxe;

        // Shared punches come first so their network IDs stay the same for every target.
        private AnimationClip[] sharedPunches, allPunches;
        private AnimationClip[] SharedPunches => sharedPunches ??= punches.Where(c => c != null).Distinct().ToArray();
        private AnimationClip[] Punches => allPunches ??= SharedPunches.Union(combatOnlyPunches.Where(c => c != null)).ToArray();
        private void OnValidate() => sharedPunches = allPunches = null;

        internal int TreePunchCount => SharedPunches.Length;
        internal int PunchCount => Punches.Length;
        internal AnimationClip Punch(int variant) =>
            variant > 0 && variant <= PunchCount ? Punches[variant - 1] : null;

        internal GameObject ToolFor(AnimationClip clip)
        {
            if (clip == null) return null;
            if (clip == hammerAnvil || clip == hammerWall || clip == hammerGround || clip == hammerTable) return hammer;
            if (clip == mine || clip == mineWall) return pickaxe;
            return clip == water ? wateringCan : null;
        }

        internal AnimationClip AtStation(WorkSite site) => site switch
        {
            WorkSite.Forge => hammerAnvil,
            WorkSite.Tailor => stitch,
            WorkSite.Loom => weave,
            WorkSite.Mill => spinThread,
            WorkSite.Wash => washCloth,
            WorkSite.Hearth => stirPot,
            WorkSite.Field or WorkSite.Berry => gather,
            _ => null
        };

        // Use the same sample as the mechanism on the bench. A suspended trial stops both.
        internal (AnimationClip clip, float phase) AtStation(Handwork trial, TimberAssets timber)
        {
            if (trial.Casting && trial.Tilt > 0)
                return (tipCrucible, (float)trial.Tilt);
            if (trial.Casting || trial.Heating || trial.Order.Game == Craft.Hammer && trial.Pump > 0)
                return (workBellows, (float)trial.Pump);
            var clip = WorkClip(trial.Order, timber);
            if (clip == null || clip.length <= 0) return default;
            float phase = trial.Order.Game switch
            {
                Craft.Hammer => (float)trial.Phase,
                // A loop includes the return stroke. Sample only the trip from left to right.
                Craft.Loom => Mathf.Repeat(.75f + trial.Shuttle * .5f, 1f),
                Craft.Hone => Mathf.Repeat(.75f + (float)trial.Stone * .5f, 1f),
                Craft.Stitch => Mathf.Clamp01((float)(trial.Elapsed - trial.SuccessAt) / .72f),
                Craft.Meter when clip == vesselDip || clip == vesselPour => Mathf.Clamp01((float)trial.Gauge),
                _ => Mathf.Repeat((float)trial.Elapsed / clip.length, 1f)
            };
            return (clip, phase);
        }

        private AnimationClip WorkClip(WorkOrder order, TimberAssets timber) => order.Id switch
        {
            Milestone.Spin => spinThread,
            Milestone.Wash or Milestone.Rinse or Milestone.Dry => washCloth,
            Milestone.Cook or Milestone.Simmer => stirPot,
            Milestone.Draw or Milestone.DrawWell or Milestone.TopUp => vesselDip,
            Milestone.Fill or Milestone.Reserve or Milestone.Flush => vesselPour,
            Milestone.Sow or Milestone.Plant => sow,
            Milestone.Water or Milestone.Irrigate => water,
            Milestone.Sample or Milestone.Copper or Milestone.Tin or Milestone.Quarry => mineWall,
            Milestone.Clear => mine,
            Milestone.Raise => hammerWall,
            Milestone.Install => hammerGround,
            Milestone.Hinge => hammerTable,
            Milestone.Spark or Milestone.Chop => timber?.Split,
            Milestone.Axe or Milestone.Sharpen => hone,
            _ => order.Game switch
            {
                Craft.Gather => gather,
                Craft.Loom or Craft.Weave => weave,
                Craft.Stitch => stitch,
                Craft.Hammer => hammerAnvil,
                _ => null
            }
        };
    }
}
