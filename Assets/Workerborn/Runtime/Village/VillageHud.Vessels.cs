using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        internal InventoryEntry HeldVessel
        {
            get
            {
                if (game == null || game.State == null || Measuring) return null;
                int id = views.TryGetValue("kitchen", out var view) && view is CookingWindowView { IsOpen: true } kitchen ?
                    kitchen.SelectedEntry : draggedEntry;
                if (id <= 0) return null;
                var entry = game.State.Inventory.Find(id);
                return entry != null && !entry.IsListed && entry.Spec.CapacityMl > 0 ? entry : null;
            }
        }

        // Conceal sibling HUD layers without closing the player's windows,
        // clearing shortcuts or changing the active quest.
        private readonly System.Collections.Generic.Dictionary<CanvasGroup, (float Alpha, bool Raycasts)> kitchenHidden = new();

        internal void FocusKitchen(Component window)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child == window.transform || !child.gameObject.activeSelf ||
                    child == hoverTip || child == worldFade?.transform || child == toast?.transform) continue;
                if (!child.TryGetComponent<CanvasGroup>(out var layer))
                    layer = child.gameObject.AddComponent<CanvasGroup>();
                kitchenHidden.TryAdd(layer, (layer.alpha, layer.blocksRaycasts));
                if (layer.alpha != 0) layer.alpha = 0;
                if (layer.blocksRaycasts) layer.blocksRaycasts = false;
            }
        }

        internal void LeaveKitchen()
        {
            if (Measuring && fromKitchen) CancelMeasure();
            foreach (var pair in kitchenHidden)
                if (pair.Key != null)
                {
                    pair.Key.alpha = pair.Value.Alpha;
                    pair.Key.blocksRaycasts = pair.Value.Raycasts;
                }
            kitchenHidden.Clear();
        }

        private TransferView transferView;
        private Action<TransferMeasure, double> kitchenPreview;
        private TransferMeasure transfer;
        private double pressTime, hideReadingAt;
        private Action<int> applyTransfer;
        private Component pressOwner;
        private WorldContextView measureMenu;
        private StationWork? stationMeasure;
        private Transform measureTarget;
        private bool waitingForHold;
        private bool MeasureSourceAvailable => stationMeasure is StationWork work
            ? measureTarget != null && game.State.WorkAt(work.Order.Site)?.Id == work.Order.Id &&
                work.SameSource(game.State.Station(work.Order))
            : !ReferenceEquals(measureMenu, null)
            ? measureMenu != null && measureMenu.IsOpen && measureMenu.MenuValid
            : fromKitchen ? CookingOpen : IsHoldingItem;
        private bool fromKitchen, refreshAfterMeasure;
        private WorkerAnimation transferActor;
        private CampfireView measuredFire;
        private KitchenState measuredPot;
        private string measuredMaterial;
        internal bool MeasuringVessel => Measuring;
        private bool Measuring => applyTransfer != null;

        // Approaching may outlast the original click. Once in reach the same
        // gauge, vessel motion and release-to-commit path work on any vessel.
        private void BeginStationMeasure(StationWork work, Transform target)
        {
            bool metal = work.Order.Game == Craft.Smelt;
            bool soup = work.Order.Game == Craft.Heat;
            var material = metal ? "molten" : work.Liquid(game.State.Town);
            var tool = metal || soup ? ItemIds.Ladle : ItemIds.WaterJug;
            if (!BeginMeasure(null, work.Measure, tool, material, amount =>
                game.PerformWorld(CampaignAction.HelpCamp, work.Melting ? game.State.ScoopCommand(work) :
                    game.State.StationCommand(work), amount, interruptPlayer: false))) return;
            stationMeasure = work;
            measureTarget = target;
            waitingForHold = true;
            transferView.Show(CanvasRect.rect.size, work.Melting ? "쇳물 뜨기" : work.Step.Verb, material, game.Settings.FindItem(tool)?.Icon);
            if (metal) transferView.Counterpart(transfer.Pour ? "주형" : "도가니",
                transfer.Pour ? work.Batch.amount : work.LiquidMl, transfer.Capacity);
            transferView.Draw(transfer, 0, hold: StationHoldKey);
        }

        private string StationHoldKey => PadActive ? "A" : "클릭 / " + GameplayBindings.PrimaryKey("Sit");

        internal bool BeginMeasure(Component owner, TransferMeasure measure, string tool, string material,
            Action<int> commit, Vector3? ground = null, CampfireView station = null, InventoryEntry other = null,
            Action<TransferMeasure, double> preview = null, bool drink = false)
        {
            if (Measuring || game.AwaitingWorldCommand || game.IsWorldTransitioning || game.DialogueBlocksInput ||
                game.Worker.IsResting || measure.Limit <= 0 || commit == null)
                return false;
            bool kitchen = preview != null;
            var actor = game.Worker;
            if (ground.HasValue && (WorldActionsLocked && !kitchen || actor.Action != WorkerAction.Idle || actor.CurrentMount != null ||
                actor.IsEating || actor.CarriedLogs > 0 || actor.IsStandingUp))
            {
                ShowToast("멈춰 서서 손을 비워야 한다.");
                return false;
            }
            HideItemTooltip();
            transfer = measure;
            fromKitchen = kitchen;
            pressOwner = owner;
            measureMenu = owner != null ? owner.GetComponentInParent<WorldContextView>() : null;
            applyTransfer = commit;
            hideReadingAt = 0;
            pressTime = Time.unscaledTimeAsDouble;
            var definition = game.Settings.FindItem(tool);
            measuredFire = station;
            measuredPot = station != null ? game.State.KitchenAt(station.Point) : null;
            measuredMaterial = material;
            kitchenPreview = preview;
            if (preview == null)
            {
                var name = game.State.Rules.Kitchen?.Name(material) ?? material;
                transferView ??= new TransferView(this);
                transferView.Show(CanvasRect.rect.size, $"{ItemCatalog.Get(tool).Name}  ·  {name}", material, definition?.Icon);
                transferView.Counterpart(measuredPot != null ? ItemCatalog.Get(measuredPot.vessel).Name : other?.Spec.Name,
                    measuredPot?.Volume ?? other?.Condition.contents.ml ?? 0, measuredPot?.Capacity ?? other?.Spec.CapacityMl ?? 0);
                transferView.Draw(measure, 0);
            }
            else
            {
                transferView?.Hide();
                preview(measure, 0);
            }
            if (ground.HasValue)
            {
                game.Worker.FaceVesselTarget(ground.Value);
                transferActor = game.Worker.GetComponent<WorkerAnimation>();
                transferActor?.ReachWithVessel(definition, ground.Value, measure, material, station != null, drink);
            }
            return true;
        }

        // Preview continuously, then commit exactly once on release. UI holds
        // receive pointer-up even outside their button. Terrain uses the binding.
        private bool UpdateMeasure()
        {
            if (!Measuring)
            {
                if (hideReadingAt > 0 && Time.unscaledTimeAsDouble >= hideReadingAt) CancelMeasure();
                return false;
            }
            if (game == null || !isActiveAndEnabled || game.IsWorldTransitioning ||
                game.AwaitingWorldCommand || game.DialogueBlocksInput || game.State.NeedsRest ||
                game.State.AwaitingIncarnation || game.Worker.IsResting || CharacterCreationFlow.BlocksGameplay ||
                !MeasureSourceAvailable ||
                WorkerbornInput.Pressed("Gameplay/Cancel") || WorkerbornInput.Pressed("Camera/OrbitRight"))
            {
                CancelMeasure();
                return true;
            }
            if (stationMeasure is StationWork job)
            {
                if (Gamepad.current?.buttonEast.wasPressedThisFrame == true) { CancelMeasure(); return true; }
                bool held = WorkerbornInput.Held("Gameplay/Interact") || WorkerbornInput.Held("Gameplay/Sit") ||
                    WorkerbornInput.Held("UI/Click") || Gamepad.current?.buttonSouth.isPressed == true;
                if (job.Melting)
                {
                    job = game.State.Station(job.Order);
                    transfer = job.Measure;
                    transferView.Counterpart("도가니", job.LiquidMl, transfer.Capacity);
                    if (waitingForHold && !held) transferView.Draw(transfer, 0, hold: StationHoldKey);
                }
                if (waitingForHold)
                {
                    if (!held) return true;
                    waitingForHold = false;
                    pressTime = Time.unscaledTimeAsDouble;
                    Vector3 point = measureTarget.position + Vector3.up * (job.Step.Tool == StationTool.Site ? .6f : .22f);
                    game.Worker.FaceVesselTarget(point);
                    transferActor = game.Worker.GetComponent<WorkerAnimation>();
                    string tool = job.Order.Game == Craft.Meter ? ItemIds.WaterJug : ItemIds.Ladle;
                    transferActor?.ReachWithVessel(game.Settings.FindItem(tool), point, transfer, measuredMaterial, true);
                }
                int moved = transfer.Amount(Time.unscaledTimeAsDouble - pressTime);
                if (!held || moved == transfer.Limit) { ReleaseMeasure(null); return true; }
                game.PreviewStation(job, moved);
            }
            else if (ReferenceEquals(pressOwner, null) && !WorkerbornInput.Held("Gameplay/Interact"))
            {
                if (WorkerbornInput.Released("Gameplay/Interact")) ReleaseMeasure(null);
                else CancelMeasure();
                return true;
            }
            if (!ReferenceEquals(pressOwner, null) && (pressOwner == null || !pressOwner.gameObject.activeInHierarchy))
            {
                CancelMeasure();
                return true;
            }
            if (measuredPot != null)
            {
                var live = measuredFire == null ? null : game.State.KitchenAt(measuredFire.Point);
                if (live == null || live.revision != measuredPot.revision)
                {
                    CancelMeasure();
                    return true;
                }
                measuredPot = live;
                if (!transfer.Pour && measuredMaterial == VesselContents.Water && live.Count(VesselContents.Snow) > 0)
                    transfer = new TransferMeasure(transfer.Capacity, transfer.Initial, live.Count(VesselContents.Water), false);
                int change = transfer.Amount(Time.unscaledTimeAsDouble - pressTime) * (transfer.Pour ? 1 : -1);
                measuredFire.PreviewVolume(live, measuredMaterial, change);
                transferActor?.AimVessel(transfer.Pour ? measuredFire.Rim : measuredFire.Surface);
            }
            double elapsed = Time.unscaledTimeAsDouble - pressTime;
            if (kitchenPreview != null) kitchenPreview(transfer, elapsed);
            else transferView.Draw(transfer, elapsed);
            return true;
        }

        internal bool IsMeasureTap(Component owner) => Measuring && ReferenceEquals(pressOwner, owner) &&
            Time.unscaledTimeAsDouble - pressTime < TransferMeasure.Preparation;

        internal void ReleaseMeasure(Component owner)
        {
            if (!Measuring || !ReferenceEquals(owner, pressOwner)) return;
            var submit = applyTransfer;
            double elapsed = Time.unscaledTimeAsDouble - pressTime;
            int amount = transfer.Amount(elapsed);
            if (stationMeasure.HasValue && waitingForHold || amount == 0 || game == null || game.IsWorldTransitioning || game.AwaitingWorldCommand ||
                game.DialogueBlocksInput || game.Worker.IsResting || !MeasureSourceAvailable)
            {
                CancelMeasure(keepMenu: amount == 0);
                return;
            }
            if (kitchenPreview == null) transferView.Draw(transfer, elapsed, stopped: true);
            CancelMeasure(keepReading: kitchenPreview == null);
            submit(amount);
        }

        private void CancelMeasure(bool keepReading = false, bool keepMenu = false)
        {
            applyTransfer = null;
            if (stationMeasure.HasValue)
            {
                stationMeasure = null;
                measureTarget = null;
                handworkClosedFrame = Time.frameCount;
                if (game != null) game.PreviewWork(null);
            }
            kitchenPreview = null;
            if (!keepMenu && measureMenu != null && measureMenu.IsOpen) CloseWorldContext();
            measureMenu = null;
            if (pressOwner is HoldButton button && button != null) button.ResetPointer();
            pressOwner = null;
            hideReadingAt = keepReading ? Time.unscaledTimeAsDouble + .65 : 0;
            if (!keepReading) transferView?.Hide();
            if (transferActor != null) transferActor.StopVesselReach();
            transferActor = null;
            measuredFire = null;
            measuredPot = null;
        }

        internal bool TryMeasureInto(InventoryItemDrag other)
        {
            if (releaseHeldOnMouseUp || draggedEntry <= 0 || HasQuantityPrompt || WorldActionsLocked) return false;
            var target = game.State.Inventory.Find(other.EntryId);
            var held = game.State.Inventory.Find(draggedEntry);
            if (target == null || held == null || target.IsListed || held.Spec.CapacityMl <= 0 ||
                target.Spec.CapacityMl <= 0 || held.Condition.contents.Empty && target.Condition.contents.Empty)
                return false;
            StartVesselTransfer(held, target, other, null);
            return true;
        }

        private bool TryMeasurePot(CampfireView fire)
        {
            var entry = game.State.Inventory.Find(draggedEntry);
            var pot = game.State.KitchenAt(fire.Point);
            if (entry == null || entry.Spec.CapacityMl <= 0 || pot?.Mounted != true) return false;
            var rules = game.State.Rules.Kitchen;
            var held = entry.Condition.contents;
            bool pour = !held.Empty;
            var actor = game.Worker.StandingPosition;
            if (!fire.Point.Within(new FirePoint(actor.x, actor.z), 2.5f))
            {
                ShowToast("솥에 가까이 다가가야 한다.");
                return true;
            }
            var obstacle = pot.PlanTransfer(rules, entry, pour, out var measure, out var material);
            if (obstacle != null)
            {
                ShowToast(obstacle);
                return true;
            }
            var command = new KitchenCommand
            {
                point = fire.Point, revision = pot.revision, measured = true, expected = held, entry = entry.Id,
                action = pour ? CookingAction.Pour : pot.Ready ? CookingAction.Portion : CookingAction.Draw
            };
            BeginMeasure(null, measure, entry.ItemId, material,
                amount => { command.amount = amount; game.Cook(command); }, pour ? fire.Rim : fire.Surface, station: fire);
            return true;
        }

        private bool TryMeasureGround(Vector3 ground)
        {
            if (draggedEntry <= 0) return false;
            var entry = game.State.Inventory.Find(draggedEntry);
            if (entry == null || entry.Spec.CapacityMl == 0) return false;
            if (game.CurrentInterior != null || WorldActionsLocked ||
                !game.State.CanTransferAt(new FirePoint(ground.x, ground.z), !entry.Condition.contents.Empty))
            {
                ShowToast("이곳에서는 퍼내거나 부을 수 없다. 물건을 놓으려면 가방에서 끌어 놓자.");
                return true;
            }
            StartVesselTransfer(entry, null, null, ground);
            return true;
        }

        private void StartVesselTransfer(InventoryEntry hand, InventoryEntry other, Component owner, Vector3? ground)
        {
            var cmd = new VesselCommand
            {
                hand = hand.Id, target = other?.Id ?? 0, held = hand.Condition.contents,
                other = other?.Condition.contents ?? default,
                ground = ground.HasValue ? new FirePoint(ground.Value.x, ground.Value.z) : default
            };
            FirePoint Actor() => new(game.Worker.StandingPosition.x, game.Worker.StandingPosition.z);
            if (!game.State.PlanTransfer(cmd, Actor(), out var measure, out string material, out string error))
            {
                ShowToast(error);
                return;
            }
            BeginMeasure(owner, measure, hand.ItemId, material, amount =>
            {
                cmd.amount = amount;
                if (game.IsOnline) VillageSession.Instance.Submit(CampaignAction.TransferContents, vessel: cmd);
                else game.Perform(() => game.State.TryTransfer(cmd, Actor()));
            }, ground, other: other);
        }
    }
}
