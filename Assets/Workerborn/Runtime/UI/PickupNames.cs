using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    [DefaultExecutionOrder(110)]
    public sealed class PickupNames : MonoBehaviour
    {
        private readonly Dictionary<WorldInteractable, WorldNameplateView> names = new Dictionary<WorldInteractable, WorldNameplateView>();
        private readonly List<WorldInteractable> removed = new List<WorldInteractable>();
        private readonly List<DepthEntry> visible = new List<DepthEntry>();
        private readonly Dictionary<HarvestWorker, (PlayerOverheadView Bubble, float Depth)> speaking =
            new Dictionary<HarvestWorker, (PlayerOverheadView, float)>();

        private struct DepthEntry
        {
            internal Transform View, Group;
            internal float Depth;
            internal int Part;
            internal WorldNameplateView Name;
            internal HarvestWorker Actor;
        }
        private PrefabPool<WorldNameplateView> nameplates;
        private VillagePrototype game;

        public void Initialize(VillagePrototype owner, int prewarm)
        {
            game = owner;
            nameplates = new PrefabPool<WorldNameplateView>(game.Hud.Library.Nameplate, transform);
            nameplates.Prewarm(prewarm);
        }

        private void LateUpdate()
        {
            if (game == null)
                return;
            game.Hud.PositionOverheads();
            bool alt = WorkerbornInput.Held("Gameplay/Names");
            var canvas = (RectTransform)transform;
            var tracked = game.Hud.DisplayedTrackingTarget;

            removed.Clear();
            foreach (var pair in names)
                if (!CanDisplay(pair.Value.Subject))
                    removed.Add(pair.Key);
            foreach (var item in removed)
            {
                var view = names[item];
                view.Unbind();
                nameplates.Return(view);
                names.Remove(item);
            }

            foreach (var target in WorldInteractable.Active)
            {
                if (!CanDisplay(target) || !game.SharesMap(target.transform.position) ||
                    (!target.ShowNameByDefault && !alt && target != tracked && game.Hud.QuestLabelFor(target) == null && !HasSpeech(target)) || names.ContainsKey(target))
                    continue;
                var view = nameplates.Rent();
                view.Bind(target, game.Targeting);
                names.Add(target, view);
            }

            var nearby = game.Worker.NearbyPickup();
            foreach (var pair in names)
            {
                var target = pair.Key;
                var view = pair.Value;
                var quest = game.Hud.QuestLabelFor(target);
                var actor = target.GetComponent<HarvestWorker>();
                if (game.Hud.DialogueDisplaysSpeaker(actor) ||
                    actor != null && speaking.TryGetValue(actor, out var speech) && speech.Bubble.Scripted ||
                    (!alt && !target.ShowNameByDefault && target != tracked && quest == null && !HasSpeech(target)) ||
                    !TryProject(game, canvas, target.transform.position, target.NamePosition, out var point, out float depth))
                {
                    view.gameObject.SetActive(false);
                    continue;
                }
                if (target is MonsterInteractable { Combat: not null } monster)
                {
                    var targeting = game.Targeting;
                    bool showHealth = alt || monster.WasRecentlyHit || game.Worker.IsInteractingWith(monster) ||
                        targeting != null && (targeting.CurrentTarget == monster || targeting.IsOverNameplate(view));
                    view.SetHealth(showHealth, monster.Health, monster.Combat.Health);
                }
                view.SetCollectKey(target == nearby);
                view.SetTracked(target == tracked);
                view.SetQuestCue(quest);
                view.SetBox(alt);
                view.PlaceAt(point);
                IncludeName(view, depth, actor);
            }

            // A speaking character's caption belongs to that bubble's depth
            // group, not to the ordinary name layer underneath all speech.
            // The bubble is painted first, then its own caption and quest cues.
            for (int i = 0; i < visible.Count; i++)
            {
                var entry = visible[i];
                if (entry.Name == null || entry.Actor == null ||
                    !speaking.TryGetValue(entry.Actor, out var speaker) || speaker.Bubble == null || !speaker.Bubble.isActiveAndEnabled)
                    continue;
                if (speaker.Bubble.Scripted)
                {
                    entry.Name.gameObject.SetActive(false);
                    continue;
                }
                entry.Name.PlaceAt(speaker.Bubble.SpeechNameCenter);
                entry.Group = speaker.Bubble.transform;
                entry.Depth = speaker.Depth;
                entry.Part = 1;
                visible[i] = entry;
            }
            visible.RemoveAll(entry => entry.View == null);
            visible.Sort(CompareDepth);
            for (int i = 0; i < visible.Count; i++)
                if (visible[i].View != null && visible[i].View.GetSiblingIndex() != i)
                    visible[i].View.SetSiblingIndex(i);
            visible.Clear();
            speaking.Clear();
        }

        internal void IncludeDepth(Transform view, float depth) =>
            visible.Add(new DepthEntry { View = view, Depth = depth });

        internal void IncludeName(WorldNameplateView view, float depth, HarvestWorker actor) =>
            visible.Add(new DepthEntry { View = view.transform, Depth = depth, Name = view, Actor = actor });

        internal void IncludeSpeech(PlayerOverheadView view, float depth, HarvestWorker actor)
        {
            visible.Add(new DepthEntry { View = view.transform, Group = view.transform, Depth = depth });
            if (actor != null)
                speaking[actor] = (view, depth);
        }

        private bool HasSpeech(WorldInteractable subject) => subject.TryGetComponent<HarvestWorker>(out var actor) &&
            speaking.ContainsKey(actor);

        private void OnDisable()
        {
            visible.Clear();
            speaking.Clear();
        }

        private static int CompareDepth(DepthEntry a, DepthEntry b)
        {
            // Unrelated names always stay behind speech, even when nearer.
            // Overlapping conversations still sort as complete bubbles.
            int layer = (a.Group != null).CompareTo(b.Group != null);
            if (layer != 0)
                return layer;
            int depth = b.Depth.CompareTo(a.Depth);
            if (depth != 0)
                return depth;
            int group = (a.Group != null ? a.Group : a.View).GetInstanceID().CompareTo(
                (b.Group != null ? b.Group : b.View).GetInstanceID());
            if (group != 0)
                return group;
            int part = a.Part.CompareTo(b.Part);
            return part != 0 ? part : a.View.GetInstanceID().CompareTo(b.View.GetInstanceID());
        }

        internal static bool TryProject(VillagePrototype game, RectTransform canvas, Vector3 position, Vector3 namePosition,
            out Vector2 point, out float depth)
        {
            point = default;
            depth = 0f;
            if (!game.SharesMap(position) || game.ObscuredByWeather(position))
                return false;

            var camera = game.WorldCamera;
            Vector3 screen = camera.WorldToScreenPoint(namePosition);
            depth = screen.z;
            return screen.z >= camera.nearClipPlane && screen.z <= camera.farClipPlane &&
                WorkerbornInput.IsInView(camera, screen) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out point);
        }

        private static bool CanDisplay(WorldInteractable target) => target != null && target.isActiveAndEnabled &&
            target is not VillageInteractable { IsRemotePlayer: true } &&
            (target.CanInteract || target is MonsterInteractable { WasRecentlyHit: true });
    }
}
