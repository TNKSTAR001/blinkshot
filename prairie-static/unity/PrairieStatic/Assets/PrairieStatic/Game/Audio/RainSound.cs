using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>Rain and hail on whatever is between the sky and the ears: glass and sheet steel in a cab, tin in a barn, shingles in a house, road, field or grass outside.</summary>
    internal sealed class RainSound : SoundPart
    {
        Ladder _road, _crop, _open, _roof, _glass, _tin, _wood, _hailMetal, _hailGlass, _hailGround; float _roadShare, _cropShare, _rate, _heavy;
        // Hail has no number of its own in the recordings. Kinetic energy arriving per square metre, W: pea-size stones at 10 mm/h, and inch stones at 60 mm/h.
        static readonly float[] HailFlux = { 0.11f, 1.9f };

        public override void Open(SoundScene s)
        {
            var f = s.Field; _road = Rain(f, Hearing.World, "asphalt"); _crop = Rain(f, Hearing.World, "wheat"); _open = Rain(f, Hearing.World, "open"); _roof = Rain(f, Hearing.Close, "truck_roof"); _glass = Rain(f, Hearing.Close, "windshield"); _tin = Rain(f, Hearing.Close, "tin_roof"); _wood = Rain(f, Hearing.Close, "wood");
            _hailMetal = Hail(f, Hearing.Close, "metal"); _hailGlass = Hail(f, Hearing.Close, "glass"); _hailGround = Hail(f, Hearing.World, "ground"); _rate = s.Sim.Weather == null ? 0f : -1f; _roadShare = _cropShare = -1f; _heavy = 0f;
        }
        static Ladder Rain(SoundField f, Hearing h, string on) => new Ladder(f, h, SoundGroup.Weather, 0f, "rain_" + on + "_light", "rain_" + on + "_medium", "rain_" + on + "_heavy");
        static Ladder Hail(SoundField f, Hearing h, string on) => new Ladder(f, h, SoundGroup.Weather, 0f, HailFlux, new[] { "hail_" + on + "_light", "hail_" + on + "_heavy" });

        public override void Frame(SoundScene s)
        {
            float dt = s.SimDt, rate = s.Air.RainRate; if (_rate < 0f) _rate = rate; _rate += (rate - _rate) * Conv.Follow(dt, 0.8f); rate = _rate; bool cab = s.InCab, indoors = !cab && s.House != null;
            bool hard = s.Surface == SurfaceType.Asphalt || s.Surface == SurfaceType.Concrete || s.Surface == SurfaceType.BridgeDeck || s.Surface == SurfaceType.Metal; float road = hard ? 1f : 0f, crop = s.Crop ? s.CropStanding : 0f; if (_roadShare < 0f) { _roadShare = road; _cropShare = crop; }
            _roadShare += (road - _roadShare) * Conv.Follow(dt, 0.6f); _cropShare += (crop - _cropShare) * Conv.Follow(dt, 0.6f); float c = _cropShare * (1f - 0.6f * _roadShare), o = Mathf.Max(0f, 1f - _roadShare - c);
            // Through a shut door the ground outside is lost under the roof overhead.
            bool outside = !(cab && s.CabOpen < 0.12f) && !(indoors && s.RoomOpen < 0.12f) && rate > 0.4f; Lay(_road, outside, rate, _roadShare); Lay(_crop, outside, rate, c); Lay(_open, outside, rate, o);
            float roofed = cab && s.Truck != null ? 1f - s.Truck.PartDamage[(int)VehiclePart.Roof] * 0.3f : 0f; Lay(_roof, cab && rate > 0.4f, rate, roofed);
            if (cab && rate > 0.4f && s.Truck != null && !s.Truck.PartMissing[(int)VehiclePart.Windshield])
            {
                // Driving into it, the glass meets more drops than the roof does: they fall at about 8 m/s and the truck adds its own speed.
                Vector3 rel = s.Wind - s.TruckVelocity; float into = Mathf.Max(0f, -Vector3.Dot(rel, s.TruckForward)); _glass.Set(rate * (0.6f + into / 8f), 0f, s.OnTruck(0f, 1.5f, 1.1f), 1.5f, 0.55f); _glass.Trim(0f);
            }
            else _glass.Silence();
            Lay(_tin, indoors && s.Tin && rate > 0.4f, rate, 1f); Lay(_wood, indoors && !s.Tin && rate > 0.4f, rate, House(s)); Hail(s, cab, indoors);
        }
        // The deeper in the house, the quieter the roof.
        static float House(SoundScene s) { var rooms = s.House?.Archetype?.Rooms; if (rooms == null || (uint)s.Room >= (uint)rooms.Length) return 1f; return rooms[s.Room].Basement ? 0.18f : rooms[s.Room].Attic ? 1.6f : 1f; }
        static void Lay(Ladder l, bool on, float rate, float share) { if (on && share > 0.02f) l.Set(rate, Db.FromAmplitude(share)); else l.Silence(); }

        void Hail(SoundScene s, bool cab, bool indoors)
        {
            float rate = s.Air.HailRate, mm = Mathf.Max(5f, s.Air.HailSize); if (rate < 0.3f) { _hailMetal.Silence(); _hailGlass.Silence(); _hailGround.Silence(); return; }
            // Terminal speed of a stone, 14 m/s at 10 mm and as the square root of its size (Knight and Heymsfield); rate is the melted depth, 1 mm = 1 kg per square metre.
            float speed = 4.4f * Mathf.Sqrt(mm), mass = rate / 3600f, flux = 0.5f * mass * speed * speed; if (cab) { _hailMetal.Set(flux, 0f); _hailGlass.Set(flux, -2f); } else { _hailGlass.Silence(); if (indoors && s.Tin) _hailMetal.Set(flux, 3f); else if (indoors) _hailMetal.Set(flux, -13f, 0.8f, 900f); else _hailMetal.Silence(); }
            if (!(cab && s.CabOpen < 0.12f) && !indoors) _hailGround.Set(flux, 0f); else _hailGround.Silence();
            if (mm < 18f || s.SimDt <= 0f) return;
            // The big ones are few enough to be heard one by one: about a seventh of the stones have the largest common size.
            float stone = 900f * 0.5236f * mm * mm * mm * 1e-9f, area = cab ? 6f : indoors ? 14f : 60f; _heavy += Mathf.Min(6f, 0.15f * area * mass / stone) * s.SimDt; if (_heavy < 1f) return; _heavy -= 0.6f + 0.8f * s.Next(); float size = mm * (0.75f + 0.35f * s.Next()), up = 0.9f + 0.2f * s.Next();
            if (cab) { bool glass = s.Next() < 0.3f; var at = glass ? s.OnTruck(1.2f * (s.Next() - 0.5f), 1.45f, 1.2f) : s.OnTruck(1.6f * (s.Next() - 0.5f), 1.95f, 1.6f * (s.Next() - 0.45f)); s.Field.Shot(s.Bank.Nearest(glass ? "hail_hit_glass" : "hail_hit_metal", size), at, 0f, 1.8f, up, 22000f, 0.2f, Hearing.Close, 0f, 0f, 0f, SoundGroup.Weather); }
            else if (indoors) s.Field.Shot(s.Bank.Nearest(s.Tin ? "hail_hit_metal" : "hail_hit_ground", size), s.Ear + new Vector3(8f * (s.Next() - 0.5f), 3.5f, 8f * (s.Next() - 0.5f)), s.Tin ? 4f : 0f, 4f, s.Tin ? up : 0.6f * up, s.Tin ? 9000f : 700f, 0.2f, Hearing.Close, 0f, 0f, 0f, SoundGroup.Weather);
            else { float a = 6.283f * s.Next(), r = 1.5f + 9f * s.Next(); s.Field.Shot(s.Bank.Nearest("hail_hit_ground", size), new Vector3(s.Ear.x + r * Mathf.Cos(a), s.Ground, s.Ear.z + r * Mathf.Sin(a)), 0f, 0f, up, 22000f, 0f, Hearing.World, 0f, 0f, 0f, SoundGroup.Weather); }
        }
        public override void Close() => _heavy = 0f;
    }
}
