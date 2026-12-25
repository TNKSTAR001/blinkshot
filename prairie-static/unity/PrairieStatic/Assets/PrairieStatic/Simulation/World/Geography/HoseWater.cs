using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// Water put down by hose or tanker, in 4 m squares that exist only where some was poured. A square remembers when it was last watered;
    /// how much has soaked in or dried since is worked out when somebody asks, so old puddles cost nothing.
    /// </summary>
    public sealed class HoseWater
    {
        const float Size = 4f, SoakTime = 420f, DryTime = 9000f;
        struct Square { public int X, Z, Next; /// <summary>mm on the surface, mm soaked in, and the time both were true.</summary>
            public float Film, Soaked; public double At; }
        Square[] _s = new Square[64]; int _count; readonly int[] _bucket = new int[256];
        public HoseWater() { Clear(); }
        public bool Any => _count > 0;
        void Clear() { _count = 0; Array.Fill(_bucket, -1); }
        static int Hash(int x, int z) => (int)((unchecked((uint)x * 73856093u) ^ unchecked((uint)z * 19349663u)) * 2654435769u >> 24);
        int Find(int x, int z) { int i = _bucket[Hash(x, z)]; while (i >= 0 && (_s[i].X != x || _s[i].Z != z)) i = _s[i].Next; return i; }
        static void Age(ref Square q, double now) { float dt = (float)Math.Max(0.0, now - q.At); if (dt <= 0f) return; float left = q.Film * MathF.Exp(-dt / SoakTime); q.Soaked = (q.Soaked + 0.8f * (q.Film - left)) * MathF.Exp(-dt / DryTime); q.Film = left; q.At = now; }

        public void Add(float x, float z, float litres, float radius, double now)
        {
            if (!(litres > 0f) || float.IsNaN(x + z) || MathF.Abs(x) > 1e6f || MathF.Abs(z) > 1e6f) return; radius = MathX.Clamp(radius, 0.5f, 60f); float r = radius + 0.5f * Size; int x0 = Floor(x - r), x1 = Floor(x + r), z0 = Floor(z - r), z1 = Floor(z + r); float sum = 0f;
            for (int j = z0; j <= z1; j++) for (int i = x0; i <= x1; i++) sum += Share(i, j, x, z, r); if (sum <= 0f) return;
            for (int j = z0; j <= z1; j++) for (int i = x0; i <= x1; i++)
            {
                float w = Share(i, j, x, z, r); if (w <= 0f) continue; int k = Find(i, j); if (k < 0) { if (_count == _s.Length) Array.Resize(ref _s, _count * 2); k = _count++; int h = Hash(i, j); _s[k] = new Square { X = i, Z = j, Next = _bucket[h], At = now }; _bucket[h] = k; }
                Age(ref _s[k], now); float mm = litres * w / sum / (Size * Size), room = MathF.Max(0f, 6f - _s[k].Film); _s[k].Film += MathF.Min(mm, room); _s[k].Soaked = MathF.Min(30f, _s[k].Soaked + 0.5f * MathF.Max(0f, mm - room)); // more than 6 mm runs off
            }
        }
        static int Floor(float v) => (int)MathF.Floor(v / Size);
        static float Share(int i, int j, float x, float z, float r) { float dx = (i + 0.5f) * Size - x, dz = (j + 0.5f) * Size - z, d = MathF.Sqrt(dx * dx + dz * dz); return MathX.Saturate((r - d) / Size); }

        /// <summary>mm lying on the surface and mm in the top soil, blended between squares.</summary>
        public void Read(float x, float z, double now, out float film, out float soaked)
        {
            film = soaked = 0f; if (_count == 0 || float.IsNaN(x + z) || MathF.Abs(x) > 1e6f || MathF.Abs(z) > 1e6f) return; float u = x / Size - 0.5f, v = z / Size - 0.5f; int i = (int)MathF.Floor(u), j = (int)MathF.Floor(v); u -= i; v -= j;
            for (int k = 0; k < 4; k++) { int at = Find(i + (k & 1), j + (k >> 1)); if (at < 0) continue; Square q = _s[at]; Age(ref q, now); float w = ((k & 1) == 0 ? 1f - u : u) * (k < 2 ? 1f - v : v); film += q.Film * w; soaked += q.Soaked * w; }
        }

        public void Save(SaveNode n) { if (_count == 0) return; SaveNode a = n.Array_("hose"); for (int i = 0; i < _count; i++) { ref Square q = ref _s[i]; a.Add(q.X); a.Add(q.Z); a.Add(q.Film); a.Add(q.Soaked); a.Add(q.At); } }
        public void Load(SaveNode n)
        {
            Clear(); SaveNode a = n["hose"]; int count = a.Count / 5; if (_s.Length < count) _s = new Square[count + 16]; for (int i = 0; i < count; i++) { int x = a[i * 5].AsInt, z = a[i * 5 + 1].AsInt, h = Hash(x, z); _s[_count] = new Square { X = x, Z = z, Film = a[i * 5 + 2].AsFloat, Soaked = a[i * 5 + 3].AsFloat, At = a[i * 5 + 4].AsDouble, Next = _bucket[h] }; _bucket[h] = _count++; }
        }
    }
}
