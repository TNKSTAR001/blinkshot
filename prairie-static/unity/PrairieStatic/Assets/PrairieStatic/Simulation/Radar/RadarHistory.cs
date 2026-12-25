using System;
using System.Collections;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Completed sweeps of one site, oldest first. The last eight are kept whole. Older ones keep only the neighbourhood of weather, dropping the
    /// insects and haze that make up nine tenths of a sweep's data, so an hour of radar still fits in a save on a phone.
    ///
    /// Sweeps are stored packed; the most recently used also keep their float arrays. Indexing a sweep whose arrays were released decodes it
    /// again, so callers can treat this as a plain list. A caller that holds on to an old sweep while paging through more than
    /// <see cref="Expanded"/> others should index it again before reading its arrays. What is stored never depends on who looked.
    /// </summary>
    internal sealed class RadarHistory : IReadOnlyList<RadarScan>
    {
        /// <summary>Longest loop kept, sweeps. At 14 s a tilt this is over an hour and a half.</summary>
        public const int MaxScans = 400;
        /// <summary>Sweeps kept whole: two full volumes of a four-tilt radar.</summary>
        public const int WholeScans = 8;
        readonly List<RadarScan> _scans = new List<RadarScan>(64); readonly List<byte[]> _whole = new List<byte[]>(64), _storm = new List<byte[]>(64); readonly List<int> _used = new List<int>(64);
        readonly Stack<float[]> _pool = new Stack<float[]>(); readonly int _size; readonly float _velocityStep; int _clock, _live; byte[] _codes;
        /// <summary>How many sweeps keep their arrays at once.</summary>
        public readonly int Expanded;

        public RadarHistory(int rays, int gates, float velocityStep, int expanded) { _size = rays * gates; _velocityStep = velocityStep; Expanded = Math.Max(4, expanded); _codes = new byte[gates * RadarCodec.Products]; }

        public int Count => _scans.Count;
        public RadarScan this[int index] { get { Touch(index); return _scans[index]; } }
        /// <summary>The sweep without waking its arrays: times, tilt and markers only.</summary>
        public RadarScan Peek(int index) => _scans[index];
        /// <summary>Packed rays with everything the dish saw. Null once the sweep has aged out of the loop.</summary>
        public byte[] Whole(int index) => _whole[index];
        /// <summary>Packed rays reduced to the neighbourhood of weather.</summary>
        public byte[] Storm(int index) => _storm[index];
        public IEnumerator<RadarScan> GetEnumerator() { for (int i = 0; i < _scans.Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Allocates arrays for this many sweeps up front, so that none is needed while the game runs.</summary>
        public void Prewarm(int sweeps) { while (_pool.Count < sweeps * RadarCodec.Products) _pool.Push(new float[_size]); }
        public float[] Rent() => _pool.Count > 0 ? _pool.Pop() : new float[_size];
        public void Return(float[] a) { if (a != null && a.Length == _size) _pool.Push(a); }

        /// <summary>Appends a sweep that still owns its arrays (rented from here).</summary>
        public void Add(RadarScan scan, byte[] whole, byte[] storm)
        {
            if (_scans.Count >= MaxScans) { Release(0); _scans.RemoveAt(0); _whole.RemoveAt(0); _storm.RemoveAt(0); _used.RemoveAt(0); }
            _scans.Add(scan); _whole.Add(whole); _storm.Add(storm); _used.Add(++_clock); if (scan.Reflectivity != null) { _live++; Trim(_scans.Count - 1); }
            int old = _scans.Count - 1 - WholeScans; if (old >= 0 && _whole[old] != null) { _whole[old] = null; Release(old); }
        }
        public void Clear() { for (int i = 0; i < _scans.Count; i++) Release(i); _scans.Clear(); _whole.Clear(); _storm.Clear(); _used.Clear(); _live = 0; }

        void Touch(int index)
        {
            _used[index] = ++_clock; var s = _scans[index]; if (s.Reflectivity != null) return;
            s.Reflectivity = Rent(); s.Velocity = Rent(); s.Correlation = Rent(); s.Width = Rent(); Unpack(_whole[index] ?? _storm[index], s, s.Rays, _velocityStep, ref _codes); _live++; Trim(index);
        }
        void Release(int index)
        {
            var s = _scans[index]; if (s.Reflectivity == null) return;
            Return(s.Reflectivity); Return(s.Velocity); Return(s.Correlation); Return(s.Width); s.Reflectivity = s.Velocity = s.Correlation = s.Width = null; _live--;
        }
        void Trim(int keep)
        {
            while (_live > Expanded)
            {
                int oldest = -1; for (int i = 0; i < _scans.Count; i++) if (i != keep && i != _scans.Count - 1 && _scans[i].Reflectivity != null && (oldest < 0 || _used[i] < _used[oldest])) oldest = i;
                if (oldest < 0) return; Release(oldest);
            }
        }

        public static byte[] Bytes(string base64) => string.IsNullOrEmpty(base64) ? Array.Empty<byte>() : Convert.FromBase64String(base64);

        /// <summary>Fills the first <paramref name="rays"/> rays of a sweep from packed data and the rest with "no signal".</summary>
        public static void Unpack(byte[] packed, RadarScan s, int rays, float velocityStep, ref byte[] codes)
        {
            int n = s.Gates; if (codes == null || codes.Length < n * RadarCodec.Products) codes = new byte[n * RadarCodec.Products]; var reader = new RadarPacker.Reader(packed);
            for (int r = 0; r < s.Rays; r++)
            {
                int at = r * n; if (r < rays) reader.ReadRay(codes, n); else if (r == rays) Array.Clear(codes, 0, n * RadarCodec.Products);
                for (int g = 0; g < n; g++)
                {
                    s.Reflectivity[at + g] = RadarCodec.DecodeZ(codes[g]); s.Correlation[at + g] = RadarCodec.DecodeRho(codes[n + g]);
                    s.Velocity[at + g] = RadarCodec.DecodeV(codes[2 * n + g], velocityStep); s.Width[at + g] = RadarCodec.DecodeW(codes[3 * n + g]);
                }
            }
        }
    }
}
