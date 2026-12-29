using System;
using System.Collections.Generic;

namespace Workerborn
{
    // The keys are fixed to the landscape, never to the camera or an actor.
    // Only compressed cells need history. The GPU sees a window onto them.
    internal sealed class GroundPressure
    {
        internal const int Size = 512;
        internal const float Cell = 1f / 64f;
        private struct Load
        {
            internal FootingSurface Ground;
            internal float Strength, End, Recovery;
            internal float At(float time) => Strength * Math.Clamp((End - time) / Recovery, 0f, 1f);
        }

        private static readonly byte MudDepth = (byte)MathF.Round(
            255f * FootContact.Depth(FootingSurface.Mud) / FootContact.Depth(FootingSurface.Snow));
        private readonly Dictionary<(int x, int z), Load> cells = new();
        private readonly List<(int, int)> expired = new();
        internal bool Active => cells.Count != 0;
        internal static int Index(float metres) => (int)MathF.Round(metres / Cell);
        internal float Compression(float x, float z, FootingSurface surface, float time) =>
            cells.TryGetValue((Index(x), Index(z)), out var load) && load.Ground == surface ? load.At(time) : 0f;

        internal void Press(float heelX, float heelZ, float toeX, float toeZ, float heel, float toe,
            float scale, bool left, FootingSurface surface, float time, float life)
        {
            float dx = toeX - heelX, dz = toeZ - heelZ;
            float length = MathF.Sqrt(dx * dx + dz * dz);
            if (FootContact.Depth(surface) <= 0f || Math.Max(heel, toe) <= 0f || length < .04f || life <= 0f) return;
            dx /= length;
            dz /= length;
            float cx = (heelX + toeX) * .5f, cz = (heelZ + toeZ) * .5f;
            scale = Math.Clamp(scale, .65f, 1.55f);
            // Skin probes sit at 9% and 91% along the boot. As the heel
            // lifts, use its projected length rather than a horizontal sole.
            float projected = Math.Clamp(length / .164f, .4f, scale);
            int span = (int)MathF.Ceiling(.13f * scale / Cell);
            int ox = Index(cx), oz = Index(cz);
            for (int z = oz - span; z <= oz + span; z++)
            for (int x = ox - span; x <= ox + span; x++)
            {
                float rx = x * Cell - cx, rz = z * Cell - cz;
                float u = (rx * dz - rz * dx) * (left ? 1f : -1f) / scale;
                float v = (rx * dx + rz * dz) / projected;
                float distance = FootContact.SoleDistance(u, v);
                if (distance >= .01f) continue;
                float t = Math.Clamp((v + .05f) * 10f, 0f, 1f);
                float pressure = (heel + (toe - heel) * t) * Math.Clamp((.01f - distance) / .024f, 0f, 1f);
                Deposit(x, z, pressure, surface, time, life);
            }
        }

        // A boot can swing without ever clearing the powder. Sweep the shin's
        // surface intersection so the channel stays continuous at low FPS.
        internal void SweepSnow(float x0, float z0, float x1, float z1, float load, float scale, float time, float life)
        {
            if (load <= 0f || life <= 0f) return;
            float dx = x1 - x0, dz = z1 - z0;
            float span = dx * dx + dz * dz;
            if (span > .6f * .6f)
            {
                x0 = x1;
                z0 = z1;
                span = dx = dz = 0f;
            }
            float radius = .115f * Math.Clamp(scale, .65f, 1.55f);
            int left = Index(Math.Min(x0, x1) - radius), right = Index(Math.Max(x0, x1) + radius);
            int back = Index(Math.Min(z0, z1) - radius), front = Index(Math.Max(z0, z1) + radius);
            for (int z = back; z <= front; z++)
            for (int x = left; x <= right; x++)
            {
                float a = x * Cell - x0, b = z * Cell - z0;
                float t = span > 0 ? Math.Clamp((a * dx + b * dz) / span, 0, 1) : 0f;
                a -= dx * t;
                b -= dz * t;
                float profile = Math.Max(0, 1f - (a * a + b * b) / (radius * radius));
                Deposit(x, z, profile * profile * load, FootingSurface.Snow, time, life);
            }
        }

        private void Deposit(int x, int z, float pressure, FootingSurface surface, float time, float life)
        {
            if (pressure <= .005f) return;
            var key = (x, z);
            if (cells.TryGetValue(key, out var old) && old.Ground == surface && old.At(time) > pressure)
                return;
            cells[key] = new Load { Ground = surface, Strength = pressure, End = time + life, Recovery = life * .4f };
        }

        // RG holds compression and remaining compressible depth relative to fresh snow.
        internal void Write(byte[] pixels, int x0, int z0, float time, Func<int, int, float> snowAt)
        {
            Array.Clear(pixels, 0, pixels.Length);
            expired.Clear();
            foreach (var entry in cells)
            {
                var (x, z) = entry.Key;
                float pressure = entry.Value.At(time);
                bool snow = entry.Value.Ground == FootingSurface.Snow;
                float depth = snow ? snowAt(x, z) : 0f;
                if (pressure <= 0 || snow && depth <= 0)
                {
                    expired.Add(entry.Key);
                    continue;
                }
                x -= x0;
                z -= z0;
                if ((uint)x >= Size || (uint)z >= Size) continue;
                int i = (z * Size + x) * 2;
                pixels[i] = (byte)(pressure * 255f + .5f);
                pixels[i + 1] = snow ? (byte)(depth * 255f + .5f) : MudDepth;
            }
            foreach (var key in expired) cells.Remove(key);
        }
    }

    // R/G store the horizontal bend vector, B the signed water height.
    // Keep two time levels for the damped wave equation, independent of FPS.
    internal sealed class SurfaceFlow
    {
        internal const int Size = 256;
        internal const float Cell = 3f / 32f;
        internal const float Step = 1f / 30f;
        private struct Sample
        {
            internal float X, Z, Height, Previous;
        }
        private readonly Sample[] samples = new Sample[Size * Size];
        private readonly float[] next = new float[Size * Size];
        internal readonly byte[] Pixels = new byte[Size * Size * 4];
        internal int X0 { get; private set; }
        internal int Z0 { get; private set; }
        private float remainder, waves, grass;
        internal bool Active => waves > 0 || grass > 0;

        // Move by whole texels and clear newly exposed strips. A teleport
        // never wraps an old splash onto a different part of the map.
        internal void Centre(float x, float z)
        {
            int cx = (int)MathF.Round(x / Cell), cz = (int)MathF.Round(z / Cell);
            int dx = cx - (X0 + Size / 2), dz = cz - (Z0 + Size / 2);
            if (Math.Abs(dx) < 16 && Math.Abs(dz) < 16) return;
            X0 += dx;
            Z0 += dz;
            if (!Active || Math.Abs(dx) >= Size || Math.Abs(dz) >= Size)
            {
                Array.Clear(samples, 0, samples.Length);
                return;
            }
            int width = Size - Math.Abs(dx);
            for (int row = 0; row < Size; row++)
            {
                int target = dz >= 0 ? row : Size - 1 - row;
                int source = target + dz;
                int offset = target * Size;
                if ((uint)source >= Size)
                {
                    Array.Clear(samples, offset, Size);
                    continue;
                }
                Array.Copy(samples, source * Size + Math.Max(0, dx), samples, offset + Math.Max(0, -dx), width);
                Array.Clear(samples, offset + (dx >= 0 ? width : 0), Size - width);
            }
        }

        internal void Disturb(float x, float z, float bendX, float bendZ, float splash)
        {
            float u = x / Cell - X0, v = z / Cell - Z0;
            if (u < 2 || v < 2 || u >= Size - 2 || v >= Size - 2) return;
            if (splash != 0) waves = 3f;
            if (bendX != 0 || bendZ != 0) grass = 1.8f;
            for (int j = (int)v - 2; j <= (int)v + 2; j++)
            for (int i = (int)u - 2; i <= (int)u + 2; i++)
            {
                float d2 = (i - u) * (i - u) + (j - v) * (j - v);
                float weight = Math.Max(0, 1 - d2 * .2f);
                ref Sample s = ref samples[j * Size + i];
                s.X = Math.Clamp(s.X + bendX * weight, -1f, 1f);
                s.Z = Math.Clamp(s.Z + bendZ * weight, -1f, 1f);
                s.Height = Math.Clamp(s.Height - splash * Math.Max(0, 1 - d2 * .55f), -1f, 1f);
            }
        }

        internal bool Advance(float dt)
        {
            if (!Active) return false;
            remainder += Math.Min(dt, .2f);
            if (remainder < Step) return false;
            while (remainder >= Step)
            {
                remainder -= Step;
                waves -= Step;
                grass -= Step;
                if (waves > 0)
                {
                    for (int z = 1; z < Size - 1; z++)
                    for (int i = z * Size + 1; i < (z + 1) * Size - 1; i++)
                    {
                        ref Sample s = ref samples[i];
                        float laplacian = samples[i - 1].Height + samples[i + 1].Height +
                            samples[i - Size].Height + samples[i + Size].Height - 4 * s.Height;
                        next[i] = s.Height + .92f * (s.Height - s.Previous) + .34f * laplacian;
                    }
                }
                for (int i = 0; i < samples.Length; i++)
                {
                    ref Sample s = ref samples[i];
                    s.Previous = waves > 0 ? s.Height : 0;
                    s.Height = waves > 0 ? next[i] : 0;
                    s.X *= grass > 0 ? .88f : 0;
                    s.Z *= grass > 0 ? .88f : 0;
                }
            }
            for (int i = 0; i < samples.Length; i++)
            {
                ref Sample s = ref samples[i];
                Pixels[4 * i] = Encode(s.X);
                Pixels[4 * i + 1] = Encode(s.Z);
                Pixels[4 * i + 2] = Encode(s.Height);
            }
            return true;
        }

        private static byte Encode(float v) => (byte)(128 + Math.Clamp((int)MathF.Round(v * 127f), -127, 127));
    }
}
