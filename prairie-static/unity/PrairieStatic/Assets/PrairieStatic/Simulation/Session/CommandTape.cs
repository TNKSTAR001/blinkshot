using System;
using System.Collections;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Every command of a session in order; entry i drove tick i + 1. Playing the tape into a fresh world with the same scenario gives the same session, so this is the replay file, the
    /// strongest test there is, and what a co-op host would send.
    ///
    /// Controls change every tick and take 40 bytes. Lens settings, the action argument and reports change rarely and sit in a second list that ticks point into. Minutes are packed once,
    /// when they are full, so that saving late in a chase costs no more than saving early.
    /// </summary>
    public sealed class CommandTape : IReadOnlyList<PlayerCommand>
    {
        /// <summary>Ticks per block: one minute.</summary>
        const int Block = 3600;
        const int Lanes = 9;

        struct Hot { public float MoveX, MoveY, Yaw, Pitch, Steer, Throttle, Brake, Handbrake; public uint Bits; public int Rare; }
        struct Rare { public int Arg; public PhotoSettings Photo; public float Aspect; public SpotterReport Report; }

        readonly List<Hot[]> _blocks = new List<Hot[]>(); readonly List<string> _packed = new List<string>(); readonly List<Rare> _rare = new List<Rare>(64); int _count;

        public CommandTape(double expectedSeconds = 0)
        {
            // Room for the whole chase up front, so that no tick has to ask for memory.
            int blocks = (int)Math.Ceiling(Math.Min(Math.Max(expectedSeconds, 60), 3600) * SimConstants.TickRate / Block) + 1; for (int i = 0; i < blocks; i++) _blocks.Add(new Hot[Block]);
        }

        public int Count => _count;
        public PlayerCommand this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index)); Hot h = _blocks[index / Block][index % Block]; Rare r = _rare[h.Rare]; uint b = h.Bits;
                return new PlayerCommand
                {
                    Move = new Vec2(h.MoveX, h.MoveY), ViewYaw = h.Yaw, ViewPitch = h.Pitch, Sprint = Bit(b, 0), Crouch = Bit(b, 1), Brace = Bit(b, 2),
                    Drive = new VehicleControls
                    {
                        Steer = h.Steer, Throttle = h.Throttle, Brake = h.Brake, Handbrake = h.Handbrake, Ignition = Bit(b, 3), Headlights = Bit(b, 4), HighBeams = Bit(b, 5), Defrost = Bit(b, 6), Horn = Bit(b, 7), LightBar = Bit(b, 8), Assist = Bit(b, 9),
                        Gear = (GearRequest)((int)(b >> 10 & 7) - 3), Drive = (DriveMode)(b >> 13 & 3), Wipers = (WiperMode)(b >> 15 & 3), Signal = (TurnSignal)(b >> 17 & 3)
                    },
                    Action = (PlayerAction)(b >> 19 & 31), ActionArg = r.Arg, Photo = r.Photo, PhotoAspect = r.Aspect, Report = r.Report
                };
            }
        }
        static bool Bit(uint b, int i) => (b >> i & 1) != 0;

        public void Add(in PlayerCommand c)
        {
            var rare = new Rare { Arg = c.ActionArg, Photo = c.Photo, Aspect = c.PhotoAspect, Report = c.Report.Kind == ReportKind.None ? default : c.Report }; if (_rare.Count == 0 || !Same(_rare[_rare.Count - 1], rare)) _rare.Add(rare);
            uint b = 0; if (c.Sprint) b |= 1; if (c.Crouch) b |= 2; if (c.Brace) b |= 4; VehicleControls d = c.Drive; if (d.Ignition) b |= 1 << 3; if (d.Headlights) b |= 1 << 4; if (d.HighBeams) b |= 1 << 5; if (d.Defrost) b |= 1 << 6; if (d.Horn) b |= 1 << 7; if (d.LightBar) b |= 1 << 8; if (d.Assist) b |= 1 << 9;
            b |= (uint)((int)d.Gear + 3 & 7) << 10 | (uint)((int)d.Drive & 3) << 13 | (uint)((int)d.Wipers & 3) << 15 | (uint)((int)d.Signal & 3) << 17 | (uint)((int)c.Action & 31) << 19;
            int block = _count / Block; if (block >= _blocks.Count) _blocks.Add(new Hot[Block]);
            _blocks[block][_count % Block] = new Hot { MoveX = c.Move.X, MoveY = c.Move.Y, Yaw = c.ViewYaw, Pitch = c.ViewPitch, Steer = d.Steer, Throttle = d.Throttle, Brake = d.Brake, Handbrake = d.Handbrake, Bits = b, Rare = _rare.Count - 1 }; _count++;
        }

        static bool Same(in Rare a, in Rare b)
        {
            return a.Arg == b.Arg && a.Aspect == b.Aspect && a.Photo.FocalLength == b.Photo.FocalLength && a.Photo.Aperture == b.Photo.Aperture && a.Photo.Shutter == b.Photo.Shutter && a.Photo.Iso == b.Photo.Iso && a.Photo.FocusDistance == b.Photo.FocusDistance && a.Photo.ExposureBias == b.Photo.ExposureBias
                && a.Photo.Tripod == b.Photo.Tripod && a.Photo.Stabilized == b.Photo.Stabilized && a.Report.Kind == b.Report.Kind && a.Report.Id == b.Report.Id && a.Report.Time == b.Report.Time && a.Report.From.Equals(b.Report.From) && a.Report.BearingDeg == b.Report.BearingDeg && a.Report.Distance == b.Report.Distance
                && a.Report.HailSize == b.Report.HailSize && a.Report.WindSpeed == b.Report.WindSpeed && a.Report.Shape == b.Report.Shape && a.Report.Confidence == b.Report.Confidence && a.Report.Channel == b.Report.Channel;
        }

        // ---------------------------------------------------------------- saving

        public void Save(SaveNode node)
        {
            node.Set("count", _count); SaveNode blocks = node.Array_("blocks"); int full = _count / Block;
            for (int i = 0; i < full; i++) { if (_packed.Count <= i) _packed.Add(Pack(_blocks[i], Block)); blocks.Add(_packed[i]); }
            if (_count % Block > 0) blocks.Add(Pack(_blocks[full], _count % Block));
            var w = new ByteWriter(1024); w.Count((uint)_rare.Count);
            foreach (Rare r in _rare)
            {
                w.Int(r.Arg); w.Float(r.Photo.FocalLength); w.Float(r.Photo.Aperture); w.Float(r.Photo.Shutter); w.Float(r.Photo.Iso); w.Float(r.Photo.FocusDistance); w.Float(r.Photo.ExposureBias); w.Bool(r.Photo.Tripod); w.Bool(r.Photo.Stabilized); w.Float(r.Aspect);
                SpotterReport p = r.Report; w.Byte((byte)p.Kind); if (p.Kind == ReportKind.None) continue;
                w.Int(p.Id); w.Double(p.Time); w.Vec(p.From); w.Float(p.BearingDeg); w.Float(p.Distance); w.Float(p.HailSize); w.Float(p.WindSpeed); w.Byte((byte)p.Shape); w.Float(p.Confidence); w.Text(p.Channel);
            }
            node.SetBytes("rare", w.ToArray());
        }

        /// <summary>Each value is stored as its difference from the tick before, byte plane by byte plane. Held controls become long runs of zero, which the save's run-length coder removes.</summary>
        static string Pack(Hot[] block, int n)
        {
            var d = new byte[n * Lanes * 4]; var w = new ByteWriter(n / 4 + 16); int rare = 0;
            for (int lane = 0; lane < Lanes; lane++)
            {
                uint before = 0; int at = lane * n * 4;
                for (int i = 0; i < n; i++) { uint v = Lane(block[i], lane), x = v ^ before; before = v; d[at + i] = (byte)x; d[at + n + i] = (byte)(x >> 8); d[at + 2 * n + i] = (byte)(x >> 16); d[at + 3 * n + i] = (byte)(x >> 24); }
            }
            // The rare list only ever moves forward, so it is stored as run lengths between steps.
            for (int i = 0; i < n;) { int k = i; while (k < n && block[k].Rare == block[i].Rare) k++; w.Count((uint)(block[i].Rare - rare)); w.Count((uint)(k - i)); rare = block[i].Rare; i = k; }
            return Convert.ToBase64String(Rle.Pack(d)) + "." + Convert.ToBase64String(w.ToArray());
        }
        static uint Lane(in Hot h, int lane)
        {
            float f; switch (lane) { case 0: f = h.MoveX; break; case 1: f = h.MoveY; break; case 2: f = h.Yaw; break; case 3: f = h.Pitch; break; case 4: f = h.Steer; break; case 5: f = h.Throttle; break; case 6: f = h.Brake; break; case 7: f = h.Handbrake; break; default: return h.Bits; }
            return unchecked((uint)BitConverter.SingleToInt32Bits(f));
        }

        static void Unpack(string text, Hot[] block, int n)
        {
            int dot = text == null ? -1 : text.IndexOf('.'); if (dot < 0) throw new FormatException("Bad command block"); byte[] d = Rle.Unpack(Convert.FromBase64String(text.Substring(0, dot))); if (d.Length != n * Lanes * 4) throw new FormatException("Bad command block");
            for (int lane = 0; lane < Lanes; lane++)
            {
                uint v = 0; int at = lane * n * 4;
                for (int i = 0; i < n; i++)
                {
                    v ^= d[at + i] | (uint)d[at + n + i] << 8 | (uint)d[at + 2 * n + i] << 16 | (uint)d[at + 3 * n + i] << 24; float f = BitConverter.Int32BitsToSingle(unchecked((int)v));
                    switch (lane) { case 0: block[i].MoveX = f; break; case 1: block[i].MoveY = f; break; case 2: block[i].Yaw = f; break; case 3: block[i].Pitch = f; break; case 4: block[i].Steer = f; break; case 5: block[i].Throttle = f; break; case 6: block[i].Brake = f; break; case 7: block[i].Handbrake = f; break; default: block[i].Bits = v; break; }
                }
            }
            var r = new ByteReader(Convert.FromBase64String(text.Substring(dot + 1))); int rare = 0; for (int i = 0; i < n;) { rare += (int)r.Count(); int run = (int)r.Count(); if (run <= 0 || i + run > n) throw new FormatException("Bad command block"); for (int k = 0; k < run; k++) block[i++].Rare = rare; }
        }

        public void Load(SaveNode node)
        {
            _packed.Clear(); _rare.Clear(); _count = Math.Max(0, node.GetInt("count")); SaveNode blocks = node["blocks"]; int need = (_count + Block - 1) / Block; if (blocks.Count != need) throw new FormatException("Command tape is incomplete"); while (_blocks.Count < need) _blocks.Add(new Hot[Block]);
            for (int i = 0; i < need; i++) { int n = Math.Min(Block, _count - i * Block); Unpack(blocks[i].AsString, _blocks[i], n); if (n == Block) _packed.Add(blocks[i].AsString); }
            var r = new ByteReader(node.GetBytes("rare")); int rares = (int)r.Count();
            for (int i = 0; i < rares; i++)
            {
                var x = new Rare { Arg = r.Int() }; x.Photo.FocalLength = r.Float(); x.Photo.Aperture = r.Float(); x.Photo.Shutter = r.Float(); x.Photo.Iso = r.Float(); x.Photo.FocusDistance = r.Float(); x.Photo.ExposureBias = r.Float(); x.Photo.Tripod = r.Bool(); x.Photo.Stabilized = r.Bool(); x.Aspect = r.Float();
                x.Report.Kind = (ReportKind)r.Byte();
                if (x.Report.Kind != ReportKind.None) { x.Report.Id = r.Int(); x.Report.Time = r.Double(); x.Report.From = r.Vec(); x.Report.BearingDeg = r.Float(); x.Report.Distance = r.Float(); x.Report.HailSize = r.Float(); x.Report.WindSpeed = r.Float(); x.Report.Shape = (FunnelShape)r.Byte(); x.Report.Confidence = r.Float(); x.Report.Channel = r.Text(); }
                _rare.Add(x);
            }
            for (int i = 0; i < _count; i++) if ((uint)_blocks[i / Block][i % Block].Rare >= (uint)_rare.Count) throw new FormatException("Command tape points nowhere");
        }

        public IEnumerator<PlayerCommand> GetEnumerator() { for (int i = 0; i < _count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
