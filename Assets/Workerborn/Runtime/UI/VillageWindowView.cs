using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public class VillageWindowView : MonoBehaviour
    {
        [SerializeField]
        private string windowId;
        [SerializeField]
        private Button closeButton;
        [SerializeField]
        private WindowDragHandle dragHandle;
        [SerializeField]
        private Button minimizeButton;
        [SerializeField]
        private GameObject windowBody;
        private float expandedHeight;
        private CanvasGroup bodyInput;
        private WindowTransition transition;
        private bool embedded;
        protected VillagePrototype Game;
        protected VillageHud Hud;
        public string Id => windowId;
        public RectTransform Rect => (RectTransform)transform;
        internal bool HasSavedPosition => dragHandle != null && dragHandle.HasSavedPosition;
        internal bool IsFloating => !embedded && dragHandle != null && Id != "tooltip";
        internal bool IsClosing => transition != null && transition.IsClosing;
        internal bool IsOpen => gameObject.activeInHierarchy && !IsClosing;

        protected void ConfigureWindow(string id, Button close)
        {
            windowId = id;
            closeButton = close;
        }

        internal void EmbedPanel()
        {
            embedded = true;
            if (closeButton != null) closeButton.gameObject.SetActive(false);
            if (minimizeButton != null) minimizeButton.gameObject.SetActive(false);
            if (dragHandle != null) dragHandle.enabled = false;
            if (windowBody != null) windowBody.SetActive(true);
        }

        public virtual void Bind(VillagePrototype game, VillageHud hud)
        {
            Game = game;
            Hud = hud;
            expandedHeight = Rect.sizeDelta.y;
            transition = GetComponent<WindowTransition>();
            if (windowBody != null)
                bodyInput = windowBody.GetComponent<CanvasGroup>();
            if (minimizeButton != null && windowBody != null)
                minimizeButton.onClick.AddListener(() => SetBodyExpanded(!windowBody.activeSelf));
            if (IsFloating)
                dragHandle.Bind(Rect, Id == "inventory" ? "inventory-top" : Id);
            if (closeButton != null)
            {
                if (!embedded) TrailArt.Close(closeButton, hud.Library, Id == "journal");
                closeButton.onClick.AddListener(() => hud.CloseWindow(Id));
            }
        }

        public virtual void Refresh()
        {
        }

        protected internal static void DisableButtonSelection(Button button)
        {
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
        }

        internal void SetBodyInputEnabled(bool enabled)
        {
            if (bodyInput == null)
                return;
            bodyInput.interactable = enabled;
            bodyInput.blocksRaycasts = enabled;
        }

        private void SetBodyExpanded(bool expanded)
        {
            windowBody.SetActive(expanded);
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, expanded ? expandedHeight : 30f);
            WindowDragHandle.KeepOnScreen(Rect);
        }

        internal void PlayOpening() => transition?.PlayOpening();

        protected void SetOpeningOrigin(Vector2? offset) => transition?.SetMotionOrigin(offset);

        internal void Hide(bool animate)
        {
            dragHandle?.FinishDrag();
            if (!(animate && transition != null && transition.PlayClosing()))
                gameObject.SetActive(false);
        }

        protected void SetExpandedHeight(float height)
        {
            if (expandedHeight == height)
                return;
            expandedHeight = height;
            if (windowBody != null && !windowBody.activeSelf)
                return;
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            if (IsFloating)
                WindowDragHandle.KeepOnScreen(Rect);
        }
    }
}
