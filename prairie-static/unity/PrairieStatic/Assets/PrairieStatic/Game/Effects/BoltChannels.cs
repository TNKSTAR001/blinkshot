using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>One edge point of a lightning channel.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BoltVertex
    {
        public Vector3 Position;
        /// <summary>xyz direction of the channel here, w half width of the core m, negative on the other edge.</summary>
        public Vector4 Along;
        /// <summary>x brightness of this piece, y generation, z how late the leader reaches it 0..1, w spare.</summary>
        public Vector4 Look;
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };
    }

    /// <summary>
    /// Lightning channels. The simulation gives one shape per flash and its course in time; the shape becomes a ribbon mesh once and is then only told how
    /// bright it is: the leader creeping down, the first stroke with all its branches, later strokes in the main channel only, crawlers lit along their length one
    /// piece after another. The light goes to LightField in the same frame, through a limiter that keeps the whole screen from strobing.
    /// </summary>
    public sealed class BoltChannels
    {
        sealed class Slot { public Mesh Mesh; public MaterialPropertyBlock Block; public int Flash = -1, Indices; public Vector3 Low, Middle, Away; public float Length; public Bounds Box; public LightningFlash Data; }
        const int MaxShown = 4, MaxPoints = 2400; const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        /// <summary>Luminance of a 5 cm channel over one frame, scene units, and light of an average ground flash on a card 1 km away.</summary>
        const float ChannelLight = 1500f, FlashLight = 0.55f; const double LeaderTime = 0.045;
        static readonly int ShineId = Shader.PropertyToID("_Shine"), RunId = Shader.PropertyToID("_Run"), TintId = Shader.PropertyToID("_Tint");
        readonly Slot[] _slots = new Slot[MaxShown]; readonly List<ChannelSegment> _segments = new List<ChannelSegment>(1024); readonly BoltVertex[] _v = new BoltVertex[MaxPoints * 2]; readonly ushort[] _i = new ushort[MaxPoints * 6]; Material _material; int _scan; readonly BoltPulse _pulse = new BoltPulse();

        public int Shown { get; private set; }
        public BoltPulse Pulse => _pulse;
        public int Vertices { get; private set; }

        public void Build(Material material)
        {
            _material = material; for (int i = 0; i < MaxShown; i++) { var m = new Mesh { name = "Lightning " + i, indexFormat = IndexFormat.UInt16 }; m.MarkDynamic(); m.SetVertexBufferParams(_v.Length, BoltVertex.Layout); m.SetIndexBufferParams(_i.Length, IndexFormat.UInt16); _slots[i] = new Slot { Mesh = m, Block = new MaterialPropertyBlock() }; }
        }
        public void Clear() { _scan = 0; _pulse.Clear(); Shown = 0; foreach (Slot s in _slots) if (s != null) s.Flash = -1; }
        public void Destroy() { foreach (Slot s in _slots) if (s != null && s.Mesh) Object.Destroy(s.Mesh); if (_material) Object.Destroy(_material); }

        public void Step(double time, in FrameInfo f, SimContext sim, ParticleBatch<SparkVertex> glow, LightField lights, in ParticleView view, float intensity, bool still)
        {
            Shown = 0; Vertices = 0; var flashes = sim.Lightning?.Flashes; if (flashes == null) return; if (_scan > flashes.Count) _scan = 0;
            // Flashes are in order of time: forget the ones that are over once and for all.
            while (_scan < flashes.Count && flashes[_scan].Time + flashes[_scan].Duration + 1.2 < time) _scan++;
            float sum = 0f; Vector3 place = Vector3.zero; bool active = false; int slot = 0;
            for (int i = _scan; i < flashes.Count; i++)
            {
                LightningFlash l = flashes[i]; double age = time - l.Time; if (age < -LeaderTime || age > l.Duration + 0.45) continue; float now = sim.Lightning.Brightness(l, time); active |= age < l.Duration; Vector3 low = l.Kind == FlashKind.CloudToGround ? Conv.V(l.End) : Conv.V(l.Origin); float away = Vector3.Distance(low, view.Eye);
                // Inside a cloud the storm renderer shows the glow; only flashes with a channel in open air have something to draw here.
                float share = l.Kind == FlashKind.CloudToGround ? 1f : l.Kind == FlashKind.AnvilCrawler ? 0.35f : l.Kind == FlashKind.CloudToCloud ? 0.25f : 0.16f, weight = now * share / Mathf.Max(0.05f, away * away * 1e-6f); if (l.Kind != FlashKind.IntraCloud && slot < MaxShown && away < 60000f) { Slot s = Find(l, sim); if (s != null) { slot++; Draw(s, l, now, age, time, glow, view, intensity, still); weight = now * share / Mathf.Max(0.05f, (s.Middle - view.Eye).sqrMagnitude * 1e-6f); low = s.Middle; } }
                sum += weight; place += low * weight;
            }
            // One light for all flashes together, limited as a whole: two storms flashing in turn are as hard on the eye as one flashing twice as fast.
            float safe = _pulse.Next(sum, active, f.RealDt > 0f ? _clock += f.RealDt : _clock, f.RealDt); if (safe <= 1e-4f) return; if (sum > 1e-5f) _place = place / sum; float d2 = Mathf.Max(0.05f, (_place - view.Eye).sqrMagnitude * 1e-6f); lights.SubmitFlash(_place, new Color(0.86f, 0.92f, 1.08f) * (safe * d2 * FlashLight * intensity), 16000f);
        }
        double _clock; Vector3 _place;

        Slot Find(in LightningFlash l, SimContext sim)
        {
            for (int i = 0; i < MaxShown; i++) if (_slots[i].Flash == l.Id) return _slots[i]; Slot free = null; for (int i = 0; i < MaxShown; i++) if (_slots[i].Flash < 0 || l.Time > _slots[i].Data.Time + _slots[i].Data.Duration + 0.5) { free = _slots[i]; break; } if (free == null) return null; Shape(free, l, sim); return free;
        }

        /// <summary>Joins the pieces into ribbons, two points per joint, so that a thin bright line has no beads where pieces meet.</summary>
        void Shape(Slot s, in LightningFlash l, SimContext sim)
        {
            _segments.Clear(); sim.Lightning.BuildChannel(l, _segments); int n = _segments.Count, p = 0, k = 0; Vector3 min = Vector3.one * float.MaxValue, max = -min, low = Conv.V(l.End), mid = Vector3.zero; float all = 0f, main = 0f, weight = 0f; for (int i = 0; i < n; i++) if (_segments[i].Generation == 0) main += Vec3.Distance(_segments[i].A, _segments[i].B); main = Mathf.Max(1f, main);
            float run = 0f;
            for (int i = 0; i < n && p + 2 < MaxPoints;)
            {
                // A limb leaves the main channel somewhere: it can only light once the leader has got there.
                ChannelSegment first = _segments[i]; float late = first.Generation == 0 ? 0f : LateAt(first.A, i, main); int j = i; bool start = true; float along = 0f;
                while (j < n && p + 2 < MaxPoints)
                {
                    ChannelSegment c = _segments[j]; bool joined = j + 1 < n && _segments[j + 1].Generation == c.Generation && (_segments[j + 1].A - c.B).SqrLength < 0.25f; Vector3 a = Conv.V(c.A), b = Conv.V(c.B), dir = (b - a).normalized; float length = (b - a).magnitude, w = 0.055f * Mathf.Clamp(c.Width, 0.25f, 1.4f) * 0.5f;
                    if (start) { Point(p++, a, dir, w, c.Brightness, c.Generation, late); start = false; } along += length; if (c.Generation == 0) run += length; float t = c.Generation == 0 ? run / main : Mathf.Min(1.4f, late + along / main); Vector3 next = joined ? (Conv.V(_segments[j + 1].B) - Conv.V(_segments[j + 1].A)).normalized : dir, turn = dir + next; if (turn.sqrMagnitude < 0.05f) turn = dir;
                    if (c.Generation == 0) _late[Mathf.Min(j, _late.Length - 1)] = t; Point(p++, b, turn.normalized, joined ? w : w * 0.35f, joined ? c.Brightness : c.Brightness * 0.3f, c.Generation, t); int q = (p - 2) * 2; _i[k++] = (ushort)q; _i[k++] = (ushort)(q + 2); _i[k++] = (ushort)(q + 1); _i[k++] = (ushort)(q + 1); _i[k++] = (ushort)(q + 2); _i[k++] = (ushort)(q + 3);
                    min = Vector3.Min(min, Vector3.Min(a, b)); max = Vector3.Max(max, Vector3.Max(a, b)); if (c.Generation == 0) { mid += (a + b) * (0.5f * length); weight += length; if (a.y < low.y) low = a; if (b.y < low.y) low = b; } all += length; j++; if (!joined) break;
                }
                i = j;
            }
            s.Flash = l.Id; s.Data = l; s.Indices = k; s.Low = low; s.Length = all; s.Middle = weight > 0f ? mid / weight : low; if (l.Kind == FlashKind.CloudToGround) s.Middle = Vector3.Lerp(s.Middle, low, 0.35f); s.Box = new Bounds((min + max) * 0.5f, max - min + Vector3.one * 200f);
            s.Mesh.SetVertexBufferData(_v, 0, 0, p * 2, 0, Quick); s.Mesh.SetIndexBufferData(_i, 0, 0, k, Quick); s.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, k) { bounds = s.Box, vertexCount = p * 2 }, Quick); s.Mesh.bounds = s.Box;
        }
        readonly float[] _late = new float[1024];
        float LateAt(in Vec3 a, int before, float main) { float best = float.MaxValue, late = 0f; for (int i = 0; i < before && i < _late.Length; i++) { if (_segments[i].Generation != 0) break; float d = (_segments[i].B - a).SqrLength; if (d < best) { best = d; late = _late[i]; } } return late; }
        void Point(int i, Vector3 at, Vector3 dir, float half, float bright, int generation, float late)
        {
            _v[i * 2] = new BoltVertex { Position = at, Along = new Vector4(dir.x, dir.y, dir.z, half), Look = new Vector4(bright, generation, late, 0f) }; _v[i * 2 + 1] = new BoltVertex { Position = at, Along = new Vector4(dir.x, dir.y, dir.z, -half), Look = new Vector4(bright, generation, late, 1f) };
        }

        void Draw(Slot s, in LightningFlash l, float now, double age, double time, ParticleBatch<SparkVertex> glow, in ParticleView view, float intensity, bool still)
        {
            bool crawler = l.Kind != FlashKind.CloudToGround; float second = l.Strokes > 1 ? l.StrokeOffset(1) : 1e3f, lead = 2f, limbs = age < second ? 1f : 0.05f; float main = now;
            if (age < 0.0) { lead = 1f + (float)(age / LeaderTime); main = 0.012f; limbs = 1f; }
            // Crawlers: a front of light runs out along the channel over the first part of the flash and the pieces behind it glow on.
            else if (crawler) lead = (float)(age / Mathf.Max(0.15f, l.Duration * 0.7f)) * 1.45f;
            if (still && !crawler && age >= 0.0) main = Mathf.Max(main, 0.4f * Mathf.Exp(-(float)age / 0.25f)); if (main < 0.002f || s.Indices == 0) return;
            // After the stroke the hot core cools from blue-white through violet and thins from its ends.
            float hot = Mathf.Clamp01(main * 1.4f); s.Block.SetVector(ShineId, new Vector4(main * ChannelLight * intensity, limbs, age < 0.0 ? 1f : 0f, 0f)); s.Block.SetVector(RunId, new Vector4(lead, crawler ? 0.16f : 0.02f, 0f, 0f)); s.Block.SetVector(TintId, Vector4.Lerp(new Vector4(0.80f, 0.68f, 1.05f, 1f), new Vector4(0.90f, 0.95f, 1.10f, 1f), hot));
            var p = new RenderParams(_material) { worldBounds = s.Box, matProps = s.Block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }; Graphics.RenderMesh(p, s.Mesh, 0, Matrix4x4.identity); Shown++; Vertices += s.Indices / 6 * 4;
            Halo(s, main * intensity, lead, crawler, glow, view);
        }

        /// <summary>Air, rain and cloud round the channel light up. A few wide soft lights strung along it stand for that glow.</summary>
        void Halo(Slot s, float shine, float lead, bool crawler, ParticleBatch<SparkVertex> glow, in ParticleView view)
        {
            if (shine < 0.02f) return; _segments.Clear(); Vector3 a = s.Low, b = s.Data.Kind == FlashKind.CloudToGround ? Conv.V(s.Data.Origin) : Conv.V(s.Data.End); int beads = 7; for (int i = 0; i < beads; i++) { float t = (i + 0.5f) / beads; if (crawler && t > lead) break; Vector3 at = Vector3.Lerp(a, b, t); float away = Vector3.Distance(at, view.Eye); SparkArcs.Glow(glow, at, new Color(0.70f, 0.78f, 1f), Mathf.Clamp(away * 0.10f, 60f, 900f), 0.05f * Mathf.Min(1.2f, shine), 40f); }
        }
    }
}
