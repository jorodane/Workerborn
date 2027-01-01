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
                if (string.IsNullOrEmpty(Text)) return Text;
                if (string.IsNullOrEmpty(Action)) return Locale.Text(Text);
                string key = GameplayBindings.PrimaryKey(Action);
                return string.IsNullOrEmpty(key) ? Locale.Text(Text) : $"{Locale.Text(Text)}({key})";
            }
        }
        internal string EffectName, EffectTime;
        internal Sprite EffectIcon;
    }
}
