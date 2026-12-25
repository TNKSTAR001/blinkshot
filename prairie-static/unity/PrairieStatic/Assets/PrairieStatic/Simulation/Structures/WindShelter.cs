using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// How much neighbours take out of the wind before it reaches a building: the houses and trees that stand upwind, by how much of its width they
    /// cover, how tall they are and how far away. A neighbour that has been blown apart shelters nobody, and bare trees little.
    /// </summary>
    internal sealed class WindShelter
    {
        const float BuildingReach = 90f, TreeReach = 60f, Floor = 0.65f;
        readonly StructureSystem _system; readonly List<int[]> _buildings = new List<int[]>(), _trees = new List<int[]>(); public WindShelter(StructureSystem system) { _system = system; }

        /// <summary>Lists who can shelter whom. Called when buildings are placed.</summary>
        public void Rebuild()
        {
            _buildings.Clear(); _trees.Clear(); TreeDef[] trees = _system.Context.District?.Trees ?? Array.Empty<TreeDef>(); var near = new List<int>();
            for (int i = 0; i < _system.CountOf; i++)
            {
                Vec2 p = _system.At(i).S.Pose.Position.XZ; near.Clear(); for (int k = 0; k < _system.CountOf; k++) if (k != i && _system.At(k).S.Archetype.SurveyFamily != "bridge" && Vec2.Distance(p, _system.At(k).S.Pose.Position.XZ) < BuildingReach) near.Add(k); _buildings.Add(near.ToArray()); near.Clear();
                for (int t = 0; t < trees.Length; t++) if (trees[t].Height > 2.5f && Vec2.Distance(p, trees[t].Position) < TreeReach) near.Add(t); _trees.Add(near.ToArray());
            }
        }

        /// <summary>Factor on wind speed at building i, 1 in the open, never below 0.65: gusts reach over and around anything.</summary>
        public float At(int i)
        {
            if (i >= _buildings.Count) return 1f; StructureInstance s = _system.At(i).S; Vec3 wind = _system.Context.Weather != null ? _system.Context.Weather.SampleWind(s.Pose.TransformPoint(new Vec3(0f, s.Archetype.EaveHeight, 0f)), s.Archetype.EaveHeight, _system.Context.Time) : Vec3.Zero; Vec2 d = wind.XZ.Normalized; if (d.SqrLength < 0.5f) return 1f;
            float half = s.Archetype.Footprint.Length * 0.5f, height = MathF.Max(2f, s.Archetype.RidgeHeight), lost = 0f; Vec2 at = s.Pose.Position.XZ;
            foreach (int k in _buildings[i])
            {
                StructureInstance o = _system.At(k).S; Vec2 r = at - o.Pose.Position.XZ; float along = Vec2.Dot(r, d), side = MathF.Abs(Vec2.Cross(r, d)), oh = o.Archetype.RidgeHeight, ow = o.Archetype.Footprint.Length * 0.42f; if (along < 2f || side > half + ow) continue;
                float standing = o.RemainingComponents / (float)o.Components.Length, cover = MathX.Saturate((half + ow - side) / (2f * MathF.Min(half, ow))); lost += 0.32f * cover * MathX.Saturate(standing * 1.6f - 0.6f) * MathX.Saturate(oh / height) * MathF.Exp(-along / (7f * oh));
            }
            TreeDef[] trees = _system.Context.District?.Trees; IReadOnlyList<TreeState> states = _system.Context.Crops?.Trees;
            foreach (int t in _trees[i])
            {
                TreeDef tree = trees[t]; Vec2 r = at - tree.Position; float along = Vec2.Dot(r, d), side = MathF.Abs(Vec2.Cross(r, d)); if (along < 1f || side > half + tree.CrownRadius) continue; float leaf = 1f; if (states != null && t < states.Count) { TreeState ts = states[t]; if (ts.Fallen) continue; leaf = 1f - 0.7f * MathF.Max(ts.Defoliation, ts.LimbLoss); }
                lost += 0.10f * leaf * MathX.Saturate(tree.CrownRadius / half) * MathX.Saturate(tree.Height / height) * MathF.Exp(-along / (5f * tree.Height));
            }
            return MathX.Clamp(1f - lost, Floor, 1f);
        }
    }
}
