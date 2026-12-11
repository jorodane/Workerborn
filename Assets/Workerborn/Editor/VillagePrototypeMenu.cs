using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Workerborn.Editor
{
    [InitializeOnLoad]
    public static class VillagePrototypeMenu
    {
        public static string ScenePath => VillageStartup.Load()?.ScenePath;
        private const string P09Path = "Assets/Workerborn/Data/Characters/Player_P09_Trial.asset";
        private const string TitlePath = "Assets/Workerborn/Scenes/MainMenu.unity";

        static VillagePrototypeMenu()
        {
            EditorApplication.delayCall += UseTitleForPlay;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                    UseTitleForPlay();
            };
        }

        private static void UseTitleForPlay()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(TitlePath);
        }

        internal static void PlayCurrentScene()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Workerborn/Village Prototype/Open Village")]
        public static void OpenVillage() => TryOpenVillage();

        [MenuItem("Workerborn/Village Prototype/Play Village")]
        public static void PlayVillage()
        {
            if (TryOpenVillage())
                PlayCurrentScene();
        }

        [MenuItem("Workerborn/Village Prototype/Play With P09")]
        public static void PlayWithP09() => PlayWithAppearance(AssetDatabase.LoadAssetAtPath<CharacterDefinition>(P09Path));

        internal static void PlayWithAppearance(CharacterDefinition definition)
        {
            if (definition == null || definition.BasePrefab == null)
            {
                Debug.LogError("Choose a Workerborn character appearance with a base prefab.");
                return;
            }
            if (!TryOpenVillage())
                return;
            VillagePrototype.QueueEditorAppearanceTrial(definition);
            PlayCurrentScene();
        }

        private static bool TryOpenVillage()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;
            string scene = ScenePath;
            if (string.IsNullOrWhiteSpace(scene) || AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) == null)
            {
                Debug.LogError("Assign a world scene in Resources/VillageStartup.");
                return false;
            }
            return EditorSceneManager.OpenScene(scene).IsValid();
        }
    }
}
