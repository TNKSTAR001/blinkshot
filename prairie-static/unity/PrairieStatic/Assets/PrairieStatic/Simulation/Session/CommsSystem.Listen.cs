using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public sealed partial class CommsSystem
    {
        MissionPhase _phase; double _talkAt = 55, _askAt = 60; int _asked;

        void Greet() { Say(_stale ? "net.open" : "net.open.quiet", 1, 24, 60, 0, 0); }

        /// <summary>People notice what happens and say so, a little late and only if they could have seen it or been told.</summary>
        void Listen(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.StormPhaseChanged:
                    if ((StormPhase)(int)e.Value0 == StormPhase.Mesocyclone) Say("chaser.base", 0, _delay.Range(8f, 30f), 60, e.Id, 100); else if ((StormPhase)(int)e.Value0 == StormPhase.Occluding) Say("chaser.slot", 1, _delay.Range(6f, 20f), 45, e.Id, 100); break;
                case SimEventType.WallCloudFormed: Unsay("chaser.early"); Say("chaser.wall", 1, _delay.Range(8f, 25f), 60, e.Id, 120); break;
                case SimEventType.MesocycloneTightened: Say("chaser.slot", 1, _delay.Range(12f, 30f), 45, e.Id, 150); break;
                case SimEventType.RotationCollapsed: Unsay("chaser.slot"); Say("chaser.bust", 1, _delay.Range(15f, 40f), 90, e.Id, 200); break;
                case SimEventType.TornadoTouchdown: Unsay("chaser.slot"); Unsay("chaser.early"); Unsay("chaser.base"); if (Out(e.Subject.Id)) Say("chaser.down", 2, _delay.Range(4f, 11f), 40, e.Id, 90); Remember(ReportKind.Tornado, e, e.Subject); break;
                case SimEventType.CondensationGapOpened: Say("chaser.gap", 1, _delay.Range(9f, 22f), 45, e.Id, 180); break;
                case SimEventType.RapidIntensification: Say("chaser.strong", 2, _delay.Range(3f, 9f), 30, e.Id, 120); break;
                case SimEventType.VortexFormed: if ((VortexKind)(int)e.Value0 == VortexKind.Subvortex) Say("chaser.many", 1, _delay.Range(5f, 14f), 40, e.Id, 240); break;
                case SimEventType.TornadoLifted: Unsay("chaser.strong"); Unsay("chaser.near"); if (Out(e.Subject.Id)) Say("chaser.up", 1, _delay.Range(6f, 16f), 60, e.Id, 120); break;
                case SimEventType.ConductorFailed: case SimEventType.PoleFailed: Remember(ReportKind.PowerLine, e, e.Subject); if (e.Type == SimEventType.ConductorFailed) Say("chaser.wire", 1, _delay.Range(3f, 8f), 30, e.Id, 400); break;
                case SimEventType.FeederDeenergized: if (e.Subject.Id == _relayFeeder) { Say("chaser.dark", 1, _delay.Range(5f, 12f), 40, e.Id, 300); Say("dispatch.dark", 1, _delay.Range(35f, 70f), 120, e.Id, 300); } else if (_hasTown) Say("dispatch.dark.town", 1, _delay.Range(20f, 45f), 120, e.Id, 300); break;
                case SimEventType.FeederRestored: if (!_hasTown) break; Unsay("dispatch.dark"); Say(e.Subject.Id == _relayFeeder ? "dispatch.lit" : "dispatch.lit.town", 1, _delay.Range(15f, 40f), 120, e.Id, 60); break;
                case SimEventType.BridgeClosed: Remember(ReportKind.BridgeStatus, e, e.Subject); Unsay("crew.near"); Say(e.Cause == CauseKind.Water ? "crew.shut.river" : e.Cause == CauseKind.Wind && !GroundNear(e.Position.XZ, 6000f) ? "crew.shut.wind" : GroundNear(e.Position.XZ, 9000f) ? "crew.shut.tornado" : "crew.shut.other", 2, _delay.Range(3f, 9f), 90, e.Id, 10); NoWayOver(e.Id); break;
                case SimEventType.BridgeReopened: Unsay("dispatch.only"); Say("crew.open", 2, _delay.Range(5f, 12f), 90, e.Id, 10); break;
                case SimEventType.CrossingFlooded: Remember(ReportKind.Flooding, e, e.Subject); Say("dispatch.ford.closed", 2, _delay.Range(15f, 40f), 120, e.Id, 60); if (_floodAt < 0 && !IsFlooded()) { _floodAt = _ctx.Time + _delay.Range(70f, 130f); _floodCause = e.Id; } NoWayOver(e.Id); break;
                case SimEventType.CrossingCleared: _floodAt = -1; Unsay("dispatch.only"); Unsay("dispatch.ford"); Say("dispatch.ford.open", 1, _delay.Range(30f, 80f), 120, e.Id, 60); for (int i = 0; i < _warnings.Count; i++) if (_warnings[i].Active && _warnings[i].Kind == WarningKind.FlashFlood) End(i, "the water has gone down"); break;
                case SimEventType.RoadClosed: case SimEventType.RoadReopened: Road(e); break;
                case SimEventType.FireIgnited: Remember(ReportKind.Fire, e, e.Subject); if (_hasTown) Say("dispatch.smoke", 1, _delay.Range(60f, 130f), 120, e.Id, 300); break;
                case SimEventType.SectionCollapsed: Remember(ReportKind.Damage, e, new EntityRef(e.Subject.Kind == EntityKind.StructureComponent ? EntityKind.Structure : e.Subject.Kind, e.Subject.Id)); if (_hasTown && !Rubble(e.Subject.Id)) Say("dispatch.damage", 1, _delay.Range(60f, 120f), 120, e.Id, 400); break;
                case SimEventType.ComponentDetached: case SimEventType.TreeDamaged: if (e.Type == SimEventType.ComponentDetached || e.Value0 >= (float)TreeDamage.TrunkSnapped) Remember(ReportKind.Damage, e, new EntityRef(e.Subject.Kind == EntityKind.StructureComponent ? EntityKind.Structure : e.Subject.Kind, e.Subject.Id)); break;
                case SimEventType.ProbeDeployed: Say("net.probe.up", 1, _delay.Range(7f, 15f), 30, e.Id, 60); break;
                case SimEventType.ProbePressureFall: Say("net.probe.fall", 2, _delay.Range(2f, 5f), 20, e.Id, 90); break;
                case SimEventType.ProbeSignalLost: Say("net.probe.lost", 1, _delay.Range(4f, 9f), 30, e.Id, 200); break;
                case SimEventType.RotationMarker: case SimEventType.DebrisSignature: _desk.Marked(e.Id); break;
            }
        }

        bool Out(int vortex) { IReadOnlyList<VortexState> v = _ctx.Vortices.Live; for (int i = 0; i < v.Count; i++) if (v[i].Id == vortex) return v[i].Kind == VortexKind.Tornado; return true; }
        bool GroundNear(Vec2 at, float reach) { IReadOnlyList<VortexState> v = _ctx.Vortices.Live; for (int i = 0; i < v.Count; i++) if (v[i].ReachesSurface && v[i].Kind == VortexKind.Tornado && Vec2.Distance(v[i].Foot.XZ, at) < reach) return true; return false; }
        bool IsFlooded() { for (int i = 0; i < _warnings.Count; i++) if (_warnings[i].Active && _warnings[i].Kind == WarningKind.FlashFlood) return true; return false; }
        /// <summary>Says so when the last road over the river has just closed.</summary>
        void NoWayOver(int cause)
        {
            RoadDef[] roads = _ctx.District.Roads; int ways = 0; for (int i = 0; i < roads.Length; i++) if (roads[i].BridgeId >= 0 || roads[i].LowWaterCrossing) { ways++; if (!_ctx.Roads.GetStatus(roads[i].Id).Closed) return; } if (ways > 1) Say("dispatch.only", 2, _delay.Range(30f, 60f), 120, cause, 240);
        }
        /// <summary>A shed nobody lives in does not bring calls to the county.</summary>
        bool Rubble(int structure) { ResidentDef[] r = _ctx.District.Residents; for (int i = 0; i < r.Length; i++) if (r[i].HomeStructure == structure) return false; return true; }

        void Road(in SimEvent e)
        {
            string name = null; RoadDef[] roads = _ctx.District.Roads; for (int i = 0; i < roads.Length; i++) if (roads[i].Id == e.Subject.Id) name = roads[i].Name; if (name == null || !_hasTown) return;
            string who = name.IndexOf("14", StringComparison.Ordinal) >= 0 ? "dispatch.name.cr14" : name.IndexOf("31", StringComparison.Ordinal) >= 0 ? "dispatch.name.section31" : name.IndexOf("Quarry", StringComparison.Ordinal) >= 0 ? "dispatch.name.quarry" : name.IndexOf("River", StringComparison.Ordinal) >= 0 ? "dispatch.name.river" : name.IndexOf("Dahl", StringComparison.Ordinal) >= 0 ? "dispatch.name.dahl" : null; if (who == null) return;
            string why; RoadStatus s = _ctx.Roads.GetStatus(e.Subject.Id); if (e.Type == SimEventType.RoadReopened) why = "dispatch.why.open"; else switch (s.Reason) { case ClosureReason.Debris: case ClosureReason.StructuralDamage: why = "dispatch.why.debris"; break; case ClosureReason.DownedLine: why = "dispatch.why.wires"; break; case ClosureReason.Mud: why = "dispatch.why.mud"; break; case ClosureReason.Fire: why = "dispatch.why.fire"; break; default: return; } // crews and floods speak for themselves
            string key = who + "+" + why; for (int i = _queue.Count - 1; i >= 0; i--) if (_queue[i].Key != null && _queue[i].Key.StartsWith(who, StringComparison.Ordinal)) _queue.RemoveAt(i); if (_messages.Count > 0) for (int i = _messages.Count - 1; i >= 0 && _ctx.Time - _messages[i].Time < 240.0; i--) if (_messages[i].VoiceKey == key) return;
            Enqueue(new Pending { Channel = RadioChannel.CountyDispatch, Speaker = RadioScript.Speaker(RadioScript.Voice.Dispatch), Text = RadioScript.Text(key), Key = key, Priority = 1, Source = e.Id, Due = _ctx.Time + _delay.Range(20f, 55f), Until = _ctx.Time + 240 });
        }

        /// <summary>Once a second: what people say without a single event behind it.</summary>
        void Chatter(double time)
        {
            if (!_hasRelay) return; MissionPhase phase = _ctx.Mission?.Phase ?? MissionPhase.Briefing; if (phase != _phase) { _phase = phase; if (phase == MissionPhase.Decision) Say("net.choice", 1, 4, 40, 0, 600, true); else if (phase == MissionPhase.Debrief) { Say(_stale ? "net.close" : "net.close.quiet", 1, 22, 120, 0, 600, true); _talkAt = time + 40; } }
            Near(time); Ask(time); if (phase >= MissionPhase.Complete || time < _talkAt || _queue.Count > 0 || time < _airFree + 8.0) return; _talkAt = time + _delay.Range(38f, 85f);
            if (phase == MissionPhase.Debrief) { Say("chaser.late", 0, 0, 20, 0, 0, true); return; } if (!_stale) { Say("chaser.quiet", 0, 0, 20, 0, 0, true); return; }
            IReadOnlyList<StormCellState> cells = _ctx.Weather.Cells; bool early = true; float hail = 0f; for (int i = 0; i < cells.Count; i++) { early &= cells[i].Phase < StormPhase.WallCloud; hail = MathF.Max(hail, cells[i].MaxHailSize); }
            if (hail > 24f && _lines.Since("chaser.hail", time) > 1e8 && time > 90) Say("chaser.hail", 0, 0, 20, 0, 0, true); else if (early) Say("chaser.early", 0, 0, 20, 0, 0, true);
        }

        /// <summary>The others see where the player is standing. They say it once, plainly, and leave it at that.</summary>
        void Near(double time)
        {
            IReadOnlyList<VortexState> live = _ctx.Vortices.Live; Vec3 me = _ctx.Player.State.Position;
            for (int i = 0; i < live.Count; i++)
            {
                VortexState v = live[i]; if (v.Kind != VortexKind.Tornado || !v.ReachesSurface) continue; if (v.Stage == VortexStage.RopeOut) Say("chaser.thin", 1, 2, 30, Latest(SimEventType.TornadoTouchdown, new EntityRef(EntityKind.Vortex, v.Id)), 600, true);
                Vec2 d = me.XZ - v.Foot.XZ; float far = d.Length; if (far > 1100f || far < 1f) continue; float closing = Vec2.Dot(v.Translation, d / far); if (closing > 2f && far / closing < 75f) Say("chaser.near", 2, 0.5, 8, Latest(SimEventType.TornadoTouchdown, new EntityRef(EntityKind.Vortex, v.Id)), 120);
            }
        }

        /// <summary>Net control asks for what the office is missing: a probe where the track may cross the grid, and eyes on the rotation.</summary>
        void Ask(double time)
        {
            if (!_online || time < _askAt || _phase >= MissionPhase.Decision) return; IReadOnlyList<ProbeState> probes = _ctx.Instruments.Probes; bool placed = probes.Count == 0; for (int i = 0; i < probes.Count; i++) placed |= probes[i].Status >= ProbeStatus.Placing;
            if (_asked == 0) { _asked = 1; _askAt = time + 45; if (!placed && _stale) Say("net.probe.ask", 1, 0, 40, 0, 0, true); return; }
            if (!_desk.Rotating || time - (_reports.Count > 0 ? _reports[_reports.Count - 1].Time : 0.0) < 110.0) return; if (Say("net.look", 1, 0, 40, _desk.MarkerEvent, 170, true)) _askAt = time + 60;
        }
    }
}
