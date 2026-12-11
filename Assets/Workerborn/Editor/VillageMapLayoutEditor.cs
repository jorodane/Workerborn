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
    public sealed class VillageMapLayoutEditor : EditorWindow
    {
        [SerializeField] private VillageMapDefinition selectedMap;
        private VillageMapDefinition additionalMap;
        private SceneAsset existingScene;
        [SerializeField] private int era = 1;
        private Vector2 scroll;

        [MenuItem("Workerborn/World/Map Layouts")]
        public static void Open() => GetWindow<VillageMapLayoutEditor>("맵·시대 개발");

        private void OnSelectionChange() => Repaint();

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
            scroll = EditorGUILayout.BeginScrollView(scroll);
            try { DrawMap(startup); }
            finally { EditorGUILayout.EndScrollView(); }
        }

        private void DrawMap(VillageStartup startup)
        {
            EditorGUILayout.LabelField("맵", EditorStyles.boldLabel);
            var maps = startup.Maps.Where(map => map != null).Distinct().ToArray();
            if (maps.Length > 0)
            {
                int index = Mathf.Max(0, Array.IndexOf(maps, selectedMap));
                selectedMap = maps[EditorGUILayout.Popup("편집할 맵", index, maps.Select(map => map.DisplayName).ToArray())];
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
            if (!selectedMap.IsConfigured)
            {
                EditorGUILayout.HelpBox("이 맵의 공용 씬을 연결하세요. 모든 시대는 이 씬을 공유합니다.", MessageType.Info);
                using (new EditorGUILayout.HorizontalScope())
                {
                    existingScene = EditorGUILayout.ObjectField(existingScene, typeof(SceneAsset), false) as SceneAsset;
                    using (new EditorGUI.DisabledScope(existingScene == null))
                        if (GUILayout.Button("맵 씬 연결"))
                            AssignMapScene(startup, AssetDatabase.GetAssetPath(existingScene));
                }
                return;
            }
            if (selectedMap.HasLegacyVariants)
                EditorGUILayout.HelpBox("이전 방식으로 등록한 시대별 씬은 그대로 보존됩니다. 이제 가장 처음의 맵 씬을 사용하며, 나머지 씬의 변경 사항은 공용 씬의 시대 변경 정보로 옮겨야 합니다.", MessageType.Warning);
            EditorGUILayout.LabelField("공용 씬", selectedMap.ScenePath);
            EditorGUILayout.LabelField("시작 지역", startup.EntryMap != null ? startup.EntryMap.DisplayName : "미설정");
            using (new EditorGUI.DisabledScope(selectedMap == startup.EntryMap))
                if (GUILayout.Button("이 맵을 새 월드의 시작 지역으로 지정"))
                {
                    var data = new SerializedObject(startup);
                    data.FindProperty("entryMap").objectReferenceValue = selectedMap;
                    data.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                }
            if (GUILayout.Button("공용 씬 열기"))
                OpenScene(selectedMap.ScenePath, false);
            if (GUILayout.Button("등록된 맵을 빌드 설정에 추가"))
                IncludeBuildScenes(startup);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("시대별 개발", EditorStyles.boldLabel);
            era = Mathf.Max(1, EditorGUILayout.IntField("편집할 시대", era));
            if (GUILayout.Button("선택 시대 시험 (저장하지 않음)"))
            {
                OpenScene(selectedMap.ScenePath, true);
                return;
            }
            var scene = SceneManager.GetActiveScene();
            if (scene.path != selectedMap.ScenePath)
            {
                EditorGUILayout.HelpBox("공용 씬을 먼저 열어 주세요.", MessageType.Info);
                return;
            }
            var village = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<VillagePrototype>(true)).FirstOrDefault();
            if (village == null || village.MapRoot == null)
            {
                EditorGUILayout.HelpBox("이 씬에 VillagePrototype과 Map Root를 설정하세요.", MessageType.Error);
                return;
            }
            var layout = village.MapRoot.GetComponent<VillageEraLayout>();
            if (layout != null && layout.Objects.Any(track => track == null || track.target == null))
                EditorGUILayout.HelpBox("공용 씬에서 삭제되어 연결이 끊긴 시대 변경 대상이 있습니다. 이전 시대의 대상까지 없어지지 않도록 확인하세요.", MessageType.Warning);
            if (GUILayout.Button("선택 시대 배치 표시"))
                Preview(village, layout);
            EditorGUILayout.HelpBox("모든 시대의 오브젝트는 같은 씬에 있습니다. 변경할 대상을 먼저 등록한 뒤 위치를 편집하세요. 기존 부지를 지우거나 복제하지 않고 이동하면 시설과 부지 ID가 유지됩니다. 시대별 위치 변경은 버튼으로 저장하고, 기록하지 않은 오브젝트 편집은 모든 시대에 공통입니다.", MessageType.Info);
            DrawObject(village, layout);
            DrawTerrain(village, layout);
            if (GUILayout.Button("씬 저장"))
                EditorSceneManager.SaveScene(scene);
        }

        private void DrawObject(VillagePrototype village, VillageEraLayout layout)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("부지·환경 오브젝트", EditorStyles.boldLabel);
            var plots = village.MapRoot.GetComponentsInChildren<VillagePlot>(true);
            var invalidPlots = plots.GroupBy(PlotId).Where(group => string.IsNullOrWhiteSpace(group.Key) || group.Count() > 1).ToArray();
            if (invalidPlots.Length > 0)
                EditorGUILayout.HelpBox("ID가 비어 있거나 중복된 부지가 있습니다. 새로 복제한 부지만 새로운 ID로 등록하세요. 기존 부지 ID는 바꾸지 않습니다.", MessageType.Warning);
            var target = Selection.activeGameObject != null ? Selection.activeGameObject.transform : null;
            if (target == null || target == village.MapRoot || !target.IsChildOf(village.MapRoot))
            {
                EditorGUILayout.HelpBox("Hierarchy에서 편집할 부지 또는 환경 오브젝트를 선택하세요.", MessageType.Info);
                return;
            }
            // Select the persistent resource/plot root instead of its visual child.
            if (target.GetComponentInParent<VillagePlot>(true) is { } plot)
                target = plot.transform;
            else if (target.GetComponentInParent<HarvestableCrop>(true) is { } crop)
                target = crop.transform;
            else if (target.GetComponentInParent<WorldInteractable>(true) is { } interactable)
                target = interactable.transform;
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("대상", target, typeof(Transform), true);
            if (target.TryGetComponent<VillagePlot>(out plot))
            {
                string id = PlotId(plot);
                EditorGUILayout.LabelField("부지 ID", id);
                EditorGUILayout.LabelField("사용 시작 시대", plot.FirstEra.ToString());
                if (string.IsNullOrWhiteSpace(id) || plots.Count(p => PlotId(p) == id) > 1)
                {
                    if (GUILayout.Button("선택 부지를 새 부지로 등록 (새로운 ID)"))
                    {
                        var data = new SerializedObject(plot);
                        data.FindProperty("plotId").stringValue = Guid.NewGuid().ToString("N");
                        data.FindProperty("firstEra").intValue = era;
                        data.ApplyModifiedProperties();
                        Preview(village, layout);
                    }
                    return;
                }
                EditorGUILayout.HelpBox("기존 부지의 ID·크기·종류는 모든 시대에 공유됩니다. 새 부지는 Inspector에서 First Era를 설정하세요.", MessageType.None);
            }
            var track = layout != null ? layout.ObjectTrack(target) : null;
            if (track == null)
            {
                var candidate = new EraObjectTrack { target = target };
                if (!candidate.CanChangePose && !candidate.CanChangePresence)
                {
                    EditorGUILayout.HelpBox("이 대상은 플레이 상태나 공용 시스템에서 관리하므로 시대 배치로 옮기거나 숨기지 않습니다.", MessageType.Info);
                    return;
                }
                if (GUILayout.Button("시대 변경 등록 (현재 공용 상태 보존)"))
                {
                    layout = EnsureLayout(village);
                    Undo.RecordObject(layout, "Register era object");
                    layout.TrackObject(target);
                    Dirty(layout);
                }
                if (era > 1 && candidate.CanChangePresence && GUILayout.Button("새 오브젝트: 선택 시대부터 등장"))
                {
                    layout = EnsureLayout(village);
                    Undo.RecordObject(layout, "Introduce era object");
                    track = layout.TrackObject(target);
                    track.initiallyPresent = false;
                    var change = track.ChangeFor(era);
                    change.changePresence = true;
                    change.present = true;
                    Dirty(layout);
                    Preview(village, layout);
                }
                return;
            }

            var exact = track.changes.Find(change => change != null && change.era == era);
            if (track.CanChangePose)
            {
                var inherited = track.PoseAt(era);
                EditorGUILayout.LabelField(exact?.changePose == true ? "이 시대의 위치·회전" : "이전 시대의 위치·회전 승계");
                EditorGUI.BeginChangeCheck();
                var position = EditorGUILayout.Vector3Field("로컬 위치", inherited.position);
                var rotation = EditorGUILayout.Vector3Field("로컬 회전", inherited.rotation.eulerAngles);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(layout, "Edit era pose");
                    var change = track.ChangeFor(era);
                    change.changePose = true;
                    change.pose = inherited;
                    change.pose.position = position;
                    change.pose.rotation = Quaternion.Euler(rotation);
                    Dirty(layout);
                    Preview(village, layout);
                }
                if (GUILayout.Button("현재 씬의 위치·회전을 이 시대에 저장"))
                {
                    Undo.RecordObject(layout, "Capture era pose");
                    var change = track.ChangeFor(era);
                    change.changePose = true;
                    change.pose = EraObjectPose.Capture(target);
                    if (target.TryGetComponent<VillagePlot>(out _))
                        change.pose.scale = track.initialPose.scale;
                    Dirty(layout);
                    Preview(village, layout);
                }
                if (exact?.changePose == true && GUILayout.Button("이 시대 위치 변경 취소 · 이전 배치 승계"))
                {
                    Undo.RecordObject(layout, "Inherit era pose");
                    exact.changePose = false;
                    Dirty(layout);
                    Preview(village, layout);
                }
            }
            if (track.CanChangePresence)
            {
                EditorGUILayout.LabelField("존재 여부", track.PresentAt(era) ? "존재" : "개발로 제거됨");
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("이 시대부터 제거"))
                        SetPresence(false);
                    if (GUILayout.Button("이 시대부터 등장"))
                        SetPresence(true);
                }
                if (exact?.changePresence == true && GUILayout.Button("이 시대 존재 변경 취소 · 이전 상태 승계"))
                {
                    Undo.RecordObject(layout, "Inherit era presence");
                    exact.changePresence = false;
                    Dirty(layout);
                    Preview(village, layout);
                }
            }
            if (target.TryGetComponent<LoggingTree>(out _))
                EditorGUILayout.HelpBox("벌목 가능한 나무는 같은 위치와 ID를 유지합니다. 시대 개발로 제거하더라도 기존 벌목 기록과 떨어진 통나무는 삭제되지 않습니다.", MessageType.Info);

            void SetPresence(bool present)
            {
                Undo.RecordObject(layout, "Edit era presence");
                var change = track.ChangeFor(era);
                change.changePresence = true;
                change.present = present;
                Dirty(layout);
                Preview(village, layout);
            }
        }

        private void DrawTerrain(VillagePrototype village, VillageEraLayout layout)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("지형·폴리지", EditorStyles.boldLabel);
            var terrain = village.GroundTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                EditorGUILayout.HelpBox("맵에 연결된 Terrain이 없습니다.", MessageType.Info);
                return;
            }
            var track = layout != null ? layout.TerrainTrack(terrain) : null;
            var variant = track?.changes.Find(change => change != null && change.era == era);
            if (variant != null && !track.IsCompatible(variant.data))
            {
                EditorGUILayout.HelpBox("이 시대의 지형 데이터가 공용 맵의 크기와 맞지 않습니다. 기존 월드 좌표를 유지하도록 지형 크기를 복구하세요.", MessageType.Error);
                if (GUILayout.Button("해당 지형 에셋 선택"))
                    Selection.activeObject = variant.data;
                return;
            }
            var inherited = track?.DataAt(era) ?? terrain.terrainData;
            EditorGUILayout.ObjectField("사용 지형 데이터", inherited, typeof(TerrainData), false);
            if (era == 1 || variant != null)
            {
                if (GUILayout.Button("이 시대 지형 선택 · Terrain 도구로 편집"))
                {
                    Preview(village, layout);
                    Selection.activeGameObject = terrain.gameObject;
                }
            }
            else
            {
                EditorGUILayout.HelpBox("이 시대는 이전 지형을 이어서 사용 중입니다. 색, 풀, 장식용 나무 등을 다르게 편집하려면 먼저 이전 지형을 복제하세요. 플레이어가 벤 나무와 건물 상태는 이 데이터에 포함되지 않습니다.", MessageType.Warning);
                if (GUILayout.Button("선택 시대 전용 지형 데이터 만들기"))
                {
                    string path = EditorUtility.SaveFilePanelInProject("개발 지형", selectedMap.DisplayName + "_Era" + era + "_Terrain", "asset", "이전 시대 지형을 복제할 위치");
                    if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) == null)
                    {
                        TerrainData copy;
                        string sourcePath = AssetDatabase.GetAssetPath(inherited);
                        if (!string.IsNullOrEmpty(sourcePath) && AssetDatabase.LoadMainAssetAtPath(sourcePath) == inherited)
                        {
                            if (!AssetDatabase.CopyAsset(sourcePath, path))
                            {
                                Debug.LogError("편집용 지형 데이터를 복제하지 못했어요.");
                                return;
                            }
                            copy = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                            if (copy == null)
                                return;
                        }
                        else
                        {
                            copy = Object.Instantiate(inherited);
                            copy.name = Path.GetFileNameWithoutExtension(path);
                            AssetDatabase.CreateAsset(copy, path);
                        }
                        layout = EnsureLayout(village);
                        Undo.RecordObject(layout, "Add era terrain");
                        track = layout.TrackTerrain(terrain);
                        track.changes.Add(new EraTerrainChange { era = era, data = copy });
                        Dirty(layout);
                        Preview(village, layout);
                        AssetDatabase.SaveAssets();
                        Selection.activeGameObject = terrain.gameObject;
                    }
                }
            }
        }

        private VillageEraLayout EnsureLayout(VillagePrototype village) => village.MapRoot.GetComponent<VillageEraLayout>() ??
            Undo.AddComponent<VillageEraLayout>(village.MapRoot.gameObject);

        private static string PlotId(VillagePlot plot) => new SerializedObject(plot).FindProperty("plotId").stringValue;

        private void Preview(VillagePrototype village, VillageEraLayout layout)
        {
            var changed = new List<Object>();
            if (layout != null)
            {
                foreach (var track in layout.Objects)
                    if (track != null && track.target != null)
                    {
                        changed.Add(track.target);
                        changed.Add(track.target.gameObject);
                    }
                foreach (var track in layout.Terrains)
                    if (track != null && track.terrain != null)
                    {
                        changed.Add(track.terrain);
                        if (track.terrain.TryGetComponent<TerrainCollider>(out var collider))
                            changed.Add(collider);
                    }
            }
            var plots = village.MapRoot.GetComponentsInChildren<VillagePlot>(true);
            changed.AddRange(plots.Select(plot => (Object)plot.gameObject));
            Undo.RecordObjects(changed.Distinct().ToArray(), "Show era layout");
            layout?.Apply(0, era);
            foreach (var plot in plots)
                plot.ApplyEraAvailability(0, era);
            foreach (var obj in changed)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(obj))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
                EditorUtility.SetDirty(obj);
            }
            EditorSceneManager.MarkSceneDirty(village.gameObject.scene);
            SceneView.RepaintAll();
        }

        private static void Dirty(VillageEraLayout layout)
        {
            EditorUtility.SetDirty(layout);
            EditorSceneManager.MarkSceneDirty(layout.gameObject.scene);
        }

        private void OpenScene(string path, bool preview)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (SceneManager.GetActiveScene().path != path && !EditorSceneManager.OpenScene(path).IsValid())
                return;
            if (preview)
            {
                VillagePrototype.QueueEditorLayoutPreview(path, era);
                VillagePrototypeMenu.PlayCurrentScene();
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
            if (string.IsNullOrWhiteSpace(map.Id) || startup.Maps.Any(existing => existing != null && existing.Id == map.Id) ||
                map.IsConfigured && (startup.ScenePaths().Contains(map.ScenePath) || AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null))
            {
                EditorUtility.DisplayDialog("맵 등록", "고유한 맵 ID와 다른 맵에서 사용하지 않는 씬을 지정하세요.", "확인");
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

        private void AssignMapScene(VillageStartup startup, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null || startup.ScenePaths().Contains(path))
                return;
            var data = new SerializedObject(selectedMap);
            data.FindProperty("scenePath").stringValue = path;
            data.ApplyModifiedProperties();
            existingScene = null;
            IncludeBuildScenes(startup);
            AssetDatabase.SaveAssets();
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
