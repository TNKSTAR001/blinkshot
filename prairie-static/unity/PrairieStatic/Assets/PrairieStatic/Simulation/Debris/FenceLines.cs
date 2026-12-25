using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Fences, one run per piece between two points of the definition: FenceState.SegmentDown[i] is the lean of the wire and posts from
    /// Points[i] to Points[i + 1], 0 standing to 1 flat, and a run counts as down past one half. Wire alone catches little wind; what
    /// flattens it is the straw, weeds and sheet metal it collects, which is why runs beside stripped crop go first.
    /// </summary>
    public sealed class FenceLines
    {
        const int Slot = 30, ReportGap = 120;
        struct Run { public Vec2 A, B; public float Strength; public int Fence, Index; }

        readonly SimContext _ctx; readonly GroundMarch _march; readonly WindAttribution _blame; readonly FenceDef[] _defs; public readonly FenceState[] States;
        readonly Run[] _runs; readonly int[] _first; readonly Rect2[] _bounds; readonly float[] _pending; readonly int[] _reported;

        internal FenceLines(SimContext ctx, GroundMarch march, WindAttribution blame)
        {
            _ctx = ctx; _march = march; _blame = blame; _defs = ctx.District?.Fences ?? Array.Empty<FenceDef>(); States = new FenceState[_defs.Length]; _first = new int[_defs.Length + 1]; _bounds = new Rect2[_defs.Length]; _pending = new float[_defs.Length]; _reported = new int[_defs.Length];
            for (int f = 0; f < _defs.Length; f++) { int n = RunCount(_defs[f]); States[f].SegmentDown = new float[n]; _first[f + 1] = _first[f] + n; _reported[f] = -ReportGap; }
            _runs = new Run[_first[_defs.Length]];
            for (int f = 0; f < _defs.Length; f++)
            {
                FenceDef d = _defs[f]; int n = States[f].SegmentDown.Length; var box = new Rect2(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                for (int k = 0; k < n; k++)
                {
                    Vec2 a = Point(d, k), b = Point(d, k + 1); uint key = (uint)(d.Id * 4099 + k);
                    // median gust that lays a run flat: set posts with trash-laden wire about 47 m/s, plank or panel fence about 38
                    _runs[_first[f] + k] = new Run { A = a, B = b, Fence = f, Index = k, Strength = (d.BarbedWire ? 47f : 38f) * TreeTraits.Vary(key, 31u, 0.13f) };
                    box = new Rect2(MathF.Min(box.MinX, MathF.Min(a.X, b.X)), MathF.Min(box.MinZ, MathF.Min(a.Y, b.Y)), MathF.Max(box.MaxX, MathF.Max(a.X, b.X)), MathF.Max(box.MaxZ, MathF.Max(a.Y, b.Y)));
                }
                _bounds[f] = box;
            }
        }

        static int RunCount(FenceDef d) => Math.Max(1, (d.Points?.Length ?? 0) - 1);
        static Vec2 Point(FenceDef d, int i) => d.Points == null || d.Points.Length == 0 ? Vec2.Zero : d.Points[Math.Min(i, d.Points.Length - 1)];

        public void Tick(int tick, float dt)
        {
            for (int k = tick % Slot; k < _runs.Length; k += Slot)
            {
                ref Run r = ref _runs[k]; float down = States[r.Fence].SegmentDown[r.Index]; if (down >= 1f) continue; Vec2 m = (r.A + r.B) * 0.5f;
                float near = _march.RecentWind(m.X, m.Y); if (near >= 0f && near < 24f) continue; if (_ctx.Weather == null) return;
                if (near < 0f && (tick / Slot) % 4 != 0) continue; // off the damage map: look once in two seconds
                Lean(ref r, m, down, dt * Slot);
            }
            RunOver();
        }

        void Lean(ref Run r, Vec2 m, float down, float dt)
        {
            var p = new Vec3(m.X, (_ctx.Terrain != null ? _ctx.Terrain.Height(m.X, m.Y) : 0f) + 2f, m.Y); AtmosphereSample a = _ctx.Weather.SampleAtmosphere(p, 2f, _ctx.Time); Vec2 wind = a.Wind.XZ; float v = wind.Length + a.Turbulence; if (!(v > 20f)) return;
            Vec2 line = (r.B - r.A).Normalized; float broadside = MathF.Abs(Vec2.Cross(line, wind)) / MathF.Max(1e-3f, wind.Length);
            float trash = Stripped(m) ? 1.12f : 1f, load = v * (0.72f + 0.28f * broadside) * trash / r.Strength, target = MathX.SmoothStep(0.86f, 1.12f, load); if (target <= down) return;
            float now = down + (target - down) * MathX.Approach(dt, 1.1f); if (now > 0.97f) now = 1f; States[r.Fence].SegmentDown[r.Index] = now;
            if (down < 0.5f && now >= 0.5f) { _blame.Resolve(a, p, _ctx, out EntityRef by, out int cause); Down(ref r, p, by, CauseKind.Wind, cause); }
        }
        bool Stripped(Vec2 m) { var map = _march.Map; return map.ToCell(m.X, m.Y, out int x, out int z) && x >= 0 && z >= 0 && map.Data[(z * map.Width + x) * 4 + 2] > 40; }

        /// <summary>Logs the first run at once and gathers the rest of a sweep into one event every two seconds. Value0 = metres of fence.</summary>
        void Down(ref Run r, in Vec3 at, EntityRef by, CauseKind cause, int causeEvent)
        {
            int f = r.Fence; _pending[f] += Vec2.Distance(r.A, r.B); if (_ctx.Tick - _reported[f] < ReportGap || _ctx.Events == null) return; _reported[f] = _ctx.Tick;
            States[f].LastEvent = _ctx.Events.Add(new SimEvent { Type = SimEventType.FenceDowned, Cause = cause, Subject = new EntityRef(EntityKind.Fence, _defs[f].Id, r.Index), Source = by, CauseId = causeEvent, Position = at, Value0 = _pending[f] }); _pending[f] = 0f;
        }

        /// <summary>Takes down every run crossed by a moving or falling body, from a to b in plan. Returns how many went.</summary>
        internal int Crush(Vec2 a, Vec2 b, EntityRef by, CauseKind cause, int causeEvent)
        {
            int hit = 0; float x0 = MathF.Min(a.X, b.X), x1 = MathF.Max(a.X, b.X), z0 = MathF.Min(a.Y, b.Y), z1 = MathF.Max(a.Y, b.Y);
            for (int f = 0; f < _defs.Length; f++)
            {
                Rect2 box = _bounds[f]; if (x1 < box.MinX || x0 > box.MaxX || z1 < box.MinZ || z0 > box.MaxZ) continue;
                for (int k = _first[f]; k < _first[f + 1]; k++)
                {
                    ref Run r = ref _runs[k]; if (States[f].SegmentDown[r.Index] >= 0.5f || !Shapes.Cross(a, b, r.A, r.B, out float s, out _)) continue;
                    States[f].SegmentDown[r.Index] = 1f; hit++; Vec2 p = Vec2.Lerp(a, b, s); Down(ref r, new Vec3(p.X, _ctx.Terrain != null ? _ctx.Terrain.Height(p.X, p.Y) : 0f, p.Y), by, cause, causeEvent);
                }
            }
            return hit;
        }

        /// <summary>Trucks drive through fences. The wire scratches paint and little else, but the fence stays down.</summary>
        void RunOver()
        {
            var all = _ctx.Vehicles?.All; if (all == null || _runs.Length == 0) return;
            for (int i = 0; i < all.Count; i++)
            {
                VehicleState v = all[i]; if (v?.Def == null) continue; Vec3 nose = new Vec3(0f, 0f, 0.5f * v.Def.Length * (v.Speed < 0f ? -1f : 1f)); Vec2 now = v.Body.Pose.TransformPoint(nose).XZ, was = v.PreviousBody.Pose.TransformPoint(nose).XZ;
                float step = (now - was).SqrLength; if (step < 1e-4f || step > 25f) continue; // parked, or just moved by a recovery
                var self = new EntityRef(EntityKind.Vehicle, v.Id); if (Crush(was, now, self, CauseKind.Collision, 0) == 0) continue;
                Vec3 at = v.Body.Pose.TransformPoint(nose + new Vec3(0f, 0.7f, 0f)); int cause = 0; for (int f = 0; f < _defs.Length && cause == 0; f++) if (States[f].LastEvent != 0 && _reported[f] == _ctx.Tick) cause = States[f].LastEvent;
                _ctx.Vehicles.ApplyImpact(v.Id, at, v.Body.Velocity.Normalized * -90f, 600f, 0.35f, new EntityRef(EntityKind.Fence, 0), cause);
            }
        }

        public void Save(SaveNode node)
        {
            var a = node.Array_("fences");
            for (int f = 0; f < _defs.Length; f++)
            {
                bool any = States[f].LastEvent != 0 || _pending[f] > 0f; foreach (float d in States[f].SegmentDown) if (d > 0f) any = true; if (!any) continue;
                a.AddObject().Set("i", f).SetFloats("down", States[f].SegmentDown).Set("e", States[f].LastEvent).Set("p", _pending[f]).Set("r", _reported[f]);
            }
        }
        public void Load(SaveNode node)
        {
            for (int f = 0; f < _defs.Length; f++) { Array.Clear(States[f].SegmentDown, 0, States[f].SegmentDown.Length); States[f].LastEvent = 0; _pending[f] = 0f; _reported[f] = -ReportGap; }
            var a = node["fences"];
            for (int k = 0; k < a.Count; k++)
            {
                var o = a[k]; int f = o.GetInt("i", -1); if (f < 0 || f >= _defs.Length) continue; float[] d = o.GetFloats("down"); if (d != null) Array.Copy(d, States[f].SegmentDown, Math.Min(d.Length, States[f].SegmentDown.Length));
                States[f].LastEvent = o.GetInt("e"); _pending[f] = o.GetFloat("p"); _reported[f] = o.GetInt("r");
            }
        }
    }
}
