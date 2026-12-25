using System;
using System.Collections.Generic;
using System.Globalization;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Where an automated picture is taken from, in words. Resolved again every frame, so a camera that looks at the tornado keeps looking at it.
    ///
    /// From: a view of the game ("cockpit", "hood", "chase", "firstperson", "thirdperson", "viewfinder", "orbit", "review", "player" for whatever is on, "probe:0", "tower:0"), or a spot with an optional offset
    /// ("truck+0,2,-9" in the truck's own frame, "tornado+800@225,2" 800 m away on compass bearing 225 and 2 m up, "place:relay,1.7", "1200,1.7,-340" east, height above ground, north).
    /// At: "tornado", "vortex:3", "storm", "truck", "player", "probe:0", "place:id", "structure:12", "1200,4,-340", or "bearing:290,6" for a direction and an angle above the horizon.
    /// </summary>
    public sealed class ShotCamera
    {
        static readonly Dictionary<string, CameraMode> Modes = new Dictionary<string, CameraMode>(StringComparer.OrdinalIgnoreCase)
        {
            { "cockpit", CameraMode.Cockpit }, { "hood", CameraMode.Hood }, { "chase", CameraMode.Chase }, { "firstperson", CameraMode.FirstPerson }, { "thirdperson", CameraMode.ThirdPerson }, { "viewfinder", CameraMode.Viewfinder },
            { "orbit", CameraMode.Orbit }, { "review", CameraMode.Review }, { "probe", CameraMode.ProbeFeed }, { "tower", CameraMode.TowerFeed }
        };
        readonly VortexState[] _vortices = new VortexState[32];

        /// <summary>
        /// Points the view for a shot. Throws FormatException for words it does not know, and says so when the thing to look at does not exist yet. True when it turned the player's head,
        /// which it does for the game's own views; from anywhere else the camera is simply put there.
        /// </summary>
        public bool Apply(ShotSpec shot, GameContext g, double time)
        {
            ViewState v = g.View; string from = shot.From ?? "player"; v.CleanFrame = !shot.Interface; string[] name = from.Split(':'); bool own = from == "player";
            if (Modes.TryGetValue(name[0], out CameraMode mode)) { own = true; v.Requested = mode; v.FeedId = name.Length > 1 ? Whole(name[1], from) : mode == CameraMode.ProbeFeed || mode == CameraMode.TowerFeed ? 0 : -1; if (shot.Lens > 0f) v.Photo.FocalLength = shot.Lens; }
            if (own) { v.Override = false; if (shot.At == null || g.Sim == null) return false; }
            if (g.Sim == null) throw new FormatException("Shot " + shot.Name + " needs a world for its camera");
            Vector3 eye = own ? v.Position : Spot(from, g, time, shot.Name, true); float yaw = 0f, pitch = 0f; string at = shot.At ?? "storm";
            if (at.StartsWith("bearing:", StringComparison.Ordinal)) { float[] a = Numbers(at.Substring(8), at); yaw = a[0]; pitch = a.Length > 1 ? a[1] : 0f; }
            else { Vector3 to = Spot(at, g, time, shot.Name, false) - eye; if (to.sqrMagnitude > 1e-4f) { yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; pitch = Mathf.Atan2(to.y, Mathf.Sqrt(to.x * to.x + to.z * to.z)) * Mathf.Rad2Deg; } }
            if (own) { g.Controls.TakeLook(); g.Controls.AddLook(new Vector2(Mathf.DeltaAngle(v.Yaw * Mathf.Rad2Deg, yaw), pitch - v.Pitch * Mathf.Rad2Deg) * Mathf.Deg2Rad); return true; }
            v.Override = true; v.OverridePosition = eye; v.OverrideRotation = Quaternion.Euler(-pitch, yaw, 0f); v.OverrideFovDeg = shot.Lens > 0f ? 2f * Mathf.Atan(12f / shot.Lens) * Mathf.Rad2Deg : shot.Fov > 0f ? shot.Fov : 50f; return true;
        }

        /// <summary>A place in the world. For a camera, heights are above the ground there and never under it.</summary>
        Vector3 Spot(string text, GameContext g, double time, string shot, bool camera)
        {
            SimContext s = g.Sim; string offset = null; int plus = text.IndexOf('+'); string what = plus >= 0 ? text.Substring(0, plus) : text; if (plus >= 0) offset = text.Substring(plus + 1);
            string[] n = what.Split(':'); string arg = n.Length > 1 ? n[1] : null; float up = 0f; if (arg != null && arg.IndexOf(',') >= 0) { up = Number(arg.Substring(arg.IndexOf(',') + 1), text); arg = arg.Substring(0, arg.IndexOf(',')); }
            Vector3 at; Quaternion frame = Quaternion.identity; bool onGround = true;
            switch (n[0])
            {
                case "tornado": { if (!Vortex(s, time, -1, out Vector3 foot, out float top)) throw new FormatException("Shot " + shot + ": there is no tornado at " + time.ToString("0", CultureInfo.InvariantCulture) + " s"); at = foot; if (!camera) { at.y += Mathf.Min(top * 0.35f, 260f); onGround = false; } break; }
                case "vortex": { if (!Vortex(s, time, Whole(arg, text), out Vector3 foot, out float top)) throw new FormatException("Shot " + shot + ": there is no vortex " + arg); at = foot; if (!camera) { at.y += top * 0.35f; onGround = false; } break; }
                case "storm": { if (s.Weather == null || s.Weather.Cells.Count == 0) throw new FormatException("Shot " + shot + ": there is no storm"); StormCellState c = s.Weather.Cells[0]; at = Conv.Ground(c.MesoCenter, camera ? 0f : c.BaseHeight * 0.75f); onGround = camera; break; }
                case "truck": { VehicleState t = Truck(s) ?? throw new FormatException("Shot " + shot + ": there is no truck"); at = Conv.V(t.Body.Position); frame = Conv.Q(t.Body.Rotation); if (!camera) at.y += 1f; onGround = false; break; }
                case "player": { PlayerState p = s.Player.State; at = Conv.V(p.Position); frame = Quaternion.Euler(0f, p.BodyYaw * Mathf.Rad2Deg, 0f); if (!camera) at.y += 1.3f; onGround = false; break; }
                case "probe": { ProbeState p = s.Instruments.Probes[Whole(arg, text)]; at = Conv.V(p.Pose.Position); onGround = false; break; }
                case "place": { at = Place(s, arg, text); if (up == 0f && camera) up = 1.7f; break; }
                case "structure": { StructureInstance b = s.Structures.Get(Whole(arg, text)) ?? throw new FormatException("There is no structure " + arg); at = Conv.V(b.Pose.Position); if (!camera) up += 2.5f; onGround = false; break; }
                default: { float[] p = Numbers(what, text); if (p.Length != 3) throw new FormatException("'" + text + "' is not a place the shot camera knows"); at = new Vector3(p[0], 0f, p[2]); up = p[1]; break; }
            }
            if (offset != null) at = Offset(at, frame, offset, text, ref up, ref onGround);
            float ground = s.Terrain != null ? s.Terrain.Height(at.x, at.z) : 0f; at.y = onGround ? ground + up : at.y + up; if (camera) at.y = Mathf.Max(at.y, ground + 0.25f); return at;
        }

        /// <summary>"800@225,2": metres away on a compass bearing, then height above ground there. "x,y,z": right, up, forward in the thing's own frame.</summary>
        static Vector3 Offset(Vector3 at, Quaternion frame, string offset, string text, ref float up, ref bool onGround)
        {
            int round = offset.IndexOf('@'); if (round < 0) { float[] o = Numbers(offset, text); if (o.Length != 3) throw new FormatException("Write an offset as right,up,forward or distance@bearing,height: " + text); return at + frame * new Vector3(o[0], o[1], o[2]); }
            float[] b = Numbers(offset.Substring(round + 1), text); float d = Number(offset.Substring(0, round), text); up = b.Length > 1 ? b[1] : 1.7f; onGround = true; return at + Conv.Heading(b[0] * Mathf.Deg2Rad) * d;
        }

        bool Vortex(SimContext s, double time, int id, out Vector3 foot, out float height)
        {
            foot = default; height = 0f; if (s.Vortices == null) return false; int n = s.Vortices.GetVortices(time, _vortices), best = -1; float strength = -1f;
            for (int i = 0; i < n; i++)
            {
                VortexState v = _vortices[i]; if (v.NodeCount == 0) continue; if (id >= 0) { if (v.Id == id) best = i; continue; }
                float x = v.Kind == VortexKind.Tornado ? 1000f + v.SurfaceVmax : v.Kind == VortexKind.Subvortex ? -1f : v.SurfaceVmax; if (x > strength) { strength = x; best = i; }
            }
            if (best < 0) return false; foot = Conv.V(_vortices[best].Foot); height = Mathf.Abs(_vortices[best].Top.Y - _vortices[best].Foot.Y); return true;
        }
        internal static VehicleState Truck(SimContext s) { PlayerState p = s.Player?.State; if (s.Vehicles == null || s.Vehicles.All.Count == 0) return null; return p != null && p.Vehicle >= 0 ? s.Vehicles.Get(p.Vehicle) : s.Vehicles.All[0]; }
        static Vector3 Place(SimContext s, string id, string text)
        {
            foreach (PlaceDef p in s.District.Places) if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return Conv.V(p.Position);
            var known = new List<string>(); foreach (PlaceDef p in s.District.Places) known.Add(p.Id); throw new FormatException("There is no place '" + id + "'. Known: " + string.Join(", ", known));
        }

        static float[] Numbers(string s, string context) { string[] p = s.Split(','); var v = new float[p.Length]; for (int i = 0; i < p.Length; i++) v[i] = Number(p[i], context); return v; }
        static float Number(string s, string context) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : throw new FormatException("'" + s + "' is not a number in " + context);
        static int Whole(string s, string context) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : throw new FormatException("'" + s + "' is not a whole number in " + context);
    }
}
