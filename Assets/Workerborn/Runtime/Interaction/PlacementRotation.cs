using System;

namespace Workerborn
{
    internal struct PlacementRotation
    {
        private const double Delay = .2;
        private int direction;
        private double pressedAt;
        private float origin;
        internal float Yaw { get; private set; }

        internal void Update(double now, bool leftDown, bool rightDown, bool leftHeld, bool rightHeld)
        {
            if ((leftDown || leftHeld) && (rightDown || rightHeld))
            {
                direction = 0;
                return;
            }
            if (leftDown || rightDown)
            {
                direction = leftDown ? -1 : 1;
                pressedAt = now;
                origin = Yaw;
            }
            if (direction == 0) return;
            bool released = !(direction < 0 ? leftHeld : rightHeld);
            double elapsed = now - pressedAt;
            if (elapsed > Delay)
                Yaw = Wrap(origin + direction * (elapsed - Delay) * 90);
            else if (released)
                Yaw = Wrap(direction * 45 * (Math.Floor(direction * origin / 45d) + 1));
            if (released) direction = 0;
        }

        private static float Wrap(double angle) => (float)((angle % 360 + 360) % 360);
    }
}
