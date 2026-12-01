using System;

namespace Workerborn
{
    internal enum ConversationGesture { None, Wave, Nod, Talk, Point }

    [Serializable]
    public struct CharacterEmote
    {
        internal const float MaximumSeconds = 4f;
        public int id;
        public int gesture;
        public float seconds;
        public float elapsed;
        public float x, y, z;

        internal CharacterEmote Validated()
        {
            if (id <= 0 || gesture is <= (int)ConversationGesture.None or > (int)ConversationGesture.Point ||
                !float.IsFinite(seconds) || seconds <= 0f || !float.IsFinite(elapsed))
                return default;
            var result = this;
            result.seconds = Math.Min(seconds, MaximumSeconds);
            result.elapsed = Math.Max(0f, elapsed);
            if (result.elapsed >= result.seconds)
                return default;
            if (gesture == (int)ConversationGesture.Point)
            {
                if (!ValidCoordinate(x) || !ValidCoordinate(y) || !ValidCoordinate(z))
                    return default;
            }
            else
                result.x = result.y = result.z = 0f;
            return result;
        }

        private static bool ValidCoordinate(float value) => float.IsFinite(value) && Math.Abs(value) <= 10000f;
    }
}
