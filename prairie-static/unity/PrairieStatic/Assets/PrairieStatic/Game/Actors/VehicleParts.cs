using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>How the parts of a vehicle model are named, which of them move and how. Every vehicle model uses the same names, so one table serves them all.</summary>
    internal static class VehicleParts
    {
        /// <summary>Nodes that disappear with a part. The first one that exists in a model stands for the part; the rest are loose pieces of it elsewhere in the tree.</summary>
        static readonly string[][] Names = new string[(int)VehiclePart.Count][];
        /// <summary>Nodes whose sheet metal shows a part's dents, beyond the part's own.</summary>
        static readonly string[][] Skins = new string[(int)VehiclePart.Count][];

        static VehicleParts()
        {
            for (int i = 0; i < Names.Length; i++) { Names[i] = Array.Empty<string>(); Skins[i] = Array.Empty<string>(); }
            Set(VehiclePart.Frame, "cab", "body"); Set(VehiclePart.Hood, "hood"); Set(VehiclePart.Roof, "roof"); Set(VehiclePart.Windshield, "glass_windshield", "windshield"); Set(VehiclePart.RearGlass, "glass_rear", "rear_glass", "glass_backlight");
            Set(VehiclePart.DoorFL, "door_fl"); Set(VehiclePart.DoorFR, "door_fr"); Set(VehiclePart.DoorRL, "door_rl"); Set(VehiclePart.DoorRR, "door_rr"); Set(VehiclePart.GlassFL, "glass_fl"); Set(VehiclePart.GlassFR, "glass_fr"); Set(VehiclePart.GlassRL, "glass_rl"); Set(VehiclePart.GlassRR, "glass_rr");
            Set(VehiclePart.FenderL, "fender_l"); Set(VehiclePart.FenderR, "fender_r"); Set(VehiclePart.Bed, "bed", "trunk"); Set(VehiclePart.Tailgate, "tailgate", "trunk_lid"); Set(VehiclePart.BumperF, "bumper_f"); Set(VehiclePart.BumperR, "bumper_r");
            Set(VehiclePart.MirrorL, "mirror_l"); Set(VehiclePart.MirrorR, "mirror_r"); Set(VehiclePart.HeadlampL, "headlamp_l"); Set(VehiclePart.HeadlampR, "headlamp_r"); Set(VehiclePart.TaillampL, "taillamp_l"); Set(VehiclePart.TaillampR, "taillamp_r");
            Set(VehiclePart.Radiator, "radiator"); Set(VehiclePart.Engine, "engine"); Set(VehiclePart.Transmission, "transmission"); Set(VehiclePart.Steering, "steering"); Set(VehiclePart.Electrics, "electrics"); Set(VehiclePart.FuelTank, "fuel_tank");
            Set(VehiclePart.WheelFL, "wheel_fl"); Set(VehiclePart.WheelFR, "wheel_fr"); Set(VehiclePart.WheelRL, "wheel_rl"); Set(VehiclePart.WheelRR, "wheel_rr"); Set(VehiclePart.RoofStation, "roof_station"); Set(VehiclePart.LightBar, "light_bar"); Set(VehiclePart.Antenna, "antenna"); Set(VehiclePart.ProbeRack, "probe_rack");
            Skins[(int)VehiclePart.Hood] = new[] { "grille" }; Skins[(int)VehiclePart.Roof] = new[] { "roof_rack" };
        }
        static void Set(VehiclePart p, params string[] names) => Names[(int)p] = names;

        public static string[] Of(VehiclePart p) => Names[(int)p];
        public static string[] SkinsOf(VehiclePart p) => Skins[(int)p];

        /// <summary>Sheet metal and castings that show dents. Glass has its own damage; hidden machinery has none that can be seen.</summary>
        public static bool Dents(VehiclePart p) => p == VehiclePart.Frame || p == VehiclePart.Hood || p == VehiclePart.Roof || (p >= VehiclePart.DoorFL && p <= VehiclePart.DoorRR) || (p >= VehiclePart.FenderL && p <= VehiclePart.TaillampR) || p == VehiclePart.LightBar || p == VehiclePart.ProbeRack;
        public static bool IsPane(VehiclePart p) => p == VehiclePart.Windshield || p == VehiclePart.RearGlass || (p >= VehiclePart.GlassFL && p <= VehiclePart.GlassRR);
        public static bool IsDoor(VehiclePart p) => p >= VehiclePart.DoorFL && p <= VehiclePart.DoorRR;
        public static readonly VehiclePart[] Panes = { VehiclePart.Windshield, VehiclePart.RearGlass, VehiclePart.GlassFL, VehiclePart.GlassFR, VehiclePart.GlassRL, VehiclePart.GlassRR };
        public static readonly VehiclePart[] Hinged = { VehiclePart.DoorFL, VehiclePart.DoorFR, VehiclePart.DoorRL, VehiclePart.DoorRR, VehiclePart.Tailgate, VehiclePart.Hood };
        public static readonly string[] Corner = { "fl", "fr", "rl", "rr" };

        /// <summary>Panels swing in the engine's left-handed axes: a left door opens with positive yaw, the hood and the tailgate with negative pitch. Angles in degrees.</summary>
        public static void Hinge(VehiclePart p, out Vector3 axis, out float open)
        {
            switch (p)
            {
                case VehiclePart.DoorFL: case VehiclePart.DoorRL: axis = Vector3.up; open = 67.6f; return;
                case VehiclePart.DoorFR: case VehiclePart.DoorRR: axis = Vector3.up; open = -67.6f; return;
                case VehiclePart.Hood: axis = Vector3.right; open = -55f; return;
                case VehiclePart.Tailgate: axis = Vector3.right; open = -90f; return;
                default: axis = Vector3.up; open = 0f; return;
            }
        }
    }

    /// <summary>One moving node with where it rests. Detail levels that lie side by side in a model get one new parent here, so that a part is always a single node to turn, move or switch off.</summary>
    internal sealed class VehicleJoint
    {
        public readonly Transform Node; public readonly Vector3 RestPosition; public readonly Quaternion RestRotation;
        public static VehicleJoint Of(Transform node) => new VehicleJoint(node);
        VehicleJoint(Transform node) { Node = node; RestPosition = node.localPosition; RestRotation = node.localRotation; }

        public static VehicleJoint Find(ModelInstance m, params string[] names)
        {
            for (int k = 0; k < names.Length; k++)
            {
                Transform t = m.Node(names[k]); if (t != null) return new VehicleJoint(t); Transform first = m.Node(names[k] + "_LOD0"); if (first == null) continue;
                var holder = new GameObject(names[k]).transform; holder.SetParent(first.parent, false); holder.SetLocalPositionAndRotation(first.localPosition, first.localRotation); first.SetParent(holder, false); first.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                for (int i = 1; i <= 3; i++) { t = m.Node(names[k] + "_LOD" + i); if (t == null) continue; t.SetParent(holder, false); t.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity); }
                return new VehicleJoint(holder);
            }
            return null;
        }

        public void Turn(Quaternion local) => Node.localRotation = RestRotation * local;
        public void Turn(Vector3 axis, float degrees) => Node.localRotation = RestRotation * Quaternion.AngleAxis(degrees, axis);
        public void Move(Vector3 offset) => Node.localPosition = RestPosition + offset;
        public void Pose(Vector3 offset, Quaternion local) => Node.SetLocalPositionAndRotation(RestPosition + offset, RestRotation * local);
        public bool Shown => Node.gameObject.activeSelf;
        public void Show(bool on) { if (Node.gameObject.activeSelf != on) Node.gameObject.SetActive(on); }
    }
}
