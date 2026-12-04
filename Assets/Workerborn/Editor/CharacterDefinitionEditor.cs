using System;
using UnityEditor;
using UnityEngine;

namespace Workerborn.Editor
{
    [CustomEditor(typeof(CharacterDefinition))]
    public sealed class CharacterDefinitionEditor : UnityEditor.Editor
    {
        private PreviewRenderUtility preview;
        private GameObject model;
        private Vector2 orbit = new Vector2(160f, 5f);
        private float distance = 3.2f;
        private bool dirty = true;
        private int seenRevision = -1;
        private CharacterPartDefinition[] partLibrary;
        private bool showP09Basic = true, showP09Face, showP09Body, showP09Color;
        private void OnEnable()
        {
            EditorApplication.projectChanged += InvalidateLibrary;
        }

        private void InvalidateLibrary()
        {
            partLibrary = null;
            dirty = true;
        }

        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("basePrefab"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("height"));
            DrawPart("hair", "머리", CharacterPartSlot.Hair);
            DrawPart("outfit", "의상", CharacterPartSlot.Outfit);
            DrawPart("eyes", "눈", CharacterPartSlot.Eyes);
            DrawPart("eyebrows", "눈썹", CharacterPartSlot.Eyebrows);
            DrawPart("mouth", "입", CharacterPartSlot.Mouth);
            DrawPart("headwear", "머리 장식", CharacterPartSlot.Headwear);
            DrawPart("rightHand", "오른손", CharacterPartSlot.RightHand);
            DrawPart("leftHand", "왼손", CharacterPartSlot.LeftHand);
            foreach (string field in new[]
            {
                "toonPalette",
                "hideBaseWeapons",
                "hideBaseHair",
                "skinTint",
                "clothingTint",
                "useP09",
                "equipmentOnlyClothing",
                "rightHandSocket",
                "leftHandSocket",
                "idle",
                "walk",
                "run",
                "work"
            }

            )
                EditorGUILayout.PropertyField(serializedObject.FindProperty(field), true);
            if (serializedObject.FindProperty("useP09").boolValue)
                DrawP09Look();
            serializedObject.ApplyModifiedProperties();
            if (EditorGUI.EndChangeCheck())
            {
                dirty = true;
                CharacterEditorRefresh.RefreshActors();
            }

            EditorGUILayout.HelpBox("NPC와 주인공이 같은 외형 에셋을 사용합니다. 파츠가 비어 있으면 기본 프리팹의 해당 파츠를 유지합니다. 아래 미리보기를 드래그해 회전하고 휠로 확대할 수 있습니다.", MessageType.Info);
            if (GUILayout.Button("Scene의 이 외형 갱신"))
                CharacterEditorRefresh.RefreshActors();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("이 외형으로 마을 테스트"))
                    VillagePrototypeMenu.PlayWithAppearance((CharacterDefinition)target);
        }

        private void DrawP09Look()
        {
            var property = serializedObject.FindProperty("p09Look");
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("P09 외형", EditorStyles.boldLabel);
            void Control(AppearanceControl control)
            {
                var range = CharacterLook.RangeOf(control);
                string name = control.ToString();
                name = char.ToLowerInvariant(name[0]) + name.Substring(1);
                var container = control >= AppearanceControl.Height ? property.FindPropertyRelative("bodyShape") :
                    control >= AppearanceControl.EyeSize ? property.FindPropertyRelative("faceShape") : property;
                var value = container.FindPropertyRelative(name);
                bool male = property.FindPropertyRelative("body").intValue == 1;
                if (control == AppearanceControl.Beard && !male || control == AppearanceControl.Bust && male)
                {
                    value.intValue = 0;
                    return;
                }
                int current = Math.Clamp(value.intValue, range.Minimum, range.Maximum);
                if (control < AppearanceControl.EyeSize)
                {
                    var labels = new string[range.Maximum - range.Minimum + 1];
                    for (int i = 0; i < labels.Length; i++)
                        labels[i] = CharacterLook.DisplayValue(control, i + range.Minimum);
                    value.intValue = range.Minimum + EditorGUILayout.Popup(CharacterLook.LabelOf(control),
                        current - range.Minimum, labels);
                }
                else
                    value.intValue = EditorGUILayout.IntSlider(CharacterLook.LabelOf(control), current, range.Minimum, range.Maximum);
            }
            showP09Basic = EditorGUILayout.Foldout(showP09Basic, "기본 외형", true);
            if (showP09Basic)
            {
                foreach (AppearanceControl control in Enum.GetValues(typeof(AppearanceControl)))
                    if (control is AppearanceControl.Body or AppearanceControl.Hair or AppearanceControl.Face or
                        AppearanceControl.Expression or AppearanceControl.Beard)
                        Control(control);
                var outfit = property.FindPropertyRelative("outfit");
                if (serializedObject.FindProperty("equipmentOnlyClothing").boolValue)
                    outfit.intValue = 0;
                else
                    outfit.intValue = EditorGUILayout.IntSlider("기본 의상 (0: 속옷)", Math.Clamp(outfit.intValue, 0, CharacterLook.OutfitCount), 0, CharacterLook.OutfitCount);
            }
            showP09Face = EditorGUILayout.Foldout(showP09Face, "얼굴 형태", true);
            if (showP09Face)
                foreach (AppearanceControl control in Enum.GetValues(typeof(AppearanceControl)))
                    if (control >= AppearanceControl.EyeSize && control < AppearanceControl.Height)
                        Control(control);
            showP09Body = EditorGUILayout.Foldout(showP09Body, "신체 비율", true);
            if (showP09Body)
                foreach (AppearanceControl control in Enum.GetValues(typeof(AppearanceControl)))
                    if (control >= AppearanceControl.Height && control < AppearanceControl.FullnessPreview &&
                        control is not (AppearanceControl.Build or AppearanceControl.Legs))
                        Control(control);
            showP09Color = EditorGUILayout.Foldout(showP09Color, "색상", true);
            if (showP09Color)
            {
                void Tint(AppearanceControl part, string field, string preset)
                {
                    var tint = property.FindPropertyRelative(field);
                    bool custom = tint.intValue != 0;
                    bool enabled = EditorGUILayout.Toggle(CharacterLook.LabelOf(part) + " 직접 선택", custom);
                    if (!enabled)
                    {
                        tint.intValue = 0;
                        if (preset != null)
                            Control(part);
                        return;
                    }
                    Color current = Color.white;
                    if (custom)
                    {
                        var (r, g, b) = CharacterLook.UnpackTint(tint.intValue);
                        current = new Color32((byte)r, (byte)g, (byte)b, 255);
                    }
                    Color32 chosen = EditorGUILayout.ColorField(CharacterLook.LabelOf(part), current);
                    tint.intValue = CharacterLook.PackTint(chosen.r, chosen.g, chosen.b);
                    if (preset != null)
                        property.FindPropertyRelative(preset).intValue = 0;
                }
                Tint(AppearanceControl.HairColor, "hairTint", "hairColor");
                Tint(AppearanceControl.HairAccentColor, "hairAccentTint", null);
                Tint(AppearanceControl.BrowColor, "browTint", null);
                Tint(AppearanceControl.EyeColor, "eyeTint", "eyeColor");
                Tint(AppearanceControl.SkinColor, "skinTint", "skinColor");
            }
        }

        private void DrawPart(string propertyName, string label, CharacterPartSlot slot)
        {
            if (partLibrary == null)
            {
                var parts = new System.Collections.Generic.List<CharacterPartDefinition>();
                foreach (string id in AssetDatabase.FindAssets("t:CharacterPartDefinition"))
                    parts.Add(AssetDatabase.LoadAssetAtPath<CharacterPartDefinition>(AssetDatabase.GUIDToAssetPath(id)));
                parts.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                partLibrary = parts.ToArray();
            }

            var property = serializedObject.FindProperty(propertyName);
            var choices = new System.Collections.Generic.List<CharacterPartDefinition>
            {
                null
            };
            var names = new System.Collections.Generic.List<string>
            {
                "기본 프리팹 유지"
            };
            foreach (var part in partLibrary)
                if (part != null && part.Slot == slot)
                {
                    choices.Add(part);
                    names.Add(part.name);
                }

            var current = (CharacterPartDefinition)property.objectReferenceValue;
            if (current != null && !choices.Contains(current))
            {
                choices.Add(current);
                names.Add(current.name + " (슬롯 확인)");
            }

            EditorGUILayout.BeginHorizontal();
            int selected = EditorGUILayout.Popup(label, choices.IndexOf(current), names.ToArray());
            if (selected >= 0)
                property.objectReferenceValue = choices[selected];
            using (new EditorGUI.DisabledScope(property.objectReferenceValue == null))
                if (GUILayout.Button("편집", GUILayout.Width(42)))
                    Selection.activeObject = property.objectReferenceValue;
            EditorGUILayout.EndHorizontal();
        }

        public override bool HasPreviewGUI() => true;
        public override bool RequiresConstantRepaint() => true;
        public override void OnInteractivePreviewGUI(Rect rect, GUIStyle background) => OnPreviewGUI(rect, background);
        public override void OnPreviewGUI(Rect rect, GUIStyle background)
        {
            var definition = (CharacterDefinition)target;
            if (seenRevision != CharacterEditorRefresh.Revision)
            {
                seenRevision = CharacterEditorRefresh.Revision;
                dirty = true;
            }

            if (definition.BasePrefab == null)
            {
                GUI.Label(rect, "기본 캐릭터 프리팹을 지정하세요.");
                return;
            }

            if (preview == null)
            {
                preview = new PreviewRenderUtility();
                preview.camera.fieldOfView = 30f;
                preview.camera.nearClipPlane = 0.01f;
                preview.camera.farClipPlane = 30f;
                preview.camera.clearFlags = CameraClearFlags.Color;
                preview.camera.backgroundColor = new Color(0.18f, 0.2f, 0.23f);
                preview.lights[0].intensity = 1.2f;
                preview.lights[0].transform.rotation = Quaternion.Euler(35f, 30f, 0f);
                preview.lights[1].intensity = 0.8f;
            }

            if (dirty || model == null)
            {
                if (model != null)
                    DestroyImmediate(model);
                model = CharacterAssembler.Build(definition, null);
                model.hideFlags = HideFlags.HideAndDontSave;
                preview.AddSingleGO(model);
                var animator = model.GetComponentInChildren<Animator>();
                if (definition.Idle != null)
                    definition.Idle.SampleAnimation(animator != null ? animator.gameObject : model.transform.GetChild(0).gameObject, 0f);
                if (definition.UsesP09)
                    CharacterDeformation.Attach(model.transform, definition, definition.DefaultLook);
                dirty = false;
            }

            var current = Event.current;
            if (rect.Contains(current.mousePosition))
            {
                if (current.type == EventType.MouseDrag && current.button == 0)
                {
                    orbit += current.delta;
                    current.Use();
                    Repaint();
                }

                if (current.type == EventType.ScrollWheel)
                {
                    distance = Mathf.Clamp(distance + current.delta.y * 0.12f, 1.3f, 8f);
                    current.Use();
                    Repaint();
                }
            }

            if (current.type != EventType.Repaint)
                return;
            preview.BeginPreview(rect, background);
            Vector3 focus = Vector3.up * (definition.Height * 0.5f);
            Quaternion rotation = Quaternion.Euler(Mathf.Clamp(orbit.y, -60f, 70f), orbit.x, 0f);
            preview.camera.transform.SetPositionAndRotation(focus + rotation * Vector3.back * distance, rotation);
            preview.Render(true);
            GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= InvalidateLibrary;
            preview?.Cleanup();
            preview = null;
            model = null;
        }
    }

    [CustomEditor(typeof(CharacterPartDefinition))]
    public sealed class CharacterPartDefinitionEditor : UnityEditor.Editor
    {
        private UnityEditor.Editor prefabPreview;
        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck())
                CharacterEditorRefresh.RefreshActors();
        }

        public override bool HasPreviewGUI() => ((CharacterPartDefinition)target).Prefab != null;
        public override void OnPreviewGUI(Rect rect, GUIStyle background)
        {
            var prefab = ((CharacterPartDefinition)target).Prefab;
            if (prefab == null)
                return;
            CreateCachedEditor(prefab, null, ref prefabPreview);
            prefabPreview.OnInteractivePreviewGUI(rect, background);
        }

        private void OnDisable()
        {
            if (prefabPreview != null)
                DestroyImmediate(prefabPreview);
        }
    }

    [CustomEditor(typeof(CharacterActor))]
    public sealed class CharacterActorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            bool changed = EditorGUI.EndChangeCheck();
            using (new EditorGUI.DisabledScope(!CharacterAppearanceSynchronizer.CanEditScene))
                if (GUILayout.Button("외형을 Scene에 반영") || changed)
                    CharacterAppearanceSynchronizer.Rebuild((CharacterActor)target, "Change character appearance");

            if (((CharacterActor)target).Appearance != null && GUILayout.Button("외형 에셋 선택"))
                Selection.activeObject = ((CharacterActor)target).Appearance;
        }
    }

    internal static class CharacterEditorRefresh
    {
        private static bool queued;
        public static int Revision { get; private set; }

        public static void RefreshActors()
        {
            if (queued || !CharacterAppearanceSynchronizer.CanEditScene)
                return;
            Revision++;
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                if (!CharacterAppearanceSynchronizer.CanEditScene)
                    return;
                foreach (var actor in Resources.FindObjectsOfTypeAll<CharacterActor>())
                    CharacterAppearanceSynchronizer.Rebuild(actor, "Refresh character appearance");
            };
        }
    }
}
