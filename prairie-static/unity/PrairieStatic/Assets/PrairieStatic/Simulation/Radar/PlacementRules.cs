using System;

namespace PrairieStatic.Sim
{
    /// <summary>What is wrong with a spot. The first group refuses it; the second allows it with a caution, because the reading would suffer.</summary>
    [Flags]
    public enum PlacementLimit : ushort
    {
        None = 0, NotReady = 1, OutOfArea = 2, Slope = 4, Water = 8, Surface = 16, Indoors = 32, SoftGround = 64, Clearance = 128, Vehicle = 256, OtherProbe = 512,
        Crop = 1024, Sheltered = 2048, TrafficLane = 4096, WeakSignal = 8192, Refusals = 1023
    }

    /// <summary>Everything known about a spot before the probe is set down there.</summary>
    public struct PlacementReport
    {
        public bool Allowed; public PlacementLimit Limits;
        /// <summary>One sentence each, null when there is nothing to say: why it cannot go here, and what will spoil the reading if it does.</summary>
        public string Reason, Caution;
        /// <summary>Slope in degrees, standing water m, 0..1 share of the horizon that is open, 0..1 relay signal, wind the pod would hold against here, m/s.</summary>
        public float SlopeDeg, WaterDepth, OpenSky, Signal, HoldsTo;
        /// <summary>0..1 how good the measurements will be, all together. Data from a poor spot is worth less.</summary>
        public float Quality;
    }

    /// <summary>
    /// Where a ground pod may go and how good the spot is. Rules follow what field crews do: level firm ground, nothing within a metre, no standing water over the
    /// pressure port, open to the wind. All text is constant, so a check can run every frame while someone looks for a place.
    /// </summary>
    internal static class PlacementRules
    {
        public const float MaxSlopeDeg = 12f, MaxWater = 0.05f, Clear = 1f, VehicleGap = 1.5f, ProbeGap = 5f; const float SoftClay = 0.82f; const int Directions = 8;

        /// <summary>The condition of the ground and what stands on it. Whether the probe itself is ready is checked by its owner.</summary>
        public static PlacementReport Check(SimContext ctx, in Vec3 at, ContactHit[] buffer)
        {
            var r = new PlacementReport { Quality = 1f, OpenSky = 1f, Signal = 1f }; if (!at.IsFinite) return Refuse(r, PlacementLimit.OutOfArea, "There is no ground there.");
            if (ctx.District != null && ctx.District.Bounds.Width > 0f && !ctx.District.Bounds.Contains(at.X, at.Z)) return Refuse(r, PlacementLimit.OutOfArea, "That is outside the area you may work in.");
            GroundHit g = PodMotion.Ground(ctx, at); r.SlopeDeg = MathF.Acos(MathX.Clamp(g.Normal.Y, -1f, 1f)) * MathX.Rad2Deg; r.WaterDepth = MathF.Max(g.WaterDepth, ctx.Ground != null && g.Surface != SurfaceType.BridgeDeck ? ctx.Ground.WaterDepth(at.X, at.Z) : 0f); r.HoldsTo = PodMotion.HoldsTo(g.Surface, g.Wetness, SimConstants.RhoSurface);

            if (g.Surface == SurfaceType.BridgeDeck) return Refuse(r, PlacementLimit.Surface, "Not on the bridge. The deck shakes and traffic needs it.");
            if (r.WaterDepth > MaxWater || g.Surface == SurfaceType.Water) return Refuse(r, PlacementLimit.Water, "Standing water. It would flood the pressure port.");
            if (g.Surface == SurfaceType.RiverBed) return Refuse(r, PlacementLimit.Water, "River bed. It floods first.");
            if (g.Surface == SurfaceType.WoodFloor || ctx.Structures != null && ctx.Structures.IsSheltered(new Vec3(at.X, g.Height + 1f, at.Z), out _, out _)) return Refuse(r, PlacementLimit.Indoors, "Under a roof it would only measure the building.");
            if (r.SlopeDeg > MaxSlopeDeg) return Refuse(r, PlacementLimit.Slope, "Too steep. Find ground flatter than 12 degrees.");
            bool soil = g.Surface == SurfaceType.Clay || g.Surface == SurfaceType.Dirt; if (g.Surface == SurfaceType.Mud || soil && MathF.Max(g.SoilMoisture, ctx.Ground != null ? ctx.Ground.SoilMoisture(at.X, at.Z) : 0f) > SoftClay) return Refuse(r, PlacementLimit.SoftGround, "Too soft. It would sink and tilt.");
            if (ctx.Collision != null) { int n = ctx.Collision.OverlapSphere(new Vec3(at.X, g.Height + 1.15f, at.Z), Clear, ColliderFlags.Solid, buffer); if (n > 0) return Refuse(r, PlacementLimit.Clearance, TooClose(buffer[0].Owner.Kind)); }
            if (ctx.Vehicles != null)
            {
                var all = ctx.Vehicles.All; for (int i = 0; i < all.Count; i++)
                {
                    VehicleState v = all[i]; if (v?.Def == null) continue; Vec3 l = v.Body.Pose.InverseTransformPoint(new Vec3(at.X, g.Height, at.Z)); float dx = MathF.Max(0f, MathF.Abs(l.X) - 0.5f * v.Def.Width), dz = MathF.Max(0f, MathF.Abs(l.Z) - 0.5f * v.Def.Length);
                    if (MathF.Abs(l.Y) < 4f && dx * dx + dz * dz < VehicleGap * VehicleGap) return Refuse(r, PlacementLimit.Vehicle, "Too close to a vehicle. Walk a few steps away from it.");
                }
            }

            // Allowed from here on. The rest decides how good the data will be.
            r.Allowed = true; float crop = CropCover(ctx, at); if (crop < 0.97f) { r.Limits |= PlacementLimit.Crop; r.Quality *= MathX.Lerp(1f, crop, 0.8f); r.Caution = "The crop is as tall as the sensor. It will read low."; }
            r.OpenSky = OpenHorizon(ctx, new Vec3(at.X, g.Height + PodMotion.MastHeight, at.Z)); if (r.OpenSky < 0.99f) r.Quality *= 0.35f + 0.65f * r.OpenSky; if (r.OpenSky < 0.7f) { r.Limits |= PlacementLimit.Sheltered; r.Caution = "Things nearby will block the wind from some sides."; }
            if (ctx.Roads != null) { int road = ctx.Roads.NearestRoad(at.XZ, out _, out float off, out _); float width = 0f; var roads = ctx.Roads.Roads; if (road >= 0 && roads != null) for (int i = 0; i < roads.Count; i++) if (roads[i].Id == road) { width = roads[i].Width; break; } if (width > 0f && off < 0.5f * width - 0.2f) { r.Limits |= PlacementLimit.TrafficLane; r.Quality *= 0.9f; r.Caution = "This is the driving lane. Someone could run it over."; } }
            if (ctx.Comms != null) { r.Signal = ctx.Comms.RelaySignal(at); if (r.Signal < 0.35f) { r.Limits |= PlacementLimit.WeakSignal; if (r.Caution == null) r.Caution = "The relay hardly reaches here. Stay within about 3 km to read it live."; } }
            r.Quality *= 1f - 0.3f * MathX.InverseLerp(4f, MaxSlopeDeg, r.SlopeDeg); return r;
        }

        public static PlacementReport Refuse(PlacementReport r, PlacementLimit limit, string reason) { r.Allowed = false; r.Limits |= limit; r.Reason = reason; r.Caution = null; r.Quality = 0f; return r; }

        static string TooClose(EntityKind k)
        {
            switch (k)
            {
                case EntityKind.Structure: case EntityKind.StructureComponent: return "Too close to the building. Leave a clear metre all round."; case EntityKind.Tree: return "Too close to a tree. Leave a clear metre all round."; case EntityKind.Pole: case EntityKind.PowerNode: return "Too close to a power pole. Leave a clear metre all round.";
                case EntityKind.Fence: return "Too close to the fence. Leave a clear metre all round."; case EntityKind.Debris: return "Debris in the way. Find clear ground."; default: return "Something is in the way. Leave a clear metre all round.";
            }
        }

        /// <summary>
        /// Share of the wind that reaches mast height over a crop, 1 on open ground. Air slips over a dense canopy as if the ground were higher, so a 1.2 m sensor in
        /// 0.85 m wheat reads about a third low, until the wind has flattened the wheat.
        /// </summary>
        public static float CropCover(SimContext ctx, in Vec3 at)
        {
            if (ctx.Crops == null) return 1f; FieldDef f = ctx.Crops.FieldAt(at.X, at.Z); if (f == null || f.Height < 0.3f) return 1f; if (ctx.Terrain != null) { SurfaceType s = ctx.Terrain.Surface(at.X, at.Z); if (s != SurfaceType.Wheat && s != SurfaceType.Grass && s != SurfaceType.Stubble) return 1f; }
            float standing = f.Height; GroundDamageMap map = ctx.Crops.Map; if (map != null && map.ToCell(at.X, at.Z, out int x, out int z)) { int c = (z * map.Width + x) * 4; standing *= 1f - MathF.Max(map.Data[c], MathF.Max(map.Data[c + 2], map.Data[c + 3])) / 255f; }
            return 1f - 0.38f * MathX.Saturate((standing - 0.3f) / 0.6f);
        }

        /// <summary>
        /// Share of the wind left behind an obstacle upwind, 1 in the open. A wake recovers over roughly six times the smaller of the obstacle's height and width:
        /// a pole matters for a couple of metres, a barn for sixty.
        /// </summary>
        public static float Wake(SimContext ctx, in Vec3 sensor, Vec2 wind)
        {
            float s = wind.Length; if (ctx.Collision == null || s < 0.5f) return 1f; const float reach = 70f; Vec3 upwind = Vec3.FromXZ(wind * (-1f / s), 0f); if (!ctx.Collision.Raycast(sensor, upwind, reach, ColliderFlags.Solid | ColliderFlags.BlocksWind, out RayHit hit) || hit.Terrain || !ctx.Collision.TryGet(hit.Collider, out ColliderDef c)) return 1f;
            float ground = ctx.Terrain != null ? ctx.Terrain.Height(sensor.X, sensor.Z) : 0f, height = c.Shape == ColliderShape.Sphere ? c.Pose.Position.Y + c.HalfExtents.X - ground : c.Pose.Position.Y + c.HalfExtents.Y - ground, width = 2f * (c.Shape == ColliderShape.Box ? MathF.Max(c.HalfExtents.X, c.HalfExtents.Z) : c.HalfExtents.X), size = MathF.Max(0.1f, MathF.Min(height, width));
            if (hit.Owner.Kind == EntityKind.StructureComponent) size = MathF.Max(size, 4f); // one wall panel stands for the whole building behind it
            return 1f - 0.7f * MathF.Exp(-hit.Distance / (6f * size)) * MathX.Saturate((height - 0.5f * (sensor.Y - ground)) / MathF.Max(0.3f, sensor.Y - ground));
        }

        static float OpenHorizon(SimContext ctx, in Vec3 sensor)
        {
            float open = 0f; for (int i = 0; i < Directions; i++) { Vec2 d = MathX.FromBearing(i * MathX.TwoPi / Directions); open += MathX.Saturate((Wake(ctx, sensor, d) - 0.3f) / 0.7f); } return open / Directions;
        }
    }
}
