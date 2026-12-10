using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Workerborn.Editor
{
    internal static class InspectorTable
    {
        public static Rect Cell(Rect row, int column, params float[] widths)
        {
            float x = row.x;
            for (int i = 0; i < column; i++)
                x += widths[i] * row.width;
            return new Rect(x + 2, row.y, Mathf.Max(1, widths[column] * row.width - 5), EditorGUIUtility.singleLineHeight);
        }
    }

    [CustomEditor(typeof(VillageEffectLibrary))]
    public sealed class VillageEffectLibraryEditor : UnityEditor.Editor
    {
        private static readonly float[] widths = { .25f, .35f, .19f, .21f };
        private ReorderableList table;

        private void OnEnable()
        {
            var rows = serializedObject.FindProperty("effects");
            table = new ReorderableList(serializedObject, rows, true, true, true, true);
            table.drawHeaderCallback = rect =>
            {
                EditorGUI.LabelField(InspectorTable.Cell(rect, 0, widths), "이펙트");
                EditorGUI.LabelField(InspectorTable.Cell(rect, 1, widths), "프리팹");
                EditorGUI.LabelField(InspectorTable.Cell(rect, 2, widths), "사전 생성");
                EditorGUI.LabelField(InspectorTable.Cell(rect, 3, widths), "지속(초)");
            };
            table.drawElementCallback = (rect, index, active, focused) =>
            {
                var entry = rows.GetArrayElementAtIndex(index);
                var effect = entry.FindPropertyRelative("effect");
                rect.y += 1;
                EditorGUI.PropertyField(InspectorTable.Cell(rect, 0, widths), effect, GUIContent.none);
                EditorGUI.PropertyField(InspectorTable.Cell(rect, 1, widths), entry.FindPropertyRelative("prefab"), GUIContent.none);
                EditorGUI.PropertyField(InspectorTable.Cell(rect, 2, widths), entry.FindPropertyRelative("prewarm"), GUIContent.none);
                using (new EditorGUI.DisabledScope(VillageEffectLibrary.UsesTrail((VillageEffectKind)effect.enumValueIndex)))
                    EditorGUI.PropertyField(InspectorTable.Cell(rect, 3, widths), entry.FindPropertyRelative("lifetime"), GUIContent.none);
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            table.DoLayoutList();
            serializedObject.ApplyModifiedProperties();

            var seen = new HashSet<VillageEffectKind>();
            foreach (var entry in ((VillageEffectLibrary)target).Effects)
            {
                if (!seen.Add(entry.effect))
                {
                    EditorGUILayout.HelpBox("이펙트 종류마다 한 행을 사용하세요. 중복이면 처음 지정된 프리팹을 사용합니다.", MessageType.Warning);
                    break;
                }
            }
            EditorGUILayout.HelpBox("드롭·획득 트레일은 루트에 LootFlightTrail이 있는 프리팹을 지정하세요.", MessageType.Info);
        }
    }

    [CustomEditor(typeof(SkillDefinition))]
    public sealed class SkillDefinitionEditor : UnityEditor.Editor
    {
        private static readonly float[] widths = { .14f, .14f, .37f, .15f, .20f };
        private static readonly string[] columns = { "시작", "마지막", "효과", "수치", "랭크당 +" };
        private static readonly string[] fields = { "fromRank", "throughRank", "effect", "amount", "increasePerRank" };
        private static readonly string[] effectNames =
        {
            "획득 배율 보너스", "스태미나 절약", "최대 스태미나", "맨손 피해", "(구) 럭키", "(구) 대박", "(예약)",
            "초당 자동 습득", "경험치 획득률", "치명타 확률", "치명타 배율", "나무 슬롯", "나무 성공률", "나무 생산량",
            "들기 개수", "들기 이동속도", "들기 절약", "던지기 범위", "휴식 효율", "타격당 절단도", "연속 작업 확률", "연속 작업 추가 횟수"
        };
        private ReorderableList table;

        private void OnEnable()
        {
            var rows = serializedObject.FindProperty("rankEffects");
            table = new ReorderableList(serializedObject, rows, true, true, true, true);
            table.drawHeaderCallback = rect =>
            {
                for (int i = 0; i < columns.Length; i++)
                    EditorGUI.LabelField(InspectorTable.Cell(rect, i, widths), columns[i]);
            };
            table.drawElementCallback = (rect, index, active, focused) =>
            {
                var entry = rows.GetArrayElementAtIndex(index);
                rect.y += 1;
                for (int i = 0; i < fields.Length; i++)
                {
                    var field = entry.FindPropertyRelative(fields[i]);
                    var cell = InspectorTable.Cell(rect, i, widths);
                    if (i < 2)
                        field.intValue = Mathf.Clamp(EditorGUI.IntField(cell, field.intValue), 0, SkillProgression.MaxRank);
                    else if (i == 2)
                        field.intValue = EditorGUI.Popup(cell, field.intValue, effectNames);
                    else
                        EditorGUI.PropertyField(cell, field, GUIContent.none);
                }
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "rankEffects");
            table.DoLayoutList();
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("0은 연습입니다. 범위 안에서 도달한 각 랭크의 수치를 합산합니다. 연속 작업 확률은 100 = 1% 단위이며 추가 횟수는 실제로 수확할 추가 슬롯 수입니다.", MessageType.Info);
        }
    }
}
