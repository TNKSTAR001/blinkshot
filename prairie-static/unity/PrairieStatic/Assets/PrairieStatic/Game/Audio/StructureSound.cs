using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Buildings under load. What is heard follows the real demand on the joints: timber works, then nails draw, then something lets go, and the
    /// letting go comes from the event log. Two buildings at a time, the one overhead first.
    /// </summary>
    internal sealed class StructureSound : SoundPart
    {
        sealed class Site
        {
            public Ladder Strain; public Emitter Flap; public Slot Slot; public int Wanted = -1; public float Demand, Worst; public Vector3 At, Middle, Flapping; public bool HasFlap, Tin, Inside, Barn, Crown;
        }
        readonly Site[] _sites = { new Site(), new Site() }; float _slow; int _turn;

        public override void Open(SoundScene s) { foreach (var b in _sites) { b.Strain = new Ladder(s.Field, Hearing.World, SoundGroup.Effects, 0f, "structure_strain_light", "structure_strain_heavy"); b.Flap = s.Field.Loop("tin_flap", Hearing.World); b.Slot = default; b.Wanted = -1; b.Demand = b.Worst = 0f; b.HasFlap = false; } _slow = 0f; _turn = 0; }

        public override void Frame(SoundScene s)
        {
            if ((_slow -= s.SimDt) <= 0f) { _slow = 0.12f; if (_turn++ % 4 == 0) Choose(s); Measure(s, _sites[_turn & 1]); }
            foreach (var b in _sites) Sound(s, b);
        }

        void Choose(SoundScene s)
        {
            var all = s.Sim.Structures?.All; _sites[0].Wanted = s.House?.Id ?? _sites[0].Wanted; int first = -1, second = -1; float a = 130f, c = 130f; if (all != null) for (int i = 0; i < all.Count; i++)
            {
                var h = all[i]; if (h.Archetype == null || h.Components == null) continue; float d = Vector3.Distance(Conv.V(h.Pose.Position), s.Ear) - Mathf.Max(h.Archetype.HalfExtents.X, h.Archetype.HalfExtents.Z); if (s.House != null && h.Id == s.House.Id) d = -100f; if (d < a) { second = first; c = a; first = h.Id; a = d; } else if (d < c) { second = h.Id; c = d; }
            }
            if (first == _sites[1].Wanted && first >= 0 || second == _sites[0].Wanted && second >= 0) { int t = first; first = second; second = t; } _sites[0].Wanted = first; _sites[1].Wanted = second;
        }

        /// <summary>The mean of the six hardest-worked pieces: one bad nail is not a building in trouble.</summary>
        void Measure(SoundScene s, Site b)
        {
            if (b.Slot.Id < 0) { b.Demand = b.Worst = 0f; b.HasFlap = false; return; } var h = s.Sim.Structures.Get(b.Slot.Id); if (h?.Components == null) return; Span<float> top = stackalloc float[6]; top.Clear(); int worst = -1; float most = 0f; b.HasFlap = false; float nearest = 60f;
            for (int i = 0; i < h.Components.Length; i++)
            {
                ref var c = ref h.Components[i]; if (c.Status > ComponentStatus.Loosened) continue; float q = c.Demand; if (q > top[5]) { int k = 5; while (k > 0 && top[k - 1] < q) { top[k] = top[k - 1]; k--; } top[k] = q; } if (q > most) { most = q; worst = i; }
                if (c.Status == ComponentStatus.Loosened && Sheet(h.Archetype.Components[i].Material)) { Vector3 p = Conv.V(h.Pose.TransformPoint(h.Archetype.Components[i].Local.Position)); float d = Vector3.Distance(p, s.Ear); if (d < nearest) { nearest = d; b.Flapping = p; b.HasFlap = true; } }
            }
            float sum = 0f; for (int i = 0; i < 6; i++) sum += top[i]; b.Demand = Mathf.Min(1.4f, sum / 6f); b.Worst = most; b.Middle = Conv.V(h.Pose.TransformPoint(new Vec3(0f, h.Archetype.EaveHeight * 0.8f, 0f))); if (worst >= 0) b.At = Conv.V(h.Pose.TransformPoint(h.Archetype.Components[worst].Local.Position)); else b.At = b.Middle;
            b.Tin = SoundScene.IsTin(h); b.Barn = h.Archetype.Id.StartsWith("postframe", StringComparison.Ordinal); b.Inside = s.House != null && s.House.Id == h.Id;
        }
        internal static bool Sheet(MaterialKind m) => m == MaterialKind.CorrugatedSteel || m == MaterialKind.StandingSeam || m == MaterialKind.Tin || m == MaterialKind.Aluminium;

        void Sound(SoundScene s, Site b)
        {
            if (!b.Slot.Follow(b.Wanted, s.SimDt)) { b.Strain.Silence(); b.Flap?.Silence(); return; } var hearing = b.Inside ? Hearing.Close : Hearing.World; float q = b.Demand; b.Strain.Move(hearing, b.Inside ? 14f : 0f);
            if (q > 0.12f) b.Strain.Set(Mathf.Min(1.15f, q), b.Slot.Db + (b.Inside ? 3f : 0f), Vector3.Lerp(b.Middle, b.At, 0.5f), 4f, b.Inside ? 0.6f : 0.15f); else b.Strain.Silence();
            if (b.Flap != null) if (b.HasFlap && s.Speed > 6f) { b.Flap.Hearing = hearing; b.Flap.Set(b.Flap.Sound.Spl + 38f * Mathf.Log10(s.Speed / 20f) + b.Slot.Db, b.Flapping, 5f, Mathf.Clamp(0.75f + 0.25f * s.Speed / 20f, 0.7f, 1.35f)); } else b.Flap.Silence();
            if (q < 0.25f || s.SimDt <= 0f) return; float db = b.Inside ? 0f : -2f, far = b.Inside ? 0f : 1f; Vector3 at = Vector3.Lerp(b.Middle, b.At, s.Next()) + new Vector3(2f * (s.Next() - 0.5f), 0f, 2f * (s.Next() - 0.5f));
            // Rates per second against demand: a groan now and then from a third of capacity, nails from three quarters, cracks close to the end.
            if (s.Chance(0.30f * Rise(q, 0.28f, 0.9f))) s.Field.Shot(s.Bank.Pick("barn_groan"), at, db + (b.Barn ? 0f : -9f) + 8f * (q - 0.9f), 4f, b.Barn ? 0.92f + 0.12f * s.Next() : 1.2f + 0.3f * s.Next(), 22000f, 0.35f, hearing);
            if (b.Tin && s.Chance(0.9f * Rise(q, 0.25f, 0.85f))) s.Field.Shot(s.Bank.Pick("tin_flex"), at, db - 8f + 12f * (q - 0.6f), 4f, 0.88f + 0.24f * s.Next(), 22000f, 0.2f, hearing);
            if (s.Chance(2.6f * Rise(q, 0.68f, 1.05f))) s.Field.Shot(s.Bank.Pick("nail_pull"), at, db - 4f + 5f * s.Next(), 3f, 0.9f + 0.25f * s.Next(), 22000f, 0.1f, hearing);
            if (s.Chance(0.8f * Rise(q, 0.85f, 1.1f))) s.Field.Shot(s.Bank.Pick("timber_crack"), at, db - 8f + 6f * s.Next(), 3f, 0.9f + 0.2f * s.Next(), 22000f, 0.15f, hearing);
        }
        static float Rise(float q, float from, float to) { float t = Mathf.Clamp01((q - from) / (to - from)); return t * t; }
        /// <summary>Highest demand among the two buildings listened to, for tests.</summary>
        public float Demand => Mathf.Max(_sites[0].Demand, _sites[1].Demand);
    }
}
