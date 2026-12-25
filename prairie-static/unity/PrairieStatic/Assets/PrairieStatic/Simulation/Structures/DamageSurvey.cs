using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// What a survey team would conclude from the wreck: which parts are gone, what broke each of them, which published degree of damage that
    /// amounts to and what wind that degree stands for in a building of this quality. The simulated wind itself is never read here.
    /// Degrees and winds follow the public EF-scale damage indicators (3 s gust at 10 m, mph): expected, lower bound for poor and upper bound
    /// for good construction.
    /// </summary>
    internal sealed class DamageSurvey
    {
        const float Mph = 0.44704f;

        /// <summary>One thing to look for. Parts of the listed kinds must be gone to the given share (by area) or number.</summary>
        sealed class Sign
        {
            public int Degree, MinCount; public float Low, Expected, High, MinShare; public string Text; public ComponentKind[] Kinds; public Func<DamageSurvey, bool, bool> Test;
            public Sign(int degree, float low, float expected, float high, string text, float minShare, int minCount, params ComponentKind[] kinds) { Degree = degree; Low = low; Expected = expected; High = high; Text = text; MinShare = minShare; MinCount = minCount; Kinds = kinds; }
            public Sign When(Func<DamageSurvey, bool, bool> test) { Test = test; return this; }
        }
        sealed class Indicator { public string Name; public int Number; public Sign[] Signs; }

        static readonly ComponentKind[] Skin = { ComponentKind.RoofCover, ComponentKind.Siding, ComponentKind.Fascia, ComponentKind.Awning, ComponentKind.MetalRoofPanel, ComponentKind.MetalWallPanel, ComponentKind.WallSheathing, ComponentKind.RoofDeck, ComponentKind.Antenna, ComponentKind.SignPanel, ComponentKind.Gable };

        static readonly Indicator Residence = new Indicator { Name = "One- or two-family residence", Number = 2, Signs = new[]
        {
            new Sign(1, 53, 65, 80, "Threshold of visible damage", 0f, 1, Skin),
            new Sign(2, 63, 79, 97, "Loss of some roof covering", 0.02f, 1, ComponentKind.RoofCover), new Sign(2, 63, 79, 97, "Loss of siding, gutters or awning", 0f, 2, ComponentKind.Siding, ComponentKind.Fascia, ComponentKind.Awning),
            new Sign(3, 79, 96, 114, "Broken glass in doors and windows", 0f, 1, ComponentKind.Window),
            new Sign(4, 81, 97, 116, "Uplift of roof deck", 0.02f, 1, ComponentKind.RoofDeck), new Sign(4, 81, 97, 116, "Loss of more than a fifth of the roof covering", 0.2f, 1, ComponentKind.RoofCover), new Sign(4, 81, 97, 116, "Garage door driven in or pulled out", 0f, 1, ComponentKind.GarageDoor),
            new Sign(4, 81, 97, 116, "Collapse of the chimney", 0f, 1, ComponentKind.Chimney), new Sign(4, 81, 97, 116, "Failure of the porch", 0.4f, 1, ComponentKind.PorchRoof, ComponentKind.PorchPost),
            new Sign(5, 103, 121, 141, "House shifted on its foundation", 0f, 0).When((s, all) => s.AnchorsGone(all) > 0.5f && s.Share(ComponentKind.WallFrame, all) < 0.35f),
            new Sign(6, 104, 122, 142, "Large sections of roof structure removed", 0.25f, 3, ComponentKind.Truss),
            new Sign(7, 113, 132, 153, "Exterior walls collapsed", 0.3f, 3, ComponentKind.WallFrame),
            new Sign(8, 127, 152, 178, "Most walls collapsed", 0.6f, 3, ComponentKind.WallFrame),
            new Sign(9, 142, 170, 198, "All walls collapsed", 0f, 0).When((s, all) => s.Share(ComponentKind.WallFrame, all) > 0.95f && s.Share(ComponentKind.InteriorWall, all) > 0.85f),
            new Sign(10, 165, 200, 220, "Residence destroyed, foundation swept clean", 0f, 0).When((s, all) => s.Share(ComponentKind.WallFrame, all) > 0.99f && s.Share(ComponentKind.InteriorWall, all) > 0.95f && s.Swept > 0.9f)
        } };
        static readonly Indicator Outbuilding = new Indicator { Name = "Small barn or farm outbuilding", Number = 1, Signs = new[]
        {
            new Sign(1, 53, 62, 78, "Threshold of visible damage", 0f, 1, Skin), new Sign(2, 61, 74, 91, "Loss of metal roof panels", 0f, 1, ComponentKind.MetalRoofPanel), new Sign(3, 68, 83, 102, "Collapse of doors", 0f, 1, ComponentKind.SlidingDoor, ComponentKind.Door),
            new Sign(4, 78, 90, 110, "Major loss of roof panels", 0.25f, 3, ComponentKind.MetalRoofPanel), new Sign(5, 77, 93, 114, "Uplift or collapse of roof structure", 0.2f, 2, ComponentKind.Truss), new Sign(6, 81, 97, 119, "Collapse of walls", 0.25f, 3, ComponentKind.Post, ComponentKind.MetalWallPanel),
            new Sign(7, 83, 99, 118, "Building pulled loose from its footings", 0f, 0).When((s, all) => s.AnchorsGone(all) > 0.4f), new Sign(8, 94, 112, 131, "Total destruction", 0f, 0).When((s, all) => s.Share(ComponentKind.Truss, all) > 0.9f && s.Share(ComponentKind.Post, all) > 0.6f)
        } };
        static readonly Indicator MetalBuilding = new Indicator { Name = "Metal building system", Number = 21, Signs = new[]
        {
            new Sign(1, 54, 67, 83, "Threshold of visible damage", 0f, 1, Skin), new Sign(2, 75, 89, 108, "Overhead or sliding doors driven in or out", 0f, 1, ComponentKind.GarageDoor, ComponentKind.SlidingDoor), new Sign(3, 78, 95, 120, "Metal roof or wall panels pulled off", 0.03f, 2, ComponentKind.MetalRoofPanel, ComponentKind.MetalWallPanel),
            new Sign(4, 96, 117, 135, "Column anchorage failed", 0f, 0).When((s, all) => s.AnchorsGone(all) > 0.2f), new Sign(5, 95, 118, 138, "Purlins buckled or torn out", 0.2f, 3, ComponentKind.Purlin), new Sign(7, 101, 120, 141, "Progressive collapse of the frames", 0.3f, 2, ComponentKind.Truss, ComponentKind.Beam), new Sign(8, 132, 155, 178, "Total destruction", 0.9f, 4, ComponentKind.Truss, ComponentKind.Beam, ComponentKind.Post)
        } };
        static readonly Indicator SmallRetail = new Indicator { Name = "Small retail or service building", Number = 10, Signs = new[]
        {
            new Sign(1, 54, 65, 81, "Threshold of visible damage", 0f, 1, Skin), new Sign(2, 65, 78, 98, "Loss of some roof covering", 0.02f, 1, ComponentKind.RoofCover), new Sign(3, 72, 86, 103, "Broken glass in windows and doors", 0f, 1, ComponentKind.Window), new Sign(4, 81, 98, 119, "Uplift of roof decking", 0.05f, 1, ComponentKind.RoofDeck),
            new Sign(4, 81, 98, 119, "Loss of more than a fifth of the roof covering", 0.2f, 2, ComponentKind.RoofCover), new Sign(5, 83, 98, 114, "Canopy or sign destroyed", 0f, 1, ComponentKind.Awning, ComponentKind.SignPanel), new Sign(6, 101, 119, 140, "Uplift or collapse of the roof structure", 0.3f, 2, ComponentKind.Truss, ComponentKind.Beam),
            new Sign(7, 120, 138, 159, "Collapse of exterior walls", 0.2f, 2, ComponentKind.WallFrame), new Sign(8, 143, 167, 193, "Total destruction", 0f, 0).When((s, all) => s.Share(ComponentKind.WallFrame, all) > 0.93f && s.Share(ComponentKind.InteriorWall, all) > 0.8f)
        } };
        static readonly Indicator Tower = new Indicator { Name = "Free-standing tower", Number = 25, Signs = new[] { new Sign(1, 78, 92, 111, "Antennas or fittings torn off", 0f, 1, ComponentKind.Antenna, ComponentKind.Catwalk), new Sign(2, 113, 133, 157, "Tower collapsed", 0.2f, 2, ComponentKind.Mast, ComponentKind.Tank) } };

        // ------------------------------------------------------------ evidence of one building

        /// <summary>What broke a part in the end, after following loads and lost supports back to something real.</summary>
        enum Driver : byte { None, Tornado, StraightWind, Debris, Hail, Fire, Water, Vehicle, Other }

        readonly StructureRuntime _r; readonly StructureInstance _s; readonly IEventLog _log; readonly ComponentDef[] _parts; readonly Driver[] _driver; readonly int[] _vortexOf; readonly bool[] _lost; int _only;
        public float Swept;

        public DamageSurvey(StructureRuntime runtime, SimContext ctx)
        {
            _r = runtime; _s = runtime.S; _log = ctx.Events; _parts = _s.Archetype.Components; int n = _parts.Length; _driver = new Driver[n]; _vortexOf = new int[n]; _lost = new bool[n]; float gone = 0f, all = 0f;
            for (int i = 0; i < n; i++)
            {
                ComponentStatus st = _s.Components[i].Status; _lost[i] = st == ComponentStatus.Detached || st == ComponentStatus.Collapsed || st == ComponentStatus.Destroyed || st == ComponentStatus.Burned; if (_lost[i] || _s.Components[i].Damage > 0.3f) _driver[i] = Trace(i, out _vortexOf[i]);
                if (_parts[i].Kind == ComponentKind.Foundation) continue; float m = _parts[i].Mass; all += m; if (st == ComponentStatus.Detached || st == ComponentStatus.Destroyed) gone += m;
            }
            Swept = all > 0f ? gone / all : 0f;
        }

        Driver Trace(int part, out int vortex)
        {
            vortex = 0; if (_s.Components[part].Char > 0.15f || _s.Components[part].Status == ComponentStatus.Burned) return Driver.Fire; int id = _s.Components[part].LastEvent; CauseKind cause = _s.Components[part].Cause; Driver found = Driver.None;
            for (int hop = 0; hop < 64; hop++)
            {
                SimEvent e = default; bool have = _log != null && _log.TryGet(id, out e); if (hop > 0 || cause == CauseKind.None || cause == CauseKind.LossOfSupport || cause == CauseKind.LoadRedistribution) { if (!have) break; cause = e.Cause; }
                if (found == Driver.None)
                    switch (cause)
                    {
                        case CauseKind.Wind: found = Driver.StraightWind; break; case CauseKind.InternalPressure: found = Driver.StraightWind; break; case CauseKind.DebrisImpact: return Driver.Debris; case CauseKind.Hail: return Driver.Hail;
                        case CauseKind.Fire: case CauseKind.LightningStrike: case CauseKind.ElectricalFault: return Driver.Fire; case CauseKind.Water: return Driver.Water; case CauseKind.Collision: return Driver.Vehicle; case CauseKind.Human: return Driver.Other;
                    }
                if (!have) break; if (found != Driver.None && e.Source.Kind == EntityKind.Vortex) { vortex = e.Source.Id; return Driver.Tornado; } if (found != Driver.None && (e.Type == SimEventType.TornadoTouchdown || e.Subject.Kind == EntityKind.Vortex)) { vortex = e.Subject.Id; return Driver.Tornado; }
                if (found != Driver.None && e.Source.Kind == EntityKind.StormCell || e.CauseId == 0 || e.CauseId == id) break; id = e.CauseId;
            }
            return found == Driver.None ? Driver.Other : found;
        }

        bool Counts(int part, bool all) => _lost[part] && (all || _driver[part] == Driver.Tornado);
        static float Size(ComponentDef c) => MathF.Max(0.1f, 4f * c.HalfExtents.X * c.HalfExtents.Y);
        float Share(ComponentKind kind, bool all) { float lost = 0f, total = 0f; for (int i = 0; i < _parts.Length; i++) { if (_parts[i].Kind != kind || !Belongs(i)) continue; float a = Size(_parts[i]); total += a; if (Counts(i, all)) lost += a; } return total > 0f ? lost / total : 0f; }
        bool Belongs(int part) => _only == 0 || _parts[part].DamageIndicator == _only;
        /// <summary>Share of the fastenings to the foundation that let go, or went with the walls they held.</summary>
        float AnchorsGone(bool all)
        {
            int lost = 0, total = 0; ConnectionDef[] joints = _s.Archetype.Connections; for (int j = 0; j < joints.Length; j++) { ConnectionDef c = joints[j]; if (_r.M.Ground[c.A] || c.B >= 0 && !_r.M.Ground[c.B] || !Belongs(c.A) || !(c.Kind == ConnectionKind.AnchorBolt || c.Kind == ConnectionKind.CutNail || c.Kind == ConnectionKind.PostEmbed || c.Kind == ConnectionKind.Bolt)) continue; total++; if (_s.Connections[j].Failed && (all || _driver[c.A] == Driver.Tornado || !_lost[c.A] && JointByTornado(j))) lost++; }
            return total > 0 ? lost / (float)total : 0f;
        }
        bool JointByTornado(int j) { int id = _s.Connections[j].FailEvent; for (int hop = 0; hop < 64 && _log != null && _log.TryGet(id, out SimEvent e); hop++) { if (e.Source.Kind == EntityKind.Vortex) return true; if (e.CauseId == 0 || e.CauseId == id) break; id = e.CauseId; } return false; }

        // ------------------------------------------------------------ conclusions

        public SurveyResult Assess()
        {
            var result = new SurveyResult { Structure = _s.Id }; float quality = Quality(out string words); result.Quality = words; bool listed = false;
            foreach (Indicator set in new[] { Residence, Outbuilding, MetalBuilding, SmallRetail, Tower }) { bool used = false; for (int i = 0; i < _parts.Length && !used; i++) used = _parts[i].DamageIndicator == set.Number; if (!used) continue; listed = true; _only = set.Number; foreach (Sign s in set.Signs) Look(set, s, quality, result.Evidence); }
            _only = 0; if (!listed || result.Evidence.Count == 0) Unlisted(result.Evidence); Strongest(result.Evidence); return Conclude(result);
        }

        void Look(Indicator set, Sign s, float quality, List<DamageEvidence> into)
        {
            bool reliable = Met(s, false, out int part); if (!reliable && !Met(s, true, out part)) return; if (part < 0) part = Deciding(s, reliable); if (part < 0) return; float expected = quality < 0f ? MathX.Lerp(s.Expected, s.Low, -quality) : MathX.Lerp(s.Expected, s.High, quality); Driver d = _driver[part]; string why = null;
            if (!reliable) { d = Majority(s, out part); why = Excluded(d); }
            into.Add(new DamageEvidence { Structure = _s.Id, Component = part, Indicator = set.Name, Degree = s.Degree, Description = s.Text, WindLow = s.Low * Mph, WindExpected = expected * Mph, WindHigh = s.High * Mph, Cause = CauseOf(d), CauseVortex = reliable ? _vortexOf[part] : 0, Reliable = reliable, ExclusionReason = why, EventId = _s.Components[part].LastEvent });
        }

        /// <summary>Whether a sign shows, counting tornado damage only or everything. Gives the part whose loss completed it.</summary>
        bool Met(Sign s, bool all, out int part)
        {
            part = -1; if (s.Test != null) return s.Test(this, all); float total = 0f, lost = 0f; int count = 0; for (int i = 0; i < _parts.Length; i++) { if (!Is(s, i)) continue; float a = Size(_parts[i]); total += a; if (Counts(i, all)) { lost += a; count++; } }
            if (total <= 0f || count < Math.Max(1, s.MinCount) || lost < s.MinShare * total) return false;
            // replay the losses in order until the sign first shows
            float sum = 0f; int n = 0, after = 0; for (int step = 0; step < count; step++) { int next = -1, best = int.MaxValue; for (int i = 0; i < _parts.Length; i++) { if (!Is(s, i) || !Counts(i, all)) continue; int key = _s.Components[i].LastEvent; if ((key > after || key == after && i > part) && key < best) { best = key; next = i; } } if (next < 0) break; part = next; after = best; sum += Size(_parts[next]); if (++n >= s.MinCount && sum >= s.MinShare * total) break; }
            return true;
        }
        bool Is(Sign s, int part) => Belongs(part) && Array.IndexOf(s.Kinds, _parts[part].Kind) >= 0;
        /// <summary>For signs about the whole building: the last wall to go, or the first sill that let go.</summary>
        int Deciding(Sign s, bool tornadoOnly)
        {
            int best = -1, latest = -1; for (int i = 0; i < _parts.Length; i++) { ComponentKind k = _parts[i].Kind; if (!Belongs(i) || !Counts(i, !tornadoOnly) || k != ComponentKind.WallFrame && k != ComponentKind.InteriorWall && k != ComponentKind.Post && k != ComponentKind.Truss) continue; if (_s.Components[i].LastEvent > latest) { latest = _s.Components[i].LastEvent; best = i; } }
            if (best >= 0) return best; for (int i = 0; i < _parts.Length; i++) if (_parts[i].Kind == ComponentKind.SillPlate && _s.Components[i].LastEvent != 0) return i; return best;
        }
        Driver Majority(Sign s, out int part)
        {
            var area = new float[9]; var first = new int[9]; for (int k = 0; k < 9; k++) first[k] = -1; for (int i = 0; i < _parts.Length; i++) { if (!_lost[i] || !Belongs(i) || s.Kinds.Length > 0 && !Is(s, i)) continue; int d = (int)_driver[i]; if (d == (int)Driver.Tornado) continue; area[d] += Size(_parts[i]); if (first[d] < 0) first[d] = i; }
            int best = (int)Driver.Other; for (int k = 0; k < 9; k++) if (area[k] > area[best]) best = k; part = first[best]; if (part < 0) for (int i = 0; i < _parts.Length && part < 0; i++) if (_lost[i]) part = i; part = Math.Max(0, part); return (Driver)best;
        }
        static string Excluded(Driver d)
        {
            switch (d)
            {
                case Driver.StraightWind: return "Straight-line wind, not a tornado"; case Driver.Debris: return "Broken by flying debris, so it says little about the wind here"; case Driver.Hail: return "Hail damage"; case Driver.Fire: return "Burned or weakened by fire first"; case Driver.Water: return "Flood water"; case Driver.Vehicle: return "Struck by a vehicle"; default: return "Cause not established";
            }
        }
        static CauseKind CauseOf(Driver d)
        {
            switch (d) { case Driver.Tornado: case Driver.StraightWind: return CauseKind.Wind; case Driver.Debris: return CauseKind.DebrisImpact; case Driver.Hail: return CauseKind.Hail; case Driver.Fire: return CauseKind.Fire; case Driver.Water: return CauseKind.Water; case Driver.Vehicle: return CauseKind.Collision; default: return CauseKind.None; }
        }
        /// <summary>Bridges, silos and tanks have no published wind for their failure. They are written down but cannot carry a rating.</summary>
        void Unlisted(List<DamageEvidence> into)
        {
            int best = -1; float mass = 0f; for (int i = 0; i < _parts.Length; i++) if (_lost[i] && _parts[i].DamageIndicator == 0 && _parts[i].Mass > mass) { mass = _parts[i].Mass; best = i; }
            if (best >= 0) into.Add(new DamageEvidence { Structure = _s.Id, Component = best, Indicator = _s.Archetype.SurveyFamily, Degree = 0, Description = _parts[best].Name + " lost", Cause = CauseOf(_driver[best]), CauseVortex = _vortexOf[best], Reliable = false, ExclusionReason = "No published wind for this kind of structure", EventId = _s.Components[best].LastEvent });
        }
        /// <summary>Strongest first; the usable ones before the rest.</summary>
        static void Strongest(List<DamageEvidence> e) => e.Sort((a, b) => { int c = b.Reliable.CompareTo(a.Reliable); if (c == 0) c = b.WindExpected.CompareTo(a.WindExpected); if (c == 0) c = b.Degree.CompareTo(a.Degree); return c != 0 ? c : a.EventId.CompareTo(b.EventId); });

        SurveyResult Conclude(SurveyResult r)
        {
            int use = 0, left = 0; foreach (DamageEvidence e in r.Evidence) if (e.Reliable) use++; else left++; string aside = left == 0 ? "" : left == 1 ? " One sign was set aside: " + Lead(r.Evidence).ToLowerInvariant() + "." : " " + left + " signs were set aside, first of them: " + Lead(r.Evidence).ToLowerInvariant() + ".";
            if (use == 0) { r.Rating = EfRating.Unknown; r.Confidence = _s.AnyDamage && left > 0 ? 0.2f : 0f; r.Summary = left == 0 ? "No damage found that says anything about the wind." : "EFU: damaged, but nothing here can be tied to tornado wind." + aside; return r; }
            DamageEvidence top = r.Evidence[0]; int mph = (int)MathF.Round(top.WindExpected / Mph); r.EstimatedWind = top.WindExpected; r.Rating = mph <= 85 ? EfRating.EF0 : mph <= 110 ? EfRating.EF1 : mph <= 135 ? EfRating.EF2 : mph <= 165 ? EfRating.EF3 : mph <= 200 ? EfRating.EF4 : EfRating.EF5;
            float spread = (top.WindHigh - top.WindLow) / MathF.Max(1f, top.WindExpected); r.Confidence = MathX.Clamp(0.55f + 0.07f * MathF.Min(4, use - 1) - 0.06f * MathF.Min(4, left) - 0.5f * MathF.Max(0f, spread - 0.3f), 0.15f, 0.95f);
            r.Summary = r.Rating + ", about " + mph + " mph (" + (int)MathF.Round(top.WindExpected) + " m/s). " + top.Description + "." + aside; return r;
        }
        static string Lead(List<DamageEvidence> e) { foreach (DamageEvidence x in e) if (!x.Reliable) return x.ExclusionReason; return ""; }

        /// <summary>-1 poor to +1 well built, from how it was designed, the workmanship visible at broken joints and fastenings that were never there.</summary>
        float Quality(out string words)
        {
            StructurePlacement p = _s.Placement; int bad = 0, heel = 0; ConnectionDef[] joints = _s.Archetype.Connections; for (int j = 0; j < joints.Length; j++) { ConnectionKind k = joints[j].Kind; if (k != ConnectionKind.AnchorBolt && k != ConnectionKind.CutNail && k != ConnectionKind.HurricaneClip && k != ConnectionKind.ToeNail && k != ConnectionKind.PostEmbed) continue; heel++; if (_r.ScaleOf(j) < 0.4f) bad++; }
            float q = _r.M.Blueprint.ConstructionQuality + 1.5f * (p.Workmanship - 1f) - 0.4f * MathX.Saturate(1f - p.Condition) - (heel > 0 ? MathF.Min(0.6f, 1.2f * bad / heel) : 0f); q = MathX.Clamp(q, -1f, 1f);
            words = q < -0.5f ? "Poor construction" : q < -0.15f ? "Below usual construction" : q < 0.25f ? "Usual construction" : q < 0.6f ? "Better than usual construction" : "Well built"; if (bad > 0) words += bad == 1 ? ", one fastening missing or too weak" : ", " + bad + " fastenings missing or too weak"; return q;
        }
    }
}
