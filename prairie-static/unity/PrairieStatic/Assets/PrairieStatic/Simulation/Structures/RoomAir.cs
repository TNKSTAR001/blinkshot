using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Air inside a building. Each room holds a mass of air; every crack, vent, broken window and doorway lets it in or out like an orifice,
    /// Q = 0.6 A sqrt(2 dp / rho). When a garage door goes on the windward side the room behind it fills to nearly full stagnation pressure in a
    /// few tenths of a second, and that pressure then lifts the roof from below. The same balance lets a tight house lag behind the pressure
    /// fall inside a tornado.
    /// </summary>
    internal sealed class RoomAir
    {
        public const int MaxRooms = 16; const float Orifice = 0.6f, AmbientPressure = 96000f, HeatRatio = 1.4f;
        // openings gathered for one building: room, room on the far side (-1 outdoors), area, outside pressure
        int[] _room = new int[256], _far = new int[256]; float[] _area = new float[256], _outside = new float[256]; int _count;
        readonly double[] _a = new double[MaxRooms * MaxRooms], _b = new double[MaxRooms]; readonly float[] _start = new float[MaxRooms], _p = new float[MaxRooms];

        public void Begin() => _count = 0;
        public void Add(int room, int far, float area, float outside)
        {
            if (area <= 1e-6f || room < 0 || room == far) return; if (_count == _room.Length) { int n = _count * 2; Array.Resize(ref _room, n); Array.Resize(ref _far, n); Array.Resize(ref _area, n); Array.Resize(ref _outside, n); }
            _room[_count] = room; _far[_count] = far; _area[_count] = area; _outside[_count++] = outside;
        }

        /// <summary>Advances room pressures (Pa, relative to undisturbed air) by dt with an implicit step, stable for any opening and any dt.</summary>
        public void Solve(RoomDef[] defs, RoomState[] rooms, float density, float dt)
        {
            int n = Math.Min(rooms.Length, MaxRooms); if (n == 0) return; float k = Orifice * MathF.Sqrt(2f / MathF.Max(0.3f, density)); dt = MathF.Max(1e-3f, dt); for (int i = 0; i < n; i++) _start[i] = _p[i] = rooms[i].Pressure;
            for (int pass = 0; pass < 14; pass++)
            {
                Array.Clear(_a, 0, n * n); for (int i = 0; i < n; i++) { double store = defs[i].Volume / (HeatRatio * AmbientPressure * dt); _a[i * n + i] = store; _b[i] = store * (_start[i] - _p[i]); }
                for (int o = 0; o < _count; o++)
                {
                    int r = _room[o], f = _far[o]; if (r >= n || f >= n) continue; float d = (f >= 0 ? _p[f] : _outside[o]) - _p[r], root = MathF.Sqrt(MathF.Abs(d) + 0.5f), flow = k * _area[o] * d / root; double slope = k * _area[o] * (0.5f * MathF.Abs(d) + 0.5f) / (root * root * root);
                    _b[r] += flow; _a[r * n + r] += slope; if (f >= 0) { _b[f] -= flow; _a[f * n + f] += slope; _a[r * n + f] -= slope; _a[f * n + r] -= slope; }
                }
                Eliminate(n); float worst = 0f; float relax = pass < 2 ? 0.7f : 1f; for (int i = 0; i < n; i++) { float step = (float)_b[i] * relax; if (float.IsNaN(step)) step = 0f; step = MathX.Clamp(step, -4000f, 4000f); _p[i] += step; worst = MathF.Max(worst, MathF.Abs(step)); }
                if (worst < 0.05f) break;
            }
            for (int i = 0; i < n; i++) rooms[i].Pressure = MathX.Clamp(_p[i], -20000f, 20000f);
        }
        /// <summary>Gaussian elimination; the matrix is diagonally dominant so no pivoting is needed.</summary>
        void Eliminate(int n)
        {
            for (int i = 0; i < n; i++) { double inv = 1.0 / _a[i * n + i]; for (int r = i + 1; r < n; r++) { double f = _a[r * n + i] * inv; if (f == 0.0) continue; for (int c = i; c < n; c++) _a[r * n + c] -= f * _a[i * n + c]; _b[r] -= f * _b[i]; } }
            for (int i = n - 1; i >= 0; i--) { double v = _b[i]; for (int c = i + 1; c < n; c++) v -= _a[i * n + c] * _b[c]; _b[i] = v / _a[i * n + i]; }
        }
    }
}
