using System;
using UnityEngine;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private WorkshopPanel handworkPanel;
        private Handwork trial;
        private Transform workShot, targetStation;
        private Vector3 initialPosition;
        private Quaternion initialFacing;
        private float approachTime;
        private IDisposable workClock;

        internal void OpenHandwork(WorkOrder order, Transform target, bool serve = false)
        {
            if (WorldActionsLocked || IsHoldingItem || IsDialogueOpen || Measuring || game.CameraRig == null) return;
            var state = game.State;
            targetStation = target;
            if (order.Game == Craft.Trade && !serve)
            {
                if (!state.CommerceOpen || !state.TownActive) return;
                int k = MarketState.Index(order.Site);
                var attendant = game.AtCounter(k);
                if (attendant == null) { ShowToast("주변에 점원이 없다."); return; }
                game.Worker.StopWorkForConversation();
                CloseWorldContext();
                dialogueInteraction = game.StartConversation(game.Worker, attendant, replace: true);
                if (dialogueInteraction == null) return;
                dialogueInteraction.MeetKeeper(k);
                DialogueStartedInReach = true;
                StartShot(order, target);
                (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(dialogueInteraction, null);
                return;
            }
            trial = new Handwork(order, state.Town);
            var blocker = Panel("Village workshop", CanvasRect, 0, 0, 0, 0, new Color(0, .04f, .08f, trial.AtBench ? .94f : .14f));
            blocker.rectTransform.anchorMin = Vector2.zero;
            blocker.rectTransform.anchorMax = Vector2.one;
            blocker.rectTransform.offsetMin = blocker.rectTransform.offsetMax = Vector2.zero;
            handworkPanel = blocker.gameObject.AddComponent<WorkshopPanel>();
            handworkPanel.Bind(this, trial, state, game.Settings);
            FocusKitchen(handworkPanel);
            if (!game.IsOnline && order.Game is not (Craft.Trade or Craft.Notebook)) workClock = game.ClockPauses.Pause();
            StartShot(order, target);
            if (serve && order.Game == Craft.Trade)
            {
                int shop = MarketState.Index(order.Site);
                var post = state.Town.market.Post(shop);
                if (!post.Staffed && post.keeper != game.LegendPlayerId && state.Town.Working)
                    ServeMarket(state.ServiceCommand("cover", shop), 0);
            }
        }

        private void StartShot(WorkOrder order, Transform target)
        {
            approachTime = 0;
            var camera = game.CameraRig;
            initialPosition = camera.transform.position;
            initialFacing = camera.transform.rotation;
            workShot = new GameObject("작업 시점").transform;
            workShot.SetPositionAndRotation(initialPosition, initialFacing);
            if (order.Game == Craft.Trade)
            {
                game.Worker.FaceVesselTarget(target.position);
                camera.CounterFocus = target;
            }
            camera.StoryShot = workShot;
        }

        private void UpdateCounterShot()
        {
            if (targetStation == null || workShot == null || game == null || game.IsWorldTransitioning ||
                !game.State.TownActive || game.State.Town.market == null ||
                dialogueTarget == null || game.AtCounter(dialogueInteraction.Counter) != dialogueTarget ||
                (game.Worker.StandingPosition - targetStation.position).sqrMagnitude > 16f)
            {
                CloseDialogue();
                return;
            }
            approachTime += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0, 1, approachTime / .42f);
            CounterFrame(out var point, out var end);
            workShot.SetPositionAndRotation(Vector3.Lerp(initialPosition, end, t),
                Quaternion.Slerp(initialFacing, Quaternion.LookRotation(point - end), t));
        }

        private void CounterFrame(out Vector3 point, out Vector3 end)
        {
            var eye = game.CameraRig.AppearanceHeadFocus;
            var direction = Vector3.ProjectOnPlane(targetStation.position - eye, Vector3.up);
            if (direction.sqrMagnitude < .01f) direction = game.Worker.transform.forward;
            float down = Mathf.Atan2(eye.y - targetStation.position.y - .87f, Mathf.Max(1.25f, direction.magnitude));
            end = eye;
            point = eye + direction.normalized + Vector3.down * Mathf.Tan(Mathf.Clamp(down, .18f, .34f));
        }

        private void UpdateHandwork()
        {
            if (game == null || game.IsWorldTransitioning || targetStation == null || game.State.WorkAt(trial.Order.Site) is not WorkOrder live ||
                (trial.Order.Id != live.Id && (trial.Order.Game != Craft.Trade || live.Game != Craft.Trade)) ||
                handworkPanel.Dismiss || WorkerbornInput.Pressed("Gameplay/Cancel"))
            {
                CloseHandwork();
                return;
            }
            if (live.Game == Craft.Trade && !game.AwaitingWorldCommand)
            {
                var p = game.State.Town.market.Post(MarketState.Index(live.Site));
                if (p.staff != game.LegendPlayerId && p.keeper != game.LegendPlayerId) { CloseHandwork(); return; }
            }
            approachTime += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0, 1, approachTime / .42f);
            var point = targetStation.position + Vector3.up * .58f;
            var offset = game.Worker.StandingPosition - targetStation.position;
            offset.y = 0;
            if (trial.Order.Site is WorkSite.Tailor or WorkSite.Store or WorkSite.Loom or WorkSite.Line)
                offset = Vector3.back;
            if (offset.sqrMagnitude < .04f) offset = Vector3.back;
            var end = point + Quaternion.AngleAxis(47, Vector3.up) * offset.normalized * 1.5f + Vector3.up * 2.08f;
            if (live.Game == Craft.Trade) CounterFrame(out point, out end);
            workShot.SetPositionAndRotation(Vector3.Lerp(initialPosition, end, t),
                Quaternion.Slerp(initialFacing, Quaternion.LookRotation(point - end), t));
            if (approachTime >= .42f) trial.Advance(Time.unscaledDeltaTime);
            game.PreviewWork(trial);
            handworkPanel.Draw(game.State, Mathf.SmoothStep(0, 1, (approachTime - .3f) / .21f));
            if (!trial.Complete) return;
            var command = game.State.WorkCommand(live);
            int value = trial.Value;
            CloseHandwork();
            game.PerformWorld(CampaignAction.HelpCamp, command, value);
        }

        internal void ServeMarket(string command, int value)
        {
            if (trial?.Order.Game is not (Craft.Trade or Craft.Notebook) || game.AwaitingWorldCommand) return;
            game.PerformWorld(CampaignAction.HelpCamp, command, value, interruptPlayer: false);
        }

        internal void CloseHandwork()
        {
            workClock?.Dispose();
            workClock = null;
            if (game != null && game.CameraRig != null)
            {
                if (game.CameraRig.StoryShot == workShot) game.CameraRig.StoryShot = null;
                if (game.CameraRig.CounterFocus == targetStation) game.CameraRig.CounterFocus = null;
            }
            if (workShot != null) Destroy(workShot.gameObject);
            workShot = null;
            if (handworkPanel == null) { targetStation = null; return; }
            handworkPanel.gameObject.SetActive(false);
            Destroy(handworkPanel.gameObject);
            handworkPanel = null;
            if (game != null) game.PreviewWork(null);
            trial = null;
            targetStation = null;
            LeaveKitchen();
        }
    }
}
