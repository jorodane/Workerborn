using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private readonly List<ConversationThoughtView> conversationThoughts = new List<ConversationThoughtView>();
        private ConversationThoughtView hoveredThought;
        private ConversationPreviewView conversationPreview;

        internal void TrackConversation(ConversationInteraction interaction)
        {
            if (interaction.Partner == null)
                return;
            var layer = pickupNames != null ? pickupNames.transform : transform;
            AddThought(interaction.Initiator);
            AddThought(interaction.Partner);

            void AddThought(HarvestWorker owner)
            {
                var thought = Instantiate(library.ConversationThought, layer);
                thought.Bind(this, owner, interaction);
                thought.gameObject.SetActive(false);
                conversationThoughts.Add(thought);
            }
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
            for (int i = conversationThoughts.Count - 1; i >= 0; i--)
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
                var layer = (RectTransform)thought.transform.parent;
                if (game.IsWorldTransitioning || owner.ObservedConversation != interaction ||
                    !owner.isActiveAndEnabled || !other.isActiveAndEnabled ||
                    owner.Actor == null || !game.SharesMap(other.StandingPosition) ||
                    !PickupNames.TryProject(game, layer, owner.StandingPosition, owner.Actor.NamePosition, out var point, out float depth))
                {
                    thought.gameObject.SetActive(false);
                    continue;
                }

                float spacing = thought.Rect.rect.width * .5f + 20f;
                bool onLeft = owner == interaction.Initiator;
                if (other.Actor != null && PickupNames.TryProject(game, layer, other.StandingPosition, other.Actor.NamePosition,
                    out var otherPoint, out _) && Mathf.Abs(otherPoint.x - point.x) > 1f)
                    onLeft = otherPoint.x > point.x;
                point += new Vector2(onLeft ? -spacing : spacing, -24f);
                Rect bounds = layer.rect;
                float radius = thought.Rect.rect.width * .5f;
                point.x = Mathf.Clamp(point.x, bounds.xMin + radius, bounds.xMax - radius);
                point.y = Mathf.Clamp(point.y, bounds.yMin + radius, bounds.yMax - radius);
                thought.Place(point);
                pickupNames?.IncludeDepth(thought.transform, depth - .001f);
            }

            if (hoveredThought == null || !hoveredThought.isActiveAndEnabled)
                return;
            if (conversationPreview == null)
            {
                conversationPreview = Instantiate(library.ConversationPreview, CanvasRect);
                conversationPreview.Bind(game, this);
            }
            if (conversationPreview.transform.GetSiblingIndex() != CanvasRect.childCount - 1)
                conversationPreview.transform.SetAsLastSibling();
            conversationPreview.Show(hoveredThought.Interaction, CanvasRect.InverseTransformPoint(hoveredThought.Rect.position));
        }
    }
}
