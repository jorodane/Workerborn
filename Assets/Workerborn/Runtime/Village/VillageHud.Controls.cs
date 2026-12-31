using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private RectTransform controlGuide;
        private int guideRevision = -1, guideFlags = -1;
        private bool guideEnglish;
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
            if (guideFlags == flags && guideRevision == GameplayBindings.Revision && guideEnglish == Locale.English) return;
            guideFlags = flags;
            guideRevision = GameplayBindings.Revision;
            guideEnglish = Locale.English;
            InventoryWindowView.Clear(controlGuide);
            float y = 0;
            if (PadActive)
            {
                Row("View", "소지품");
                Row("Menu", "시스템");
            }
            else
            {
                if (worker.AcceptsInteractionCommands && !seated) Row(GameplayBindings.PrimaryKey("Target"), "대상 고정");
                if (!worker.FeetSinking && !seated && !mounted) Row(GameplayBindings.PrimaryKey("Walk"), "걷기");
                if (canSit || mounted) Row(GameplayBindings.PrimaryKey("Sit"), mounted ? "내리기" : canMount ? "타기" : seated ? "일어서기" : "앉기");
                if (!seated) Row(GameplayBindings.MovementKeys(), "이동");
            }
            controlGuide.sizeDelta = new Vector2(256, y);
            void Row(string keys, string label)
            {
                if (string.IsNullOrWhiteSpace(keys)) return;
                float x = 0;
                foreach (string raw in keys.Split('/'))
                {
                    string key = raw.Trim();
                    float width = Mathf.Max(26, key.Length * 9 + 14);
                    var plate = Panel("Key", controlGuide, x, y, width, 25, TrailArt.Ink, false);
                    plate.sprite = library.replyPlate;
                    plate.type = Image.Type.Sliced;
                    Label("Binding", plate.transform, toastText, 0, 0, width, 25, 14, Color.white, TextAlignmentOptions.Center).text = key;
                    x += width + 3;
                }
                var action = Label("Control", controlGuide, toastText, x + 5, y, 142, 25, 16, Color.white, TextAlignmentOptions.Left);
                action.text = Locale.Text(label);
                TrailArt.Outline(action);
                y += 30;
            }
        }
    }
}
