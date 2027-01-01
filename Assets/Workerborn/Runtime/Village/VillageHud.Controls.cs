using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private RectTransform controlGuide;
        private int guideRevision = -1, guideFlags = -1;
        private bool guideEnglish;
        private readonly List<(Keycap cap, string action, string direction)> guideKeys = new();

        private void PressGuideKeys()
        {
            var move = WorkerbornInput.Current?.Actions?.FindAction("Gameplay/Move", false);
            foreach (var key in guideKeys)
                key.cap.Press(key.direction != null ? Keycap.DirectionHeld(move, key.direction) :
                    key.action == "View" ? Gamepad.current?.selectButton.isPressed == true :
                    key.action == "Menu" ? Gamepad.current?.startButton.isPressed == true :
                    WorkerbornInput.Held(key.action));
        }

        private void UpdateControls()
        {
            var worker = game.Worker;
            bool show = windowFocus.Count == 0 && hiddenWalkWidgets.Count == 0 && !game.WorldToolInput &&
                !IsDialogueOpen && !game.IsWorldTransitioning && !IsChatTyping && !IsTextInputFocused &&
                !WorldActionsLocked && !game.IsAppearanceEditing && !IsHoldingItem && !game.State.AwaitingIncarnation &&
                worker.AcceptsMovementCommands && shownLesson is not (Lesson.Look or Lesson.Move);
            if (!show)
            {
                if (controlGuide != null) controlGuide.gameObject.SetActive(false);
                return;
            }
            if (controlGuide == null)
            {
                controlGuide = VillageUiElements.Rect("Available controls", characterStatus.transform.parent, 0, 0, 256, 150);
                controlGuide.anchorMin = controlGuide.anchorMax = controlGuide.pivot = Vector2.zero;
            }
            controlGuide.gameObject.SetActive(true);
            controlGuide.anchoredPosition = new Vector2(16, 16);
            bool seated = worker.Action == WorkerAction.Sitting;
            bool mounted = worker.CurrentMount != null;
            bool canSit = worker.CanPerformWorldActions && worker.CarriedLogs == 0 &&
                worker.Action is WorkerAction.Idle or WorkerAction.Moving or WorkerAction.Sitting;
            bool canMount = !mounted && !seated && canSit && worker.CanMount &&
                game.FindNearbyMount(game.Targeting?.CurrentTarget as VillageMount) != null;
            int flags = (canMount ? 64 : 0) | (seated ? 1 : 0) | (mounted ? 2 : 0) | (canSit ? 4 : 0) |
                (worker.FeetSinking ? 8 : 0) | (worker.AcceptsInteractionCommands ? 16 : 0) | (PadActive ? 32 : 0);
            if (guideFlags == flags && guideRevision == GameplayBindings.Revision && guideEnglish == Locale.English)
            {
                PressGuideKeys();
                return;
            }
            guideFlags = flags;
            guideRevision = GameplayBindings.Revision;
            guideEnglish = Locale.English;
            guideKeys.Clear();
            InventoryWindowView.Clear(controlGuide);
            float y = 0;
            if (PadActive)
            {
                Row("View", "소지품");
                Row("Menu", "시스템");
            }
            else
            {
                if (worker.AcceptsInteractionCommands && !seated) Row("Target", "대상 고정");
                if (!worker.FeetSinking && !seated && !mounted) Row("Walk", "걷기");
                if (canSit || mounted) Row("Sit", mounted ? "내리기" : canMount ? "타기" : seated ? "일어서기" : "앉기");
                if (!seated)
                {
                    string[] directions = { "up", "left", "down", "right" };
                    float width = 30;
                    foreach (string direction in directions)
                        width = Mathf.Max(width, KeyWidth(GameplayBindings.MovementKey(direction)));
                    for (int i = 0; i < directions.Length; i++)
                    {
                        string binding = GameplayBindings.MovementKey(directions[i]);
                        if (binding.Length == 0) continue;
                        float x = i == 0 ? width + 3 : (i - 1) * (width + 3);
                        var cap = new Keycap(controlGuide, toastText, x, i == 0 ? y : y + 32, width, 29, 15);
                        cap.Show(binding);
                        guideKeys.Add((cap, null, directions[i]));
                    }
                    Caption("이동", 3 * (width + 3) + 6, y + 32);
                    y += 61;
                }
            }
            controlGuide.sizeDelta = new Vector2(256, y);
            PressGuideKeys();

            float KeyWidth(string key) => Mathf.Clamp(15 + key.Length * 9, 30, 82);
            void Row(string action, string label)
            {
                string key = PadActive ? action : GameplayBindings.PrimaryKey(action);
                if (string.IsNullOrWhiteSpace(key)) return;
                float width = KeyWidth(key);
                var cap = new Keycap(controlGuide, toastText, 0, y, width, 29, 15);
                cap.Show(key);
                guideKeys.Add((cap, PadActive ? action : "Gameplay/" + action, null));
                Caption(label, width + 9, y);
                y += 35;
            }
            void Caption(string label, float x, float top)
            {
                var action = Label("Control", controlGuide, toastText, x, top, 142, 29, 16, Color.white, TextAlignmentOptions.Left);
                action.text = Locale.Text(label);
                TrailArt.Outline(action);
            }
        }
    }
}
