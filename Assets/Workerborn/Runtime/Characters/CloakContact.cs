using UnityEngine;

namespace Workerborn
{
    // A support is a lower bound on the displacement of the cloth. The arm
    // can push the cloth away but cannot pull it back as it withdraws.
    internal struct CloakContact
    {
        internal float Side, Back, Sweep, Turn;

        private static float Ease(float a, float b, float x) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        // P09 neutral chest space, in metres. Reflect by the arm's identity,
        // not the sign of the hand position (hands can cross the body).
        internal static CloakContact ForArm(int side, Vector3 elbow, Vector3 wrist, bool wrapped)
        {
            float lateral = side * elbow.x;
            float span = side * wrist.x;
            var forearm = (wrist - elbow).normalized;
            float outward = side * forearm.x;

            // The relaxed elbow is at (±.173, 1.051, -.029). The seam sits
            // outside the sleeve. A diagonal push can load both regions.
            float press = Mathf.Max(Mathf.InverseLerp(.173f, .278f, lateral), Ease(.178f, .27f, lateral))
                * Ease(.096f, .012f, elbow.z);
            float back = Ease(.04f, .112f, -elbow.z) * Ease(.05f, .145f, lateral);

            // Measure rotation at the elbow separately from translation.
            // A hanging forearm already points about 19 degrees outward.
            // A turn only catches the corresponding edge within its reach.
            float outside = Mathf.Min(Ease(.35f, .70f, outward), Ease(.232f, .32f, span));
            float rear = Mathf.Min(Ease(0, .383f, -forearm.z), Ease(.055f, .197f, -wrist.z))
                * Ease(.06f, .146f, span);
            float sweep = outside;
            if (wrapped)
            {
                // A full front must also let a bent arm pass forwards.
                // An open-sided cut already has clearance there.
                float front = Ease(.027f, .086f, wrist.z) * Ease(.18f, .416f, forearm.z);
                float lift = Mathf.Max(Ease(.969f, 1.145f, wrist.y), Ease(.307f, .49f, span));
                float level = Ease(1.095f, 1.231f, wrist.y) * Ease(.26f, .405f, span);
                float height = Mathf.Lerp(CloakDrape.Parted, CloakDrape.Shoulder, lift);
                sweep = Mathf.Max(front, outside) * Mathf.Lerp(height, 100f, level) * .01f;
                // The cuff meets the side before the hand lifts the front.
                float cuff = Ease(.213f, .266f, span) * Ease(.025f, .009f, wrist.z);
                press = Mathf.Max(press, .25f * cuff * Ease(.295f, .362f, outward) * (1 - back));
                // Part the front before rolling it behind the forearm.
                sweep = Mathf.Max(sweep, CloakDrape.Parted * .01f * Mathf.Min(1f, 1.35f * rear));
            }
            float open = Ease(CloakDrape.Gather * .01f, CloakDrape.Parted * .01f, sweep);
            press *= 1 - open;
            back *= 1 - .76f * rear;
            if (wrapped)
                rear = Mathf.Max(rear, .19f * outside * Ease(.042f, -.032f, wrist.z));
            return new CloakContact { Side = press, Back = back, Sweep = sweep, Turn = rear };
        }

        // Let go immediately. Integrate a separate fall for each fold until
        // it lands on the next support or reaches the resting cut.
        internal struct Motion
        {
            private CloakContact position, speed;

            internal CloakContact Step(CloakContact support, float seconds)
            {
                position.Side = Fall(position.Side, support.Side, ref speed.Side, seconds, .09f);
                position.Back = Fall(position.Back, support.Back, ref speed.Back, seconds, .10f);
                position.Sweep = Fall(position.Sweep, support.Sweep, ref speed.Sweep, seconds, .31f);
                position.Turn = Fall(position.Turn, support.Turn, ref speed.Turn, seconds, .16f);
                return position;
            }

            private static float Fall(float from, float floor, ref float speed, float dt, float travel)
            {
                float acceleration = 9.81f / travel;
                float next = from - dt * (speed + .5f * acceleration * dt);
                speed = next > floor ? speed + acceleration * dt : 0;
                return Mathf.Max(floor, next);
            }
        }
    }
}
