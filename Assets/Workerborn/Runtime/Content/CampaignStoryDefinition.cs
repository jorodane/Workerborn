using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Campaign Story", fileName = "CampaignStory")]
    public sealed class CampaignStoryDefinition : ScriptableObject
    {
        [SerializeField] private CampaignStoryRules rules = new CampaignStoryRules();
        internal CampaignStoryRules Rules => rules != null && rules.IsConfigured ? rules : null;
    }
}
