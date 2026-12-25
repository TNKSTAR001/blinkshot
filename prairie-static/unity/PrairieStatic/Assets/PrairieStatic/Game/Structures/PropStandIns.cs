using PrairieStatic.Sim;
using UnityEngine;
using M = PrairieStatic.Game.Structures.PropMaterials;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Plain bodies of the right size and value. They stand in for a prop whose model file is missing, and serve as the last level of detail of things that are
    /// scattered by the dozen, where a bale is three pixels wide.
    /// </summary>
    internal static class PropStandIns
    {
        static Color32 Shade(float ao, float dirt = 0.25f) => new Color32((byte)(ao * 255f), (byte)(dirt * 255f), 90, 255);
        public static MeshBuilder Build(string model, Vector3 half, int lod)
        {
            var b = new MeshBuilder { Color = Shade(0.9f) }; int n = lod == 0 ? 16 : 8; float h = half.y * 2f;
            if (model.StartsWith("sign_")) return Sign(b, model, half, n);
            switch (model)
            {
                // The model lies with its axis along x.
                case "round_bale": b.Material(M.Straw); b.Cylinder(new Vector3(-half.x, half.y, 0f), new Vector3(half.x, half.y, 0f), half.y, half.y, lod == 0 ? 20 : 9); return b;
                case "grain_bin": b.Material(M.Tin); b.Cylinder(Vector3.zero, new Vector3(0f, h * 0.76f, 0f), half.x, half.x, n * 2, false); b.Cylinder(new Vector3(0f, h * 0.76f, 0f), new Vector3(0f, h, 0f), half.x * 1.01f, half.x * 0.12f, n * 2); return b;
                case "propane_tank": b.Material(M.Paint); b.Cylinder(new Vector3(0f, half.y, -half.z * 0.8f), new Vector3(0f, half.y, half.z * 0.8f), half.x, half.x, n); b.Cylinder(new Vector3(0f, half.y, -half.z * 0.8f), new Vector3(0f, half.y, -half.z), half.x, half.x * 0.5f, n); b.Cylinder(new Vector3(0f, half.y, half.z * 0.8f), new Vector3(0f, half.y, half.z), half.x, half.x * 0.5f, n); return b;
                case "stock_tank_round": case "hay_ring": case "trampoline": b.Material(M.Galvanised); b.Cylinder(Vector3.zero, new Vector3(0f, h, 0f), half.x, half.x, n * 2, model == "trampoline"); return b;
                case "culvert_pipe": b.Material(M.Tin); b.Cylinder(new Vector3(0f, half.y, -half.z), new Vector3(0f, half.y, half.z), half.x, half.x, n, false); return b;
                case "windmill_tower":
                    b.Material(M.Galvanised); for (int s = 0; s < 4; s++) { float x = (s & 1) * 2f - 1f, z = (s & 2) - 1f; b.Cylinder(new Vector3(x * half.x * 0.9f, 0f, z * half.z * 0.9f), new Vector3(x * 0.12f, h * 0.86f, z * 0.12f), 0.03f, 0.025f, 4); }
                    for (int s = 0; s < 18; s++) { float a = s * Mathf.PI / 9f; Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), t = new Vector3(-d.y, d.x, 0.25f) * 0.16f, c = new Vector3(0f, h * 0.88f, 0.4f); b.Quad(c + d * 0.45f - t * 0.5f, c + d * 1.2f - t, c + d * 1.2f + t, c + d * 0.45f + t * 0.5f); b.Quad(c + d * 0.45f + t * 0.5f, c + d * 1.2f + t, c + d * 1.2f - t, c + d * 0.45f - t * 0.5f); } return b;
                case "yard_light_pole": b.Material(M.Pole); b.Cylinder(new Vector3(0f, -0.3f, 0f), new Vector3(0f, h, 0f), 0.14f, 0.09f, n); b.Material(M.Galvanised); b.Cylinder(new Vector3(0f, h - 0.6f, 0.1f), new Vector3(0f, h - 0.25f, 0.95f), 0.025f, 0.025f, 5); b.Cylinder(new Vector3(0f, h - 0.42f, 1f), new Vector3(0f, h - 0.2f, 1f), 0.19f, 0.08f, n); return b;
                case "farm_gate": b.Material(M.Galvanised); for (int s = 0; s < 6; s++) b.Cylinder(new Vector3(-half.x, h * (0.12f + 0.17f * s), 0f), new Vector3(half.x, h * (0.12f + 0.17f * s), 0f), 0.02f, 0.02f, 5); for (int s = 0; s < 5; s++) b.Cylinder(new Vector3(-half.x + s * half.x * 0.5f, 0.1f, 0f), new Vector3(-half.x + s * half.x * 0.5f, h, 0f), 0.02f, 0.02f, 5); return b;
                case "gravel_pile": b.Material(M.Soil); b.Cylinder(new Vector3(0f, -0.05f, 0f), new Vector3(0f, h, 0f), half.x, half.x * 0.08f, n * 2); return b;
                case "guardrail_section": b.Material(M.Galvanised); b.Box(new Vector3(0f, h * 0.72f, 0f), new Vector3(0.03f, 0.155f, half.z)); b.Material(M.Timber); b.Box(new Vector3(-0.05f, half.y * 0.9f, -half.z * 0.5f), new Vector3(0.07f, half.y, 0.09f)); b.Box(new Vector3(-0.05f, half.y * 0.9f, half.z * 0.5f), new Vector3(0.07f, half.y, 0.09f)); return b;
                case "flood_gauge_post": case "mailbox_post": b.Material(M.Timber); b.Box(new Vector3(0f, half.y, 0f), new Vector3(0.05f, half.y, 0.05f)); if (model == "mailbox_post") { b.Material(M.Paint); b.Box(new Vector3(0f, h - 0.14f, 0f), new Vector3(0.09f, 0.12f, half.z)); } return b;
                default:
                    b.Material(model.Contains("tractor") || model.Contains("barricade") ? M.Red : model.Contains("harrow") || model.Contains("auger") ? M.Rust : model.Contains("picnic") ? M.Timber : model.Contains("transformer") || model.Contains("generator") ? M.Tank : model.Contains("frame") ? M.Galvanised : M.Paint);
                    if (model.Contains("frame") || model.Contains("swing")) { for (int s = 0; s < 4; s++) { float x = ((s & 1) * 2 - 1) * half.x, z = ((s & 2) - 1) * half.z; b.Cylinder(new Vector3(x, 0f, z), new Vector3(x, h, z * 0.2f), 0.05f, 0.05f, 5); } b.Box(new Vector3(0f, h - 0.06f, 0f), new Vector3(half.x, 0.06f, 0.06f)); return b; }
                    b.Box(new Vector3(0f, half.y, 0f), half, BoxFaces.All, Mathf.Min(0.03f, half.x * 0.2f)); return b;
            }
        }
        static MeshBuilder Sign(MeshBuilder b, string model, Vector3 half, int n)
        {
            float h = half.y * 2f, face = model == "sign_coop" ? half.y * 0.75f : model == "sign_town_limit" ? half.y * 0.7f : Mathf.Min(half.x, half.y); bool wide = half.x > 0.9f; b.Material(wide ? M.Timber : M.Galvanised); if (wide) { b.Box(new Vector3(-half.x * 0.8f, half.y, -0.03f), new Vector3(0.06f, half.y, 0.06f)); b.Box(new Vector3(half.x * 0.8f, half.y, -0.03f), new Vector3(0.06f, half.y, 0.06f)); } else b.Box(new Vector3(0f, half.y, -0.02f), new Vector3(0.03f, half.y, 0.02f));
            b.Material(model == "sign_stop" ? M.Red : model == "sign_low_water" ? M.Yellow : M.Paint); if (model == "sign_stop") b.Cylinder(new Vector3(0f, h - half.x, 0.012f), new Vector3(0f, h - half.x, 0.018f), half.x, half.x, 8); else b.Box(new Vector3(0f, h - face, 0.015f), new Vector3(half.x, face, 0.004f)); return b;
        }
    }
}
