using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static Workerborn.VillageUiElements;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class CookingWindowView
    {
        private Transform board, knife;
        private BoardSlices sample, pairedSample;
        private CraftMastery knifeSkill;
        private UiActionView runOption, pairOption;
        private int pairedEntry, cutWidth, strokesLeft;
        private bool repeatCuts;
        private float strokeStarted;
        private bool Cutting => strokesLeft > 0;
        private RectTransform cutMenu;
        private TMP_Text sliceHint;
        private UiActionView undoCut, finishCut;
        private int cutEntry, boundary;
        private readonly List<int> slices = new();
        private string addingPieces;
        private float nextPieceAt;
        private Transform tray;
        private BoardSlices trayFood;
        private SliceSweep sweep;
        private bool sweeping, sentSlice;
        private float pressX, trayWidth, push, releaseAt;
        private int expectedSlice;

        private void StartBoard()
        {
            if (cutMenu == null)
            {
                var bar = Panel("Chopping", Rect, 0, 0, 668, 110, Color.white);
                WorkPanel(bar, Hud.Library);
                cutMenu = bar.rectTransform;
                cutMenu.pivot = cutMenu.anchorMin = cutMenu.anchorMax = new Vector2(.5f, 0);
                cutMenu.anchoredPosition = new Vector2(0, 24);
                sliceHint = Text(cutMenu, "Portions", 8, 6, 652, 44, 17, Gold, TextAlignmentOptions.Center);
                UiActionView Option(int i, string text, Action use)
                {
                    var button = VillageUiElements.Button(Hud, cutMenu, text, 10 + 109 * i, 58, 103, 38);
                    button.Bind(text, use);
                    return button;
                }
                Option(0, "숲버섯", () => Prepare(ItemIds.Mushroom));
                Option(1, "사슴 고기", () => Prepare(CampProjects.Meat));
                undoCut = Option(2, "한 번 취소", UndoSlice);
                Option(3, "다시 썰기", () => { if (cutEntry != 0) Prepare(cutEntry<0 ? CampProjects.Meat : Game.State.Inventory.Find(cutEntry)?.ItemId); });
                finishCut = Option(4, "손질 마치기", FinishCuts);
                Option(5, "닫기", Close);
                runOption = VillageUiElements.Button(Hud, cutMenu, "", 10, 103, 290, 38);
                pairOption = VillageUiElements.Button(Hud, cutMenu, "", 308, 103, 349, 38);
            }
            knifeSkill = new CraftMastery(Game.State.RankOf(SkillId.KnifeWork));
            repeatCuts = knifeSkill.Cuts > 1;
            runOption.gameObject.SetActive(repeatCuts);
            pairOption.gameObject.SetActive(knifeSkill.Rank == 100);
            cutMenu.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, repeatCuts ? 152 : 110);
            cutMenu.gameObject.SetActive(true);
            Game.ShowBoardKnife(false);
            knife = Game.BoardKnife(board);
            Game.Worker.FaceVesselTarget(board.position);
            Prepare(Game.State.KitchenAt(target)?.boiledUnits > 0 || Game.State.Camp.courses == 2 ? CampProjects.Meat : ItemIds.Mushroom);
        }

        private void Prepare(string id)
        {
            strokesLeft = pairedEntry = 0;
            if (pairedSample != null) Destroy(pairedSample.gameObject);
            pairedSample = null;
            cutEntry = boundary = 0;
            slices.Clear();
            UpdateCutActions();
            if (sample != null) Destroy(sample.gameObject);
            var pot = Game.State.KitchenAt(target);
            var entry = Game.State.Inventory.Entries.FirstOrDefault(e => e.ItemId == id && !e.IsListed);
            if (pot == null || pot.Cuts.Any(c => c.id == id))
            {
                sliceHint.text = "이미 썰어 둔 재료는 솥에서 추가하기를 눌러 넣자.";
                return;
            }
            bool boiled = id == CampProjects.Meat && pot.boiledUnits>0;
            if (!boiled && entry == null)
            {
                sliceHint.text = "식재 상자에서 재료를 꺼내 오자.";
                return;
            }
            cutEntry = boiled ? -1 : entry.Id;
            sample = Game.BoardIngredient(board, id, boiled);
            UpdateCutActions();
            sliceHint.text = (boiled ? $"삶은 고기 {pot.boiledUnits}덩이  ·  " : "") + "오른쪽부터 왼쪽으로 칼을 대고 썰자. 한 조각은 최소 5%다.";
        }

        private void TogglePair()
        {
            if (cutEntry <= 0 || Cutting || boundary != 0) return;
            if (pairedEntry != 0)
            {
                Prepare(Game.State.Inventory.Find(cutEntry)?.ItemId);
                return;
            }
            string other = Game.State.Inventory.Find(cutEntry)?.ItemId == ItemIds.Mushroom ? CampProjects.Meat : ItemIds.Mushroom;
            var entry = Game.State.Inventory.Entries.FirstOrDefault(e => e.ItemId == other && !e.IsListed);
            if (entry == null || Game.State.KitchenAt(target)?.Cuts.Any(row => row.id == other) != false)
            {
                sliceHint.text = "아직 손질하지 않은 숲버섯과 사슴 고기가 하나씩 필요하다.";
                return;
            }
            pairedEntry = entry.Id;
            pairedSample = Game.BoardIngredient(board, other);
            sample.transform.localPosition += Vector3.back * .112f;
            pairedSample.transform.localPosition += Vector3.forward * .112f;
            UpdateCutActions();
        }

        private void UpdateCutActions()
        {
            runOption.Bind(repeatCuts ? $"연속 썰기 · 최대 {knifeSkill.Cuts}번" : "직접 썰기", () =>
            {
                repeatCuts = !repeatCuts;
                UpdateCutActions();
            }, !Cutting);
            pairOption.Bind(pairedEntry != 0 ? "한 종류만 손질" : "버섯과 고기 함께 손질", TogglePair,
                cutEntry > 0 && boundary == 0 && !Cutting);
            string reason = Cutting ? "칼이 멈출 때까지 기다리자." : cutEntry == 0 || slices.Count == 0 ? "재료를 한 번 이상 썰어야 한다." : null;
            undoCut.SetAvailability(reason);
            finishCut.SetAvailability(reason);
        }

        private void UndoSlice()
        {
            if (Cutting || cutEntry == 0 || sample == null || slices.Count == 0) return;
            int last = slices.Count - 1;
            boundary -= slices[last];
            slices.RemoveAt(last);
            sample.Undo();
            if (pairedSample != null) pairedSample.Undo();
            UpdateCutActions();
            sliceHint.text = $"마지막 칼질을 취소했다.    남은 분량 {100 - boundary}%";
        }

        private void FinishCuts()
        {
            if (Cutting || Game.AwaitingWorldCommand || cutEntry == 0) return;
            if (boundary == 0)
            {
                sliceHint.text = "칼로 한 번 이상 썰어야 한다.";
                return;
            }
            var parts = slices.Append(100 - boundary).ToArray();
            var pot = Game.State.KitchenAt(target);
            if (pot == null || !Game.Cook(new KitchenCommand
            {
                action = CookingAction.Slice,
                point = target,
                revision = pot.revision,
                entry = cutEntry,
                secondCutEntry = pairedEntry,
                percentages = parts
            }))
            {
                sliceHint.text = "손질을 마치지 못했다. 재료와 솥을 확인하자.";
                return;
            }
            cutEntry = pairedEntry = 0;
            if (pairedSample != null) Destroy(pairedSample.gameObject);
            pairedSample = null;
            UpdateCutActions();
            if (sample != null) Destroy(sample.gameObject);
            sliceHint.text = "솥에서 추가하기를 고르고 도마 위 조각을 오른쪽으로 밀자.";
        }

        private void UpdateBoard()
        {
            cutMenu.localScale = Vector3.one * Mathf.Min(1, (Hud.CanvasRect.rect.width - 20) / 668);
            if (knife == null) return;
            var worker = Game.Worker.GetComponent<WorkerAnimation>();
            if (worker != null) worker.GuideHand(knife.position + board.up*.065f - board.forward*.09f);
            if (Cutting)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - strokeStarted) / Mathf.Max(.064f, .31f * knifeSkill.Pace));
                float down = TitleSettingsView.ReducedMotion ? 0 : Mathf.Sin(Mathf.PI*t);
                knife.localPosition = new Vector3((.5f-(boundary+cutWidth)/100f)*.72f, 1.075f-.163f*down, 0);
                if (t < 1) return;
                if (knifeSkill.Trails && !TitleSettingsView.ReducedMotion)
                    Game.PlayLuckyAfterimage(knife, knife.position);
                slices.Add(cutWidth);
                boundary += cutWidth;
                sample.Cut(boundary);
                if (pairedSample != null) pairedSample.Cut(boundary);
                strokeStarted = Time.unscaledTime;
                strokesLeft--;
                if (!Cutting) UpdateCutActions();
                sliceHint.text = $"칼질 {slices.Count}회 · 남은 분량 {100-boundary}%";
                return;
            }
            if (cutEntry == 0 || !WorkerbornInput.TryGetPointerPosition(out var mouse))
            {
                knife.gameObject.SetActive(false);
                return;
            }
            var ray = Game.WorldCamera.ScreenPointToRay(mouse);
            var plane = new Plane(board.up, board.position + board.up * .95f);
            if (!plane.Raycast(ray, out float distance)) return;
            var local = board.InverseTransformPoint(ray.GetPoint(distance));
            int x = Mathf.RoundToInt((.5f - local.x / .72f) * 100);
            bool inside = Mathf.Abs(local.z) < .26f && x >= 0 && x <= 100;
            inside &= !RectTransformUtility.RectangleContainsScreenPoint(cutMenu, mouse);
            knife.gameObject.SetActive(inside);
            if (!inside) return;
            knife.localPosition = new Vector3((.5f - x / 100f) * .72f, 1.075f, 0);
            bool legal = x - boundary >= 5 && x <= 95;
            string summary = slices.Count <= 8 ? string.Join("  ", slices.Select(p => p + "%")) :
                $"{slices.Count}조각    ·    지금까지 {boundary}%";
            int repeat = repeatCuts ? knifeSkill.CutCount(boundary, x-boundary) : 1;
            if (legal && repeat > 1) summary = $"같은 너비로 {repeat}번 · 끝 조각 {100 - boundary - repeat * (x - boundary)}%";
            sliceHint.text = summary + "\n" +
                (boundary > 90 ? "남은 조각까지 손질을 마치거나 마지막 칼질을 취소하자." :
                    legal ? $"이번 조각 {x - boundary}%   ·   남은 분량 {100 - x}%" : $"다음 칼질은 {boundary + 5}%부터 95%까지 가능하다.");
            if (!legal || !WorkerbornInput.Pressed("Gameplay/Interact")) return;
            strokesLeft = repeat;
            cutWidth = x - boundary;
            strokeStarted = Time.unscaledTime;
            UpdateCutActions();
        }

        private void StopBoard()
        {
            if (sample != null) Destroy(sample.gameObject);
            if (pairedSample != null) Destroy(pairedSample.gameObject);
            pairedSample = null;
            pairedEntry = strokesLeft = 0;
            if (Game != null && Game.Worker != null) Game.Worker.GetComponent<WorkerAnimation>()?.GuideHand(null);
            if (knife != null) Destroy(knife.gameObject);
            if (cutMenu != null) cutMenu.gameObject.SetActive(false);
            if (Game != null)
            {
                Game.ShowBoardKnife(true);
                if (Game.CameraRig != null) Game.CameraRig.ChoppingBoard = null;
            }
            board = null;
            ClearTray();
        }

        private void CutChoices(KitchenState pot, List<Action> choices, string wait)
        {
            foreach (var row in pot.Cuts)
            {
                var id = row.id;
                string reason = PieceObstacle(pot, row);
                choices.Add(() => Choice(row.cooked>0 ? "삶은 사슴 고기" : ItemCatalog.Get(id).Name, "→", () => SelectTray(id, true),
                    wait ?? reason, id, "Cut " + id, $"밀어서 넣기 · {row.percentages.Length-row.next}조각",
                    begin: _ => SelectTray(id, false), release: _ => EndPush()));
            }
        }

        private static string PieceObstacle(KitchenState pot, CutIngredient row) => pot.Cooking || pot.Ready ?
            "현재 요리를 먼저 마치자." : pot.Volume + row.NextMl > pot.Capacity ? "솥에 더 들어갈 자리가 없다." : null;

        private void ClearTray()
        {
            if (tray != null)
            {
                if (Game != null && Game.Worker != null) Game.Worker.GetComponent<WorkerAnimation>()?.GuideHand(null);
                Destroy(tray.gameObject);
            }
            tray = null;
            trayFood = null;
            sweep = null;
            addingPieces = null;
            sweeping = sentSlice = false;
            releaseAt = nextPieceAt = 0;
        }

        private void ShowTray(CutIngredient row)
        {
            ClearTray();
            addingPieces = row.id;
            tray = Game.ServingBoard();
            trayFood = Game.BoardIngredient(tray, row.id, row.cooked>0);
            trayFood.transform.localPosition = Vector3.zero;
            trayFood.LoadTray(row);
            push = row.Offset;
            expectedSlice = row.next;
            PositionTray();
        }

        private void PositionTray()
        {
            var camera = Game.WorldCamera;
            float unit = fire.transform.lossyScale.x;
            var right = camera.transform.right;
            tray.rotation = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up));
            float scale = .43f * unit * Mathf.Min(1, camera.aspect / 1.4f);
            tray.localScale = Vector3.one * scale;
            tray.position = fire.Rim + Vector3.up * (.105f * unit) - right * (.095f * unit + .36f * scale);
            float Project(float u) => camera.WorldToScreenPoint(tray.TransformPoint(u, 0, 0)).x;
            trayWidth = Mathf.Max(1, Project(.36f) - Project(-.36f));
        }

        private void SelectTray(string id, bool one)
        {
            if (mode != Page.Add || sweeping || sweep != null || Game.AwaitingWorldCommand || Hud.MeasuringVessel) return;
            var pot = Game.State.KitchenAt(target);
            var row = pot?.Cuts.FirstOrDefault(c => c.id == id);
            if (row == null || PieceObstacle(pot, row) != null) return;
            if (addingPieces != id || tray == null) ShowTray(row);
            sweep = new SliceSweep(row);
            if (one || !WorkerbornInput.TryGetPointerPosition(out var p)) sweep.End();
            else { sweeping = true; pressX = p.x; }
        }

        private void EndPush()
        {
            if (!sweeping) return;
            if (WorkerbornInput.TryGetPointerPosition(out var p)) sweep.Push((p.x-pressX)*100/trayWidth);
            sweep.End();
            sweeping = false;
        }

        private void DropPieces()
        {
            if (mode != Page.Add || !ReadyForInput || Hud.MeasuringVessel || book.Root.gameObject.activeSelf ||
                fire == null || !Application.isFocused)
            {
                ClearTray();
                return;
            }
            var pot = Game.State.KitchenAt(target);
            if (pot == null || !pot.Mounted || pot.Cooking || pot.Ready || pot.Cuts.Length == 0)
            {
                ClearTray();
                return;
            }
            var row = pot.Cuts.FirstOrDefault(c => c.id == addingPieces) ?? pot.Cuts[0];
            if (tray == null || row.id != addingPieces || row.next != expectedSlice && (!sentSlice || row.next != expectedSlice+1))
                ShowTray(row);
            PositionTray();
            if (sentSlice && row.next == expectedSlice+1)
            {
                expectedSlice = row.next;
                sentSlice = false;
                releaseAt = 0;
                push = row.Offset;
            }
            else if (sentSlice && !Game.AwaitingWorldCommand && Time.unscaledTime > nextPieceAt)
            {
                // An interrupted transfer must never spend the next piece.
                ShowTray(row);
            }
            if (WorkerbornInput.TryGetPointerPosition(out var p))
            {
                if (sweeping)
                {
                    sweep.Push((p.x-pressX)*100/trayWidth);
                    if (!WorkerbornInput.Held("Gameplay/Interact")) EndPush();
                }
                else if (sweep == null && WorkerbornInput.Pressed("Gameplay/Interact"))
                {
                    var ray = Game.WorldCamera.ScreenPointToRay(p);
                    if (new Plane(tray.up, tray.position).Raycast(ray, out float d))
                    {
                        var local = tray.InverseTransformPoint(ray.GetPoint(d));
                        if (Mathf.Abs(local.x) < .4f && Mathf.Abs(local.z) < .26f) SelectTray(row.id,false);
                    }
                }
            }
            string reason = PieceObstacle(pot, row);
            if (reason != null && !sentSlice) { sweep = null; sweeping = false; releaseAt = 0; }
            bool falling = sweep != null && sweep.Through > row.next;
            float edge = row.Offset + row.percentages[row.next];
            float dest = falling ? edge : sweeping ? Mathf.Min(sweep.Edge, edge) : row.Offset;
            push = Mathf.MoveTowards(push, dest, Time.unscaledDeltaTime * 400);
            float drop = 0;
            if (falling && push >= edge)
            {
                if (releaseAt == 0) releaseAt = Time.unscaledTime;
                drop = TitleSettingsView.ReducedMotion ? 1 : Mathf.Clamp01((Time.unscaledTime-releaseAt)/.095f);
            }
            else if (!falling && !sweeping && !sentSlice) sweep = null;
            trayFood.Slide(row, push, drop, fire.Surface);
            Game.Worker.GetComponent<WorkerAnimation>()?.GuideHand(sweep == null ? null :
                tray.TransformPoint((push/100-.5f)*.72f,.095f,0));
            instruction.text = reason ?? $"오른쪽으로 밀기  →  {row.percentages.Length-row.next}조각  ·  한 번 누르면 한 조각";
            if (drop < 1 || sentSlice || Game.AwaitingWorldCommand || Time.unscaledTime < nextPieceAt) return;
            sentSlice = Game.Cook(new KitchenCommand { point = target, action = CookingAction.AddSlice,
                revision = pot.revision, amount = row.next, recipeId = row.id });
            nextPieceAt = Time.unscaledTime + .09f;
            if (!sentSlice) ClearTray();
            dirty = true;
        }
    }
}
