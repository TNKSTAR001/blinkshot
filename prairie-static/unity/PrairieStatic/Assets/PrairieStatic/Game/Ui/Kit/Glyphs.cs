using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Marks for buttons, notices and maps.</summary>
    public enum Glyph : byte
    {
        None, Back, Forward, Up, Down, Close, Check, Plus, Minus, Menu, Pause, Play, Loop, Next, Previous, Warning, Info, Bolt, Radar, Camera, Radio, Kit, Report, Map, View, Lights, HighBeam, Wipers, Horn, HandBrake, SignalLeft,
        SignalRight, Hazard, Defrost, Shifter, FourWheel, Fuel, Heat, Tire, Engine, Glass, Probe, Anemometer, Tower, Feed, Sprint, Crouch, Brace, Walk, Door, Truck, Hand, Layers, North, HeadingUp, Locate, Tornado, Funnel, WallCloud, Hail,
        Wind, Damage, Flood, Fire, PowerLine, Bridge, Shelter, House, Siren, Person, People, Jacket, Photo, Flag, Pin, Route, Dice, Mark, Settings, Sound, Display, Lock, Star, Focus, Battery, Hook, Journal, Flask, Swap, Eye, Drop, Clock, Count
    }

    /// <summary>
    /// The interface's own marks, drawn as pen strokes on a 24 x 24 grid so they stay sharp at any size and weigh the same as the lettering beside
    /// them. M/L/Z lines, C circle, D dot, A arc (compass degrees), R filled box, P filled outline ending in a semicolon.
    /// </summary>
    public static class Glyphs
    {
        struct Op { public char Kind; public int Start, Count; public bool Closed; public float X, Y, R, A0, A1; }
        sealed class Shape { public Op[] Ops; public Vector2[] Points; }

        static readonly Shape[] Shapes = new Shape[(int)Glyph.Count];

        static string Source(Glyph g)
        {
            switch (g)
            {
                case Glyph.Back: return "M 15 4 L 7 12 L 15 20";
                case Glyph.Forward: return "M 9 4 L 17 12 L 9 20";
                case Glyph.Up: return "M 4 16 L 12 8 L 20 16";
                case Glyph.Down: return "M 4 8 L 12 16 L 20 8";
                case Glyph.Close: return "M 5 5 L 19 19 M 19 5 L 5 19";
                case Glyph.Check: return "M 4 12.5 L 9.5 18 L 20 6.5";
                case Glyph.Plus: return "M 12 4 L 12 20 M 4 12 L 20 12";
                case Glyph.Minus: return "M 4 12 L 20 12";
                case Glyph.Menu: return "M 3 6 L 21 6 M 3 12 L 21 12 M 3 18 L 21 18";
                case Glyph.Pause: return "R 6 4 4 16 R 14 4 4 16";
                case Glyph.Play: return "P 6 3 20 12 6 21 ;";
                case Glyph.Loop: return "A 12 12 8 60 345 P 22.4 8.6 16.3 10.2 19.2 4.4 ;";
                case Glyph.Next: return "P 5 4 15 12 5 20 ; R 16.4 4 3 16";
                case Glyph.Previous: return "P 19 4 9 12 19 20 ; R 4.6 4 3 16";
                case Glyph.Warning: return "M 12 3 L 22 20.5 L 2 20.5 Z R 11 9 2 5.6 R 11 16 2 2";
                case Glyph.Info: return "C 12 12 9.3 R 11 10.6 2 6.6 R 11 6.8 2 2.1";
                case Glyph.Bolt: return "P 14 2 5 13.4 11 13.4 9.4 22 19 9.6 12.8 9.6 ;";
                case Glyph.Radar: return "A 12 20 16 -48 48 A 12 20 10 -48 48 D 12 20 2.2 M 12 20 L 18.6 8.6";
                case Glyph.Camera: return "M 2 7 L 7 7 L 9 4 L 15 4 L 17 7 L 22 7 L 22 20 L 2 20 Z C 12 13.3 4";
                case Glyph.Radio: return "M 6.5 8 L 17.5 8 L 17.5 22 L 6.5 22 Z M 15 8 L 15 2 M 9.6 12 L 14.4 12 M 9.6 15 L 14.4 15";
                case Glyph.Kit: return "M 2 8 L 22 8 L 22 20 L 2 20 Z M 8 8 L 8 4 L 16 4 L 16 8 M 2 13.4 L 22 13.4 M 12 12 L 12 15.4";
                case Glyph.Report: return "M 3.5 20.5 L 4.6 15 L 16 3.6 L 20.4 8 L 9 19.4 Z M 13 6.6 L 17.4 11";
                case Glyph.Map: return "M 2 6 L 9 3 L 15 6 L 22 3 L 22 18 L 15 21 L 9 18 L 2 21 Z M 9 3 L 9 18 M 15 6 L 15 21";
                case Glyph.View: return "A 12 20 13 -50.3 50.3 A 12 4 13 129.7 230.3 D 12 12 3.3";
                case Glyph.Eye: return "A 12 20 13 -50.3 50.3 A 12 4 13 129.7 230.3 C 12 12 3";
                case Glyph.Lights: return "A 13 12 7.5 0 180 M 13 4.5 L 13 19.5 M 9.6 6 L 2.4 8 M 9.6 10 L 2.4 12 M 9.6 14 L 2.4 16 M 9.6 18 L 2.4 20";
                case Glyph.HighBeam: return "A 13 12 7.5 0 180 M 13 4.5 L 13 19.5 M 9.6 6 L 2.4 6 M 9.6 10 L 2.4 10 M 9.6 14 L 2.4 14 M 9.6 18 L 2.4 18";
                case Glyph.Wipers: return "A 12 22 18 -38 38 A 12 22 8 -38 38 M 7.1 15.7 L 0.9 7.8 M 16.9 15.7 L 23.1 7.8 M 12 22 L 15.4 9.4";
                case Glyph.Horn: return "M 2.5 9.5 L 2.5 14.5 L 7 14.5 L 15 20 L 15 4 L 7 9.5 Z A 13 12 8 52 128";
                case Glyph.HandBrake: return "C 12 12 6.6 A 12 12 10.4 218 322 A 12 12 10.4 38 142 R 11 8.2 2 5 R 11 14.4 2 1.9";
                case Glyph.SignalLeft: return "P 1.5 12 11 3.6 11 8.6 22.5 8.6 22.5 15.4 11 15.4 11 20.4 ;";
                case Glyph.SignalRight: return "P 22.5 12 13 3.6 13 8.6 1.5 8.6 1.5 15.4 13 15.4 13 20.4 ;";
                case Glyph.Hazard: return "M 12 2.6 L 22.4 20.6 L 1.6 20.6 Z M 12 9.4 L 16.4 17 L 7.6 17 Z";
                case Glyph.Defrost: return "M 5.4 5 L 18.6 5 L 22 19 L 2 19 Z M 8.2 15.6 L 8.2 9 M 12 15.6 L 12 9 M 15.8 15.6 L 15.8 9";
                case Glyph.Shifter: return "M 5 5 L 5 19 M 12 5 L 12 19 M 19 5 L 19 12 L 5 12";
                case Glyph.FourWheel: return "R 2.6 3 4 7 R 17.4 3 4 7 R 2.6 14 4 7 R 17.4 14 4 7 M 6 6.5 L 18 6.5 M 6 17.5 L 18 17.5 M 12 6.5 L 12 17.5";
                case Glyph.Fuel: return "M 4 21 L 4 3 L 13.5 3 L 13.5 21 Z M 6.6 6.4 L 10.9 6.4 L 10.9 10 L 6.6 10 Z M 13.5 12 L 16.6 12 L 16.6 18 L 20 18 L 20 8 L 16.6 4.6";
                case Glyph.Heat: return "M 9.6 14 L 9.6 4.4 A 12 4.4 2.4 -90 90 M 14.4 4.4 L 14.4 14 C 12 17.4 3.9 M 17.6 5 L 21.6 5 M 17.6 9 L 21.6 9 M 12 8 L 12 17";
                case Glyph.Tire: return "A 12 11 8.4 150 570 C 12 11 3 M 2.6 20.6 L 21.4 20.6";
                case Glyph.Engine: return "M 5 9 L 8 9 L 10 7 L 15 7 L 17 10 L 19 10 L 19 8 L 22 8 L 22 17 L 19 17 L 19 15 L 17 15 L 15 18 L 8 18 L 5 15 Z M 8.6 3.6 L 15.4 3.6 M 12 3.6 L 12 7 M 2 9 L 2 15 M 2 12 L 5 12";
                case Glyph.Glass: return "M 5 4.5 L 19 4.5 L 22 19.5 L 2 19.5 Z M 10 4.5 L 12 10 L 8.6 13.4 L 12.6 19.5 M 12 10 L 17.6 12";
                case Glyph.Probe: return "M 1.8 20 L 6 12.6 L 18 12.6 L 22.2 20 Z M 12 12.6 L 12 6 M 7.6 6 L 16.4 6 D 12 4.4 1.9";
                case Glyph.Anemometer: return "M 12 22 L 12 9.6 M 12 9.6 L 4.4 7 M 12 9.6 L 19.6 7 M 12 9.6 L 12 5 D 3.8 6.6 2.7 D 20.2 6.6 2.7 D 12 3.8 2.7";
                case Glyph.Tower: return "M 12 6 L 6.4 22 M 12 6 L 17.6 22 M 8.2 17 L 15.8 17 M 10 11.6 L 14 11.6 A 12 5 4.4 55 125 A 12 5 4.4 235 305 D 12 5 1.6";
                case Glyph.Feed: return "M 2 4 L 22 4 L 22 17 L 2 17 Z M 8 21 L 16 21 P 10 7 15.6 10.5 10 14 ;";
                case Glyph.Sprint: return "M 3.6 4.6 L 11 12 L 3.6 19.4 M 12.4 4.6 L 19.8 12 L 12.4 19.4";
                case Glyph.Crouch: return "M 12 2.6 L 12 14 M 6.6 9 L 12 14.4 L 17.4 9 M 4 20.4 L 20 20.4";
                case Glyph.Brace: return "D 13 4.6 2.6 M 11.6 8.4 L 8.6 15 L 3.4 21 M 8.6 15 L 14.4 21 M 11.4 9.4 L 18 11.6 M 21 3 L 21 21";
                case Glyph.Walk: return "D 12 4 2.6 M 12 7.6 L 12 14 L 8 21.4 M 12 14 L 16 21.4 M 6.8 11.6 L 12 8.6 L 17.2 11.6";
                case Glyph.Door: return "M 5.4 21 L 5.4 3 L 17.6 3 L 17.6 21 D 14.4 12.4 1.5 M 2 21 L 22 21";
                case Glyph.Truck: return "M 3.4 17 L 1.6 17 L 1.6 11 L 10 11 L 10 6 L 15.6 6 L 18.6 11 L 22.4 12.2 L 22.4 17 L 21 17 M 9 17 L 15.4 17 D 6.2 17.6 2.7 D 18.2 17.6 2.7";
                case Glyph.Hand: return "M 7 13 L 7 5.4 M 10.6 11 L 10.6 3 M 14.2 11 L 14.2 3.8 M 17.8 12 L 17.8 6.4 M 17.8 11 L 17.8 16 L 14.4 21 L 9.4 21 L 3.6 14.6 L 5.2 13 L 7 14.6";
                case Glyph.Layers: return "M 12 2.6 L 22 7.8 L 12 13 L 2 7.8 Z M 2 12.4 L 12 17.6 L 22 12.4 M 2 16.6 L 12 21.8 L 22 16.6";
                case Glyph.North: return "P 12 2 18.6 21 12 16.6 5.4 21 ;";
                case Glyph.HeadingUp: return "M 12 2.6 L 18.6 21 L 12 16.6 L 5.4 21 Z";
                case Glyph.Locate: return "C 12 12 6 D 12 12 2.1 M 12 1.6 L 12 6 M 12 18 L 12 22.4 M 1.6 12 L 6 12 M 18 12 L 22.4 12";
                case Glyph.Tornado: return "M 2.6 4 L 21.4 4 M 4.6 8 L 19 8 M 7.6 12 L 17 12 M 10 16 L 15.4 16 M 11.4 20 L 13.6 20";
                case Glyph.Funnel: return "M 1.8 4.6 L 22.2 4.6 M 5.6 4.6 L 10.6 14.6 L 13.4 14.6 L 18.4 4.6 M 3 21 L 21 21";
                case Glyph.WallCloud: return "M 1.6 6 L 6.6 6 L 8 13 L 16 13 L 17.4 6 L 22.4 6 M 9.6 9.6 L 14.4 9.6 M 3 21 L 21 21";
                case Glyph.Hail: return "M 2.6 5 L 21.4 5 D 5.6 11 2 D 12 11 2 D 18.4 11 2 D 8.8 17.6 2 D 15.2 17.6 2";
                case Glyph.Wind: return "M 2 9.4 L 13.6 9.4 A 13.6 6.2 3.2 180 -70 M 2 13.6 L 18 13.6 A 18 16.8 3.2 0 250 M 2 17.8 L 9.6 17.8 A 9.6 20 2.2 0 230";
                case Glyph.Damage: return "M 2.6 11.4 L 12 3 L 21.4 11.4 M 5 9.6 L 5 21 L 9.6 21 L 12 16.4 L 9.8 13.2 L 13.4 9.8 M 19 9.6 L 19 21 L 14.4 21";
                case Glyph.Flood: return "M 2 8 L 5.3 5.6 L 8.6 8 L 12 5.6 L 15.4 8 L 18.7 5.6 L 22 8 M 2 13.6 L 5.3 11.2 L 8.6 13.6 L 12 11.2 L 15.4 13.6 L 18.7 11.2 L 22 13.6 M 2 19.2 L 5.3 16.8 L 8.6 19.2 L 12 16.8 L 15.4 19.2 L 18.7 16.8 L 22 19.2";
                case Glyph.Fire: return "M 12.6 2 L 17.4 8 L 19 13.4 L 17.2 18.6 L 12 21.8 L 6.8 18.6 L 5 13.4 L 6.8 9.4 L 9.6 11.8 Z M 12 13.4 L 14.6 17 L 12 19 L 9.4 17 Z";
                case Glyph.PowerLine: return "M 11 2 L 11 22 M 4 6 L 18 6 M 6 10.4 L 16 10.4 M 18 6 L 21.4 12 L 19.4 15 L 21.6 19";
                case Glyph.Bridge: return "M 1.4 17.4 L 22.6 17.4 M 2.6 17.4 L 7.4 7.4 L 16.6 7.4 L 21.4 17.4 M 7.4 7.4 L 12 17.4 L 16.6 7.4";
                case Glyph.Shelter: return "M 2.6 11 L 12 3 L 21.4 11 L 21.4 21 L 2.6 21 Z M 12 9.6 L 12 17 M 8.4 13.6 L 12 17.2 L 15.6 13.6";
                case Glyph.House: return "M 2.6 11.6 L 12 3.4 L 21.4 11.6 M 5 9.8 L 5 21 L 19 21 L 19 9.8 M 10 21 L 10 14.4 L 14 14.4 L 14 21";
                case Glyph.Siren: return "M 12 10 L 12 22 M 2.6 3.4 L 2.6 12 L 9 9.6 L 15 9.6 L 21.4 12 L 21.4 3.4 L 15 5.8 L 9 5.8 Z";
                case Glyph.Person: return "D 12 6.4 4.2 M 4 21.4 L 4 17 L 8 13.6 L 16 13.6 L 20 17 L 20 21.4";
                case Glyph.People: return "D 8.6 7 3.4 M 2.4 20 L 2.4 16.4 L 5.4 13.4 L 11.8 13.4 L 14.8 16.4 L 14.8 20 D 17 6.6 2.6 M 16 11.8 L 18.8 11.8 L 21.8 14.6 L 21.8 18";
                case Glyph.Jacket: return "M 8 3 L 3 6 L 1.8 13.4 L 5.6 14 L 5.6 21 L 18.4 21 L 18.4 14 L 22.2 13.4 L 21 6 L 16 3 L 12 7.4 Z M 12 7.4 L 12 21";
                case Glyph.Photo: return "M 2 4 L 22 4 L 22 20 L 2 20 Z M 3.4 17.6 L 9 10.8 L 13 15 L 15.6 12.4 L 20.6 17.6 D 16.4 8.2 1.8";
                case Glyph.Flag: return "M 5 22 L 5 3 L 20 3 L 16.4 7.6 L 20 12.2 L 5 12.2";
                case Glyph.Pin: return "M 12 21.6 L 5.6 11 A 12 8.8 6.8 -110 110 M 18.4 11 L 12 21.6 D 12 8.8 2.2";
                case Glyph.Route: return "D 5 19 2.6 D 19 5 2.6 M 5 16 L 5 9 L 12 9 L 12 15 L 19 15 L 19 8";
                case Glyph.Dice: return "M 3.6 3.6 L 20.4 3.6 L 20.4 20.4 L 3.6 20.4 Z D 8.2 8.2 1.7 D 15.8 15.8 1.7 D 15.8 8.2 1.7 D 8.2 15.8 1.7 D 12 12 1.7";
                case Glyph.Mark: return "M 6 3 L 18 3 L 18 21 L 12 16 L 6 21 Z";
                case Glyph.Settings: return "M 2.6 6 L 21.4 6 M 2.6 12 L 21.4 12 M 2.6 18 L 21.4 18 R 14 3.2 3 5.6 R 6 9.2 3 5.6 R 11 15.2 3 5.6";
                case Glyph.Sound: return "P 2.4 9 7.4 9 13 4 13 20 7.4 15 2.4 15 ; A 12.6 12 5 48 132 A 12.6 12 9 48 132";
                case Glyph.Display: return "M 2 4 L 22 4 L 22 17 L 2 17 Z M 8 21 L 16 21 M 12 17 L 12 21";
                case Glyph.Lock: return "M 5 11 L 19 11 L 19 21 L 5 21 Z M 8 11 L 8 7 A 12 7 4 -90 90 M 16 7 L 16 11";
                case Glyph.Star: return "M 12 2.6 L 14.8 9 L 21.8 9.6 L 16.5 14.2 L 18.1 21 L 12 17.4 L 5.9 21 L 7.5 14.2 L 2.2 9.6 L 9.2 9 Z";
                case Glyph.Focus: return "M 2.6 8 L 2.6 2.6 L 8 2.6 M 16 2.6 L 21.4 2.6 L 21.4 8 M 21.4 16 L 21.4 21.4 L 16 21.4 M 8 21.4 L 2.6 21.4 L 2.6 16 C 12 12 3.4";
                case Glyph.Battery: return "M 2 7 L 19 7 L 19 17 L 2 17 Z R 20 10 2 4";
                case Glyph.Hook: return "M 12 2 L 12 9.4 A 12 14.8 5.4 0 265 C 12 3 1.4";
                case Glyph.Journal: return "M 4 2.6 L 20 2.6 L 20 21.4 L 4 21.4 Z M 8 2.6 L 8 21.4 M 11 8 L 17 8 M 11 12 L 17 12 M 11 16 L 15 16";
                case Glyph.Flask: return "M 8.4 2.6 L 15.6 2.6 M 10 2.6 L 10 9.6 L 3.8 21 L 20.2 21 L 14 9.6 L 14 2.6 M 6.6 16 L 17.4 16";
                case Glyph.Swap: return "M 3 8 L 20 8 M 15.6 3.6 L 20 8 L 15.6 12.4 M 21 16 L 4 16 M 8.4 11.6 L 4 16 L 8.4 20.4";
                case Glyph.Drop: return "M 12 2.6 L 17.8 12 A 12 15 6.6 63 297 L 12 2.6";
                case Glyph.Clock: return "C 12 12 9.3 M 12 6.4 L 12 12 L 16 14.4";
                default: return null;
            }
        }

        static Shape Get(Glyph g)
        {
            Shape s = Shapes[(int)g]; if (s != null) return s; string text = Source(g); var ops = new List<Op>(); var pts = new List<Vector2>();
            if (text != null)
            {
                string[] t = text.Split(' '); int i = 0; float N() => float.Parse(t[i++], NumberStyles.Float, CultureInfo.InvariantCulture); int open = -1;
                void End(bool closed) { if (open < 0) return; ops.Add(new Op { Kind = 'M', Start = open, Count = pts.Count - open, Closed = closed }); open = -1; }
                while (i < t.Length)
                {
                    char k = t[i++][0];
                    switch (k)
                    {
                        case 'M': End(false); open = pts.Count; pts.Add(new Vector2(N(), N())); break;
                        case 'L': if (open < 0) open = pts.Count; pts.Add(new Vector2(N(), N())); break;
                        case 'Z': End(true); break;
                        case 'C': End(false); ops.Add(new Op { Kind = 'A', X = N(), Y = N(), R = N(), A0 = 0f, A1 = Mathf.PI * 2f }); break;
                        case 'D': End(false); ops.Add(new Op { Kind = 'D', X = N(), Y = N(), R = N() }); break;
                        case 'A': End(false); ops.Add(new Op { Kind = 'A', X = N(), Y = N(), R = N(), A0 = N() * Mathf.Deg2Rad, A1 = N() * Mathf.Deg2Rad }); break;
                        case 'R': End(false); { float x = N(), y = N(), w = N(), h = N(); int at = pts.Count; pts.Add(new Vector2(x, y)); pts.Add(new Vector2(x + w, y)); pts.Add(new Vector2(x + w, y + h)); pts.Add(new Vector2(x, y + h)); ops.Add(new Op { Kind = 'P', Start = at, Count = 4 }); } break;
                        case 'P': End(false); { int at = pts.Count; while (t[i] != ";") pts.Add(new Vector2(N(), N())); i++; ops.Add(new Op { Kind = 'P', Start = at, Count = pts.Count - at }); } break;
                        default: throw new FormatException("Bad mark: " + g);
                    }
                }
                End(false);
            }
            s = new Shape { Ops = ops.ToArray(), Points = pts.ToArray() }; Shapes[(int)g] = s; return s;
        }

        /// <summary>Stroke weight that suits a mark of this size: the same as Barlow Condensed Medium next to it.</summary>
        public static float Weight(float size) => Mathf.Max(2f, size * 0.078f);

        public static void Draw(Pen pen, Glyph g, float cx, float cy, float size, Color32 c, float weight, float turn)
        {
            if (g == Glyph.None) return; Shape s = Get(g); float k = size / 24f, w = weight > 0f ? weight : Weight(size), sn = Mathf.Sin(turn), cs = Mathf.Cos(turn);
            for (int i = 0; i < s.Ops.Length; i++)
            {
                Op o = s.Ops[i];
                if (o.Kind == 'M' || o.Kind == 'P')
                {
                    Vector2[] p = pen.Scratch(o.Count + 1); for (int j = 0; j < o.Count; j++) { Vector2 q = s.Points[o.Start + j]; float x = (q.x - 12f) * k, y = (q.y - 12f) * k; p[j] = new Vector2(cx + x * cs - y * sn, cy + x * sn + y * cs); }
                    if (o.Kind == 'M') pen.Path(p, o.Count, w, c, o.Closed); else { pen.Polygon(p, o.Count, c); if (c.a > 220) pen.Path(p, o.Count, pen.Pixel, c, true); }
                }
                else
                {
                    float x = (o.X - 12f) * k, y = (o.Y - 12f) * k, px = cx + x * cs - y * sn, py = cy + x * sn + y * cs;
                    if (o.Kind == 'D') pen.Disc(px, py, o.R * k, c); else pen.Arc(px, py, o.R * k, o.A0 + turn, o.A1 + turn, w, c);
                }
            }
        }
    }
}
