using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// The roar. What is heard now left the vortex as long ago as sound needs for the way, so the vortices are looked up at that earlier time and the
    /// roar trails the picture by three seconds a kilometre. Its strength is summed from the parent ring and every suction vortex at its own
    /// distance, which is what makes it swell and sink as the thing turns.
    /// </summary>
    internal sealed class TornadoSound : SoundPart
    {
        const int Most = 24; readonly VortexState[] _vortices = new VortexState[Most];
        /// <summary>dB(A) 160 m from the edge of a tornado with 75 m/s near the ground and 120 m of damaging wind to either side of its track.</summary>
        const float Reference = 111f, ReferenceSpeed = 75f, ReferenceRadius = 120f, ReferenceDistance = 160f;

        /// <summary>One tornado with everything that turns in it.</summary>
        sealed class Roar
        {
            public Emitter Far, Mid, Near, Debris, Pulse, Rope; public int Root; public float Level = Db.Silent, Distance = 1e6f, Delay, Swing, RopeShare; public Vector3 Place; public bool Fresh;
            public void Hush() { Far?.Silence(); Mid?.Silence(); Near?.Silence(); Debris?.Silence(); Pulse?.Silence(); Rope?.Silence(); Level = Db.Silent; }
        }
        readonly Roar _lead = new Roar(), _second = new Roar(); Emitter _hiss, _rattle;
        struct Track { public int Id; public Vector3 At; public double Seen, Rest; } readonly Track[] _tracks = new Track[Most];
        readonly int[] _roots = new int[8]; readonly float[] _power = new float[8]; float _backWind;

        public override void Open(SoundScene s)
        {
            var f = s.Field; _lead.Far = f.Loop("tornado_far", Hearing.World); _lead.Mid = f.Loop("tornado_mid", Hearing.World); _lead.Near = f.Loop("tornado_near_roar", Hearing.World); _lead.Debris = f.Loop("tornado_near_debris", Hearing.World); _lead.Pulse = f.Loop("tornado_sub_pulse", Hearing.World); _lead.Rope = f.Loop("tornado_rope", Hearing.World);
            _second.Far = f.Loop("tornado_far", Hearing.World); _second.Mid = f.Loop("tornado_mid", Hearing.World); _hiss = f.Loop("tornado_inflow_hiss", Hearing.World); _rattle = f.Loop("tornado_debris_rattle", Hearing.World);
            foreach (var r in new[] { _lead, _second }) { r.Root = 0; r.Level = Db.Silent; r.Distance = 1e6f; r.Delay = 0f; r.Fresh = true; r.RopeShare = 0f; } System.Array.Clear(_tracks, 0, Most); _backWind = 0f;
        }

        public override void Frame(SoundScene s)
        {
            Hear(s, _lead, 0); Hear(s, _second, _lead.Root); Around(s); if (_lead.Root != 0 && _lead.Near != null) s.Captions.Roar(s, _lead.Level > Db.Silent ? Loudest(_lead) : Db.Silent, _lead.Distance, s.Bearing(_lead.Place));
        }
        static float Loudest(Roar r) { float h = Db.Silent; if (r.Far != null) h = Mathf.Max(h, r.Far.Heard); if (r.Mid != null) h = Mathf.Max(h, r.Mid.Heard); if (r.Near != null) h = Mathf.Max(h, r.Near.Heard); if (r.Rope != null) h = Mathf.Max(h, r.Rope.Heard); return h; }

        void Hear(SoundScene s, Roar r, int not)
        {
            int n = s.Sim.Vortices == null ? 0 : s.Sim.Vortices.GetVortices(System.Math.Max(0.0, s.Time - r.Delay), _vortices); int roots = 0;
            for (int i = 0; i < n; i++)
            {
                ref var v = ref _vortices[i]; if (v.NodeCount == 0) continue; float p = Db.Power(Emission(v) - Spread(Edge(v, s.Ear))); if (p <= 0f) continue; int root = v.Kind == VortexKind.Subvortex && v.ParentId != 0 ? v.ParentId : v.Id; if (root == not) continue;
                int k = 0; while (k < roots && _roots[k] != root) k++; if (k == roots) { if (roots == _roots.Length) continue; _roots[roots] = root; _power[roots++] = 0f; } _power[k] += p;
            }
            int best = -1; for (int k = 0; k < roots; k++) if (best < 0 || _power[k] * (_roots[k] == r.Root ? 2f : 1f) > _power[best] * (_roots[best] == r.Root ? 2f : 1f)) best = k;
            if (best < 0 || _power[best] < 100f) { r.Hush(); r.Root = 0; r.Fresh = true; r.Delay = 0f; return; }
            if (_roots[best] != r.Root) { r.Root = _roots[best]; r.Fresh = true; }

            // The strongest part of the ring as heard from here gives the direction; suction vortices pull it to their side.
            Vector3 place = Vector3.zero, foot = default; float weight = 0f, power = 0f, load = 0f, rope = 0f, turn = 0f; bool pulse = false;
            for (int i = 0; i < n; i++)
            {
                ref var v = ref _vortices[i]; bool sub = v.Kind == VortexKind.Subvortex && v.ParentId == r.Root; if (!sub && v.Id != r.Root || v.NodeCount == 0) continue; float edge = Edge(v, s.Ear), p = Db.Power(Emission(v) - Spread(edge)); Vector3 at = Conv.V(v.Foot); Vector3 to = s.Ear - at; to.y = 0f; float d = to.magnitude;
                if (sub) { place += at * (p * 1.5f); weight += p * 1.5f; pulse = true; Pass(s, v, at, d); }
                else
                {
                    place += (at + to / Mathf.Max(1f, d) * Mathf.Min(0.5f * v.DamageRadius, 0.5f * d)) * p; weight += p; foot = at; rope = v.Stage == VortexStage.RopeOut ? 1f : 0f; load = v.DebrisLoad * (0.55f + 0.45f * v.DebrisRubble);
                    // A core is never even: the strong side of it sweeps past at about half the speed of the wind, a slow breath in the roar.
                    turn = Mathf.Cos((float)(v.Nodes[0].TwistPhase * 0.5 % 6.283185307) * v.Spin - Mathf.Atan2(to.x, to.z)); if (Vector3.SqrMagnitude(to) < 9e6f && v.Kind != VortexKind.Subvortex && v.NodeCount > 0 && d < 420f) Pass(s, v, at, d);
                }
                power += p;
            }
            if (weight <= 0f) { r.Hush(); return; } place /= weight; if (foot == default) foot = place; float dt = s.SimDt, distance = Vector3.Distance(foot, s.Ear), want = distance / SimConstants.SpeedOfSound;
            r.Delay = r.Fresh ? want : r.Delay + (want - r.Delay) * Conv.Follow(dt, 0.7f); r.Place = r.Fresh ? place : Vector3.Lerp(r.Place, place, Conv.Follow(dt, 0.35f)); r.RopeShare = r.Fresh ? rope : Mathf.MoveTowards(r.RopeShare, rope, dt / 7f); r.Swing += (turn - r.Swing) * Conv.Follow(dt, 0.4f); r.Distance = distance;
            float breath = 2.4f * r.Swing * Mathf.Clamp01(1600f / Mathf.Max(400f, distance)), near = Mathf.Max(20f, distance - 0.6f * ReferenceRadius), total = Db.FromPower(power) + breath, loss = Loss(s, distance), level = total - loss; float smooth = r.Fresh || r.Level <= Db.Silent ? level : r.Level + (level - r.Level) * Conv.Follow(dt, 0.18f); r.Level = smooth; r.Fresh = false;

            // Three recordings share the way in: the murmur beyond two kilometres, the roar between, and the thing itself inside half a kilometre.
            float x = Mathf.Log(near / 330f) / Mathf.Log(1100f / 330f), y = Mathf.Log(near / 1100f) / Mathf.Log(3200f / 1100f), wide = Mathf.Clamp01(Mathf.Atan2(1.2f * ReferenceRadius, distance) / 1.2f), body = Mathf.Cos(r.RopeShare * 1.5707963f);
            float wNear = near >= 1100f ? 0f : Mathf.Cos(Mathf.Clamp01(x) * 1.5707963f), wMid = near < 1100f ? Mathf.Sin(Mathf.Clamp01(x) * 1.5707963f) : Mathf.Cos(Mathf.Clamp01(y) * 1.5707963f), wFar = near < 1100f ? 0f : Mathf.Sin(Mathf.Clamp01(y) * 1.5707963f); if (r.Near == null) wMid = Mathf.Max(wMid, wNear);
            Lay(r.Near, smooth, wNear * body, r.Place, wide, s, distance); Lay(r.Mid, smooth, wMid * body, r.Place, wide * 0.8f, s, distance); Lay(r.Far, smooth, wFar * body, r.Place, wide * 0.6f, s, distance); Lay(r.Rope, smooth + 2f, Mathf.Sin(r.RopeShare * 1.5707963f) * Mathf.Clamp01(1.4f - distance / 3500f), r.Place, wide * 0.4f, s, distance);
            // Lofted soil grinds, lumber and tin clatter: 10 g per cubic metre at the foot is a thick skirt.
            float grind = load <= 0.01f ? 0f : Mathf.Pow(10f, 0.45f * Mathf.Log10(Mathf.Clamp(load / 10f, 0.03f, 5f))) * Mathf.Clamp01(1.35f - distance / 850f); Lay(r.Debris, smooth - 3f, grind * body, r.Place, wide, s, distance);
            Lay(r.Pulse, smooth - 5f + (pulse ? 5f : 2.5f) * r.Swing, Mathf.Clamp01(1.4f - distance / 900f) * body, r.Place, wide, s, distance);
        }

        static void Lay(Emitter e, float level, float share, in Vector3 place, float wide, SoundScene s, float distance)
        {
            if (e == null) return; if (share < 0.01f) { e.Silence(); return; } e.Baked = true; e.Width = wide; e.Set(level + Db.FromAmplitude(share), place, 90f);
        }
        /// <summary>What the country takes from it on the way. The recordings hold the tone of their distance, not the wind of the day: inflow blows against the sound and keeps it from the listener.</summary>
        static float Loss(SoundScene s, float distance)
        {
            Vector3 w = s.Wind; float along = -w.magnitude * 0.5f; return s.Field.Air.Loss(distance) * 0.7f + Mathf.Max(0f, OpenAir.Shadow(distance, along, 110f, s.Height)) * 0.6f;
        }

        /// <summary>dB(A) at the reference distance. Turbulent air tearing at the ground: sound power grows with the fifth power of speed or so, and with the size of the ring.</summary>
        static float Emission(in VortexState v)
        {
            float speed = v.SurfaceVmax * Mathf.Clamp01(v.SurfaceContact); if (v.Kind == VortexKind.HorizontalTube) speed = v.Vmax * 0.4f; if (speed < 14f) return Db.Silent;
            float radius = Mathf.Max(12f, v.DamageRadius > 1f ? v.DamageRadius : v.Nodes[0].CoreRadius * 1.5f); return Reference + 48f * Mathf.Log10(speed / ReferenceSpeed) + 9f * Mathf.Log10(radius / ReferenceRadius) + (v.Kind == VortexKind.Subvortex ? 1f : 0f);
        }
        /// <summary>A little more than the inverse square: the ring is wide near by, and turbulence scatters sound on a long way.</summary>
        static float Spread(float edge) => 23f * Mathf.Log10(edge / ReferenceDistance);
        static float Edge(in VortexState v, in Vector3 ear) { var f = v.Foot; float dx = ear.x - f.X, dz = ear.z - f.Z; return Mathf.Max(45f, Mathf.Sqrt(dx * dx + dz * dz) - 0.6f * v.DamageRadius); }

        /// <summary>A suction vortex going by at close range is a surge of its own, started so that its loudest moment falls on the closest one.</summary>
        void Pass(SoundScene s, in VortexState v, in Vector3 at, float distance)
        {
            if (s.SimDt <= 0f) return; int slot = -1, old = 0; for (int i = 0; i < Most; i++) { if (_tracks[i].Id == v.Id) { slot = i; break; } if (_tracks[i].Seen < _tracks[old].Seen) old = i; }
            if (slot < 0) { _tracks[old] = new Track { Id = v.Id, At = at, Seen = s.Time }; return; } ref var t = ref _tracks[slot]; double gap = s.Time - t.Seen; if (gap < 0.05) return; Vector3 move = (at - t.At) / (float)gap - s.EarVelocity; t.At = at; t.Seen = s.Time; if (gap > 0.6 || distance > 420f || s.Time < t.Rest) return;
            Vector3 to = at - s.Ear; to.y = move.y = 0f; float speed2 = move.sqrMagnitude; if (speed2 < 64f) return; float left = -Vector3.Dot(to, move) / speed2; if (left < 0.25f || left > 1.35f) return; float closest = (to + move * left).magnitude; if (closest > 260f) return;
            var d = s.Bank.Pick("vortex_pass"); if (d == null) return; float speed = v.SurfaceVmax * Mathf.Clamp01(v.SurfaceContact); if (speed < 25f) return; t.Rest = s.Time + 2.6;
            float level = d.Spl + 48f * Mathf.Log10(speed / 80f) - 20f * Mathf.Log10(Mathf.Max(1f, closest / 40f)); s.Field.Baked(d, level, at, 0.8f, 0.92f + 0.14f * s.Next(), Mathf.Max(0f, 0.43f * d.Seconds - left));
        }

        /// <summary>At the listener: air rushing in from behind, and what it carries rattling past.</summary>
        void Around(SoundScene s)
        {
            float speed = s.Speed, toward = 0f; if (_lead.Root != 0) { Vector3 w = s.Wind, to = _lead.Place - s.Ear; w.y = to.y = 0f; toward = w.sqrMagnitude > 1f ? Mathf.Clamp01((Vector3.Dot(w.normalized, to.normalized) - 0.1f) / 0.6f) * Mathf.Clamp01(1.5f - _lead.Distance / 2600f) : 0f; }
            _backWind += (toward - _backWind) * Conv.Follow(s.SimDt, 1.2f);
            if (_hiss != null) if (_backWind > 0.02f && speed > 8f) { _hiss.Baked = true; _hiss.Width = 0.6f; Vector3 away = s.Ear - _lead.Place; away.y = 0f; _hiss.Set(_hiss.Sound.Spl + 52f * Mathf.Log10(speed / _hiss.Sound.Tag) + Db.FromAmplitude(_backWind), s.Ear + away.normalized * 8f, 1.5f, Mathf.Clamp(Mathf.Pow(speed / _hiss.Sound.Tag, 0.2f), 0.8f, 1.15f)); } else _hiss.Silence();
            float load = s.Air.DebrisLoad; if (_rattle != null) if (load > 0.05f && speed > 14f) _rattle.Set(_rattle.Sound.Spl + 11f * Mathf.Log10(load / 4f) + 24f * Mathf.Log10(speed / 45f)); else _rattle.Silence();
        }
        /// <summary>For the captions and the rest of the mix: distance to the loudest tornado, m, and its level at the ear.</summary>
        public float Distance => _lead.Root != 0 ? _lead.Distance : float.MaxValue; public float Heard => _lead.Root != 0 ? Loudest(_lead) : Db.Silent; public float Delay => _lead.Delay;
    }
}
