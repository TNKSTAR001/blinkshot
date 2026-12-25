using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Windows. Each pane has its own Glass material: rain, dirt and breath from the vehicle's state, and up to four stars of cracks whose places and reach follow from the part's damage alone, so the same
    /// truck always breaks the same way. At 1 the pane is gone and leaves its crumbs to the debris. The effects may put their own material on the pane in front of the player's eyes; this one is then only out of use.
    /// </summary>
    internal sealed class VehiclePanes
    {
        sealed class Pane { public VehiclePart Part; public Renderer Renderer; public GameObject Object; public Material Material; public Rect Area; public float Damage = -1f, Wet = -1f, Dirt = -1f, Fog = -1f; public bool Gone; }
        static readonly int[] Hits = { Shader.PropertyToID("_Hit0"), Shader.PropertyToID("_Hit1"), Shader.PropertyToID("_Hit2"), Shader.PropertyToID("_Hit3") };
        static readonly int Wetness = Shader.PropertyToID("_Wetness"), Dust = Shader.PropertyToID("_Dust"), Fog = Shader.PropertyToID("_Fog");
        readonly Pane[] _panes = new Pane[VehicleParts.Panes.Length];

        public VehiclePanes(VehicleRig rig)
        {
            for (int i = 0; i < _panes.Length; i++)
            {
                VehiclePart part = VehicleParts.Panes[i]; VehicleJoint j = rig.Parts[(int)part]; if (j == null) continue; Renderer r = VehicleRig.Main(j); if (r == null) continue; string glass = rig.Materials.Named(j.Node, "veh_glass") ?? "veh_glass";
                Material m = rig.Materials.Another(glass); rig.Materials.Keep(m); rig.Materials.Give(j.Node, glass, m); _panes[i] = new Pane { Part = part, Renderer = r, Object = j.Node.gameObject, Material = m, Area = UvArea(r) };
            }
        }

        static Rect UvArea(Renderer r)
        {
            MeshFilter f = r.GetComponent<MeshFilter>(); Vector2[] uv = f != null && f.sharedMesh != null && f.sharedMesh.isReadable ? f.sharedMesh.uv : null; if (uv == null || uv.Length == 0) return new Rect(-0.5f, -0.2f, 1f, 0.4f);
            Vector2 lo = uv[0], hi = uv[0]; for (int i = 1; i < uv.Length; i++) { lo = Vector2.Min(lo, uv[i]); hi = Vector2.Max(hi, uv[i]); } return new Rect(lo, hi - lo);
        }

        public Renderer Of(VehiclePart part) { for (int i = 0; i < _panes.Length; i++) if (_panes[i] != null && _panes[i].Part == part) return _panes[i].Gone ? null : _panes[i].Renderer; return null; }
        /// <summary>Share of the glass that is still in its frames, counted by area.</summary>
        public float Whole { get { float all = 0f, left = 0f; for (int i = 0; i < _panes.Length; i++) if (_panes[i] != null) { float a = _panes[i].Area.width * _panes[i].Area.height; all += a; if (!_panes[i].Gone) left += a; } return all > 0f ? left / all : 1f; } }

        public void Frame(VehicleRig rig)
        {
            VehicleState s = rig.State;
            for (int i = 0; i < _panes.Length; i++)
            {
                Pane p = _panes[i]; if (p == null) continue; float d = s.PartDamage[(int)p.Part]; bool gone = s.PartMissing[(int)p.Part] || d >= 0.999f; if (gone != p.Gone) { p.Gone = gone; p.Object.SetActive(!gone); } if (gone) continue;
                if (Mathf.Abs(d - p.Damage) > 0.004f) { p.Damage = d; Crack(rig, p, d); }
                // Side glass carries less of both than the windshield, which drives into the rain; the numbers of the state are the windshield's.
                float share = p.Part == VehiclePart.Windshield ? 1f : p.Part == VehiclePart.RearGlass ? 0.75f : 0.85f; Set(p.Material, Wetness, ref p.Wet, Mathf.Max(s.GlassWater * share, rig.Surface.Wetness * 0.9f)); Set(p.Material, Dust, ref p.Dirt, s.GlassDirt * (p.Part == VehiclePart.RearGlass ? 1.5f : 1f)); Set(p.Material, Fog, ref p.Fog, s.GlassFog);
            }
        }
        static void Set(Material m, int id, ref float last, float value) { if (Mathf.Abs(value - last) < 0.004f) return; last = value; m.SetFloat(id, value); }

        /// <summary>One star for a chip, two from a third, four when the pane is about to fall. Older cracks grow as newer ones appear.</summary>
        static void Crack(VehicleRig rig, Pane p, float d)
        {
            for (int k = 0; k < 4; k++)
            {
                float from = k == 0 ? 0.015f : 0.14f + k * 0.17f, grown = Mathf.Clamp01((d - from) / (1f - from)); if (d <= from) { p.Material.SetVector(Hits[k], Vector4.zero); continue; }
                int seed = 100 + (int)p.Part * 8 + k; float x = Mathf.Lerp(0.14f, 0.86f, rig.Hash(seed)), y = Mathf.Lerp(0.18f, 0.85f, rig.Hash(seed + 300)), size = Mathf.Max(p.Area.width, p.Area.height);
                float reach = Mathf.Lerp(0.035f, size * Mathf.Lerp(0.55f, 0.95f, rig.Hash(seed + 600)), Mathf.Pow(grown, 0.62f)); p.Material.SetVector(Hits[k], new Vector4(p.Area.x + x * p.Area.width, p.Area.y + y * p.Area.height, reach, rig.Hash(seed + 900)));
            }
        }
    }
}
