using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Workerborn
{
    // Only the gameplay map is editable. Menu navigation and Escape stay
    // available even after the last customized binding has been removed.
    internal static class GameplayBindings
    {
        internal const string Key = "Workerborn.Settings.Bindings";
        private static bool listening;
        private static int consumedFrame = -1;
        internal static int Revision { get; private set; }
        internal static bool Capturing => listening || consumedFrame == Time.frameCount;

        internal static void Listen(bool active)
        {
            listening = active;
            consumedFrame = Time.frameCount;
        }

        internal static void Restore(InputActionAsset actions)
        {
            var map = actions.FindActionMap("Gameplay", false);
            if (map == null)
                return;
            map.RemoveAllBindingOverrides();
            string json = PlayerPrefs.GetString(Key, "");
            if (json.Length == 0)
                return;
            try { map.LoadBindingOverridesFromJson(json); }
            catch (ArgumentException e)
            {
                map.RemoveAllBindingOverrides();
                Debug.LogWarning("Workerborn could not load key bindings: " + e.Message);
            }
        }

        internal static IEnumerable<(InputAction action, int index)> Keys(InputActionMap map)
        {
            foreach (var action in map.actions)
                for (int i = 0; i < action.bindings.Count; i++)
                    if (action.bindings[i].path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                        yield return (action, i);
        }

        internal static bool Assign(InputAction action, int index, string path, out string conflict)
        {
            conflict = null;
            if (action.name == "Cancel" || string.IsNullOrEmpty(path) || !path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                return false;
            var binding = action.bindings[index];
            foreach (var item in Keys(action.actionMap))
            {
                if (item.action == action && item.index == index)
                    continue;
                var other = item.action.bindings[item.index];
                // Walk and the second shortcut row intentionally share Shift.
                if (other.path != binding.path && string.Equals(other.effectivePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    conflict = Label(item.action, item.index);
                    return false;
                }
            }
            if (binding.path == path)
                action.RemoveBindingOverride(index);
            else
                action.ApplyBindingOverride(index, path);
            return true;
        }

        internal static void Save(InputActionMap map)
        {
            PlayerPrefs.SetString(Key, map.SaveBindingOverridesAsJson());
            if (WorkerbornInput.Current != null)
                Restore(WorkerbornInput.Current.Actions);
            Revision++;
        }

        internal static string Label(InputAction action, int index)
        {
            string text = action.name switch
            {
                "Move" => action.bindings[index].name switch
                {
                    "up" => "앞으로", "down" => "뒤로", "left" => "왼쪽으로", _ => "오른쪽으로"
                },
                "ShortcutBank" => "보조 단축키", "Inventory" => "소지품", "Character" => "캐릭터",
                "Quests" => "퀘스트", "Skills" => "스킬", "Emotes" => "감정 표현", "Sit" => "앉기 · 탑승",
                "Map" => "지도", "Walk" => "걷기", "Target" => "대상 고정", "Names" => "이름 표시",
                "PlacementLeft" => "배치 왼쪽 회전", "PlacementRight" => "배치 오른쪽 회전",
                "ResetFarm" => "농장 초기화", "CollectNearby" => "주변 줍기", "Chat" => "채팅", "Cancel" => "취소",
                _ => action.name
            };
            if (text.StartsWith("Shortcut", StringComparison.Ordinal))
                return Locale.Text("단축키") + " " + text.Substring("Shortcut".Length);
            return Locale.Text(text) + (action.name != "Move" && action.bindings.Count > 1 ? " " + (index + 1) : "");
        }

        internal static string Display(InputAction action, int index) =>
            InputControlPath.ToHumanReadableString(action.bindings[index].effectivePath,
                InputControlPath.HumanReadableStringOptions.OmitDevice);

        internal static string PrimaryKey(string name)
        {
            var action = WorkerbornInput.Current?.Actions?.FindAction("Gameplay/" + name, false);
            if (action == null) return "";
            int first = -1;
            for (int i = 0; i < action.bindings.Count; ++i)
            {
                var binding = action.bindings[i];
                string path = binding.effectivePath;
                if (path?.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) != true) continue;
                if (!string.IsNullOrEmpty(binding.overridePath)) { first = i; break; }
                if (first < 0 || name == "Skills" && path.Equals("<Keyboard>/k", StringComparison.OrdinalIgnoreCase)) first = i;
            }
            if (first >= 0)
                return Display(action, first).Replace("Left ", "").Replace("Right ", "").Replace("Escape", "Esc");
            return "";
        }

        internal static string MovementKeys()
        {
            var move = WorkerbornInput.Current?.Actions?.FindAction("Gameplay/Move", false);
            if (move == null) return "";
            var keys = new List<string>(4);
            foreach (string direction in new[] { "up", "left", "down", "right" })
                for (int i = 0; i < move.bindings.Count; i++)
                {
                    var binding = move.bindings[i];
                    if (string.Equals(direction, binding.name, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(binding.effectivePath)) keys.Add(Display(move, i));
                }
            return keys.Count == 0 ? Guide("Move") : string.Join(" / ", keys);
        }

        internal static string RotationGuide => $"{Guide("PlacementLeft")} / {Guide("PlacementRight")}";

        internal static string Guide(string name)
        {
            var action = WorkerbornInput.Current?.Actions.FindAction("Gameplay/" + name, false);
            if (action == null)
                return "";
            var labels = new List<string>();
            for (int i = 0; i < action.bindings.Count; i++)
                if (!action.bindings[i].isComposite)
                    labels.Add(Display(action, i));
            return string.Join(" / ", labels);
        }
    }
}
