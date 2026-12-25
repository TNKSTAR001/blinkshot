using System;
using System.Collections.Generic;
using System.Globalization;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Changes one thing about an otherwise identical building, for the wind lab, acceptance tests and prior damage. Written as "target:value" in
    /// StructurePlacement.Options:
    ///   garage-door:weak | rated | removed | 0.7      strength of the garage door's track and rollers (rated = built for 1.9 kPa)
    ///   anchors:missing-3 | none | 0.5                 the third anchor along the sills never got its nut; all missing; all at half strength
    ///   clips:none | toe-nails | 0.8                   truss-to-wall ties left off (toe-nails only), or scaled
    ///   windows:0.8  doors:0.8  shingles:0.7  decking:0.7  siding:0.7  walls:0.8  tin:0.7  chimney:0.6
    ///   connection:412=0.3                             one joint by id
    ///   component:57=0.5                               every joint that holds one component
    /// Unknown words are ignored so that old saves and scenarios keep loading.
    /// </summary>
    public static class StructureOptions
    {
        /// <summary>Calls apply(joint, scale) for every joint an option touches. Later options win.</summary>
        internal static void Apply(string[] options, StructureArchetype a, Action<int, float> apply)
        {
            if (options == null) return;
            foreach (string option in options)
            {
                if (string.IsNullOrEmpty(option)) continue; int colon = option.IndexOf(':'); if (colon <= 0) continue; string target = option.Substring(0, colon).Trim(), value = option.Substring(colon + 1).Trim();
                switch (target)
                {
                    case "garage-door": Holding(a, c => c.Kind == ComponentKind.GarageDoor || c.Kind == ComponentKind.SlidingDoor, value == "weak" ? 0.62f : value == "rated" ? 1.95f : Factor(value, 1f), apply); break;
                    case "windows": Holding(a, c => c.Kind == ComponentKind.Window, Factor(value, 1f), apply); break;
                    case "doors": Holding(a, c => c.Kind == ComponentKind.Door || c.Kind == ComponentKind.SlidingDoor, Factor(value, 1f), apply); break;
                    case "shingles": Holding(a, c => c.Kind == ComponentKind.RoofCover, Factor(value, 1f), apply); break;
                    case "decking": Holding(a, c => c.Kind == ComponentKind.RoofDeck, Factor(value, 1f), apply); break;
                    case "siding": Holding(a, c => c.Kind == ComponentKind.Siding, Factor(value, 1f), apply); break;
                    case "tin": Holding(a, c => c.Kind == ComponentKind.MetalRoofPanel || c.Kind == ComponentKind.MetalWallPanel, Factor(value, 1f), apply); break;
                    case "chimney": Holding(a, c => c.Kind == ComponentKind.Chimney, Factor(value, 1f), apply); break;
                    case "walls": Holding(a, c => c.Kind == ComponentKind.WallFrame, Factor(value, 1f), apply); break;
                    case "clips": Heels(a, value == "none" || value == "toe-nails" ? 0.3f : Factor(value, 1f), apply); break;
                    case "anchors": Anchors(a, value, apply); break;
                    case "connection": if (Pair(value, out int joint, out float js) && joint >= 0 && joint < a.Connections.Length) apply(joint, js); break;
                    case "component": if (Pair(value, out int part, out float ps)) Holding(a, c => c.Id == part, ps, apply); break;
                }
            }
        }
        static float Factor(string v, float fallback)
        {
            if (v == "none" || v == "removed") return 0f; if (v == "weak") return 0.6f; if (v == "strong" || v == "rated") return 1.6f; return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f >= 0f ? MathF.Min(f, 10f) : fallback;
        }
        static bool Pair(string v, out int id, out float scale)
        {
            id = -1; scale = 1f; int e = v.IndexOf('='); return e > 0 && int.TryParse(v.Substring(0, e), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && float.TryParse(v.Substring(e + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && scale >= 0f;
        }
        static void Holding(StructureArchetype a, Predicate<ComponentDef> which, float scale, Action<int, float> apply) { foreach (ConnectionDef j in a.Connections) if (which(a.Components[j.A])) apply(j.Id, scale); }
        static void Heels(StructureArchetype a, float scale, Action<int, float> apply)
        {
            foreach (ConnectionDef j in a.Connections) if (a.Components[j.A].Kind == ComponentKind.Truss && j.B >= 0 && j.Axis.Y > 0.7f && a.Components[j.B].Kind != ComponentKind.Truss) apply(j.Id, scale);
        }
        /// <summary>Anchor joints in building order, front wall first from left to right.</summary>
        public static List<int> AnchorJoints(StructureArchetype a)
        {
            var list = new List<int>(); foreach (ConnectionDef j in a.Connections) if ((j.Kind == ConnectionKind.AnchorBolt || j.Kind == ConnectionKind.CutNail || j.Kind == ConnectionKind.PostEmbed) && (j.B < 0 || a.Components[j.B].Kind == ComponentKind.Foundation)) list.Add(j.Id); return list;
        }
        static void Anchors(StructureArchetype a, string value, Action<int, float> apply)
        {
            List<int> all = AnchorJoints(a); const string missing = "missing-";
            if (value.StartsWith(missing, StringComparison.Ordinal)) { if (int.TryParse(value.Substring(missing.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int which) && which >= 1 && which <= all.Count) apply(all[which - 1], 0f); return; }
            float scale = value == "missing" ? 0f : Factor(value, 1f); foreach (int j in all) apply(j, scale);
        }
    }
}
