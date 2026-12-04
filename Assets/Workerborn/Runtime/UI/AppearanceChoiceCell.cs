using System;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // Static atlas cells rendered from P09's actual mesh and shape keys.
    // No preview camera, portrait RenderTexture, or duplicated live actor.
    public sealed class AppearanceChoiceCell : MonoBehaviour
    {
        [SerializeField] private AppearanceControl part;
        [SerializeField] private int value;
        [SerializeField] private Button button;
        [SerializeField] private RawImage preview;
        private static readonly Color Selected = new Color(.44f, .77f, .79f, 1f);
        private static readonly Color Normal = new Color(1f, .98f, .92f, 1f);

        internal AppearanceControl Part => part;
        internal int Value => value;

        internal bool Bind(Action<AppearanceControl, int> choose)
        {
            button ??= GetComponent<Button>();
            if (button == null)
                return false;
            button.targetGraphic ??= button.GetComponent<Graphic>();
            button.onClick ??= new Button.ButtonClickedEvent();
            if (part is AppearanceControl.Hair or AppearanceControl.Face or AppearanceControl.Expression)
            {
                preview ??= GetComponentInChildren<RawImage>(true);
                if (preview == null || preview.texture == null)
                    return false;
            }
            button.onClick.AddListener(() => choose(part, value));
            return button.targetGraphic != null;
        }

        internal void Refresh(CharacterLook look, bool enabled)
        {
            button.interactable = enabled && CharacterLook.Available(part, look);
            button.targetGraphic.color = look.ValueOf(part) == value ? Selected : Normal;
            if (preview == null)
                return;
            if (part == AppearanceControl.Hair)
            {
                int index = look.body * CharacterLook.HairCount + value - 1;
                preview.uvRect = Cell(index % 7, index / 7, 7, 4);
            }
            else
            {
                int face = part == AppearanceControl.Face ? value : look.face;
                int expression = part == AppearanceControl.Expression ? value : 0;
                preview.uvRect = Cell(expression, look.body * CharacterLook.FaceCount + face - 1, 10, 6);
            }
        }

        private Rect Cell(int x, int y, int columns, int rows)
        {
            // Inset half a texel to prevent the adjacent portrait bleeding.
            float sx = 1f / columns, sy = 1f / rows;
            float dx = .5f / preview.texture.width, dy = .5f / preview.texture.height;
            return new Rect(x * sx + dx, 1f - (y + 1) * sy + dy, sx - dx * 2f, sy - dy * 2f);
        }
    }
}
