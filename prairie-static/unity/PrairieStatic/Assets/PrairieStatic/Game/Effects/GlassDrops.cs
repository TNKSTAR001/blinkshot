using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>What moves water about on a pane at one moment. Directions are on the pane: x along its u axis, y up the glass.</summary>
    public struct GlassForces
    {
        /// <summary>Pull along the glass, m/s2 (gravity and whatever the vehicle does), and air rushing over it, m/s.</summary>
        public Vector2 Pull, Air;
        /// <summary>How the air fans out to the sides: extra sideways speed per metre from the middle, m/s.</summary>
        public float Fan;
        /// <summary>Water arriving, mm of depth per second, and how much the glass trembles, 0..1.</summary>
        public float Rain, Shake;
    }

    /// <summary>
    /// The drops on one pane that are big enough to be followed. Rain collects cell by cell; where enough has gathered a drop stands, grows, and lets go once pull and air beat the grip of the glass. On its
    /// way it drinks what it meets, loses a little to its track, and joins others it touches. Steps are fixed at 60 per second of simulation time and every choice comes from a counter, so the
    /// same seconds look the same at any frame rate. Lengths are metres, volumes cubic millimetres (a drop of radius r mm holds about r cubed).
    /// </summary>
    public sealed class GlassDrops
    {
        public struct Drop
        {
            public float X, Y, Radius, Vx, Vy, Seed;
            /// <summary>Where it stood when it was last drawn, for the track it leaves.</summary>
            public float FromX, FromY;
            /// <summary>0 round and still .. 1 drawn out; seconds since it formed.</summary>
            public float Lean, Age; public bool Runs;
        }

        public const float Step = 1f / 60f; public const int Capacity = 150; const int Columns = 40, Rows = 20;
        const float Grip = 4.4e-5f, Thick = 3.0e-4f, Push = 5.2e-5f;   // m3/s2, m2/s, m: tuned so that 2.6 mm lets go on a parked car and 4 mm turns round near 25 m/s
        public readonly Drop[] Drops = new Drop[Capacity]; public int Count;
        /// <summary>Mean depth of the water no drop has taken up yet, mm. Beyond about 0.12 mm the pane runs with it.</summary>
        public float Film { get; private set; }
        /// <summary>Water a blade is pushing along, mm3.</summary>
        public readonly float[] Pushed = new float[2];

        readonly float[] _wet = new float[Columns * Rows], _left = new float[Rows], _right = new float[Rows]; float _x0, _y0, _w = 1f, _h = 0.6f, _cellArea; uint _seed, _count; int _place;

        /// <summary>area: the pane's rectangle in its own metres. left and right give its outline per row from the bottom, or null for a rectangle.</summary>
        public void Reset(Rect area, float[] left, float[] right, uint seed)
        {
            _x0 = area.xMin; _y0 = area.yMin; _w = Mathf.Max(area.width, 0.05f); _h = Mathf.Max(area.height, 0.05f); _cellArea = _w * _h * 1e6f / (Columns * Rows); _seed = seed; _count = 0; _place = 0; Count = 0; Pushed[0] = Pushed[1] = 0f;
            for (int r = 0; r < Rows; r++) { int k = left != null ? Mathf.Min(left.Length - 1, r * left.Length / Rows) : 0; _left[r] = left != null ? left[k] : area.xMin; _right[r] = right != null ? right[k] : area.xMax; }
            for (int i = 0; i < _wet.Length; i++) _wet[i] = 0f; Film = 0f;
        }

        /// <summary>Puts the pane into the state it would be in after a while in this weather, for a loaded save or a change of seat.</summary>
        public void Settle(in GlassForces f, float wet)
        {
            for (int i = 0; i < _wet.Length; i++) _wet[i] = wet * 0.10f * Chance(); GlassForces g = f; g.Rain = Mathf.Max(f.Rain, wet * 0.01f); int steps = Mathf.RoundToInt(180f * Mathf.Clamp01(wet * 2f)); for (int i = 0; i < steps; i++) Advance(g);
            for (int i = 0; i < Count; i++) { Drops[i].FromX = Drops[i].X; Drops[i].FromY = Drops[i].Y; }
        }

        float Chance() => SimRandom.Value01(_seed, _count++);
        int Row(float y) => Mathf.Clamp((int)((y - _y0) / _h * Rows), 0, Rows - 1);
        int Cell(float x, float y) => Mathf.Clamp((int)((x - _x0) / _w * Columns), 0, Columns - 1) + Row(y) * Columns;
        bool Inside(float x, float y) { if (y < _y0 || y > _y0 + _h) return false; int r = Row(y); return x > _left[r] && x < _right[r]; }

        /// <summary>One sixtieth of a second.</summary>
        public void Advance(in GlassForces f)
        {
            // Rain falls evenly; what the drops leave behind drains and dries slowly.
            float add = f.Rain * Step, sum = 0f; for (int i = 0; i < _wet.Length; i++) { float w = _wet[i] + add; if (w > 0.12f) w -= (w - 0.12f) * 0.03f; w *= 0.99985f; _wet[i] = w; sum += w; } Film = sum / _wet.Length;
            // A few cells a step are looked at in turn. One that holds enough makes a drop.
            for (int n = 0; n < 24; n++)
            {
                _place = (_place + 331) % _wet.Length; float ripe = 0.030f + 0.035f * SimRandom.Value01(_seed ^ 77u, (uint)_place); if (_wet[_place] < ripe || Count >= Capacity - 12) continue;
                float x = _x0 + (_place % Columns + Chance()) * _w / Columns, y = _y0 + (_place / Columns + Chance()) * _h / Rows, volume = _wet[_place] * _cellArea * (0.35f + 0.5f * Chance()); if (!Inside(x, y)) continue;
                _wet[_place] -= volume / _cellArea; Spawn(x, y, Mathf.Pow(volume, 1f / 3f));
            }
            for (int i = 0; i < Count; i++) { ref Drop d = ref Drops[i]; Move(ref d, f); if (!Inside(d.X, d.Y)) Remove(i--); }
            Join();
        }

        void Spawn(float x, float y, float millimetres)
        {
            if (Count >= Capacity) return; Drops[Count++] = new Drop { X = x, Y = y, FromX = x, FromY = y, Radius = Mathf.Clamp(millimetres, 0.8f, 8f) * 0.001f, Seed = Chance() };
        }
        void Remove(int i) { Drops[i] = Drops[--Count]; }

        void Move(ref Drop d, in GlassForces f)
        {
            d.Age += Step; float r = d.Radius, ax = f.Air.x + f.Fan * d.X, ay = f.Air.y, air = Mathf.Sqrt(ax * ax + ay * ay), push = Push * air / r, px = f.Pull.x + ax * push, py = f.Pull.y + ay * push;
            // The glass is not equally clean everywhere: the same places hold drops back and turn them aside every time.
            float gripNoise = Noise(d.X * 31f, d.Y * 31f), turnNoise = Noise(d.X * 55f + 9f, d.Y * 34f - 5f) - 0.5f, force = Mathf.Sqrt(px * px + py * py), hold = Grip * (0.62f + 0.85f * gripNoise) * (1f - 0.45f * f.Shake) * (d.Runs ? 0.55f : 1f), drive = force * r * r - hold;
            if (drive <= 0f || force < 1e-3f) { d.Vx *= 0.75f; d.Vy *= 0.75f; if (d.Vx * d.Vx + d.Vy * d.Vy < 1e-6f) d.Runs = false; d.Lean += ((d.Runs ? 0.5f : 0.12f) - d.Lean) * 0.12f; }
            else
            {
                float speed = Mathf.Min(drive / Thick, 1.6f), ux = px / force, uy = py / force, turn = turnNoise * 1.7f, vx = (ux - uy * turn) * speed, vy = (uy + ux * turn) * speed; d.Vx += (vx - d.Vx) * 0.22f; d.Vy += (vy - d.Vy) * 0.22f; d.Runs = true;
                d.Lean += (Mathf.Clamp01(0.35f + speed * 2.5f) - d.Lean) * 0.15f;
            }
            float dx = d.Vx * Step, dy = d.Vy * Step, path = Mathf.Sqrt(dx * dx + dy * dy); d.X += dx; d.Y += dy; if (path < 1e-6f) return;
            // It drinks the water it runs over and leaves a thread behind.
            int c = Cell(d.X, d.Y); float mm = r * 1000f, volume = mm * mm * mm, taken = Mathf.Min(_wet[c] * _cellArea, path * 1000f * 2f * mm * _wet[c] * 1.3f), lost = path * 1000f * (0.010f * mm * mm + (mm > 6f ? (mm - 6f) * 1.5f : 0f)); _wet[c] -= taken / _cellArea;
            volume = Mathf.Max(volume + taken - lost, 0.3f); d.Radius = Mathf.Pow(volume, 1f / 3f) * 0.001f;
        }

        void Join()
        {
            for (int i = 0; i < Count; i++)
            {
                Drop a = Drops[i];
                for (int k = i + 1; k < Count; k++)
                {
                    float dx = Drops[k].X - a.X; if (dx > 0.014f || dx < -0.014f) continue; float dy = Drops[k].Y - a.Y, touch = (a.Radius + Drops[k].Radius) * 0.85f; if (dx * dx + dy * dy > touch * touch) continue;
                    // The heavier one keeps its place; what the other brings speeds it up.
                    Drop b = Drops[k], big = a.Radius >= b.Radius ? a : b, small = a.Radius >= b.Radius ? b : a; float vb = big.Radius * big.Radius * big.Radius, vs = small.Radius * small.Radius * small.Radius, share = vs / (vb + vs);
                    big.X += (small.X - big.X) * share; big.Y += (small.Y - big.Y) * share; big.Vx += (small.Vx - big.Vx) * share; big.Vy += (small.Vy - big.Vy) * share; big.Radius = Mathf.Min(Mathf.Pow(vb + vs, 1f / 3f), 0.0085f); big.Runs |= small.Runs; a = big; Drops[i] = a; Remove(k--);
                }
            }
        }

        /// <summary>A blade has gone from one angle to another (radians, counter-clockwise from +u). It takes everything in its sector with it.</summary>
        public void Wipe(int blade, Vector2 pivot, float inner, float outer, float from, float to)
        {
            float low = Mathf.Min(from, to), wide = Mathf.Abs(to - from); if (wide < 1e-5f) return; float load = 0f;
            for (int i = 0; i < Count; i++) if (Within(Drops[i].X - pivot.x, Drops[i].Y - pivot.y, inner, outer, low, wide)) { float mm = Drops[i].Radius * 1000f; load += mm * mm * mm; Remove(i--); }
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Columns; c++)
                    if (Within(_x0 + (c + 0.5f) * _w / Columns - pivot.x, _y0 + (r + 0.5f) * _h / Rows - pivot.y, inner, outer, low, wide)) { ref float w = ref _wet[c + r * Columns]; load += w * 0.9f * _cellArea; w *= 0.1f; }
            Pushed[blade & 1] = Mathf.Min(Pushed[blade & 1] + load, 6000f);
        }
        static bool Within(float x, float y, float inner, float outer, float low, float wide) { float rr = x * x + y * y; if (rr < inner * inner || rr > outer * outer) return false; float a = Mathf.Atan2(y, x) - low; a -= 6.2831853f * Mathf.Floor(a / 6.2831853f); return a <= wide; }

        /// <summary>The blade turned round: the water it pushed stays behind as a line and soon breaks into drops, most of them near its tip.</summary>
        public void Release(int blade, Vector2 pivot, float inner, float outer, float angle)
        {
            float load = Pushed[blade & 1] * 0.5f; Pushed[blade & 1] = 0f; int n = Mathf.Min(12, (int)(load / 30f)); float cx = Mathf.Cos(angle), cy = Mathf.Sin(angle);
            for (int i = 0; i < n; i++) { float t = Mathf.Sqrt(Chance()), at = Mathf.Lerp(inner, outer, t) + 0.004f * Chance(), x = pivot.x + cx * at, y = pivot.y + cy * at; if (Inside(x, y)) Spawn(x, y, Mathf.Pow(Mathf.Clamp(load / n, 12f, 110f) * (0.4f + Chance()), 1f / 3f)); }
        }

        /// <summary>Smooth fixed pattern on the glass, 0..1.</summary>
        float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y); float fx = x - ix, fy = y - iy; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(At(ix, iy), At(ix + 1, iy), fx), Mathf.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), fx), fy);
        }
        float At(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263) ^ _seed; h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
    }
}
