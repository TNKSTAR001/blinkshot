using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// Dust, litter, smoke, flame, embers, sparks, power arcs and lightning channels. Reads the simulation, keeps its own loose pieces moving in the simulated
    /// wind, and draws everything in at most five draws plus one per lightning flash. Lasting things (fires and their smoke, arcs, steam, blowing dust) follow from
    /// the state of the world, so they are there after loading a save; events only add one-shots.
    /// </summary>
    public sealed class ParticleEffects : IGameView
    {
        public string Name => "Effects.Particles";
        public int Order => 52;

        GameContext _g; ParticleWind _wind; ParticlePuffs _puffs; ParticleScraps _scraps; ParticleSparks _sparks; ParticleSort _sort; FireFlames _flames; FireSmoke _smoke; FireGlow _glow; SparkArcs _arcs; BoltChannels _bolts;
        DustWheels _wheels; DustGusts _gusts; DustVortex _vortex; DustBursts _bursts; ParticleBatch<PuffVertex> _puffBatch; ParticleBatch<ScrapVertex> _scrapBatch; ParticleBatch<SparkVertex> _sparkBatch; ParticleBatch<BedVertex> _bedBatch; double _last = double.NaN; float _density = 1f;

        public ParticlePuffs Puffs => _puffs; public ParticleScraps Scraps => _scraps; public ParticleSparks Sparks => _sparks; public SparkArcs Arcs => _arcs; public BoltChannels Bolts => _bolts; public FireFlames Flames => _flames; public ParticleWind Wind => _wind;
        /// <summary>Draw calls, vertices and screens of puff pixels of the last frame, for the developer overlay and the timing test.</summary>
        public int Draws { get; private set; }
        public int VerticesDrawn { get; private set; }
        public float Coverage => _puffs?.Coverage ?? 0f;

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; int all = Mathf.Max(600, g.Quality.Particles); _density = Mathf.Clamp(all / 4500f, 0.35f, 1.4f);
            // A quarter of the pool is big soft puffs, a tenth glows, the rest is litter.
            int puffs = all / 4, sparks = all / 9, tongues = Mathf.Clamp(all / 22, 60, 260), scraps = all - puffs - sparks; _wind = new ParticleWind(); _wind.Reset(g.Sim); _puffs = new ParticlePuffs(puffs) { CoverageLimit = g.Quality.Level == QualityLevel.Low ? 0.8f : g.Quality.Level == QualityLevel.Ultra ? 2f : 1.3f }; _scraps = new ParticleScraps(scraps); _sparks = new ParticleSparks(sparks); yield return 0.2f;
            _flames = new FireFlames(tongues); _smoke = new FireSmoke(); _glow = new FireGlow(); _arcs = new SparkArcs(); _bolts = new BoltChannels(); _wheels = new DustWheels(); _gusts = new DustGusts(); _vortex = new DustVortex(); _bursts = new DustBursts(_puffs, _scraps, _sparks); _bursts.Begin(g.Sim, _wind, g.View.Position, _density); _sort = new ParticleSort(puffs + tongues);
            Material smoke = Make("ParticlePuff"); Bind(smoke, "_SmokeSideTex", "fx_smoke_rlt"); Bind(smoke, "_SmokeDeepTex", "fx_smoke_bbf"); Bind(smoke, "_DustSideTex", "fx_dust_rlt"); Bind(smoke, "_DustDeepTex", "fx_dust_bbf"); Bind(smoke, "_FlameTex", "fx_flame"); smoke.SetFloat("_Soft", g.Quality.SoftParticles ? 1f : 0f); yield return 0.45f;
            Material scrap = Make("ParticleScrap"); Bind(scrap, "_PieceTex", "fx_fragments_a"); _puffBatch = new ParticleBatch<PuffVertex>("Dust, smoke and flame", puffs + tongues, PuffVertex.Layout, smoke); _scrapBatch = new ParticleBatch<ScrapVertex>("Litter", scraps, ScrapVertex.Layout, scrap); yield return 0.65f;
            Material spark = Make("ParticleSpark"); spark.SetFloat("_Soft", g.Quality.SoftParticles ? 1f : 0f); _sparkBatch = new ParticleBatch<SparkVertex>("Sparks and glow", sparks + 640, SparkVertex.Layout, spark); _bedBatch = new ParticleBatch<BedVertex>("Fuel bed", tongues, BedVertex.Layout, Make("FireBed")); yield return 0.85f; _bolts.Build(Make("BoltChannel")); yield return 1f;
        }

        static Material Make(string shader) { Shader s = Shader.Find("PrairieStatic/" + shader); if (s == null) throw new System.InvalidOperationException("Shader PrairieStatic/" + shader + " is missing."); return new Material(s) { name = shader }; }
        void Bind(Material m, string property, string texture) { Texture2D t = _g.Materials.Texture(texture); if (t != null) m.SetTexture(property, t); }

        public void OnEvent(in SimEvent e) { if (_bursts == null) return; _bursts.OnEvent(e); _arcs.OnEvent(e, _g.Sim); }

        public void Frame(in FrameInfo f)
        {
            SimContext sim = _g.Sim; ViewState v = _g.View; Camera cam = _g.Camera; float width = cam ? cam.pixelWidth : 1560f, height = cam ? cam.pixelHeight : 722f; ParticleView view = ParticleView.From(v.Position, v.Rotation, v.VerticalFovDeg, width, height); bool still = _g.Settings.ReducedMotion; float bright = _g.Settings.FlashIntensity;
            float dt = f.Paused ? 0f : Mathf.Min(f.SimDt, 0.1f); _wind.Prepare(v.Position, f.Time);
            // The first look at a world, or a jump in it: whatever stood in the air is not known, except what a fire must have made.
            if (double.IsNaN(_last) || f.Time < _last - 0.01 || f.Time > _last + 3.0) Arrive(f.Time, sim, v.Position); _last = f.Time;
            _bursts.Begin(sim, _wind, v.Position, _density); _bedBatch.Clear(); _sparkBatch.Clear(); _puffBatch.Clear(); _scrapBatch.Clear();
            if (dt > 0f)
            {
                _bursts.Refill(dt); _wheels.Step(dt, f.Alpha, f.Time, sim, _wind, _puffs, _scraps, v.Position, _density); _gusts.Step(dt, sim, _wind, _puffs, _scraps, view, _density); _vortex.Step(dt, sim, _wind, _puffs, _scraps, view, _density); _smoke.Step(dt, f.Time, sim, _wind, _puffs, v.Position, _density); _smoke.Leaks(dt, sim, _wind, _puffs, v.Position, _density);
                _puffs.Step(dt, _wind, sim.Terrain); _scraps.Step(dt, _wind, sim.Terrain, f.Time); _sparks.Step(dt, _wind, sim.Terrain);
            }
            _flames.Build(f.Time, sim, _wind, view, _bedBatch, still); _glow.Step(dt, f.Time, sim.Time, sim, _wind, _sparks, _sparkBatch, _g.Lights, view, _density, still); _arcs.Step(dt, f.Time, sim, _wind, _puffs, _sparks, _sparkBatch, _g.Lights, view, bright, still); _bolts.Step(f.Time, f, sim, _sparkBatch, _g.Lights, view, bright, still);
            _sparks.Write(view, 0.022f, _sparkBatch); _scraps.Write(view, _scrapBatch); _sort.Clear(); _puffs.Collect(view, _sort, 0); _flames.Collect(view, _sort, _puffs.Capacity); _sort.Run(); for (int i = 0; i < _sort.Count; i++) { int id = _sort[i]; if (id < _puffs.Capacity) _puffs.Write(id, _puffBatch); else _flames.Write(id - _puffs.Capacity, _puffBatch); }
            _bedBatch.Draw(v.Position); _puffBatch.Draw(v.Position); _scrapBatch.Draw(v.Position); _sparkBatch.Draw(v.Position);
            Draws = (_bedBatch.Count > 0 ? 1 : 0) + (_puffBatch.Count > 0 ? 1 : 0) + (_scrapBatch.Count > 0 ? 1 : 0) + (_sparkBatch.Count > 0 ? 1 : 0) + _bolts.Shown; VerticesDrawn = 4 * (_bedBatch.Count + _puffBatch.Count + _scrapBatch.Count + _sparkBatch.Count) + _bolts.Vertices;
        }

        void Arrive(double time, SimContext sim, Vector3 eye)
        {
            _puffs.Clear(); _scraps.Clear(); _sparks.Clear(); _wheels.Clear(); _gusts.Clear(); _vortex.Clear(); _smoke.Clear(); _glow.Clear(); _bolts.Clear(); if (sim.Fire != null && sim.Fire.AnyActive || Smoky(sim)) _smoke.Prewarm(22f, time, sim, _wind, _puffs, eye, _density);
        }
        static bool Smoky(SimContext sim) { var all = sim.Structures?.All; if (all == null) return false; for (int i = 0; i < all.Count; i++) if (all[i].Rooms != null) for (int r = 0; r < all[i].Rooms.Length; r++) if (all[i].Rooms[r].Smoke > 0.04f) return true; return false; }

        public void Teardown() { _puffBatch?.Destroy(); _scrapBatch?.Destroy(); _sparkBatch?.Destroy(); _bedBatch?.Destroy(); _bolts?.Destroy(); _puffBatch = null; _scrapBatch = null; _sparkBatch = null; _bedBatch = null; _bolts = null; }
    }
}
