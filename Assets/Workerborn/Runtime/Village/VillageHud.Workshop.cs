using System;
using UnityEngine;
using UnityEngine.InputSystem;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private WorkshopPanel handworkPanel;
        private Handwork trial;
        private int handworkClosedFrame = -1;
        private Transform workShot, targetStation;
        private Vector3 initialPosition;
        private Quaternion initialFacing;
        private float approachTime;
        private IDisposable workClock;
        private WorkerAnimation workshopActor;
        private StationWork? handStation;

        internal void OpenHandwork(WorkOrder order, Transform target, StationAction? crucible = null)
        {
            if (WorldActionsLocked || IsHoldingItem || IsDialogueOpen || Measuring || game.CameraRig == null) return;
            var state = game.State;
            if (order.Game == Craft.Service) return;
            handStation = null;
            if (order.Steps.Length > 0)
            {
                if (state.WorkBlock(order) is string reason) { ShowToast(reason); return; }
                var work = state.Station(order);
                if (work.Step.Transfer || work.CanSkim && crucible == StationAction.Draw)
                {
                    BeginStationMeasure(work, target);
                    return;
                }
                if (work.Step.Action != StationAction.Hand)
                {
                    if (work.Step.Timed && !work.CanFan) ShowToast(work.Verb + "  ·  자리를 비워도 괜찮다.");
                    else game.PerformWorld(CampaignAction.HelpCamp, state.StationCommand(work, split: crucible == StationAction.Add), 1, interruptPlayer: false);
                    return;
                }
                handStation = work;
            }
            targetStation = target;
            trial = new Handwork(order, state.Town, handStation);
            workshopActor = game.Worker.GetComponent<WorkerAnimation>();
            var blocker = Panel("Village workshop", CanvasRect, 0, 0, 0, 0, new Color(0, .04f, .08f, trial.AtBench ? .94f : .14f));
            blocker.rectTransform.anchorMin = Vector2.zero;
            blocker.rectTransform.anchorMax = Vector2.one;
            blocker.rectTransform.offsetMin = blocker.rectTransform.offsetMax = Vector2.zero;
            handworkPanel = blocker.gameObject.AddComponent<WorkshopPanel>();
            handworkPanel.Bind(this, trial, state, game.Settings);
            FocusKitchen(handworkPanel);
            if (!game.IsOnline && order.Game == Craft.Decide) workClock = game.ClockPauses.Pause();
            StartShot();
        }

        private void StartShot()
        {
            approachTime = 0;
            var camera = game.CameraRig;
            initialPosition = camera.transform.position;
            initialFacing = camera.transform.rotation;
            workShot = new GameObject("작업 시점").transform;
            workShot.SetPositionAndRotation(initialPosition, initialFacing);
            camera.StoryShot = workShot;
        }

        private void UpdateHandwork()
        {
            if (game == null || game.IsWorldTransitioning || targetStation == null || game.State.WorkAt(trial.Order.Site) is not WorkOrder live ||
                trial.Order.Id != live.Id ||
                handStation.HasValue && game.State.Station(live).Batch.index != handStation.Value.Batch.index ||
                handworkPanel.Dismiss || WorkerbornInput.Pressed("Gameplay/Cancel") ||
                !handworkPanel.Suspended && Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            {
                CloseHandwork();
                return;
            }
            if (TitleSettingsView.ReducedMotion) approachTime = .51f;
            else approachTime += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0, 1, approachTime / .42f);
            var point = targetStation.position + Vector3.up * .58f;
            var offset = game.Worker.StandingPosition - targetStation.position;
            offset.y = 0;
            if (trial.Order.Site is WorkSite.Tailor or WorkSite.Store or WorkSite.Loom or WorkSite.Line)
                offset = Vector3.back;
            if (offset.sqrMagnitude < .04f) offset = Vector3.back;
            var end = point + Quaternion.AngleAxis(47, Vector3.up) * offset.normalized * 1.5f + Vector3.up * 2.08f;
            workShot.SetPositionAndRotation(Vector3.Lerp(initialPosition, end, t),
                Quaternion.Slerp(initialFacing, Quaternion.LookRotation(point - end), t));
            string blocked = game.State.WorkBlock(live);
            // Keep the clock aligned with the moment controls become usable.
            if (approachTime >= .51f && !handworkPanel.Suspended && blocked == null)
                trial.Advance(Time.unscaledDeltaTime);
            if (workshopActor != null && approachTime >= .51f && game.Settings.Actions is { } actions)
            {
                var (clip, phase) = actions.AtStation(trial, game.Settings.Timber);
                workshopActor.SetWorkshopClip(clip, phase);
            }
            game.PreviewWork(trial);
            handworkPanel.Draw(game.State, Mathf.SmoothStep(0, 1, (approachTime - .3f) / .21f), blocked);
            if (!trial.Complete || blocked != null) return;
            var command = handStation.HasValue ? game.State.StationCommand(handStation.Value) : game.State.WorkCommand(live);
            int value = trial.Value;
            CloseHandwork();
            game.PerformWorld(CampaignAction.HelpCamp, command, value);
        }

        internal void ServeMarket(string command, int value)
        {
            if (trial?.Order.Game != Craft.Notebook || game.AwaitingWorldCommand) return;
            game.PerformWorld(CampaignAction.HelpCamp, command, value, interruptPlayer: false);
        }

        internal void CloseHandwork()
        {
            if (workshopActor != null) workshopActor.SetWorkshopClip(null);
            workshopActor = null;
            workClock?.Dispose();
            workClock = null;
            if (game != null && game.CameraRig != null)
            {
                if (game.CameraRig.StoryShot == workShot) game.CameraRig.StoryShot = null;
            }
            if (workShot != null) Destroy(workShot.gameObject);
            workShot = null;
            if (handworkPanel == null) { targetStation = null; return; }
            // Space can complete a task before the worker reads its sit binding this frame.
            handworkClosedFrame = Time.frameCount;
            handworkPanel.gameObject.SetActive(false);
            Destroy(handworkPanel.gameObject);
            handworkPanel = null;
            if (game != null) game.PreviewWork(null);
            trial = null;
            handStation = null;
            targetStation = null;
            LeaveKitchen();
        }
    }
}
