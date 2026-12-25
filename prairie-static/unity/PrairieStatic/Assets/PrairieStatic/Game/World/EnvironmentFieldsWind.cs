using System;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// A square of wind samples round the camera. It is filled a few cells per frame, all of them at one instant of the simulation, and handed over when complete. Two complete
    /// sheets are kept: the picture shows both, each carried along by its own mean wind to the present moment, so gusts travel smoothly at any refresh rate and arrive when the simulation says.
    /// </summary>
    sealed class WindSheet
    {
        /// <summary>Height above ground at which plants feel the wind, m. A pickup's side mirror is there too.</summary>
        public const float SampleHeight = 2f;
        public readonly int Size; public readonly float Cell; readonly int _mean;
        readonly float[] _u, _v, _turb, _speed, _line; readonly bool[] _whirl; readonly ushort[] _px; Texture2D _old, _new;
        /// <summary>World rectangle and instant of the two sheets on show.</summary>
        public Vector4 OldRect, NewRect; public double OldTime, NewTime, ReadyAt; public Texture2D Old => _old; public Texture2D New => _new; public bool Ready { get; private set; }

        int _cell, _phase; double _time; float _x0, _z0; public float OriginX => _x0; public float OriginZ => _z0;
        /// <summary>Called with every sample, for whoever wants the rain and hail that come with it.</summary>
        public Action<int, AtmosphereSample> Seen;

        /// <summary>mean = half width in cells of the square a gust is measured against.</summary>
        public WindSheet(string name, int size, float cell, int mean)
        {
            Size = size; Cell = cell; _mean = mean; int n = size * size; _u = new float[n]; _v = new float[n]; _turb = new float[n]; _speed = new float[n]; _line = new float[size + 1]; _whirl = new bool[n]; _px = new ushort[n * 4]; _old = Make(name + " a"); _new = Make(name + " b");
        }
        Texture2D Make(string name) => new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 1 };

        public void Restart(double time, float x, float z) { _cell = 0; _phase = 0; _time = time; _x0 = (Mathf.Round(x / Cell) - Size / 2) * Cell; _z0 = (Mathf.Round(z / Cell) - Size / 2) * Cell; }
        /// <summary>Forgets what was shown, after the clock jumped.</summary>
        public void Drop() => Ready = false;

        /// <summary>Works off so many cells. Returns true when a new sheet has just gone up.</summary>
        public bool Fill(IWeather weather, int cells, double now)
        {
            int n = Size * Size;
            if (_phase == 0)
            {
                for (; cells > 0 && _cell < n; cells--, _cell++)
                {
                    var p = new Vec3(_x0 + (_cell % Size + 0.5f) * Cell, SampleHeight, _z0 + (_cell / Size + 0.5f) * Cell); AtmosphereSample a = weather.SampleAtmosphere(p, SampleHeight, _time);
                    _u[_cell] = a.Wind.X; _v[_cell] = a.Wind.Z; _turb[_cell] = a.Turbulence; _whirl[_cell] = a.DominantVortex != 0; _speed[_cell] = Mathf.Sqrt(a.Wind.X * a.Wind.X + a.Wind.Z * a.Wind.Z); Seen?.Invoke(_cell, a);
                }
                if (_cell < n) return false; _phase = 1; _cell = 0; if (cells <= 0) return false;
            }
            // The rest is arithmetic, about twenty times cheaper than a sample.
            for (int rows = 1 + cells * 20 / Size; rows > 0 && _phase < 4; rows--)
            {
                if (_phase == 1) Average(_speed, _cell * Size, 1); else if (_phase == 2) Average(_speed, _cell, Size); else Encode(_cell);
                if (++_cell == Size) { _cell = 0; _phase++; }
            }
            if (_phase < 4) return false;
            Texture2D t = _old; _old = _new; _new = t; OldRect = NewRect; OldTime = NewTime; _new.SetPixelData(_px, 0); _new.Apply(false, false); NewRect = PsGlobals.RectToUv(_x0, _z0, Size * Cell, Size * Cell); NewTime = _time; ReadyAt = now;
            if (!Ready) { _old.SetPixelData(_px, 0); _old.Apply(false, false); OldRect = NewRect; OldTime = NewTime; Ready = true; }
            _phase = 5; return true;
        }
        public bool Idle => _phase == 5;

        /// <summary>Running mean along a row or column, in place.</summary>
        void Average(float[] f, int start, int stride)
        {
            _line[0] = 0f; for (int i = 0; i < Size; i++) _line[i + 1] = _line[i] + f[start + i * stride];
            for (int i = 0; i < Size; i++) { int a = Math.Max(0, i - _mean), b = Math.Min(Size, i + _mean + 1); f[start + i * stride] = (_line[b] - _line[a]) / (b - a); }
        }
        void Encode(int row)
        {
            for (int o = row * Size; o < (row + 1) * Size; o++)
            {
                // In a vortex the whole wind counts as gust: nothing there drifts along with it, the pattern turns on the spot.
                float speed = Mathf.Sqrt(_u[o] * _u[o] + _v[o] * _v[o]), gust = _whirl[o] ? speed : speed - _speed[o];
                _px[o * 4] = Mathf.FloatToHalf(_u[o] * 0.01f); _px[o * 4 + 1] = Mathf.FloatToHalf(_v[o] * 0.01f); _px[o * 4 + 2] = Mathf.FloatToHalf(gust * 0.02f); _px[o * 4 + 3] = Mathf.FloatToHalf(_turb[o] * 0.04f);
            }
        }
        public void Release() { if (_old != null) UnityEngine.Object.Destroy(_old); if (_new != null) UnityEngine.Object.Destroy(_new); _old = _new = null; }
        public long Bytes => Size * Size * 16L;
    }
}
