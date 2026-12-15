using System;
using System.Collections.Generic;
using UnityEngine;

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
        internal bool IgnitionInput => ignition != IgnitionStep.None || ignitionInputFrame == Time.frameCount;

        private void OpenIgnition()
        {
            if (IgnitionInput || IsWorldTransitioning || AwaitingWorldCommand || State.RankOf(SkillId.Ignition) < 1 ||
                !worker.AcceptsInteractionCommands || !worker.CanPerformWorldActions || worker.CarriedLogs > 0 ||
                hud.WorldActionsLocked || hud.IsHoldingItem || hud.IsChatTyping)
                return;
            if (CurrentInterior != null || InRebirthZone)
            {
                hud.ShowToast("밖에서 불을 피울 자리를 찾아보세요.");
                return;
            }
            worker.Cancel();
            hud.CloseWindow("skills");
            hud.CloseWindow("inventory");
            hud.CloseWorldContext();
            ignition = IgnitionStep.Choose;
            hud.ChooseEmber(choice =>
            {
                selectedEmber = choice;
                ignition = IgnitionStep.Aim;
                hud.AimEmber(choice);
            }, CancelIgnition);
        }

        private Vector3 FirePosition(HeatSource source)
        {
            if (!string.IsNullOrEmpty(source.facility) && fireFacilities.TryGetValue(source.facility, out var fixture) && fixture != null)
                return fixture.FlameAnchor.position;
            return SurfacePosition(source.point.x, source.point.z);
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
                if (i < activeFires.Count && activeFires[i].Represents(fire))
                    continue;
                var view = CampfireView.Place(this, fire, FirePosition(fire));
                view.Burn(1f);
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
                 WorkerbornInput.Pressed("Gameplay/Cancel") || cameraRig.RightClickThisFrame))
                CancelIgnition();

            switch (ignition)
            {
                case IgnitionStep.Aim:
                    if (WorkerbornInput.TryGetPointerPosition(out var cursor) &&
                        targeting.TryIgnitionPoint(cursor, out var point, out var facility))
                    {
                        var reason = SelectFireTarget(point, facility, out var source);
                        valid = reason == null;
                        aim = valid ? FirePosition(source) : point;
                        hud.FireHint(reason ?? (string.IsNullOrEmpty(source.facility)
                            ? "클릭해서 모닥불 놓기   ·   Esc 취소" : "클릭해서 시설에 불붙이기   ·   Esc 취소"));
                        if (valid && WorkerbornInput.Pressed("Gameplay/Interact"))
                            ApproachFire(source);
                    }
                    else
                        hud.FireHint("평평한 땅이나 불을 붙일 시설을 고르세요.  ·  Esc 취소");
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
                        hud.ShowToast("불 앞에 앉을 수 없어요.");
                        CancelIgnition();
                    }
                    break;
                case IgnitionStep.Seating:
                    if (fanAnimation == null || !fanAnimation.IsSittingDown)
                    {
                        ignition = IgnitionStep.Fan;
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
                    return "이 시설에는 불을 붙일 수 없어요.";
                source.facility = fixture.IgnitionId;
                var anchor = fixture.FlameAnchor.position;
                source.point = new FirePoint(anchor.x, anchor.z);
            }
            else
            {
                if (State.NeedsCampFire)
                    foreach (var site in State.CampFireSites())
                        if (site.Within(source.point, .61f))
                        {
                            source.point = site;
                            break;
                        }
                position = FirePosition(source);
                if (RestSpaceInUse(worker, position, .48f) || !TrackingGroundBounds.Contains(new Vector2(position.x, position.z)))
                    return "비어 있는 땅을 고르세요.";
            }
            return State.IgnitionObstacle(source);
        }

        private void ApproachFire(HeatSource source)
        {
            var center = FirePosition(source);
            if (string.IsNullOrEmpty(source.facility) && !worker.TryRestFooting(center, .5f, out _))
            {
                hud.ShowToast("이곳은 모닥불을 놓기 어려워요.");
                return;
            }
            Vector3 toward = worker.StandingPosition - center;
            toward.y = 0;
            if (toward.sqrMagnitude < .01f)
                toward = Vector3.back;
            for (int i = 0; i < 12; ++i)
            {
                float angle = (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * 30;
                var seat = center + Quaternion.Euler(0, angle, 0) * toward.normalized * 1.08f;
                seat = SurfacePosition(seat.x, seat.z);
                if (!worker.TryRestFooting(seat, HarvestWorker.GroundSitRadius, out var point) ||
                    RestSpaceInUse(worker, point, HarvestWorker.GroundSitRadius) ||
                    (point - center).sqrMagnitude < .67f || (point - center).sqrMagnitude > 4f)
                    continue;
                fireSeat = point;
                fireTarget = source;
                ignition = IgnitionStep.Approach;
                worker.CommandMove(point);
                hud.FireHint("불을 피울 자리로 이동 중  ·  Esc 취소");
                return;
            }
            hud.ShowToast("불 앞에 앉을 공간이 필요해요.");
        }

        private FirePoint PlayerPoint => new(worker.StandingPosition.x, worker.StandingPosition.z);

        private void StartFire()
        {
            worker.Cancel();
            var direction = FirePosition(fireTarget) - worker.StandingPosition;
            direction.y = 0;
            worker.transform.rotation = Quaternion.LookRotation(direction);
            if (!worker.SitOnGround())
            {
                CancelIgnition();
                hud.ShowToast("앉을 자리가 비좁아요.");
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
            hud.FireHint("자리에 앉으면 클릭해서 바람을 넣으세요.");
        }

        private void UpdateFanning()
        {
            float now = (float)(Time.unscaledTimeAsDouble - ignitionStart);
            fanning.AdvanceTo(now);
            if (fanning.Result == IgnitionResult.Fanning && WorkerbornInput.Pressed("Gameplay/Interact") && fanTimes.Count < 512)
            {
                fanTimes.Add(now);
                fanning.Fan(now);
                fanAnimation?.FanEmbers();
            }
            previewFire.Burn(fanning.Glowing ? .38f : 0);
            hud.DisplayFanning(fanning);
            if (fanning.Result == IgnitionResult.Fanning)
                return;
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
            if (ignition is (IgnitionStep.Fan or IgnitionStep.Seating) && IsOnline && !IsWorldTransitioning)
                Session?.Submit(CampaignAction.CompleteIgnition, ignition: new IgnitionCommand { abandon = true });
            if (ignition is not (IgnitionStep.Choose or IgnitionStep.Aim) && !worker.IsResting)
                worker.Cancel();
            if (previewFire != null)
                Destroy(previewFire.gameObject);
            hud.CloseIgnition();
            fanning = null;
            ignition = IgnitionStep.None;
            ignitionInputFrame = Time.frameCount;
        }
    }
}
