using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private readonly List<ConversationThoughtView> conversationThoughts = new List<ConversationThoughtView>();
        private readonly Dictionary<HarvestWorker, int> visibleThoughtCounts = new Dictionary<HarvestWorker, int>();
        private ConversationThoughtView hoveredThought;
        private ConversationPreviewView conversationPreview;

        internal void TrackConversation(ConversationInteraction interaction)
        {
            if (interaction.Partner == null)
                return;
            var layer = pickupNames != null ? pickupNames.transform : transform;
            var thought = Instantiate(library.ConversationThought, layer);
            thought.Bind(this, interaction.Partner, interaction);
            thought.gameObject.SetActive(false);
            conversationThoughts.Add(thought);
        }

        internal void PreviewConversation(ConversationThoughtView thought) => hoveredThought = thought;

        internal void HideConversationPreview(ConversationThoughtView thought)
        {
            if (hoveredThought != thought)
                return;
            hoveredThought = null;
            if (conversationPreview != null)
                conversationPreview.gameObject.SetActive(false);
        }

        private void UpdateConversationThoughts()
        {
            visibleThoughtCounts.Clear();
            ConversationThoughtView incoming = null;
            for (int i = 0; i < conversationThoughts.Count;)
            {
                var thought = conversationThoughts[i];
                var interaction = thought.Interaction;
                var owner = thought.Owner;
                var other = interaction.Other(owner);
                if (!interaction.IsActive || owner == null || other == null)
                {
                    interaction.End();
                    thought.gameObject.SetActive(false);
                    Destroy(thought.gameObject);
                    conversationThoughts.RemoveAt(i);
                    continue;
                }
                i++;
                var layer = (RectTransform)thought.transform.parent;
                if (game.IsWorldTransitioning || interaction.Initiator == game.Worker ||
                    !owner.isActiveAndEnabled || !other.isActiveAndEnabled ||
                    !game.SharesMap(other.StandingPosition) ||
                    !PickupNames.TryProject(game, layer, owner.StandingPosition, owner.ConversationNamePosition, out var point, out float depth))
                {
                    thought.gameObject.SetActive(false);
                    continue;
                }

                float spacing = thought.Rect.rect.width * .5f + 20f;
                bool onLeft = false;
                if (PickupNames.TryProject(game, layer, other.StandingPosition, other.ConversationNamePosition,
                    out var otherPoint, out _) && Mathf.Abs(otherPoint.x - point.x) > 1f)
                    onLeft = otherPoint.x > point.x;
                visibleThoughtCounts.TryGetValue(owner, out int index);
                visibleThoughtCounts[owner] = index + 1;
                point += new Vector2(onLeft ? -spacing : spacing, -24f - index * (thought.Rect.rect.height + 4f));
                Rect bounds = layer.rect;
                float radius = thought.Rect.rect.width * .5f;
                point.x = Mathf.Clamp(point.x, bounds.xMin + radius, bounds.xMax - radius - (interaction.Shared ? 0f : 18f));
                point.y = Mathf.Clamp(point.y, bounds.yMin + radius, bounds.yMax - radius);
                if (owner == game.Worker && !interaction.IsPeer && hoveredThought == null &&
                    !string.IsNullOrEmpty(interaction.Line) && FreeToListen())
                    incoming = thought;
                thought.Place(point);
                pickupNames?.IncludeDepth(thought.transform, depth - .001f);
            }

            var preview = hoveredThought ?? incoming;
            if (preview == null || !preview.isActiveAndEnabled || !preview.Interaction.CanRead(game.Worker))
            {
                if (conversationPreview != null)
                    conversationPreview.gameObject.SetActive(false);
                return;
            }
            if (conversationPreview == null)
            {
                conversationPreview = Instantiate(library.ConversationPreview, CanvasRect);
                conversationPreview.Bind(game, this);
            }
            int top = CanvasRect.childCount - 1;
            if (skillBubble.gameObject.activeSelf && skillBubble.GetSiblingIndex() == top) top--;
            if (conversationPreview.transform.GetSiblingIndex() < top)
                conversationPreview.transform.SetSiblingIndex(top);
            conversationPreview.Show(preview.Interaction, CanvasRect.InverseTransformPoint(preview.Rect.position),
                automatic: incoming != null && preview == incoming);
        }
    }
}
