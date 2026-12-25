using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Landscape;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The landscape's memory of the storm: lodged and scoured fields, trees, fences, tyre tracks and burn scars. GroundMarch paints the map,
    /// TreeStand and FenceLines hold the standing things, and this class turns field damage into events that name the wind responsible.
    /// </summary>
    public sealed class CropSystem : ICrops, IFenceTargets
    {
        const float ReportArea = 400f;    // m2 of new damage worth an event
        const int ReportGap = 360, QuietGap = 120; // at least six seconds apart per field, or once it has stopped for two
        SimContext _ctx; GroundMarch _march; TreeStand _trees; FenceLines _fences; readonly WindAttribution _blame = new WindAttribution(); readonly ImpactInbox _inbox = new ImpactInbox();

        public string Name => "Crops";
        public GroundDamageMap Map => _march.Map;
        public IReadOnlyList<TreeState> Trees => _trees.States;
        public IReadOnlyList<FenceState> Fences => _fences.States;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _blame.Reset(); _march = new GroundMarch(ctx); _fences = new FenceLines(ctx, _march, _blame); _trees = new TreeStand(ctx, _march, _blame, _fences);
        }

        public void Tick(double time, float dt)
        {
            _blame.Scan(_ctx.Events); TakeImpacts(); _march.Tick(_ctx.Tick, time); _trees.Tick(_ctx.Tick, dt); _fences.Tick(_ctx.Tick, dt); Report();
        }

        void TakeImpacts()
        {
            int n = _inbox.Open(_ctx.Collision);
            for (int i = 0; i < n; i++) if (_inbox.Take(i, EntityKind.Tree, out ImpactReport r)) _trees.TakeImpact(r, _ctx.Collision.TryGet(r.Collider, out ColliderDef c) ? c.BreakEnergy : 0f);
            _inbox.Close();
        }

        /// <summary>One field per tick gets the chance to report, so a swath across many fields never bunches its events.</summary>
        void Report()
        {
            var parcels = _march.Parcels; int i = _ctx.Tick % parcels.Length; if (i == 0) return; ref GroundMarch.Parcel p = ref parcels[i]; float wind = p.Lodged + p.Scoured;
            if (wind < 1f && p.HailArea < 1f) return; int since = _ctx.Tick - p.LastReport; bool quiet = _ctx.Tick - p.LastChange > QuietGap;
            if (since < ReportGap && p.LastReport != 0 && !quiet) return; if (wind < ReportArea && p.HailArea < ReportArea * 10f && !(quiet && wind + p.HailArea > ReportArea * 0.25f)) return;
            GroundDamageMap m = _march.Map; int field = p.Field != null ? p.Field.Id : -1;
            if (wind >= 1f)
            {
                Vec3 peak = Ground(m.Area.MinX + (p.PeakX + 0.5f) * m.CellSize, m.Area.MinZ + (p.PeakZ + 0.5f) * m.CellSize), centre = Ground(m.Area.MinX + p.SumX / wind * m.CellSize, m.Area.MinZ + p.SumZ / wind * m.CellSize);
                // ask who owned the air at the worst spot at the moment it was worst, which the storm archive still knows
                AtmosphereSample a = _ctx.Weather != null ? _ctx.Weather.SampleAtmosphere(peak + Vec3.Up * GroundMarch.SampleHeight, GroundMarch.SampleHeight, p.PeakTick * (double)SimConstants.TickDt) : default;
                _blame.Resolve(a, peak, _ctx, out EntityRef by, out int cause);
                _ctx.Events?.Add(new SimEvent { Type = SimEventType.CropDamaged, Cause = CauseKind.Wind, Subject = GroundCell.At(centre, field), Source = by, CauseId = cause, Position = centre, Value0 = p.Lodged, Value1 = p.Scoured, Value2 = p.PeakSpeed });
            }
            if (p.HailArea >= ReportArea * 0.25f)
                _ctx.Events?.Add(new SimEvent { Type = SimEventType.CropDamaged, Cause = CauseKind.Hail, Subject = GroundCell.At(Centre(p), field), Source = WindAttribution.NearestStorm(Centre(p), _ctx.Weather), Position = Centre(p), Value0 = p.HailArea });
            p.Lodged = p.Scoured = p.SumX = p.SumZ = p.HailArea = p.PeakSpeed = 0f; p.LastReport = _ctx.Tick;
        }
        Vec3 Centre(in GroundMarch.Parcel p) { Vec2 c = p.Field != null ? p.Field.Area.Center : _march.Map.Area.Center; return Ground(c.X, c.Y); }
        Vec3 Ground(float x, float z) => new Vec3(x, _ctx.Terrain != null ? _ctx.Terrain.Height(x, z) : 0f, z);

        public FieldDef FieldAt(float x, float z) { int i = _march.FieldIndex(x, z); return i < 0 ? null : _march.Parcels[i + 1].Field; }
        public void MarkBurned(float x, float z, float radius, float amount) => _march.Burn(x, z, radius, amount);
        public void Flatten(in Vec3 position, float radius, float amount, float heading) => _march.Flatten(position.X, position.Z, radius, amount, heading);
        public void DamageTree(int tree, TreeDamage damage, float heading, EntityRef source, CauseKind cause, int causeEvent) => _trees.Damage(tree, damage, heading, source, cause, causeEvent);
        void IFenceTargets.StrikeFences(Vec2 from, Vec2 to, EntityRef by, int causeEvent) => _fences.Crush(from, to, by, CauseKind.DebrisImpact, causeEvent);

        public void Save(SaveNode node) { _march.Save(node.Object("ground")); _trees.Save(node); _fences.Save(node); _inbox.Save(node, "inbox"); }
        public void Load(SaveNode node) { _blame.Reset(); _march.Load(node["ground"]); _trees.Load(node); _fences.Load(node); _inbox.Load(node, "inbox"); }
    }
}
