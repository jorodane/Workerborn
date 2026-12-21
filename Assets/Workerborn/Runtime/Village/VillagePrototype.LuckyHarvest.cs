using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        internal IReadOnlyList<HarvestableCrop> HarvestTargets => allCrops;
        internal bool HasLuckyHarvests
        {
            get
            {
                if (worker != null && worker.IsLuckyHarvesting)
                    return true;
                foreach (var actor in villageCharacters.Values)
                    if (actor != null && actor.IsLuckyHarvesting)
                        return true;
                return false;
            }
        }

        private void FinishLuckyHarvests()
        {
            worker?.FinishLuckyHarvest(present: false);
            foreach (var actor in villageCharacters.Values)
                if (actor != null)
                    actor.FinishLuckyHarvest(present: false);
        }

        internal void ShowLuckyStart(HarvestWorker source, int actions)
        {
            if (SharesMap(source.StandingPosition))
                hud.ShowFloatingText(source.StandingPosition + Vector3.up * 1.8f,
                    $"럭키 보너스 ×{actions}", new Color(1f, .88f, .5f));
        }

        internal void PlayLuckyAfterimage(HarvestWorker source) =>
            PlayLuckyAfterimage(source.Actor?.VisualRoot, source.StandingPosition);

        internal void PlayLuckyAfterimage(Transform model, Vector3 position)
        {
            if (model != null && SharesMap(position))
                effects?.PlayLuckyAfterimage(model);
        }

        internal WorkAnimationDefinition LuckyWorkAnimation(string id)
        {
            foreach (var crop in allCrops)
                if (crop != null && crop.PersistentId == id)
                    return crop.Definition?.WorkAnimation;
            return null;
        }

        internal void ShowLuckyFinish(HarvestWorker source, IReadOnlyDictionary<string, int> yields,
            int actions, int experience, int waiting, int previousLevel)
        {
            if (IsOnline)
                nextSave = Mathf.Min(nextSave, Time.unscaledTime + 1f);
            int total = 0;
            foreach (var reward in yields)
                total = (int)System.Math.Min(int.MaxValue, (long)total + reward.Value);
            PlayHarvestAcquisition(source, source.StandingPosition + source.transform.forward * .8f + Vector3.up * .25f,
                System.Math.Max(0, total - waiting));
            if (source.IsLocallyControlled)
            {
                if (experience > 0)
                    hud.ShowFloatingText(source.StandingPosition + Vector3.up * 1.8f, $"+{experience:N0} EXP", Color.white);
                if (waiting > 0)
                    hud.ShowToast($"가방 공간이 생기면 남은 수확물 {waiting:N0}개를 받을 수 있다.");
            }
            ShowLevelUp(source, previousLevel);
        }
    }
}
