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
        private BoardSlices sample;
        private RectTransform cutMenu;
        private TMP_Text sliceHint;
        private int cutEntry, boundary;
        private readonly List<int> slices = new();
        private string addingPieces;
        private float nextPieceAt;
        private Component dispenser;

        private void StartBoard()
        {
            if (cutMenu == null)
            {
                var bar = Panel("Chopping", Rect, 0, 0, 668, 110, new Color32(23, 39, 48, 241));
                cutMenu = bar.rectTransform;
                cutMenu.pivot = cutMenu.anchorMin = cutMenu.anchorMax = new Vector2(.5f, 0);
                cutMenu.anchoredPosition = new Vector2(0, 24);
                sliceHint = Text(cutMenu, "Portions", 8, 6, 652, 44, 17, Gold, TextAlignmentOptions.Center);
                void Option(int i, string text, Action use) =>
                    VillageUiElements.Button(Hud, cutMenu, text, 12 + 130 * i, 58, 124, 38).Bind(text, use);
                Option(0, "숲버섯", () => Prepare(ItemIds.Mushroom));
                Option(1, "사슴 고기", () => Prepare(CampProjects.Meat));
                Option(2, "다시 썰기", () => { if (cutEntry > 0) Prepare(Game.State.Inventory.Find(cutEntry)?.ItemId); });
                Option(3, "손질 마치기", FinishCuts);
                Option(4, "닫기", Close);
            }
            cutMenu.gameObject.SetActive(true);
            knife = Game.BoardKnife(board);
            Prepare(Game.State.Camp.courses == 2 ? CampProjects.Meat : ItemIds.Mushroom);
        }

        private void Prepare(string id)
        {
            cutEntry = boundary = 0;
            slices.Clear();
            if (sample != null) Destroy(sample.gameObject);
            var pot = Game.State.KitchenAt(target);
            var entry = Game.State.Inventory.Entries.FirstOrDefault(e => e.ItemId == id && !e.IsListed);
            if (pot == null || pot.Cuts.Any(c => c.id == id))
            {
                sliceHint.text = "이미 썰어 둔 재료는 솥에서 추가하기를 눌러 넣자.";
                return;
            }
            if (entry == null)
            {
                sliceHint.text = "식재 상자에서 재료를 꺼내 오자.";
                return;
            }
            cutEntry = entry.Id;
            sample = Game.BoardIngredient(board, id);
            sliceHint.text = "왼쪽부터 칼을 대고 클릭해 썰자. 한 조각은 최소 5%다.";
        }

        private void FinishCuts()
        {
            if (Game.AwaitingWorldCommand || cutEntry == 0) return;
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
                percentages = parts
            }))
            {
                sliceHint.text = "손질을 마치지 못했다. 재료와 솥을 확인하자.";
                return;
            }
            cutEntry = 0;
            if (sample != null) Destroy(sample.gameObject);
            sliceHint.text = "솥에서 추가하기를 누르면 썬 순서대로 넣을 수 있다.";
        }

        private void UpdateBoard()
        {
            cutMenu.localScale = Vector3.one * Mathf.Min(1, (Hud.CanvasRect.rect.width - 20) / 668);
            if (knife == null) return;
            if (cutEntry == 0 || !WorkerbornInput.TryGetPointerPosition(out var mouse))
            {
                knife.gameObject.SetActive(false);
                return;
            }
            var ray = Game.WorldCamera.ScreenPointToRay(mouse);
            var plane = new Plane(board.up, board.position + board.up * .95f);
            if (!plane.Raycast(ray, out float distance)) return;
            var local = board.InverseTransformPoint(ray.GetPoint(distance));
            int x = Mathf.RoundToInt((local.x / .72f + .5f) * 100);
            bool inside = Mathf.Abs(local.z) < .26f && x >= 0 && x <= 100;
            knife.gameObject.SetActive(inside);
            if (!inside || RectTransformUtility.RectangleContainsScreenPoint(cutMenu, mouse)) return;
            knife.localPosition = new Vector3((x / 100f - .5f) * .72f, 1.075f, 0);
            bool legal = x - boundary >= 5 && x <= 95;
            sliceHint.text = string.Join("  ", slices.Select(p => p + "%")) + "\n" +
                (legal ? $"이번 조각 {x - boundary}%   ·   남은 분량 {100 - x}%" : "한 조각은 최소 5%다.");
            if (!legal || !WorkerbornInput.Pressed("Gameplay/Interact")) return;
            slices.Add(x - boundary);
            boundary = x;
            sample.Cut(x);
        }

        private void StopBoard()
        {
            if (sample != null) Destroy(sample.gameObject);
            if (knife != null) Destroy(knife.gameObject);
            if (cutMenu != null) cutMenu.gameObject.SetActive(false);
            if (Game != null && Game.CameraRig != null) Game.CameraRig.ChoppingBoard = null;
            board = null;
            dispenser = null;
            addingPieces = null;
        }

        private void CutChoices(KitchenState pot, List<Action> choices, string wait)
        {
            foreach (var row in pot.Cuts)
            {
                var id = row.id;
                string reason = PieceObstacle(pot, row);
                choices.Add(() => Choice(ItemCatalog.Get(id).Name, "+", null, wait ?? reason, id, "Cut " + id,
                    $"다음 {row.percentages[row.next]}% · {row.percentages.Length - row.next}조각",
                    begin: owner =>
                    {
                        if (Hud.MeasuringVessel || Game.AwaitingWorldCommand) return;
                        dispenser = owner;
                        addingPieces = id;
                        nextPieceAt = Time.unscaledTime + .4f;
                        Send(CookingAction.AddSlice, row.next, recipeId: id);
                    }, release: _ => dispenser = null));
            }
        }

        private static string PieceObstacle(KitchenState pot, CutIngredient row) => pot.Cooking || pot.Ready ?
            "현재 요리를 먼저 마치자." : pot.Volume + row.NextMl > pot.Capacity ? "솥에 더 들어갈 자리가 없다." : null;

        private void DropPieces()
        {
            if (dispenser == null || mode != Page.Add || dispenser.name != "Cut " + addingPieces ||
                !dispenser.gameObject.activeInHierarchy || !WorkerbornInput.Held("Gameplay/Interact"))
            {
                dispenser = null;
                return;
            }
            if (Game.AwaitingWorldCommand || Time.unscaledTime < nextPieceAt) return;
            var pot = Game.State.KitchenAt(target);
            var row = pot?.Cuts.FirstOrDefault(c => c.id == addingPieces);
            if (row == null || PieceObstacle(pot, row) != null) { dispenser = null; return; }
            nextPieceAt = Time.unscaledTime + .19f;
            Send(CookingAction.AddSlice, row.next, recipeId: row.id);
        }
    }
}
