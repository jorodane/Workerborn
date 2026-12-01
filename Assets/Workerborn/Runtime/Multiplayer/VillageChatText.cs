using System.Linq;

namespace Workerborn
{
    internal static class VillageChatText
    {
        public const int MaximumLength = 240;

        internal static string CleanName(string name, string fallback)
        {
            if (string.IsNullOrWhiteSpace(name))
                return fallback;
            string text = new string(name.Where(c => !char.IsControl(c) && c != '<' && c != '>').Take(32).ToArray()).Trim();
            if (text.Length > 0 && char.IsHighSurrogate(text[text.Length - 1]))
                text = text.Substring(0, text.Length - 1);
            return text.Length > 0 ? text : fallback;
        }

        public static bool TryNormalize(string input, out string message)
        {
            message = null;
            if (string.IsNullOrWhiteSpace(input) || input.Length > MaximumLength)
                return false;
            foreach (char character in input)
                if (char.IsControl(character))
                    return false;
            message = input.Trim();
            return true;
        }
    }
}
