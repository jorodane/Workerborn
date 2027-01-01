using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    // The panel is a child of the journal button. Its transparent left padding
    // bridges the gap so crossing to a section does not exit the button.
    internal sealed class JournalFlyout : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal GameObject Panel;
        public void OnPointerEnter(PointerEventData data) => Panel.SetActive(true);
        public void OnPointerExit(PointerEventData data) => Close();
        private void OnDisable() => Close();
        internal void Close()
        {
            if (Panel != null) Panel.SetActive(false);
        }
    }
}
