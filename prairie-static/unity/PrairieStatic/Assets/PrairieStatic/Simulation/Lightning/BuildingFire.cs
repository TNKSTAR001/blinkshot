using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// What fire needs to know about one building: which parts touch, what lies above each part and keeps the rain off it, which room it burns in,
    /// and how hot, wet and burnt everything is. Geometry is worked out once, when the building is first heated; state is saved.
    /// Works in the structure's own frame, so an old farmhouse at an angle costs nothing extra.
    /// </summary>
    internal sealed class BuildingFire
    {
        /// <summary>Node values for parts that are not burning.</summary>
        public const int Idle = -1, Spent = -2;
        const int Samples = 5;

        public readonly int StructureId; public StructureInstance Home; public readonly ComponentDef[] Defs; public readonly RoomDef[] RoomDefs; public readonly int Count, Rooms;

        // ---- geometry
        public readonly Aabb[] Box; public readonly FireFuel.SolidTraits[] Traits; public readonly bool[] Burnable;
        /// <summary>Direction through the thinnest side of each part, its face area in m2, and whether it stands upright.</summary>
        public readonly Vec3[] Normal; public readonly float[] Face; public readonly bool[] Upright;
        /// <summary>Whether losing the part opens its room to the outside, and leakage of each room through everything still in place, m2.</summary>
        public readonly bool[] Outer; public readonly float[] Leak;
        /// <summary>Touching parts of c are Near[NearStart[c] .. NearStart[c + 1]); weight is how well flames of c reach them: up 1.8, across 0.75, down 0.22.</summary>
        public readonly int[] NearStart; public int[] Near; public float[] NearWeight;
        /// <summary>Room each part stands in, -1 outdoors, and the room on its other side if it is a partition or ceiling.</summary>
        public readonly int[] Room, Beyond;
        readonly int[] _coverStart; int[] _cover;
        public readonly float Radius, Top;

        // ---- state
        public readonly int[] Node;
        /// <summary>Per part: progress toward catching fire 0..1, water on it kg/m2, how far it is burnt or heated through 0..1, share open to the sky 0..1.</summary>
        public readonly float[] Preheat, Water, Wear, Open;
        /// <summary>Per room: gas temperature deg C, smoke g/m3, oxygen as a share of fresh air.</summary>
        public readonly float[] Heat, Smoke, Oxygen;
        public Vec3 Wind; public float Rain, Dead = 0.1f, Air = 25f; 
        /// <summary>Heat being released, MW, and its centre in the world. Busy is false once nothing in the building is alight, warm or smoky.</summary>
        public float Power; public Vec3 Center; public bool Busy = true;
        /// <summary>What the event log has already heard about this fire: kinds of part, rooms, and when it last heard anything.</summary>
        public ulong ToldKinds; public uint ToldRooms; public double ToldAt = -100.0;

        public BuildingFire(StructureInstance home)
        {
            Home = home; StructureId = home.Id; Defs = home.Archetype.Components; RoomDefs = home.Archetype.Rooms ?? Array.Empty<RoomDef>(); Count = Math.Min(Defs.Length, home.Components.Length); Rooms = RoomDefs.Length;
            Box = new Aabb[Count]; Traits = new FireFuel.SolidTraits[Count]; Burnable = new bool[Count]; Room = new int[Count]; Beyond = new int[Count]; Node = new int[Count]; Preheat = new float[Count]; Water = new float[Count]; Wear = new float[Count]; Open = new float[Count]; Normal = new Vec3[Count]; Face = new float[Count]; Upright = new bool[Count]; Outer = new bool[Count]; NearStart = new int[Count + 1]; _coverStart = new int[Count * Samples + 1];
            Heat = new float[Rooms]; Smoke = new float[Rooms]; Oxygen = new float[Rooms]; Leak = new float[Rooms]; for (int r = 0; r < Rooms; r++) { Heat[r] = 25f; Oxygen[r] = 1f; Leak[r] = MathF.Max(0f, RoomDefs[r].LeakArea); }
            Vec3 h = home.Archetype.HalfExtents; Radius = MathF.Sqrt(h.X * h.X + h.Z * h.Z); Top = MathF.Max(home.Archetype.RidgeHeight, 2f * h.Y);
            for (int c = 0; c < Count; c++)
            {
                ComponentDef d = Defs[c]; Vec3 e = d.HalfExtents; Node[c] = Idle; Box[c] = BoundsOf(d); Traits[c] = FireFuel.Solid(d.Material, d.Kind); Burnable[c] = d.FuelLoad > 0f; float thin = MathF.Max(0.001f, MathF.Min(e.X, MathF.Min(e.Y, e.Z)));
                Normal[c] = d.Local.Rotation.Rotate(e.Y <= e.X && e.Y <= e.Z ? Vec3.Up : e.X <= e.Z ? Vec3.Right : Vec3.Forward); Face[c] = 4f * e.X * e.Y * e.Z / thin; Upright[c] = MathF.Abs(Normal[c].Y) < 0.3f; FindRooms(c, thin);
                Outer[c] = d.OpeningArea > 0f && Beyond[c] < 0 && Room[c] >= 0 && d.Zone != CpZone.Interior && d.Kind != ComponentKind.InteriorWall && d.Kind != ComponentKind.Ceiling && d.Kind != ComponentKind.Furnishing; if (Outer[c]) Leak[Room[c]] += MathF.Max(0f, d.LeakArea);
            }
            Link(); FindCovers(); UpdateOpen();
        }

        static Aabb BoundsOf(ComponentDef d)
        {
            Vec3 x = d.Local.Rotation.Rotate(new Vec3(d.HalfExtents.X, 0, 0)), y = d.Local.Rotation.Rotate(new Vec3(0, d.HalfExtents.Y, 0)), z = d.Local.Rotation.Rotate(new Vec3(0, 0, d.HalfExtents.Z));
            var e = new Vec3(MathF.Abs(x.X) + MathF.Abs(y.X) + MathF.Abs(z.X), MathF.Abs(x.Y) + MathF.Abs(y.Y) + MathF.Abs(z.Y), MathF.Abs(x.Z) + MathF.Abs(y.Z) + MathF.Abs(z.Z)); return new Aabb(d.Local.Position - e, d.Local.Position + e);
        }

        /// <summary>
        /// Room a part stands in, and the one on its other side when it is a board between two rooms. A roof has only the sky beyond it, and a layer
        /// of insulation holds nothing back once the ceiling under it is gone.
        /// </summary>
        void FindRooms(int c, float thin)
        {
            ComponentDef d = Defs[c]; Vec3 m = Box[c].Center, step = Normal[c] * (thin + 0.35f); int a = RoomAt(m + step), b = RoomAt(m - step), r = d.Room >= 0 && d.Room < Rooms ? d.Room : RoomAt(m); if (r < 0) r = a >= 0 ? a : b; if (r < 0 && d.Sheltered) r = RoomBelow(m);
            bool divides = thin < 0.16f && Face[c] > 0.3f && d.Material != MaterialKind.Insulation && d.Kind != ComponentKind.RoofDeck && d.Kind != ComponentKind.RoofCover && d.Kind != ComponentKind.MetalRoofPanel && d.Kind != ComponentKind.Truss && d.Kind != ComponentKind.Furnishing; Room[c] = r; Beyond[c] = !divides ? -1 : a >= 0 && a != r ? a : b >= 0 && b != r ? b : -1;
        }
        /// <summary>Open roof framing over a garage or barn belongs to the space it covers.</summary>
        int RoomBelow(Vec3 p) { for (int r = 0; r < Rooms; r++) { Vec3 d = p - RoomDefs[r].Center, h = RoomDefs[r].HalfExtents; if (MathF.Abs(d.X) <= h.X + 0.3f && MathF.Abs(d.Z) <= h.Z + 0.3f && d.Y > 0f && d.Y < h.Y + 4f) return r; } return -1; }
        /// <summary>Smallest room containing a point of the structure's frame, -1 when outdoors.</summary>
        public int RoomAt(Vec3 p)
        {
            int best = -1; float size = float.MaxValue;
            for (int r = 0; r < Rooms; r++) { Vec3 d = p - RoomDefs[r].Center, h = RoomDefs[r].HalfExtents; if (MathF.Abs(d.X) > h.X || MathF.Abs(d.Y) > h.Y || MathF.Abs(d.Z) > h.Z) continue; float v = h.X * h.Y * h.Z; if (v < size) { size = v; best = r; } }
            return best;
        }
        public float Volume(int room) { RoomDef r = RoomDefs[room]; return MathF.Max(8f, r.Volume > 0f ? r.Volume : 8f * r.HalfExtents.X * r.HalfExtents.Y * r.HalfExtents.Z); }

        /// <summary>Finds the parts that touch. Sorted along the building first, so a house of four hundred parts takes a millisecond instead of ten.</summary>
        void Link()
        {
            const float gap = 0.18f; var order = new int[Count]; var from = new float[Count]; for (int c = 0; c < Count; c++) { order[c] = c; from[c] = Box[c].Min.X; } Array.Sort(from, order); var count = new int[Count]; int total = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { for (int c = 0; c < Count; c++) { NearStart[c] = total; total += count[c]; count[c] = NearStart[c]; } NearStart[Count] = total; Near = new int[total]; NearWeight = new float[total]; }
                for (int i = 0; i < Count; i++)
                {
                    int a = order[i]; Aabb p = Box[a]; for (int j = i + 1; j < Count && from[j] <= p.Max.X + gap; j++)
                    {
                        int b = order[j]; ref Aabb q = ref Box[b]; if (p.Min.Y > q.Max.Y + gap || q.Min.Y > p.Max.Y + gap || p.Min.Z > q.Max.Z + gap || q.Min.Z > p.Max.Z + gap) continue; if (pass == 0) { count[a]++; count[b]++; continue; }
                        Vec3 d = q.Center - p.Center; float up = d.Y / MathF.Max(0.05f, d.Length); Near[count[a]] = b; NearWeight[count[a]++] = Reach(up); Near[count[b]] = a; NearWeight[count[b]++] = Reach(-up);
                    }
                }
            }
            for (int c = 0; c < Count; c++) Array.Sort(Near, NearWeight, NearStart[c], NearStart[c + 1] - NearStart[c]); // by part number, so the order never depends on how the sort broke ties
        }
        /// <summary>Flames climb: parts above catch several times faster than parts beside, and far faster than parts below.</summary>
        static float Reach(float up) => up > 0.35f ? 1.8f : up < -0.35f ? 0.22f : MathX.Lerp(0.6f, 0.95f, 0.5f + up);

        static bool Sheds(ComponentKind k) => k == ComponentKind.RoofDeck || k == ComponentKind.RoofCover || k == ComponentKind.MetalRoofPanel || k == ComponentKind.PorchRoof || k == ComponentKind.FloorDeck || k == ComponentKind.Ceiling || k == ComponentKind.BridgeDeckPanel || k == ComponentKind.HeadHouse || k == ComponentKind.Awning;
        /// <summary>Height of a sloping or level panel at a point of the plan. Shingles lie a centimetre above their deck, so boxes would not tell them apart.</summary>
        float HeightAt(int c, float x, float z) { Vec3 n = Normal[c], m = Box[c].Center; return Upright[c] ? m.Y : m.Y - (n.X * (x - m.X) + n.Z * (z - m.Z)) / n.Y; }
        void FindCovers()
        {
            var list = new List<int>(); var sheds = new List<int>(); for (int k = 0; k < Count; k++) if (Sheds(Defs[k].Kind)) sheds.Add(k);
            for (int c = 0; c < Count; c++)
                for (int s = 0; s < Samples; s++)
                {
                    _coverStart[c * Samples + s] = list.Count; if (!Defs[c].Sheltered) continue; Vec3 m = Box[c].Center, h = Box[c].HalfExtents; float x = m.X + (s == 0 ? 0f : s < 3 ? 0.6f * h.X : -0.6f * h.X), z = m.Z + (s == 0 ? 0f : (s & 1) == 1 ? 0.6f * h.Z : -0.6f * h.Z);
                    float own = Sheds(Defs[c].Kind) && !Upright[c] ? HeightAt(c, x, z) + 0.002f : Box[c].Min.Y + 0.05f;
                    for (int i = 0; i < sheds.Count; i++) { int k = sheds[i]; if (k == c) continue; ref Aabb b = ref Box[k]; if (x >= b.Min.X - 0.03f && x <= b.Max.X + 0.03f && z >= b.Min.Z - 0.03f && z <= b.Max.Z + 0.03f && HeightAt(k, x, z) > own) list.Add(k); }
                }
            _coverStart[Count * Samples] = list.Count; _cover = list.ToArray();
        }

        /// <summary>Gone as a barrier: torn off, collapsed, or burnt through where it stands.</summary>
        public bool Lost(int c) => Home.Components[c].Status > ComponentStatus.Loosened || Wear[c] >= 1f;

        /// <summary>
        /// Works out how much of each part the sky can see. A sheltered part counts five points of its plan area; a point is open once everything
        /// above it is gone. Studs and sheathing also open up as the skin in front of them goes.
        /// </summary>
        public void UpdateOpen()
        {
            for (int c = 0; c < Count; c++)
            {
                if (Home.Components[c].Status > ComponentStatus.Loosened) { Open[c] = 1f; continue; }
                if (!Defs[c].Sheltered) { ComponentKind k = Defs[c].Kind; Open[c] = k == ComponentKind.RoofCover || k == ComponentKind.RoofDeck || k == ComponentKind.MetalRoofPanel || k == ComponentKind.PorchRoof || k == ComponentKind.Chimney || k == ComponentKind.Antenna ? 1f : 0.45f; continue; }
                int open = 0, seen = 0; for (int s = 0; s < Samples; s++) { int from = _coverStart[c * Samples + s], to = _coverStart[c * Samples + s + 1]; if (to == from) continue; seen++; bool clear = true; for (int k = from; k < to && clear; k++) clear = Lost(_cover[k]); if (clear) open++; }
                float above = seen > 0 ? open / (float)seen : 0f; if (!Upright[c]) { Open[c] = above; continue; } // a wall catches less than a floor, but also what comes in where its skin is gone
                int skin = 0, gone = 0; for (int k = NearStart[c]; k < NearStart[c + 1]; k++) { int o = Near[k]; if (Defs[o].Sheltered || Defs[o].ExposedArea <= 0f) continue; skin++; if (Lost(o)) gone++; }
                Open[c] = MathF.Max(0.6f * above, skin > 0 ? 0.45f * gone / skin : 0f);
            }
        }

        /// <summary>Size of the hole between two rooms at a board that separates them: its face when it is gone, a doorway when a door stands open, else the cracks round it.</summary>
        public float Gap(int c)
        {
            ComponentDef d = Defs[c]; if (Lost(c)) return Face[c]; if (d.Kind == ComponentKind.Door || d.Kind == ComponentKind.GarageDoor || d.Kind == ComponentKind.SlidingDoor) { Pose3 o = Home.Components[c].Offset; if (o.Position.SqrLength > 1e-4f) return MathF.Max(d.OpeningArea, 0.5f * Face[c]); } return MathF.Max(0f, d.LeakArea);
        }

        public Vec3 WorldOf(int c) => Home.Pose.TransformPoint(Defs[c].Local.Position + Home.Components[c].Offset.Position);
        /// <summary>Distance from a point of the structure's frame to a part, m.</summary>
        public float Distance(int c, Vec3 local) { Vec3 q = Vec3.Max(Box[c].Min, Vec3.Min(Box[c].Max, local)); return (q - local).Length; }
        /// <summary>Moisture of a part: air-dry timber plus rain or hose water lying on it and what the structure module says has soaked in.</summary>
        public float Moisture(int c) => 0.02f + 0.8f * Dead + 0.35f * MathX.Saturate(Home.Components[c].Wetness) + 0.4f * Water[c];
        /// <summary>True while no part has burnt, been worn by heat or been wetted: nothing worth remembering.</summary>
        public bool Untouched() { for (int c = 0; c < Count; c++) if (Node[c] != Idle || Wear[c] > 0f || Preheat[c] > 0f || Water[c] > 0.02f) return false; return true; }
        /// <summary>Whether rain or a stream from outside gets at a part.</summary>
        public bool Reached(int c) => Open[c] >= 0.2f;
    }
}
