using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Workerborn.Editor
{
    [CustomPropertyDrawer(typeof(MapEraScene))]
    public sealed class MapEraSceneDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight * 2f + EditorGUIUtility.standardVerticalSpacing;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            var era = property.FindPropertyRelative("firstEra");
            var path = property.FindPropertyRelative("scenePath");
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(line, era, new GUIContent("시작 시대"));
            era.intValue = Mathf.Max(1, era.intValue);
            line.y += line.height + EditorGUIUtility.standardVerticalSpacing;
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path.stringValue);
            EditorGUI.BeginChangeCheck();
            var selected = EditorGUI.ObjectField(line, "씬", scene, typeof(SceneAsset), false) as SceneAsset;
            if (EditorGUI.EndChangeCheck())
                path.stringValue = selected != null ? AssetDatabase.GetAssetPath(selected) : "";
            EditorGUI.EndProperty();
        }
    }

    public sealed class VillageMapLayoutEditor : EditorWindow
    {
        private VillageMapDefinition selectedMap;
        private VillageMapDefinition additionalMap;
        private SceneAsset existingScene;
        private int era = 1;

        [MenuItem("Workerborn/World/Map Layouts")]
        public static void Open() => GetWindow<VillageMapLayoutEditor>("맵·시대 편집");

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("맵 편집은 Play 모드를 종료한 뒤 진행하세요.", MessageType.Info);
                return;
            }
            var startup = VillageStartup.Load();
            if (startup == null)
            {
                EditorGUILayout.HelpBox("Resources/VillageStartup 에셋을 먼저 준비하세요.", MessageType.Error);
                return;
            }

            EditorGUILayout.LabelField("맵", EditorStyles.boldLabel);
            var maps = startup.Maps.Where(map => map != null).Distinct().ToArray();
            if (maps.Length > 0)
            {
                int index = Mathf.Max(0, Array.IndexOf(maps, selectedMap));
                index = EditorGUILayout.Popup("편집할 맵", index, maps.Select(map => map.DisplayName).ToArray());
                selectedMap = maps[index];
            }
            else
                selectedMap = null;
            using (new EditorGUILayout.HorizontalScope())
            {
                additionalMap = EditorGUILayout.ObjectField(additionalMap, typeof(VillageMapDefinition), false) as VillageMapDefinition;
                using (new EditorGUI.DisabledScope(additionalMap == null || startup.IsRegistered(additionalMap)))
                    if (GUILayout.Button("맵 등록"))
                    {
                        RegisterMap(startup, additionalMap);
                        additionalMap = null;
                        return;
                    }
                if (GUILayout.Button("새 맵 에셋"))
                {
                    CreateMap(startup);
                    return;
                }
            }
            if (selectedMap == null)
                return;
            EditorGUILayout.LabelField("시작 지역", startup.EntryMap != null ? startup.EntryMap.DisplayName : "미설정");
            using (new EditorGUI.DisabledScope(selectedMap == startup.EntryMap || selectedMap.LayoutFor(1) == null))
                if (GUILayout.Button("이 맵을 새 월드의 시작 지역으로 지정"))
                {
                    var serialized = new SerializedObject(startup);
                    serialized.FindProperty("entryMap").objectReferenceValue = selectedMap;
                    serialized.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("시대별 레이아웃", EditorStyles.boldLabel);
            era = Mathf.Max(1, EditorGUILayout.IntField("편집할 시대", era));
            var layout = selectedMap.LayoutFor(era);
            bool exact = layout != null && layout.firstEra == era;
            if (layout == null && selectedMap.Layouts.Count > 0 && !selectedMap.IsConfigured)
                EditorGUILayout.HelpBox("맵 ID와 시대별 씬을 확인하세요. 시작 시대와 씬 경로는 중복될 수 없습니다.", MessageType.Warning);
            else if (layout == null)
                EditorGUILayout.HelpBox("이 시대에 등록된 레이아웃이 없어요. 씬을 지정할 수 있습니다.", MessageType.Info);
            else
            {
                EditorGUILayout.LabelField(exact ? "이 시대의 씬" : $"{layout.firstEra}시대부터 이어지는 씬");
                EditorGUILayout.SelectableLabel(layout.scenePath, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("씬 열기"))
                        OpenScene(layout.scenePath, preview: false);
                    if (GUILayout.Button("선택한 시대 시험"))
                        OpenScene(layout.scenePath, preview: true);
                }
                if (!exact && GUILayout.Button($"{era}시대 전용 씬 복제"))
                    CloneLayout(startup, selectedMap, layout);
            }
            if (!exact)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    existingScene = EditorGUILayout.ObjectField(existingScene, typeof(SceneAsset), false) as SceneAsset;
                    using (new EditorGUI.DisabledScope(existingScene == null))
                        if (GUILayout.Button("이 시대에 씬 연결"))
                        {
                            RegisterLayout(startup, selectedMap, era, AssetDatabase.GetAssetPath(existingScene));
                            existingScene = null;
                        }
                }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("맵 에셋 편집"))
                Selection.activeObject = selectedMap;
            if (GUILayout.Button("등록된 씬을 빌드 설정에 추가"))
                IncludeBuildScenes(startup);
            EditorGUILayout.HelpBox("전용 씬을 복제하면 부지, 오브젝트 배치, 지형 데이터가 해당 시대에 따로 저장됩니다. 별도 씬을 지정하지 않은 시대에는 가장 가까운 이전 레이아웃을 사용합니다.", MessageType.Info);
        }

        private void OpenScene(string path, bool preview)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!EditorSceneManager.OpenScene(path).IsValid())
                return;
            if (preview)
            {
                VillagePrototype.QueueEditorLayoutPreview(path, era);
                EditorApplication.isPlaying = true;
            }
        }

        private void CreateMap(VillageStartup startup)
        {
            string path = EditorUtility.SaveFilePanelInProject("새 맵 에셋", "VillageMap", "asset", "맵 설정 에셋의 위치");
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
                return;
            var map = CreateInstance<VillageMapDefinition>();
            var data = new SerializedObject(map);
            data.FindProperty("id").stringValue = Guid.NewGuid().ToString("N");
            data.FindProperty("displayName").stringValue = Path.GetFileNameWithoutExtension(path);
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(map, path);
            RegisterMap(startup, map);
        }

        private void RegisterMap(VillageStartup startup, VillageMapDefinition map)
        {
            if (string.IsNullOrWhiteSpace(map.Id) || startup.Maps.Any(existing => existing != null && existing.Id == map.Id))
            {
                EditorUtility.DisplayDialog("맵 등록", "맵에 고유 ID를 지정하세요.", "확인");
                return;
            }
            if (map.Layouts.Count > 0 && (!map.IsConfigured || map.Layouts.Any(layout =>
                AssetDatabase.LoadAssetAtPath<SceneAsset>(layout.scenePath) == null || startup.ScenePaths().Contains(layout.scenePath))))
            {
                EditorUtility.DisplayDialog("맵 등록", "유효하고 다른 맵에 등록되지 않은 씬을 지정하세요.", "확인");
                return;
            }
            var serialized = new SerializedObject(startup);
            var maps = serialized.FindProperty("maps");
            maps.InsertArrayElementAtIndex(maps.arraySize);
            maps.GetArrayElementAtIndex(maps.arraySize - 1).objectReferenceValue = map;
            serialized.ApplyModifiedProperties();
            selectedMap = map;
            IncludeBuildScenes(startup);
            AssetDatabase.SaveAssets();
        }

        private static bool CanRegisterLayout(VillageStartup startup, VillageMapDefinition map, int era, string path)
        {
            return AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null &&
                !map.Layouts.Any(layout => layout != null && layout.firstEra == era) &&
                !startup.ScenePaths().Contains(path);
        }

        private static void RegisterLayout(VillageStartup startup, VillageMapDefinition map, int era, string path)
        {
            if (!CanRegisterLayout(startup, map, era, path))
            {
                EditorUtility.DisplayDialog("시대 등록", "등록되지 않은 씬과 시작 시대를 선택하세요.", "확인");
                return;
            }
            var serialized = new SerializedObject(map);
            var layouts = serialized.FindProperty("layouts");
            layouts.InsertArrayElementAtIndex(layouts.arraySize);
            var layout = layouts.GetArrayElementAtIndex(layouts.arraySize - 1);
            layout.FindPropertyRelative("firstEra").intValue = era;
            layout.FindPropertyRelative("scenePath").stringValue = path;
            serialized.ApplyModifiedProperties();
            IncludeBuildScenes(startup);
            AssetDatabase.SaveAssets();
        }

        private void CloneLayout(VillageStartup startup, VillageMapDefinition map, MapEraScene source)
        {
            string name = Path.GetFileNameWithoutExtension(source.scenePath) + "_Era" + era;
            string destination = EditorUtility.SaveFilePanelInProject("시대 전용 씬", name, "unity", "새 시대 씬을 저장할 위치");
            if (string.IsNullOrEmpty(destination) || AssetDatabase.LoadMainAssetAtPath(destination) != null ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.CopyAsset(source.scenePath, destination))
            {
                EditorUtility.DisplayDialog("씬 복제", "씬을 복제하지 못했어요.", "확인");
                return;
            }

            var scene = EditorSceneManager.OpenScene(destination);
            try
            {
                CopyTerrainData(scene, destination);
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var navigation in root.GetComponentsInChildren<VillageNavigation>(true))
                    {
                        navigation.SetBakedData(null);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(navigation);
                        EditorUtility.SetDirty(navigation);
                    }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException("The new era scene could not be saved.");
                RegisterLayout(startup, map, era, destination);
            }
            catch (Exception error)
            {
                Debug.LogError("시대 씬 복제를 완료하지 못했어요. " + error.Message);
            }
        }

        private static void CopyTerrainData(Scene scene, string scenePath)
        {
            var copies = new Dictionary<TerrainData, TerrainData>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
                {
                    if (terrain.terrainData == null)
                        continue;
                    terrain.terrainData = Copy(terrain.terrainData);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(terrain);
                    EditorUtility.SetDirty(terrain);
                }
                foreach (var collider in root.GetComponentsInChildren<TerrainCollider>(true))
                {
                    if (collider.terrainData == null)
                        continue;
                    collider.terrainData = Copy(collider.terrainData);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                    EditorUtility.SetDirty(collider);
                }
            }

            TerrainData Copy(TerrainData original)
            {
                if (copies.TryGetValue(original, out var existing))
                    return existing;
                if (copies.Values.Contains(original))
                    return original;
                var duplicate = Object.Instantiate(original);
                string folder = Path.GetDirectoryName(scenePath).Replace('\\', '/');
                string name = Path.GetFileNameWithoutExtension(scenePath) + "_Terrain_" + (copies.Count + 1);
                string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".asset");
                duplicate.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(duplicate, path);
                copies.Add(original, duplicate);
                return duplicate;
            }
        }

        private static void IncludeBuildScenes(VillageStartup startup)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (string path in startup.ScenePaths())
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    continue;
                int index = scenes.FindIndex(scene => scene.path == path);
                if (index < 0)
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                else if (!scenes[index].enabled)
                    scenes[index] = new EditorBuildSettingsScene(path, true);
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
