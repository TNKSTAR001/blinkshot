using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Fastening recipe used by the generators. Capacities in kN because that is how connection tables read; stored in N.</summary>
    internal readonly struct JointSpec
    {
        public readonly ConnectionKind Kind; public readonly float Tension, Shear, Radius, Variability;
        /// <summary>How much further than usual the joint moves before it is fully loaded: slotted clips, long nails through gypsum board. Soft joints attract little load.</summary>
        public readonly float Give;
        public JointSpec(ConnectionKind kind, float tensionKn, float shearKn, float radius = 0f, float variability = 0f, float give = 1f)
        {
            Kind = kind; Tension = tensionKn; Shear = shearKn; JointTraits t = JointTraits.Of(kind); Give = give;
            Radius = radius > 0f ? radius : t.Radius; Variability = variability > 0f ? variability : t.Variability;
        }
        public JointSpec Scaled(float s) => new JointSpec(Kind, Tension * s, Shear * s, Radius, Variability, Give);
    }

    /// <summary>
    /// Collects parts, joints and rooms while an archetype is framed. Works in a movable local frame so an annex or a rotated barn can be laid
    /// out in its own simple coordinates. Convention for joints: A is the piece that is attached or carried, B the piece that holds it, and the
    /// axis points the way A would pull out.
    /// Names may contain {F} {B} {L} {R} for the front, back, left and right of the building (as seen standing inside looking out of the front);
    /// they become compass words when a building is placed.
    /// </summary>
    internal sealed partial class ArchetypeBuilder
    {
        public const float Stud = 0.038f, Depth2x4 = 0.089f, Depth2x6 = 0.140f, Depth2x8 = 0.184f, Depth2x10 = 0.235f, Drywall = 0.0125f;

        readonly List<ComponentDef> _parts = new List<ComponentDef>(320);
        readonly List<ConnectionDef> _joints = new List<ConnectionDef>(1024);
        readonly List<RoomDef> _rooms = new List<RoomDef>(8);
        readonly List<float> _roomFloor = new List<float>(8);
        readonly List<AeroPatch> _aero = new List<AeroPatch>(320);
        readonly List<int> _behind = new List<int>(320), _front = new List<int>(320), _provider = new List<int>(1024);
        readonly List<JointRole> _roles = new List<JointRole>(1024);
        readonly List<float> _radius = new List<float>(1024), _give = new List<float>(1024);
        readonly List<Pose3> _frames = new List<Pose3>();
        Pose3 _frame = Pose3.Identity;

        /// <summary>Damage indicator number (published EF-scale numbering) given to every part.</summary>
        public int DamageIndicator;
        /// <summary>Width of the high-suction strip along free edges, m, and mean roof height, m.</summary>
        public float EdgeStrip = 0.9f, MeanRoofHeight = 4f;
        public float ConstructionQuality, FloorLevel;
        public int PartCount => _parts.Count;
        public int JointCount => _joints.Count;

        public void PushFrame(Vec3 origin, float yaw) { _frames.Add(_frame); _frame = _frame.Transform(new Pose3(origin, Quat.Yaw(yaw))); }
        public void PopFrame() { _frame = _frames[_frames.Count - 1]; _frames.RemoveAt(_frames.Count - 1); }
        Vec2 ToStructure(Vec2 v) { Vec3 w = _frame.TransformDirection(new Vec3(v.X, 0f, v.Y)); return new Vec2(w.X, w.Z); }

        // ------------------------------------------------------------ parts, joints, rooms

        public int Part(string name, ComponentKind kind, MaterialKind material, Vec3 position, Quat rotation, Vec3 half, float mass, string style)
        {
            var c = new ComponentDef { Id = _parts.Count, Name = name, Kind = kind, Material = material, Local = _frame.Transform(new Pose3(position, rotation)), HalfExtents = half, Mass = MathF.Max(0.5f, mass), Style = style, DamageIndicator = DamageIndicator };
            c.Local.Rotation = c.Local.Rotation.Normalized;
            _parts.Add(c); _aero.Add(default); _behind.Add(-1); _front.Add(-1); return c.Id;
        }
        public int Box(string name, ComponentKind kind, MaterialKind material, Vec3 min, Vec3 max, float mass, string style)
            => Part(name, kind, material, (min + max) * 0.5f, Quat.Identity, (max - min) * 0.5f, mass, style);

        public ComponentDef this[int id] => _parts[id];
        public void SetBehind(int layer, int behind) => _behind[layer] = behind;
        public int BehindOf(int layer) => _behind[layer];

        public int Join(int a, int b, in JointSpec spec, Vec3 position, Vec3 axis, JointRole role = JointRole.Support, int provider = -1)
        {
            if (a < 0 || a == b) throw new InvalidOperationException("Joint without a carried part near " + position);
            var j = new ConnectionDef
            {
                Id = _joints.Count, A = a, B = b, Kind = spec.Kind, LocalPosition = _frame.TransformPoint(position), Axis = _frame.TransformDirection(axis).Normalized, Tension = spec.Tension * 1000f, Shear = spec.Shear * 1000f,
                Variability = spec.Variability, FatigueExponent = JointTraits.Of(spec.Kind).Fatigue
            };
            _joints.Add(j); _roles.Add(role); _provider.Add(provider); _radius.Add(spec.Radius); _give.Add(spec.Give); return j.Id;
        }

        /// <summary>Axis-aligned interior volume. Floor is where people stand.</summary>
        public int Room(string name, Vec3 min, Vec3 max, float leak, float volume = 0f, bool attic = false, bool basement = false)
        {
            Vec3 h = (max - min) * 0.5f, c = _frame.TransformPoint((min + max) * 0.5f), ax = _frame.TransformDirection(new Vec3(h.X, 0, 0)), az = _frame.TransformDirection(new Vec3(0, 0, h.Z));
            _rooms.Add(new RoomDef { Id = _rooms.Count, Name = name, Center = c, HalfExtents = new Vec3(MathF.Abs(ax.X) + MathF.Abs(az.X), h.Y, MathF.Abs(ax.Z) + MathF.Abs(az.Z)), LeakArea = leak, Volume = volume > 0f ? volume : 8f * h.X * h.Y * h.Z, Attic = attic, Basement = basement });
            _roomFloor.Add(min.Y); return _rooms.Count - 1;
        }

        /// <summary>Marks a panel as the boundary of a room: what opens if it goes, and what leaks while it holds.</summary>
        public void Close(int part, int room, float openingArea, float leakArea, int frontRoom = -1)
        {
            ComponentDef c = _parts[part]; c.Room = room; c.OpeningArea = openingArea; c.LeakArea = leakArea; _front[part] = frontRoom;
        }

        public void Expose(int part, float area, CpZone zone, in AeroPatch patch)
        {
            ComponentDef c = _parts[part]; c.ExposedArea = area; c.Zone = zone; AeroPatch p = patch; p.AxisA = ToStructure(p.AxisA); p.AxisB = ToStructure(p.AxisB); p.OverhangDir = ToStructure(p.OverhangDir); p.MemberAxis = _frame.TransformDirection(p.MemberAxis); _aero[part] = p;
        }
        /// <summary>Bars, posts, tanks, lattices: drag along the wind on a reference area.</summary>
        public void ExposeDrag(int part, float area, float cd, Vec3 memberAxis = default, CpZone zone = CpZone.OpenFrame) => Expose(part, area, zone, new AeroPatch { Kind = AeroKind.Drag, Coefficient = cd, MemberAxis = memberAxis });
        public void ExposeInterior(int part, float area) => Expose(part, area, CpZone.Interior, new AeroPatch { Kind = AeroKind.Interior, Coefficient = 1.2f });

        /// <summary>Share of [a0,a1] that lies in the strip of width EdgeStrip at the low end (or the high end) of [lo,hi].</summary>
        float LowStrip(float a0, float a1, float lo) => MathX.Saturate((MathF.Min(a1, lo + EdgeStrip) - a0) / MathF.Max(1e-4f, a1 - a0));
        float HighStrip(float a0, float a1, float hi) => MathX.Saturate((a1 - MathF.Max(a0, hi - EdgeStrip)) / MathF.Max(1e-4f, a1 - a0));

        /// <summary>Local +X of a panel with this outward normal: the right-hand side for someone behind it looking out.</summary>
        public static Vec3 RightOf(Vec3 normal) => new Vec3(normal.Z, 0f, -normal.X).Normalized;
        public static Quat Facing(Vec3 normal) => Quat.LookRotation(normal, Vec3.Up);

        // ------------------------------------------------------------ finishing

        static float DefaultBreach(ComponentDef c)
        {
            // Energy of a missile that goes through or destroys the part, J. From 2x4 (4.1 kg) impact tests: 11 mm OSB with vinyl about 450 J, 19 mm plank
            // 700 J, single glass 40-60 J, 8 in block several kJ.
            switch (c.Kind)
            {
                case ComponentKind.Window: return 55f; case ComponentKind.Door: return 420f; case ComponentKind.GarageDoor: return 320f; case ComponentKind.SlidingDoor: return 380f;
                case ComponentKind.RoofCover: return c.Material == MaterialKind.AsphaltShingle ? 140f : 220f; case ComponentKind.MetalWallPanel: case ComponentKind.MetalRoofPanel: return 190f;
                case ComponentKind.WallSheathing: return c.Material == MaterialKind.PlankBoard ? 700f : 380f; case ComponentKind.RoofDeck: return c.Material == MaterialKind.PlankBoard ? 760f : 430f;
                case ComponentKind.Siding: return c.Material == MaterialKind.Brick ? 2400f : c.Material == MaterialKind.Concrete ? 5000f : c.Material == MaterialKind.VinylSiding ? 70f : 180f;
                case ComponentKind.WallFrame: return c.Material == MaterialKind.Concrete ? 6500f : 2600f; case ComponentKind.InteriorWall: return 700f; case ComponentKind.Ceiling: return 160f;
                case ComponentKind.Truss: return 2200f; case ComponentKind.Gable: return 600f; case ComponentKind.Post: return 7000f; case ComponentKind.PorchPost: return 1600f; case ComponentKind.PorchRoof: return 700f;
                case ComponentKind.Girt: case ComponentKind.Purlin: return 1300f; case ComponentKind.Fascia: return 160f; case ComponentKind.Awning: case ComponentKind.SignPanel: return 220f; case ComponentKind.Antenna: return 300f;
                case ComponentKind.Chimney: return 5500f; case ComponentKind.Furnishing: return 900f; case ComponentKind.Brace: return 900f; case ComponentKind.Beam: return 5000f; case ComponentKind.Catwalk: return 6000f;
                case ComponentKind.Spout: return 2500f; case ComponentKind.ConveyorLeg: return 9000f; case ComponentKind.FloorDeck: case ComponentKind.FloorJoists: return 6000f; case ComponentKind.Stairs: return 2500f; case ComponentKind.SillPlate: return 6000f;
                case ComponentKind.SiloShell: case ComponentKind.HeadHouse: return c.Material == MaterialKind.ReinforcedConcrete ? 400000f : 20000f; case ComponentKind.Tank: return 60000f; case ComponentKind.Mast: return 9000f;
                case ComponentKind.BridgeTrussMember: return 60000f; case ComponentKind.BridgeDeckPanel: return 90000f; case ComponentKind.BridgeRail: return 6000f; case ComponentKind.Pier: case ComponentKind.Foundation: return 500000f;
                default: return 1500f;
            }
        }
        static float DefaultHail(ComponentDef c)
        {
            // Largest stone shrugged off, mm. Impact-rating steps for shingles are 32, 38, 44 and 51 mm; annealed glass fails near 45 mm.
            switch (c.Material)
            {
                case MaterialKind.Glass: return 45f; case MaterialKind.AsphaltShingle: return 38f; case MaterialKind.VinylSiding: return 40f; case MaterialKind.Plastic: return 45f; case MaterialKind.CorrugatedSteel: case MaterialKind.Tin: return 70f;
                case MaterialKind.ClapboardSiding: return 60f; case MaterialKind.FiberCement: return 65f; case MaterialKind.Aluminium: return 50f; default: return 100f;
            }
        }
        static float FuelPerKg(MaterialKind m)
        {
            // Heat of combustion, MJ/kg, times the share of the assembly that burns.
            switch (m)
            {
                case MaterialKind.Softwood: case MaterialKind.Hardwood: case MaterialKind.PlankBoard: case MaterialKind.ClapboardSiding: return 17f; case MaterialKind.Plywood: case MaterialKind.Osb: return 18f;
                case MaterialKind.AsphaltShingle: return 11f; case MaterialKind.VinylSiding: return 16f; case MaterialKind.Plastic: return 30f; case MaterialKind.Rubber: return 32f; case MaterialKind.Fabric: return 18f; case MaterialKind.Drywall: return 1.5f; case MaterialKind.Insulation: return 4f; default: return 0f;
            }
        }

        /// <summary>Freezes everything into a blueprint and fills in what follows from kind, material and joints.</summary>
        public StructureBlueprint Build(string id, string displayName, string construction, int year, string surveyFamily, Vec2 footprint, float eave, float ridge)
        {
            int n = _parts.Count; var supports = new List<int>[n]; var bounds = Aabb.Empty;
            for (int i = 0; i < n; i++) supports[i] = new List<int>(4);
            for (int j = 0; j < _joints.Count; j++)
            {
                ConnectionDef c = _joints[j]; if (_roles[j] != JointRole.Support || c.B < 0) continue;
                if (!supports[c.A].Contains(c.B)) supports[c.A].Add(c.B);
            }
            for (int i = 0; i < n; i++)
            {
                ComponentDef c = _parts[i]; if (c.SupportedBy.Length == 0) c.SupportedBy = supports[i].ToArray();
                if (c.MinSupports > c.SupportedBy.Length) c.MinSupports = Math.Max(1, c.SupportedBy.Length);
                if (c.BreachEnergy <= 0f) c.BreachEnergy = DefaultBreach(c); if (c.HailResistance <= 0f) c.HailResistance = DefaultHail(c); if (c.FuelLoad <= 0f) c.FuelLoad = c.Mass * FuelPerKg(c.Material);
                c.Sheltered = Hidden(i);
                Vec3 h = c.HalfExtents; for (int k = 0; k < 8; k++) if (c.Kind != ComponentKind.Foundation && c.Kind != ComponentKind.Pier) bounds.Encapsulate(c.Local.TransformPoint(new Vec3((k & 1) == 0 ? -h.X : h.X, (k & 2) == 0 ? -h.Y : h.Y, (k & 4) == 0 ? -h.Z : h.Z)));
            }
            var a = new StructureArchetype
            {
                Id = id, DisplayName = displayName, Construction = construction, YearBuilt = year, Components = _parts.ToArray(), Connections = _joints.ToArray(), Rooms = _rooms.ToArray(), SurveyFamily = surveyFamily, Footprint = footprint, EaveHeight = eave, RidgeHeight = ridge,
                HalfExtents = new Vec3(MathF.Max(MathF.Abs(bounds.Min.X), MathF.Abs(bounds.Max.X)), bounds.Max.Y * 0.5f, MathF.Max(MathF.Abs(bounds.Min.Z), MathF.Abs(bounds.Max.Z)))
            };
            foreach (RoomDef r in a.Rooms) a.HasBasement |= r.Basement;
            return new StructureBlueprint { Archetype = a, Aero = _aero.ToArray(), Behind = _behind.ToArray(), FrontRoom = _front.ToArray(), Roles = _roles.ToArray(), Provider = _provider.ToArray(), Radius = _radius.ToArray(), Give = _give.ToArray(), MeanRoofHeight = MeanRoofHeight, ConstructionQuality = ConstructionQuality, FloorLevel = FloorLevel, RoomFloor = _roomFloor.ToArray() };
        }

        /// <summary>Rain cannot reach a part that is inside or behind another layer while the building is whole.</summary>
        bool Hidden(int i)
        {
            for (int k = 0; k < _behind.Count; k++) if (_behind[k] == i) return true;
            switch (_parts[i].Kind)
            {
                case ComponentKind.InteriorWall: case ComponentKind.Ceiling: case ComponentKind.Furnishing: case ComponentKind.FloorDeck: case ComponentKind.FloorJoists: case ComponentKind.Stairs: case ComponentKind.Truss: case ComponentKind.Purlin: case ComponentKind.Girt: case ComponentKind.WallFrame: case ComponentKind.Post: return true;
                default: return false;
            }
        }
    }
}
