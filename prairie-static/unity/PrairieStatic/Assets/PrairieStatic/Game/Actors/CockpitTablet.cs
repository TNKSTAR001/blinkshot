using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// What the tablet on the dash shows until the interface draws its own picture there: the newest completed sweep round the vehicle, north up, with range rings and the truck in the middle. Painted a few
    /// rows per frame and only when a new sweep arrives or the truck has moved on, so it costs next to nothing.
    /// </summary>
    internal sealed class CockpitTablet
    {
        const int W = 256, H = 160, RowsPerFrame = 8; readonly Texture2D _texture; readonly Color32[] _px = new Color32[W * H]; RadarScan _scan, _drawn; Vector2 _at, _site; int _row = -1; float _wait; readonly int _vehicle;
        static readonly Color32 Back = new Color32(13, 15, 17, 255), Ink = new Color32(226, 220, 204, 255), Rule = new Color32(58, 62, 64, 255);
        /// <summary>dBZ steps of the picture: slate, greens, amber, red, bone. Not the colours of any real service.</summary>
        static readonly Color32[] Steps = { new Color32(30, 38, 42, 255), new Color32(38, 60, 58, 255), new Color32(44, 92, 74, 255), new Color32(66, 128, 76, 255), new Color32(132, 158, 70, 255), new Color32(206, 164, 58, 255), new Color32(214, 116, 44, 255), new Color32(186, 58, 40, 255), new Color32(150, 40, 62, 255), new Color32(224, 208, 196, 255) };

        public CockpitTablet(int vehicle) { _vehicle = vehicle; _texture = new Texture2D(W, H, TextureFormat.RGBA32, false, false) { name = "tablet radar", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; for (int i = 0; i < _px.Length; i++) _px[i] = Back; _texture.SetPixels32(_px); _texture.Apply(false, false); }

        public Texture Picture(GameContext g, VehicleRig rig, in FrameInfo f)
        {
            if (_row < 0)
            {
                _wait -= f.RealDt; if (_wait > 0f) return _texture; _wait = 0.5f; RadarScan scan = Newest(g.Sim, out Vector2 site); var at = new Vector2(rig.State.Body.Position.X, rig.State.Body.Position.Z); if (scan == null || ReferenceEquals(scan, _drawn) && (at - _at).sqrMagnitude < 60f * 60f) return _texture; _scan = scan; _site = site; _at = at; _row = 0;
            }
            int to = Mathf.Min(H, _row + RowsPerFrame); for (; _row < to; _row++) Paint(_row); if (_row >= H) { _row = -1; _drawn = _scan; _texture.SetPixels32(_px); _texture.Apply(false, false); } return _texture;
        }

        /// <summary>The latest finished sweep of the nearest site that is on the air, lowest tilt first.</summary>
        RadarScan Newest(SimContext sim, out Vector2 site)
        {
            site = Vector2.zero; if (sim.Radar == null || sim.Radar.Sites == null) return null; RadarScan best = null; IReadOnlyList<RadarSiteDef> sites = sim.Radar.Sites;
            for (int i = 0; i < sites.Count; i++) { RadarSiteDef d = sites[i]; RadarScan s = sim.Radar.Latest(d.Id, d.Tilts != null && d.Tilts.Length > 0 ? d.Tilts[0] : 0.5f); if (s == null || best != null && s.EndTime <= best.EndTime) continue; best = s; site = new Vector2(d.Position.X, d.Position.Z); }
            return best;
        }

        void Paint(int y)
        {
            const float metresPerPixel = 160f; float dz = (y - H * 0.5f) * metresPerPixel;
            for (int x = 0; x < W; x++)
            {
                float dx = (x - W * 0.5f) * metresPerPixel; Vector2 p = _at + new Vector2(dx, dz) - _site; float range = p.magnitude; Color32 c = Back; int gate = Mathf.FloorToInt((range - _scan.FirstGate) / Mathf.Max(1f, _scan.GateSpacing));
                if (gate >= 0 && gate < _scan.Gates && _scan.Rays > 0) { float a = Mathf.Atan2(p.x, p.y) / (2f * Mathf.PI); int ray = Mathf.FloorToInt((a - Mathf.Floor(a)) * _scan.Rays) % _scan.Rays; float dbz = _scan.Reflectivity[ray * _scan.Gates + gate]; if (!float.IsNaN(dbz) && dbz > 5f) c = Steps[Mathf.Clamp((int)((dbz - 5f) / 7f), 0, Steps.Length - 1)]; }
                float r = Mathf.Sqrt(dx * dx + dz * dz), ring = Mathf.Abs(Mathf.Repeat(r + 2500f, 5000f) - 2500f); if (r > 2500f && ring < 70f) c = Color32.Lerp(c, Rule, 0.8f); if (Mathf.Abs(dx) < 700f && Mathf.Abs(dz) < 90f || Mathf.Abs(dz) < 700f && Mathf.Abs(dx) < 90f) c = Ink; _px[y * W + x] = c;
            }
        }
        public void Destroy() => Object.Destroy(_texture);
    }
}
