using UnityEngine;

namespace Workerborn
{
    internal sealed class UiHoverHint : MonoBehaviour
    {
        internal string Text, Action;
        internal string Caption
        {
            get
            {
                if (string.IsNullOrEmpty(Action) || string.IsNullOrEmpty(Text)) return Text;
                string key = GameplayBindings.PrimaryKey(Action);
                return string.IsNullOrEmpty(key) ? Locale.Text(Text) : $"{Locale.Text(Text)}({key})";
            }
        }
        internal string EffectName, EffectTime;
        internal Sprite EffectIcon;
    }
}
