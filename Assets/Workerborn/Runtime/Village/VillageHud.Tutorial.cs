using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private TutorialFocus tutorial;
        private enum Lesson { Look, Move, Skills, Character, Life, Drag, Drop, Replace, Bank, Use, Place }
        private Lesson? shownLesson;
        private int shownSlot;
        private Vector3? firstStep;
        private bool moved;

        private void UpdateTutorial()
        {
            if (!game.IsWorldTransitioning && !game.AwaitingWorldCommand && !game.IsAppearanceEditing &&
                !IsDialogueOpen && !WorldActionsLocked && !IsHoldingItem && !IsChatTyping && !IsTextInputFocused &&
                !game.State.AwaitingIncarnation && TryShowLesson()) return;
            if (tutorial != null) tutorial.gameObject.SetActive(false);
            shownLesson = null;
        }

        // Derive the next cue from actual controls and bindings. Closing a
        // window, cancelling a drag or using the skill directly needs no reset.
        private bool TryShowLesson()
        {
            var state = game.State;
            var journal = views.TryGetValue("journal", out var view) && view.IsOpen ? view as JournalWindowView : null;
            if (windowFocus.Count > 0 && (journal == null || windowFocus[windowFocus.Count - 1] != journal) ||
                journal != null && journal.Selected == JournalWindowView.Tab.System) return false;
            if (state.Opening == WalkOpening.LookAround)
                return journal == null && !game.WorldToolInput && Teach(Lesson.Look);
            if (state.Opening == WalkOpening.Rejoin)
            {
                var point = game.Worker.StandingPosition;
                firstStep ??= point;
                if ((point - firstStep.Value).sqrMagnitude > .25f) moved = true;
                return !moved && journal == null && !game.WorldToolInput && Teach(Lesson.Move);
            }

            if (!state.NeedsCampFire || state.CampFireLit || !state.HasCampFuel || state.CanReclaimFire || !state.IsSkillLearned(SkillId.Ignition)) return false;
            if (game.IgnitionInput && choicesView != null && choicesView.activeInHierarchy)
            {
                var confirm = choicesView.GetComponent<SkillChoiceView>().Confirmation;
                return confirm.name == state.CampFire.id && confirm.GetComponent<UnityEngine.UI.Button>().interactable &&
                    Teach(Lesson.Place, confirm);
            }
            if (game.WorldToolInput || !ShortcutsAvailable || game.SkillObstacle(SkillId.Ignition) != null) return false;

            const int count = VillageState.ItemShortcutCount;
            bool dragging = skillShortcutGhost != null;
            if (dragging && draggedSkill != SkillId.Ignition) return false;
            int empty = -1;
            for (int i = 0; i < count * 2; i++)
            {
                int binding = (i + shownShortcutOffset) % (count * 2);
                var skill = state.SkillShortcutAt(binding);
                if (!dragging && skill == SkillId.Ignition)
                {
                    if (i >= count) return Teach(Lesson.Bank, (RectTransform)shiftButton.transform);
                    return Teach(Lesson.Use, itemShortcuts.Slot(i), i);
                }
                if (empty < 0 && !skill.HasValue && state.ItemShortcutAt(binding) == null) empty = i;
            }
            if (dragging)
            {
                if (empty < 0) return Teach(Lesson.Replace, itemShortcuts.Rect);
                var bar = empty < count ? itemShortcuts : shiftShortcuts;
                return Teach(Lesson.Drop, bar.Slot(empty % count));
            }
            if (journal == null)
                return skillsButton != null && Teach(Lesson.Skills, (RectTransform)skillsButton.transform);
            var target = journal.SkillGuideTarget(SkillId.Ignition, out bool icon);
            return Teach(icon ? Lesson.Drag : journal.Selected == JournalWindowView.Tab.Character
                ? Lesson.Life : Lesson.Character, target);
        }

        private bool Teach(Lesson lesson, RectTransform target = null, int slot = -1)
        {
            if (target != null && !target.gameObject.activeInHierarchy) return false;
            if (tutorial == null) tutorial = TutorialFocus.Create(this);
            if (shownLesson != lesson || shownSlot != slot)
            {
                shownLesson = lesson;
                shownSlot = slot;
                tutorial.Caption.text = lesson switch
                {
                    Lesson.Look => "마우스 오른쪽 버튼이나 휠을 누른 채 드래그해 둘러보기",
                    Lesson.Move => $"바닥 좌클릭 또는 {GameplayBindings.Guide("Move")}로 이동",
                    Lesson.Skills => $"스킬 창 열기  ·  {GameplayBindings.Guide("Skills")}",
                    Lesson.Character => "스탯 · 스킬 탭 열기",
                    Lesson.Life => "생활 탭에서 점화 찾기",
                    Lesson.Drag => "점화 아이콘을 화면 위 퀵슬롯으로 드래그하기",
                    Lesson.Drop => "원하는 빈 칸에 놓아 점화 등록하기",
                    Lesson.Replace => "교체할 퀵슬롯에 점화 놓기",
                    Lesson.Bank => $"점화가 있는 퀵슬롯 줄로 전환하기  ·  {GameplayBindings.Guide("ShortcutBank")}",
                    Lesson.Use => $"점화 사용하기  ·  칸을 클릭하거나 {GameplayBindings.Guide(ShortcutActions[slot].Substring("Gameplay/".Length))} 키 누르기",
                    _ => "배치하기를 누르고 표시된 원 안을 클릭하기"
                };
            }
            tutorial.PointAt(this, target, lesson == Lesson.Drop ? shiftShortcuts.Rect : null);
            return true;
        }
    }
}
