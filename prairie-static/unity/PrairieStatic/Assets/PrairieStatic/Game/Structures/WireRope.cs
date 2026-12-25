using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// A conductor that no longer hangs in a clean curve: broken, slack over a fallen pole, or lying in the ditch. A chain of points with fixed distances, pulled by weight
    /// and wind, stopped by the ground. Drawn aluminium remembers the drum it came on, so a free end curls. It runs in fixed steps from a start that
    /// follows from the break alone, so a loaded chase settles into the same tangle that a watched one does.
    /// </summary>
    internal sealed class WireRope
    {
        public const int N = WireBatch.Nodes; public const float Step = 1f / 120f;
        /// <summary>Drag on a metre of wire over its mass, for the square of the wind across it.</summary>
        const float Drag = 0.016f;
        readonly Vector3[] _p = new Vector3[N], _q = new Vector3[N]; readonly float[] _seg = new float[N], _two = new float[N], _four = new float[N], _floor = new float[N];
        public bool PinnedA, PinnedB, Asleep; public Vector3 A, B; public float Radius = 0.007f, Length; float _calm, _debt; int _tick; uint _seed; ITerrain _ground; int _curlFrom = N;

        public Vector3 this[int i] => _p[i];

        /// <summary>
        /// Lays the chain along the piece of an old curve between t0 and t1 of the parabola a, b, hang. length is what the piece really measures; a pinned end stays with its insulator, a free one curls.
        /// </summary>
        public void Lay(Vector3 a, Vector3 b, Vector3 hang, float t0, float t1, float length, bool pinnedA, bool pinnedB, float radius, uint seed, ITerrain ground, bool whip)
        {
            PinnedA = pinnedA; PinnedB = pinnedB; Radius = radius; Length = length; Asleep = false; _calm = _debt = 0f; _tick = 0; _seed = seed; _ground = ground; bool free = pinnedA != pinnedB; float sum = 0f;
            // Short links where the end is free, so that it can coil; long ones along the rest.
            for (int i = 0; i < N - 1; i++) { float s = pinnedA ? (float)i / (N - 2) : 1f - (float)i / (N - 2); _seg[i] = free ? Mathf.Lerp(1f, Mathf.Clamp(0.24f * (N - 1) / Mathf.Max(1f, length), 0.03f, 1f), Mathf.SmoothStep(0f, 1f, (s - 0.35f) / 0.35f)) : 1f; sum += _seg[i]; }
            for (int i = 0; i < N - 1; i++) _seg[i] *= length / sum; float at = 0f; float curl = 0.30f + 0.35f * SimRandom.Value01(seed, 3u);
            for (int i = 0; i < N; i++)
            {
                float t = Mathf.Lerp(t0, t1, at / length); _p[i] = Vector3.Lerp(a, b, t) + hang * (4f * t * (1f - t)); if (i < N - 1) at += _seg[i];
                float freeEnd = !free ? 0f : pinnedA ? (float)i / (N - 1) : 1f - (float)i / (N - 1), loose = Mathf.Clamp01((freeEnd - 0.62f) / 0.3f); _two[i] = _four[i] = 0f;
                if (i + 2 < N && loose > 0f) { float s = (_seg[i] + _seg[i + 1]) * 0.5f, r = Mathf.Lerp(2.5f, curl, loose); _two[i] = 2f * r * Mathf.Sin(Mathf.Min(1.5f, s / r)); if (i + 4 < N) _four[i] = 2f * r * Mathf.Sin(Mathf.Min(1.5f, 2f * s / r)); }
            }
            Vector3 along = (_p[N - 1] - _p[0]).normalized, side = Vector3.Cross(Vector3.up, along).normalized; if (side.sqrMagnitude < 0.5f) side = Vector3.right;
            for (int i = 0; i < N; i++)
            {
                float freeEnd = !free ? 0f : pinnedA ? (float)i / (N - 1) : 1f - (float)i / (N - 1); Vector3 v = Vector3.zero;
                // Let go under tension, the end springs back toward its pole and throws a loop.
                if (free && whip) v = along * ((pinnedA ? -1f : 1f) * 9f * freeEnd) + side * ((SimRandom.Value01(seed, 11u) - 0.5f) * 10f * freeEnd) + Vector3.up * (4f * freeEnd * SimRandom.Value01(seed, 12u));
                v += side * ((SimRandom.Value01(seed, (uint)(40 + i)) - 0.5f) * 0.8f) + Vector3.up * ((SimRandom.Value01(seed, (uint)(80 + i)) - 0.5f) * 0.4f); _q[i] = _p[i] - v * Step; _floor[i] = Ground(i);
            }
            A = _p[0]; B = _p[N - 1];
        }
        float Ground(int i) => _ground != null ? _ground.Height(_p[i].x, _p[i].z) + Radius : -1e6f;

        /// <summary>An insulator moved. A sleeping wire wakes.</summary>
        public void Pull(Vector3 a, Vector3 b) { if (PinnedA && (a - A).sqrMagnitude > 1e-6f || PinnedB && (b - B).sqrMagnitude > 1e-6f) { Asleep = false; _calm = 0f; } A = a; B = b; }

        /// <summary>Runs up to a number of steps toward the present. Returns true when anything moved.</summary>
        public bool Run(float dt, Vector3 wind, int most)
        {
            if (Asleep) return false; _debt = Mathf.Min(_debt + dt, 0.25f); bool any = false; while (_debt >= Step && most-- > 0) { _debt -= Step; Once(wind); any = true; } return any;
        }
        /// <summary>Straight to rest, for a chase that is loaded after the damage.</summary>
        public void Settle(int steps = 1500) { for (int i = 0; i < steps && !Asleep; i++) Once(Vector3.zero); Asleep = true; }

        void Once(Vector3 wind)
        {
            _tick++; float g = -9.81f * Step * Step, most = 0f; Vector3 along = B - A;
            for (int i = 0; i < N; i++)
            {
                Vector3 p = _p[i], v = p - _q[i]; bool down = p.y <= _floor[i] + 0.012f;
                if (down) { float hold = 0.55f; v.x *= hold; v.z *= hold; if (v.y < 0f) v.y = 0f; } else v *= 0.9975f;
                Vector3 rel = wind * Step - v; float speed = rel.magnitude / Step; if (!down) v += rel * (Drag * speed * Step); v.y += g; float m = v.sqrMagnitude; if (m > 0.25f) v *= 0.5f / Mathf.Sqrt(m); _q[i] = p; _p[i] = p + v;
            }
            if (PinnedA) _p[0] = A; if (PinnedB) _p[N - 1] = B;
            for (int it = 0; it < 14; it++)
            {
                if ((it & 1) == 0) for (int i = 0; i < N - 1; i++) Link(i, i + 1, _seg[i], 1f, true); else for (int i = N - 2; i >= 0; i--) Link(i, i + 1, _seg[i], 1f, true);
                if (it % 3 == 1) for (int i = 0; i + 2 < N; i++) { if (_two[i] > 0f) Link(i, i + 2, _two[i], 0.35f, false); if (_four[i] > 0f) Link(i, i + 4, _four[i], 0.12f, false); }
            }
            for (int i = 0; i < N; i++)
            {
                if ((i + _tick & 3) == 0) _floor[i] = Ground(i); if (_p[i].y < _floor[i]) _p[i].y = _floor[i]; float d = (_p[i] - _q[i]).sqrMagnitude; if (d > most) most = d;
            }
            _calm = most < 4e-7f ? _calm + Step : 0f; if (_calm > 0.35f || _tick > 120 * 40) Asleep = true;
        }
        /// <summary>stretchOnly: a wire can go slack but not get longer. A bent one resists both ways.</summary>
        void Link(int i, int j, float rest, float stiff, bool stretchOnly)
        {
            Vector3 d = _p[j] - _p[i]; float l = d.magnitude; if (l < 1e-6f || stretchOnly && l <= rest) return; float wi = i == 0 && PinnedA ? 0f : 1f, wj = j == N - 1 && PinnedB ? 0f : 1f, w = wi + wj; if (w == 0f) return;
            d *= (l - rest) / l * stiff / w; if (wi > 0f) _p[i] += d; if (wj > 0f) _p[j] -= d;
        }
        /// <summary>Longest stretch of any link over its length, for the tests.</summary>
        public float Stretch { get { float m = 0f; for (int i = 0; i < N - 1; i++) m = Mathf.Max(m, Vector3.Distance(_p[i], _p[i + 1]) / _seg[i]); return m; } }
        public void Show(WireBatch lines, int row) { for (int i = 0; i < N; i++) lines.Node(row, i, _p[i]); }
    }
}
