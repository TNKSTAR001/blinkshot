using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>The two small windows between the big dials: turn arrows, high beam and warning marks above, gear and odometer below. One painted picture that changes when what it says changes.</summary>
    internal sealed class CockpitLamps
    {
        const int W = 120, H = 96; readonly Texture2D _texture; readonly Material _material; readonly Mesh _mesh; readonly Color32[] _px = new Color32[W * H]; long _shown = -1; float _bright = -1f;
        static readonly Color32 Off = new Color32(3, 3, 3, 255), Green = new Color32(60, 235, 90, 255), Blue = new Color32(70, 130, 255, 255), Amber = new Color32(255, 150, 20, 255), Red = new Color32(255, 40, 24, 255), Segment = new Color32(150, 230, 170, 255);

        public static CockpitLamps For(VehicleRig rig, GameContext g) { VehicleJoint lens = rig.Joint("lens_cluster"), needle = rig.Joint("needle_rpm"); Shader s = Shader.Find("PrairieStatic/Emissive"); return lens == null || needle == null || s == null ? null : new CockpitLamps(lens, needle, s); }

        CockpitLamps(VehicleJoint lens, VehicleJoint needle, Shader shader)
        {
            Quaternion face = needle.RestRotation; Vector3 right = Vector3.right, up = face * Vector3.up, n = face * Vector3.back; var b = new MeshBuilder(); b.Material("lamps"); Window(b, right, up, n, new Vector2(0f, 0.046f), 0.5f, 1f); Window(b, right, up, n, new Vector2(0f, -0.050f), 0f, 0.5f); _mesh = b.ToMesh("cluster lamps");
            _texture = new Texture2D(W, H, TextureFormat.RGBA32, false, false) { name = "cluster lamps", wrapMode = TextureWrapMode.Clamp }; _material = new Material(shader) { name = "cluster lamps" }; _material.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f)); _material.SetTexture("_EmissionMap", _texture); _material.SetFloat("_Falloff", 0.6f);
            var go = new GameObject("cluster_lamps"); go.transform.SetParent(lens.Node.parent, false); go.transform.localPosition = lens.RestPosition; go.AddComponent<MeshFilter>().sharedMesh = _mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = _material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        static void Window(MeshBuilder b, Vector3 right, Vector3 up, Vector3 n, Vector2 at, float v0, float v1)
        {
            Vector3 c = right * at.x + up * at.y + n * 0.0016f, x = right * 0.0145f, y = up * 0.0056f; int i = b.Vertex(c - x - y, n, new Vector2(0f, v0)); b.Vertex(c - x + y, n, new Vector2(0f, v1)); b.Vertex(c + x + y, n, new Vector2(1f, v1)); b.Vertex(c + x - y, n, new Vector2(1f, v0)); b.Triangle(i, i + 1, i + 2); b.Triangle(i, i + 2, i + 3);
        }

        public void Frame(VehicleRig rig, bool key, double time)
        {
            VehicleState s = rig.State; bool flash = rig.Lamps.FlashOn; TurnSignal t = s.Controls.Signal; bool left = flash && (t == TurnSignal.Left || t == TurnSignal.Hazard), right = flash && (t == TurnSignal.Right || t == TurnSignal.Hazard), high = key && s.Controls.Headlights && s.Controls.HighBeams; bool running = s.EngineRunning;
            bool charge = key && (!running || s.BatteryVoltage < 12.2f), oil = key && !running, engine = key && (!running || s.PartDamage[(int)VehiclePart.Engine] > 0.3f || s.CoolantTemp > 112f), belt = false, brake = key && s.Controls.Handbrake; int open = 0; for (int i = (int)VehiclePart.DoorFL; i <= (int)VehiclePart.DoorRR; i++) if (s.DoorOpen[i] > 0.02f) open = 1;
            int gear = s.Gear; long miles = (long)(s.Odometer / 1609.344 * 10.0) + 1872340L; long say = (left ? 1 : 0) | (right ? 2 : 0) | (high ? 4 : 0) | (charge ? 8 : 0) | (oil ? 16 : 0) | (engine ? 32 : 0) | (belt ? 64 : 0) | (brake ? 128 : 0) | (key ? 256 : 0) | open << 9 | (long)(gear + 8) << 10 | (long)s.Controls.Gear + 8 << 15 | miles << 20;
            float bright = 0.34f - 0.22f * rig.Lamps.Dash; if (bright != _bright) { _bright = bright; _material.SetColor("_Emission", Color.white * bright); } if (say == _shown) return; _shown = say;
            for (int i = 0; i < _px.Length; i++) _px[i] = Off; if (left) Arrow(2, 72, false, Green); if (right) Arrow(100, 72, true, Green); if (high) Beam(52, 76); if (charge) Box(26, 52, "+-", Red); if (oil) Box(46, 52, "O", Red); if (engine) Box(60, 52, "E", Amber); if (brake) Box(74, 52, "B", Red); if (open != 0) Box(88, 52, "D", Red);
            if (key) { string g = gear == -3 ? "P" : gear < 0 ? "R" : gear == 0 ? "N" : s.Controls.Gear == GearRequest.Drive || s.Controls.Gear == GearRequest.Automatic ? "D" : gear.ToString(); Text(g, 6, 14, 3, Segment); long whole = miles / 10; for (int i = 0; i < 6; i++) { Glyph((char)('0' + whole % 10), 90 - i * 13, 17, 2, Segment); whole /= 10; } }
            _texture.SetPixels32(_px); _texture.Apply(false, false);
        }

        void Set(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < W && y < H) _px[y * W + x] = c; }
        void Arrow(int x, int y, bool right, Color32 c) { for (int i = 0; i < 18; i++) { int h = i < 10 ? i : 4; for (int k = -h; k <= h; k++) Set(right ? x + 17 - i : x + i, y + k, c); } }
        void Beam(int x, int y) { for (int i = 0; i < 9; i++) for (int k = -6; k <= 6; k++) if (i * i / 81f + k * k / 36f < 1f) Set(x + 6 + i, y + k, Blue); for (int k = -6; k <= 6; k += 3) for (int i = 0; i < 5; i++) Set(x + i, y + k, Blue); }
        void Box(int x, int y, string text, Color32 c) { for (int i = 0; i < text.Length; i++) Glyph(text[i], x + i * 7, y, 2, c); }
        void Text(string t, int x, int y, int size, Color32 c) { for (int i = 0; i < t.Length; i++) Glyph(t[i], x + i * 6 * size, y, size, c); }

        /// <summary>Glyphs of five by seven dots, rows from the top, five bits each.</summary>
        static readonly string Known = "0123456789PRNDEOB+-"; static readonly long[] Dots =
        {
            G(14, 17, 19, 21, 25, 17, 14), G(4, 12, 4, 4, 4, 4, 14), G(14, 17, 1, 2, 4, 8, 31), G(31, 2, 4, 2, 1, 17, 14), G(2, 6, 10, 18, 31, 2, 2), G(31, 16, 30, 1, 1, 17, 14), G(6, 8, 16, 30, 17, 17, 14), G(31, 1, 2, 4, 8, 8, 8), G(14, 17, 17, 14, 17, 17, 14), G(14, 17, 17, 15, 1, 2, 12), G(30, 17, 17, 30, 16, 16, 16),
            G(30, 17, 17, 30, 20, 18, 17), G(17, 25, 21, 19, 17, 17, 17), G(28, 18, 17, 17, 17, 18, 28), G(31, 16, 16, 30, 16, 16, 31), G(14, 17, 17, 17, 17, 17, 14), G(30, 17, 17, 30, 17, 17, 30), G(0, 4, 4, 31, 4, 4, 0), G(0, 0, 0, 31, 0, 0, 0)
        };
        static long G(int a, int b, int c, int d, int e, int f, int g) => (long)a << 30 | (long)b << 25 | (long)c << 20 | (long)d << 15 | (long)e << 10 | (long)f << 5 | (long)g;
        void Glyph(char ch, int x, int y, int size, Color32 c)
        {
            int k = Known.IndexOf(ch); if (k < 0) return; long d = Dots[k]; for (int r = 0; r < 7; r++) for (int i = 0; i < 5; i++) if ((d >> ((6 - r) * 5 + 4 - i) & 1) != 0) for (int a = 0; a < size; a++) for (int b = 0; b < size; b++) Set(x + i * size + a, y + (6 - r) * size + b, c);
        }
        public void Destroy() { Object.Destroy(_texture); Object.Destroy(_material); Object.Destroy(_mesh); }
    }
}
