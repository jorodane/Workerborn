using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private enum IgnitionStep { None, Choose, Aim, Approach, Starting, Seating, Fan, Finishing }

        private readonly Dictionary<string, VillageFacility> fireFacilities = new(StringComparer.Ordinal);
        private readonly List<CampfireView> activeFires = new();
        private readonly List<float> fanTimes = new();
        private IgnitionStep ignition;
        private IgnitionRecipe selectedEmber;
        private HeatSource fireTarget;
        private Vector3 fireSeat;
        private IgnitionTrial fanning;
        private CampfireView previewFire;
        private double ignitionStart;
        private int ignitionInputFrame = -1;
        private WorkerAnimation fanAnimation;
        internal bool LightingCampFire => State.NeedsCampFire && State.CampFire.id == fireTarget.recipe &&
            ignition is IgnitionStep.Starting or IgnitionStep.Seating or IgnitionStep.Fan or IgnitionStep.Finishing;
        internal bool IgnitionInput => ignition != IgnitionStep.None || ignitionInputFrame == Time.frameCount;

        internal bool Cook(KitchenCommand command)
        {
            if (AwaitingWorldCommand || IsWorldTransitioning || !worker.CanPerformWorldActions) return false;
            if (IsOnline) return VillageSession.Instance.Submit(CampaignAction.Cook, kitchen: command);
            Vector3 actor = worker.StandingPosition;
            return Perform(() => State.TryCook(command, new FirePoint(actor.x, actor.z)));
        }

        internal void RestAtHearth()
        {
            if (!State.CanRestAtHearth || worker.IsResting || AwaitingWorldCommand) return;
            if (!worker.BeginGroundSleep(State.ExtendedCamp ? Quaternion.Euler(0,State.Camp.Angle(1),0) : worker.transform.rotation))
            {
                hud.ShowToast("불 옆에 누울 공간을 확보해야 한다.");
                return;
            }
            StartCoroutine(RestUntilMorning());
        }

        private System.Collections.IEnumerator RestUntilMorning()
        {
            yield return new WaitForSeconds(5f);
            if (!worker.IsGroundSleeping) yield break;
            worker.WakeFromSleep();
            while (worker.IsResting) yield return null;
            if (State.CanRestAtHearth && PerformWorld(CampaignAction.WakeAtHearth) && !IsOnline)
                ResetDailyResources();
        }

        private void OpenIgnition()
        {
            if (WorldToolInput || IsWorldTransitioning || AwaitingWorldCommand || State.RankOf(SkillId.Ignition) < 1 ||
                !worker.AcceptsInteractionCommands || !worker.CanPerformWorldActions || worker.CarriedLogs > 0 ||
                hud.WorldActionsLocked || hud.IsHoldingItem || hud.IsChatTyping)
                return;
            if (CurrentInterior != null || InRebirthZone)
            {
                hud.ShowToast("밖에서 불을 피울 자리를 찾아보자.");
                return;
            }
            worker.Cancel();
            hud.CloseWindow("skills");
            hud.CloseWindow("inventory");
            hud.CloseWorldContext();
            ignition = IgnitionStep.Choose;
            var choices = State.Rules.IgnitionRecipes.Where(r => r != null && r.Valid && r.rank <= State.RankOf(SkillId.Ignition))
                .OrderBy(r => r.rank).Select(r => new SkillChoice(r.id, r.title, Settings.FindSkill(SkillId.Ignition)?.ChoiceIcon(r.id),
                    new[] { new MaterialRequirement { itemId = r.material, quantity = r.quantity } }, "배치하기",
                    () => AimFire(r))).ToArray();
            hud.BeginChoice(SkillId.Ignition, choices, CancelIgnition);
        }

        private void AimFire(IgnitionRecipe recipe)
        {
            selectedEmber = recipe;
            ignition = IgnitionStep.Aim;
            hud.CommitChoice();
            hud.AimEmber(recipe);
            string rotation = GameplayBindings.RotationGuide;
            HeatSource candidate = default;
            BeginPlacement(Settings.CampfirePrefab, recipe.scale, (point, fixture, yaw) =>
            {
                string reason = SelectFireTarget(point, fixture, out candidate);
                candidate.yaw = fixture == null ? yaw : fixture.transform.eulerAngles.y;
                return new PlacementPose(FirePosition(candidate), candidate.yaw, reason, fixture != null);
            }, pose => ApproachFire(candidate), () =>
            {
                ignition = IgnitionStep.Choose;
                hud.CloseIgnition();
                hud.LeavePlacement();
            }, pose =>
            {
                aimedPose = pose;
                hud.FireHint(pose == null ? "평평한 땅이나 시설을 고르자.  ·  Esc 취소" :
                    pose.Value.Obstacle ?? (pose.Value.Socket ? "클릭해서 시설에 불붙이기  ·  Esc 취소" :
                    $"클릭 배치  ·  {rotation} 회전 {pose.Value.Yaw:0}°  ·  Esc 취소"));
            });
        }

        private PlacementPose? aimedPose;

        private Vector3 FirePosition(HeatSource source)
        {
            if (!string.IsNullOrEmpty(source.facility) && fireFacilities.TryGetValue(source.facility, out var fixture) && fixture != null)
                return fixture.FlameAnchor.position;
            return SurfacePosition(source.point.x, source.point.z);
        }

        internal CampfireView FireView(FirePoint point)
        {
            int index = State.KitchenIndex(point);
            return index >= 0 && index < activeFires.Count ? activeFires[index] : null;
        }

        private void UpdateIgnition()
        {
            // The same presentation handles local placement, reload and remote world updates.
            while (activeFires.Count > State.Fires.Count)
            {
                int last = activeFires.Count - 1;
                Destroy(activeFires[last].gameObject);
                activeFires.RemoveAt(last);
            }
            for (int i = 0; i < State.Fires.Count; ++i)
            {
                var fire = State.Fires[i];
                float flame = !State.IsLit(fire) ? 0 : fire.kitchen?.heat switch
                {
                    -2 => .26f, -1 => .65f, 1 => 1.2f, _ => 1f
                };
                if (i < activeFires.Count && activeFires[i].Represents(fire))
                {
                    activeFires[i].RefreshContents(fire.kitchen, flame > 0);
                    activeFires[i].Burn(flame);
                    continue;
                }
                var view = CampfireView.Place(this, fire, FirePosition(fire));
                view.Burn(flame);
                if (i == activeFires.Count)
                    activeFires.Add(view);
                else
                {
                    Destroy(activeFires[i].gameObject);
                    activeFires[i] = view;
                }
            }

            Vector3? aim = null;
            bool valid = false;
            bool stoodUp = ignition is (IgnitionStep.Seating or IgnitionStep.Fan) && worker.Action != WorkerAction.Sitting;
            if (ignition != IgnitionStep.None && ignition is not (IgnitionStep.Starting or IgnitionStep.Finishing) &&
                (stoodUp || IsWorldTransitioning || State.NeedsRest || worker.IsResting || hud.IsDialogueOpen ||
                 cameraRig.RightClickThisFrame))
                CancelIgnition();

            switch (ignition)
            {
                case IgnitionStep.Aim:
                    aim = aimedPose?.Position;
                    valid = aimedPose.HasValue && aimedPose.Value.Obstacle == null;
                    break;
                case IgnitionStep.Approach:
                    aim = FirePosition(fireTarget);
                    valid = true;
                    if (worker.IsStandingUp)
                        break;
                    if (worker.InReach(fireSeat, .21f))
                        StartFire();
                    else if (worker.Action != WorkerAction.Moving)
                    {
                        hud.ShowToast("불 앞에 앉을 수 없다.");
                        CancelIgnition();
                    }
                    break;
                case IgnitionStep.Seating:
                    if (fanAnimation == null || !fanAnimation.IsSittingDown)
                    {
                        ignition = IgnitionStep.Fan;
                        fanAnimation?.SetFanningReady(true);
                        ignitionStart = Time.unscaledTimeAsDouble;
                        hud.BeginFanning(selectedEmber);
                        hud.DisplayFanning(fanning);
                    }
                    break;
                case IgnitionStep.Fan:
                    UpdateFanning();
                    break;
            }
            hud.UpdateFireGuide(ignition is IgnitionStep.Starting or IgnitionStep.Seating or IgnitionStep.Fan or IgnitionStep.Finishing, aim, valid);
        }

        private string SelectFireTarget(Vector3 position, VillageFacility fixture, out HeatSource source)
        {
            source = new HeatSource { recipe = selectedEmber.id, point = new FirePoint(position.x, position.z) };
            if (fixture != null)
            {
                if (string.IsNullOrEmpty(fixture.IgnitionId))
                    return "이 시설에는 불을 붙일 수 없다.";
                source.facility = fixture.IgnitionId;
                var anchor = fixture.FlameAnchor.position;
                source.point = new FirePoint(anchor.x, anchor.z);
            }
            else
            {
                position = FirePosition(source);
                if (RestSpaceInUse(worker, position, .48f) || !TrackingGroundBounds.Contains(new Vector2(position.x, position.z)))
                    return "비어 있는 땅을 고르자.";
            }
            return State.IgnitionObstacle(source);
        }

        private bool ApproachFire(HeatSource source)
        {
            var center = FirePosition(source);
            if (string.IsNullOrEmpty(source.facility) && !worker.TryRestFooting(center, .5f, out _))
            {
                hud.ShowToast("이곳은 모닥불을 놓기 어렵다.");
                return false;
            }
            Vector3 toward = worker.StandingPosition - center;
            toward.y = 0;
            if (toward.sqrMagnitude < .01f)
                toward = Vector3.back;
            if (!worker.TryRestBeside(center, toward.normalized * 1.08f, HarvestWorker.GroundSitRadius, out fireSeat))
            {
                hud.ShowToast("불 앞에 앉을 공간이 필요하다.");
                return false;
            }
            fireTarget = source;
            ignition = IgnitionStep.Approach;
            worker.Cancel();
            worker.CommandMove(fireSeat);
            hud.FireHint("불을 피울 자리로 이동 중  ·  Esc 취소");
            return true;
        }

        internal FirePoint PlayerPoint => new(worker.StandingPosition.x, worker.StandingPosition.z);

        private void StartFire()
        {
            worker.Cancel();
            var direction = FirePosition(fireTarget) - worker.StandingPosition;
            direction.y = 0;
            worker.transform.rotation = Quaternion.LookRotation(direction);
            if (!worker.SitOnGround())
            {
                CancelIgnition();
                hud.ShowToast("앉을 자리가 비좁다.");
                return;
            }
            ignition = IgnitionStep.Starting;
            if (IsOnline)
            {
                if (!Session.Submit(CampaignAction.BeginIgnition, ignition: new IgnitionCommand { target = fireTarget }))
                    CancelIgnition();
            }
            else if (State.TryStartIgnition(fireTarget, PlayerPoint, out fanning))
            {
                SaveGame(false);
                PrepareFanning();
            }
            else
            {
                hud.ShowToast(State.LastMessage);
                CancelIgnition();
            }
        }

        internal void IgnitionReply(bool success)
        {
            if (ignition == IgnitionStep.Starting && success)
            {
                fanning = new IgnitionTrial(selectedEmber, fireTarget);
                PrepareFanning();
            }
            else if (ignition is IgnitionStep.Starting or IgnitionStep.Finishing)
                CancelIgnition();
        }

        private void PrepareFanning()
        {
            previewFire = CampfireView.Place(this, fireTarget, FirePosition(fireTarget));
            ignition = IgnitionStep.Seating;
            fanTimes.Clear();
            fanAnimation = worker.GetComponent<WorkerAnimation>();
            hud.FireHint("자리에 앉으면 부채질로 불씨를 키우자.");
        }

        private void UpdateFanning()
        {
            var pad = Gamepad.current;
            bool accept = Application.isFocused && !GameplayBindings.Capturing && !VillageHud.IsTextInputFocused && !hud.IsChatTyping;
            if (accept && pad?.buttonEast.wasPressedThisFrame == true)
            {
                CancelIgnition();
                return;
            }
            float now = (float)(Time.unscaledTimeAsDouble - ignitionStart);
            fanning.AdvanceTo(now);
            bool tap = accept && (WorkerbornInput.Pressed("UI/WorkAction") || pad?.buttonSouth.wasPressedThisFrame == true ||
                WorkerbornInput.Pressed("Gameplay/Interact") && !hud.OverSkillBubble(WorkerbornInput.Point));
            if (fanning.Result == IgnitionResult.Fanning && tap && fanTimes.Count < 512)
            {
                fanTimes.Add(now);
                fanning.Fan(now);
                fanAnimation?.FanEmbers();
            }
            previewFire.Burn(fanning.Glowing ? .38f : 0);
            hud.DisplayFanning(fanning, tap || accept &&
                (hud.PadActive ? pad?.buttonSouth.isPressed == true : WorkerbornInput.Held("UI/WorkAction")));
            if (fanning.Result == IgnitionResult.Fanning)
                return;
            fanAnimation?.SetFanningReady(false);
            if (IsOnline)
            {
                ignition = IgnitionStep.Finishing;
                if (!Session.Submit(CampaignAction.CompleteIgnition, ignition: new IgnitionCommand { taps = fanTimes.ToArray() }))
                    CancelIgnition();
                return;
            }
            if (State.TryLightFire(fanning))
                SaveGame(false);
            hud.ShowToast(State.LastMessage);
            CancelIgnition();
        }

        private void CancelIgnition()
        {
            if (fanAnimation != null) fanAnimation.SetFanningReady(false);
            fanAnimation = null;
            if (ignition is (IgnitionStep.Fan or IgnitionStep.Seating) && IsOnline && !IsWorldTransitioning)
                Session?.Submit(CampaignAction.CompleteIgnition, ignition: new IgnitionCommand { abandon = true });
            if (ignition is not (IgnitionStep.Choose or IgnitionStep.Aim) && !worker.IsResting)
                worker.Cancel();
            if (previewFire != null)
                Destroy(previewFire.gameObject);
            if (ignition == IgnitionStep.Aim) CancelPlacement(false);
            hud.EndChoice();
            hud.CloseIgnition();
            fanning = null;
            ignition = IgnitionStep.None;
            ignitionInputFrame = Time.frameCount;
        }
    }
}
