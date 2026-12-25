using System;
using System.Collections.Generic;
using System.IO;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PrairieStatic.Game
{
    /// <summary>Automated runs: the handles AutoRun pulls. Nothing here is reachable from the player's side.</summary>
    public sealed partial class GameApp
    {
        AutoRun _auto; ISnapshotShelf _shelf; SaveNode _pilotState; bool _failed; double _openAt = double.NaN; bool _openBlind; string _chaseKey;

        public AutoRun Auto => _auto;
        internal bool Booted => _booted;
        /// <summary>Loading or skipping ahead.</summary>
        internal bool Busy => _work != null || _ask != Ask.None || (_state == FlowState.Outlook && _g.Outlook == null);
        internal bool Failed => _failed;
        public double Now => _session != null ? _session.Pump.Time : 0;
        internal float FrameStep => _frameSeconds;
        internal bool ChaseOver => _state == FlowState.Result || _state == FlowState.Review || (_session != null && _session.Finished);
        /// <summary>Past any time at which this chase should have been over.</summary>
        internal bool Overtime => _session == null || _session.Sim.Time > Math.Max(1200.0, _session.Sim.Scenario.MaxDuration) + 300.0;
        internal ScenarioDef Describe(string id) => _worlds.Scenario(id ?? _worlds.DefaultScenario);

        void BeginAutomation(AppSetup setup)
        {
            _shelf = setup.Snapshots; if (_automated) { _auto = new AutoRun(this, _launch, _shelf); return; }
            if (!_launch.Direct) return;
            if (_launch.Page == "outlook") ShowOutlook(_launch.Scenario, _launch.Seed, null); else _direct = () => OpenAt(_launch, Skip(_launch), false, false);
        }
        Action _direct;
        double Skip(LaunchOptions o) => o.Skip == null ? 0 : o.Skip == "end" ? double.PositiveInfinity : LaunchOptions.Moment(o.Skip, Describe(o.Scenario)?.StartClock ?? 0);

        /// <summary>Opens the world a launch asks for, already run forward to a moment in seconds. blind builds no views.</summary>
        internal void OpenAt(LaunchOptions o, double seconds, bool blind, bool backdrop)
        {
            var t = new ChaseTicket { Scenario = o.Scenario ?? _worlds.DefaultScenario, Seed = o.Seed, Backdrop = backdrop }; if (o.SaveFile != null) t.Save = File.ReadAllText(o.SaveFile); _openAt = seconds; _openBlind = blind; _pilotState = null; _chaseKey = null;
            if (_shelf != null && t.Save == null && !backdrop)
            {
                ScenarioDef d = Describe(t.Scenario); if (d != null) { if (o.Seed.HasValue) d.Seed = o.Seed.Value; d.Options = o.Applied(d.Options); _chaseKey = _auto.Key(d); int want = seconds >= 1e7 ? int.MaxValue : (int)Math.Round(seconds * SimConstants.TickRate); SaveNode kept = _shelf.Find(_chaseKey, want, out _pilotState); if (kept != null) t.Kept = kept; }
            }
            if (backdrop) { _paused = false; StartWork(Open(t, null, FlowState.Title)); } else Load(t, null);
        }

        internal void JumpTo(double seconds, bool blind) { if (!Live) return; _openAt = seconds; _openBlind = blind; StartWork(Rebuild()); }

        /// <summary>Runs the world on without showing it, a stretch per frame. Leaves worlds on the shelf along the way.</summary>
        IEnumerator<float> SkipAhead()
        {
            double seconds = _openAt; _openAt = double.NaN; if (double.IsNaN(seconds)) yield break; GameSession s = _session; int target = seconds >= 1e7 ? int.MaxValue : (int)Math.Round(seconds * SimConstants.TickRate), limit = (int)((Math.Max(1200.0, s.Sim.Scenario.MaxDuration) + 300.0) * SimConstants.TickRate); const int Stretch = 600, Shelve = 60 * SimConstants.TickRate;
            while (s.Sim.Tick < target && !s.Finished)
            {
                if (s.Sim.Tick >= limit) { if (target != int.MaxValue) break; Debug.LogError("The chase did not come to an end by " + s.Sim.Time.ToString("0") + " s."); break; }
                int n = Math.Min(Stretch, target - s.Sim.Tick), edge = Shelve - s.Sim.Tick % Shelve; n = Math.Min(n, edge); Exception error = null; try { s.Pump.Skip(n); } catch (Exception e) { error = e; } if (error != null) { _simError = error; yield return NextFrame; yield break; }
                if (_chaseKey != null && !s.Finished && (s.Sim.Tick % Shelve == 0 || s.Sim.Tick == target)) Shelf(s); yield return NextFrame;
            }
        }
        void Shelf(GameSession s) { try { SaveNode pilot = null; if (s.Pump.Pilot != null) { pilot = SaveNode.NewObject(); s.Pump.Pilot.Save(pilot); } _shelf.Keep(_chaseKey, s.Sim.Tick, s.World.Save(), pilot); } catch (Exception e) { Debug.LogWarning("A snapshot could not be kept: " + e.Message); _chaseKey = null; } }

        void EngagePilot(GameSession s)
        {
            if (!_launch.Driver || s.Pump.Pilot != null) return; IPilot p = _pilots?.Invoke(_launch.Decision); if (p == null) { Debug.LogError("This build has no scripted driver."); _failed = true; return; }
            if (_pilotState != null) p.Load(_pilotState); s.Pump.Pilot = p;
        }

        /// <summary>The view turns the way the scripted driver looks, through the same controls a thumb uses.</summary>
        void FollowPilot()
        {
            if (!Live || _session.Pump.Pilot == null || (_auto != null && _auto.Steers)) return; PlayerCommand c = _g.Sim.Command; ViewState v = _g.View; float turn = Mathf.DeltaAngle(v.Yaw * Mathf.Rad2Deg, c.ViewYaw * Mathf.Rad2Deg) * Mathf.Deg2Rad; _g.Controls.TakeLook(); _g.Controls.AddLook(new Vector2(turn, c.ViewPitch - v.Pitch)); if (c.Photo.FocalLength > 0f) v.Photo = c.Photo;
        }

        void AutomationFailed() { _failed = true; _auto?.Fail("The simulation threw an exception."); }
    }
}
