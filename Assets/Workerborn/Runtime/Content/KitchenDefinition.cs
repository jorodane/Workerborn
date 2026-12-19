using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Kitchen", fileName = "Kitchen")]
    public sealed class KitchenDefinition : ScriptableObject
    {
        [SerializeField] private KitchenRules rules = new();
        internal KitchenRules Rules => rules;
    }
}
