using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Things that happen once: joints, panels, glass, trees, poles, wires, blows. When a building comes apart hundreds of these fall into one second;
    /// each kind has an allowance, so the ear gets the start of it, the big pieces, and then the collapse itself.
    /// </summary>
    internal sealed class EventSound : SoundPart
    {
        enum Kind { Nail, Sheet, Timber, Glass, Hit, Tree, Wire, Big, Misc, Count }
        // Per second, and how many may come at once.
        static readonly float[] Rate = { 7f, 6f, 5f, 5f, 12f, 3f, 5f, 0.8f, 3f }, Burst = { 5f, 5f, 4f, 5f, 8f, 3f, 5f, 2f, 4f }; readonly float[] _left = new float[(int)Kind.Count];

        public override void Open(SoundScene s) => Array.Copy(Burst, _left, _left.Length);
        public override void Frame(SoundScene s) { for (int i = 0; i < _left.Length; i++) _left[i] = Mathf.Min(Burst[i], _left[i] + Rate[i] * s.SimDt); }

        void Fire(SoundScene s, Kind kind, string family, in Vec3 at, float db = 0f, float pitch = 1f, float delay = 0f, bool close = false, float lowpass = 22000f)
        {
            if (_left[(int)kind] < 1f) return; var d = s.Bank.Pick(family); if (d != null) Fire(s, kind, d, at, db, pitch, delay, close, lowpass);
        }
        void Fire(SoundScene s, Kind kind, SoundDef d, in Vec3 at, float db, float pitch, float delay, bool close, float lowpass)
        {
            if (d == null || _left[(int)kind] < 1f) return; _left[(int)kind] -= 1f; Vector3 p = Conv.V(at); float height = s.Sim.Terrain != null ? Mathf.Max(0f, p.y - s.Sim.Terrain.Height(p.x, p.z)) : 1f;
            s.Field.Shot(d, p, db + 3f * (s.Next() - 0.5f), height, pitch * (0.95f + 0.10f * s.Next()), lowpass, close ? 0.35f : 0f, close ? Hearing.Close : Hearing.World, 0f, delay);
        }
        static bool Inside(SoundScene s, int structure) => s.House != null && s.House.Id == structure;

        public override void Event(SoundScene s, in SimEvent e)
        {
            Vec3 at = e.Position; switch (e.Type)
            {
                case SimEventType.ConnectionFailed: Joint(s, e); break;
                case SimEventType.ComponentDetached: Piece(s, e); break;
                case SimEventType.ComponentDamaged: { var c = Component(s, e, out _); if (c != null && c.Kind == ComponentKind.Window && e.Value0 > 0.5f) Pane(s, e, c); break; }
                case SimEventType.EnvelopeBreached: if (e.Value0 > 0.8f) Fire(s, Kind.Timber, "timber_splinter", at, -2f, 1f, 0f, Inside(s, e.Subject.Id)); break;
                case SimEventType.InternalPressureJump: if (Inside(s, e.Subject.Id) && Mathf.Abs(e.Value0) > 150f) { var pop = s.Bank.Pick("pressure_pop"); if (pop != null) s.Field.Flat(pop, 0f, Hearing.Close, SoundGroup.Effects); } break;
                case SimEventType.SectionCollapsed: Fall(s, e); break;
                case SimEventType.DebrisImpact: Blow(s, e); break;
                case SimEventType.TreeDamaged:
                    var hurt = (TreeDamage)(int)e.Value0; if (hurt == TreeDamage.LimbsBroken) Fire(s, Kind.Tree, "limb_snap", at + Vec3.Up * 5f); else if (hurt == TreeDamage.TrunkSnapped) { Fire(s, Kind.Tree, "trunk_crack", at + Vec3.Up * 2f); Fire(s, Kind.Big, "tree_fall", at, 0f, 1f, 1.1f); } else if (hurt == TreeDamage.Uprooted) { Fire(s, Kind.Tree, "tree_uproot", at); Fire(s, Kind.Big, "tree_fall", at, 0f, 1f, 1.6f); } break;
                case SimEventType.PoleFailed: Fire(s, Kind.Tree, "pole_snap", at); break;
                case SimEventType.FenceDowned: Fire(s, Kind.Wire, "fence_ping", at); break;
                case SimEventType.ConductorFailed: Fire(s, Kind.Wire, "conductor_whip", at); break;
                case SimEventType.ElectricalArc: if (e.Subject.Kind == EntityKind.PowerNode && Transformer(s, e.Subject.Id)) Fire(s, Kind.Big, "transformer_blow", at); else Fire(s, Kind.Wire, "power_arc", at, Mathf.Clamp(6f * Mathf.Log10(Mathf.Max(1f, e.Value0) / 20000f), -9f, 4f)); break;
                case SimEventType.BreakerTripped: Fire(s, Kind.Misc, "breaker_clunk", at); break;
                case SimEventType.ConsumerLostPower: case SimEventType.ConsumerPowerRestored: if (e.Source.Kind == EntityKind.Structure && Inside(s, e.Source.Id) || e.Subject.Kind == EntityKind.Structure && Inside(s, e.Subject.Id)) Fire(s, Kind.Misc, e.Type == SimEventType.ConsumerLostPower ? "house_power_off" : "house_power_on", Conv.S(s.Ear + Vector3.forward * 2f), 0f, 1f, 0f, true); break;
                case SimEventType.BackupPowerStarted: Fire(s, Kind.Misc, "generator_start", at); break;
                case SimEventType.FireIgnited: Fire(s, Kind.Misc, "fire_ignite", at); break;
                case SimEventType.FireExtinguished: Fire(s, Kind.Misc, "steam_hiss", at); break;
            }
        }

        static bool Transformer(SoundScene s, int node) { var all = s.Sim.District?.PowerNodes; return all != null && (uint)node < (uint)all.Length && all[node].Transformer; }
        static ComponentDef Component(SoundScene s, in SimEvent e, out StructureInstance house) { house = s.Sim.Structures?.Get(e.Subject.Id); var all = house?.Archetype?.Components; return all != null && (uint)e.Subject.Sub < (uint)all.Length ? all[e.Subject.Sub] : null; }

        void Joint(SoundScene s, in SimEvent e)
        {
            var h = s.Sim.Structures?.Get(e.Subject.Id); var all = h?.Archetype?.Connections; if (all == null || (uint)e.Subject.Sub >= (uint)all.Length) return; bool close = Inside(s, e.Subject.Id); float db = close ? 0f : -2f;
            switch (all[e.Subject.Sub].Kind)
            {
                case ConnectionKind.CommonNail: case ConnectionKind.RingShankNail: case ConnectionKind.ToeNail: case ConnectionKind.CutNail: case ConnectionKind.Staple: case ConnectionKind.HurricaneClip: case ConnectionKind.Strap: Fire(s, Kind.Nail, "nail_pull", e.Position, db, 1f, 0f, close); break;
                case ConnectionKind.Screw: Fire(s, Kind.Nail, "nail_pull", e.Position, db - 2f, 1.25f, 0f, close); break;
                case ConnectionKind.Bolt: case ConnectionKind.Weld: case ConnectionKind.Rivet: case ConnectionKind.Pin: case ConnectionKind.AnchorBolt: Fire(s, Kind.Timber, "tin_clang", e.Position, db + 2f, 0.72f, 0f, close); break;
                case ConnectionKind.HingeLatch: Fire(s, Kind.Timber, "timber_crack", e.Position, db, 1.1f, 0f, close); break; case ConnectionKind.GarageTrack: Fire(s, Kind.Big, "garage_buckle", e.Position, db, 1f, 0f, close); break;
                case ConnectionKind.PostEmbed: Fire(s, Kind.Timber, "beam_break", e.Position, db, 1f, 0f, close); break; case ConnectionKind.Cable: Fire(s, Kind.Wire, "conductor_whip", e.Position, db, 1.15f, 0f, close); break;
            }
        }

        void Piece(SoundScene s, in SimEvent e)
        {
            var c = Component(s, e, out var h); if (c == null) return; bool close = Inside(s, e.Subject.Id); float size = 4f * c.HalfExtents.X * Mathf.Max(c.HalfExtents.Y, c.HalfExtents.Z), db = Mathf.Clamp(5f * Mathf.Log10(Mathf.Max(0.05f, size) / 3f), -7f, 4f), deep = Mathf.Clamp(Mathf.Pow(3f / Mathf.Max(0.4f, size), 0.12f), 0.8f, 1.25f); Vec3 at = e.Position;
            if (StructureSound.Sheet(c.Material) && c.Kind != ComponentKind.GarageDoor && c.Kind != ComponentKind.SiloShell) { Fire(s, Kind.Sheet, "tin_rip", at, db, deep, 0f, close); if (s.Next() < 0.5f) Fire(s, Kind.Sheet, "tin_tumble", at, db - 2f, deep, 0.8f + s.Next(), close); return; }
            switch (c.Kind)
            {
                case ComponentKind.Window: Pane(s, e, c); break; case ComponentKind.GarageDoor: Fire(s, Kind.Big, "garage_buckle", at, 0f, 1f, 0f, close); break; case ComponentKind.SiloShell: case ComponentKind.Tank: Fire(s, Kind.Big, "bin_buckle", at); break;
                case ComponentKind.RoofDeck: case ComponentKind.WallSheathing: case ComponentKind.Ceiling: case ComponentKind.InteriorWall: Fire(s, Kind.Sheet, "sheathing_tear", at, db, deep, 0f, close); break;
                case ComponentKind.RoofCover: Fire(s, Kind.Sheet, "shingles_rip", at, db, deep, 0f, close); break; case ComponentKind.Siding: case ComponentKind.Fascia: Fire(s, Kind.Sheet, "sheathing_tear", at, db - 5f, 1.25f, 0f, close); break;
                case ComponentKind.Truss: case ComponentKind.Beam: case ComponentKind.Post: case ComponentKind.PorchPost: case ComponentKind.PorchRoof: case ComponentKind.Gable: case ComponentKind.WallFrame: Fire(s, Kind.Timber, c.Kind == ComponentKind.PorchRoof || c.Kind == ComponentKind.Gable ? "roof_lift" : "beam_break", at, db, 1f, 0f, close); break;
                case ComponentKind.Door: case ComponentKind.SlidingDoor: case ComponentKind.Girt: case ComponentKind.Purlin: case ComponentKind.Brace: Fire(s, Kind.Timber, "timber_splinter", at, db, deep, 0f, close); break;
                case ComponentKind.Chimney: Fire(s, Kind.Timber, "brick_fall", at, 0f, 1f, 0f, close); break; case ComponentKind.BridgeTrussMember: case ComponentKind.BridgeDeckPanel: case ComponentKind.BridgeRail: case ComponentKind.Mast: case ComponentKind.Antenna: case ComponentKind.Catwalk: case ComponentKind.Spout: case ComponentKind.ConveyorLeg: case ComponentKind.SignPanel: case ComponentKind.Awning: Fire(s, Kind.Sheet, "tin_clang", at, db + 2f, 0.8f, 0f, close); break;
                default: Fire(s, Kind.Timber, "timber_crack", at, db, 1f, 0f, close); break;
            }
        }
        void Pane(SoundScene s, in SimEvent e, ComponentDef c) { bool big = c.HalfExtents.X * c.HalfExtents.Y > 0.28f, close = Inside(s, e.Subject.Id); Fire(s, Kind.Glass, big ? "glass_large" : "glass_small", e.Position, 0f, 1f, 0f, close); if (s.Next() < 0.6f) Fire(s, Kind.Glass, "glass_tinkle", e.Position, 0f, 1f, 0.5f + 0.7f * s.Next(), close); }

        void Fall(SoundScene s, in SimEvent e)
        {
            var h = s.Sim.Structures?.Get(e.Subject.Id); string id = h?.Archetype?.Id ?? ""; bool close = Inside(s, e.Subject.Id); if (e.Value0 < 6f) { Fire(s, Kind.Timber, "beam_break", e.Position, 0f, 1f, 0f, close); return; }
            bool whole = h != null && e.Value0 > 0.18f * h.Components.Length; if (!whole) { Fire(s, Kind.Big, "roof_lift", e.Position, 0f, 1f, 0f, close); return; }
            string name = id.StartsWith("postframe_barn", StringComparison.Ordinal) || id.StartsWith("grain", StringComparison.Ordinal) || id.StartsWith("bridge", StringComparison.Ordinal) ? "collapse_barn" : id.StartsWith("postframe", StringComparison.Ordinal) || id == "relay_station" ? "collapse_shed" : "collapse_house"; Fire(s, Kind.Big, name, e.Position, 0f, 1f, 0f, close);
        }

        void Blow(SoundScene s, in SimEvent e)
        {
            float energy = Mathf.Max(0.5f, e.Value0); if (energy < 1.5f) return; string size = energy < 18f ? "small" : energy < 260f ? "medium" : "large"; bool vehicle = e.Source.Kind == EntityKind.Vehicle, close = vehicle && s.InCab && s.Truck != null && s.Truck.Id == e.Source.Id || e.Source.Kind == EntityKind.StructureComponent && Inside(s, e.Source.Id);
            bool glass = vehicle && (e.Source.Sub == (int)VehiclePart.Windshield || e.Source.Sub == (int)VehiclePart.RearGlass || e.Source.Sub >= (int)VehiclePart.GlassFL && e.Source.Sub <= (int)VehiclePart.GlassRR); bool ground = !vehicle && e.Source.Kind != EntityKind.Structure && e.Source.Kind != EntityKind.StructureComponent && e.Source.Kind != EntityKind.Pole;
            if (ground) size = energy < 90f ? "small" : energy < 1600f ? "medium" : "large"; var d = s.Bank.Pick((glass ? "debris_glass_" : ground ? "debris_ground_" : "debris_body_") + size); if (d == null) return;
            Fire(s, Kind.Hit, d, e.Position, d.Tag > 0f ? Mathf.Clamp(7f * Mathf.Log10(energy / d.Tag), -9f, 6f) : 0f, vehicle ? 1f : 0.85f, 0f, close, vehicle || ground ? 22000f : 7000f);
        }
    }
}
