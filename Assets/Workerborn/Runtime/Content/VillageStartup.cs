using UnityEngine;
using UnityEngine.SceneManagement;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Village Startup", fileName = "VillageStartup")]
    public sealed class VillageStartup : ScriptableObject
    {
        [SerializeField, Tooltip("Full asset path of the world scene, included in the active build profile.")]
        private string scenePath;

        public string ScenePath => scenePath;
        public static VillageStartup Load() => Resources.Load<VillageStartup>("VillageStartup");
        internal int BuildIndex => string.IsNullOrWhiteSpace(scenePath) ? -1 : SceneUtility.GetBuildIndexByScenePath(scenePath);
    }
}
