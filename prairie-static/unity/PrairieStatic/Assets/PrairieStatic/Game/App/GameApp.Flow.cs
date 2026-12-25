using System;
using System.Collections.Generic;
using System.Diagnostics;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PrairieStatic.Game
{
    /// <summary>
    /// What comes after what. Pages ask through IGameFlow; an ask is remembered and carried out at the start of the next Step, when the world stands still and nobody is in the middle of a frame. Only
    /// pausing takes effect at once.
    /// </summary>
    public sealed partial class GameApp : IGameFlow
    {
        enum Ask : byte { None, Title, Outlook, Start, Resume, Retry, Review }

        /// <summary>Real seconds between the end of a chase and its result page: long enough to see how it ended.</summary>
        const float LastLook = 2.5f;
        /// <summary>Frames drawn behind the loading page before play starts, so first-time hitches happen there.</summary>
        const int WarmFrames = 3;

        FlowState _state = FlowState.Boot; bool _paused; Ask _ask; ChaseTicket _askTicket; bool _askNewSeed;
        IEnumerator<float> _work; int _warming; ChaseTicket _lastTicket;
        ChaseTicket _outlookTicket; WorldJob _outlookJob;
        QualityLevel _builtFor; bool _rebuild;

        // ---------------------------------------------------------------- IGameFlow

        public FlowState State => _state;
        public float LoadProgress => _plan.Progress;
        public string LoadNote => _plan.Note;
        public bool Paused => _paused;
        public bool CanResume => _g.Saved != null;

        public void ShowOutlook(string scenarioId, ulong? seed, ScenarioOptions options) => Request(Ask.Outlook, new ChaseTicket { Scenario = scenarioId ?? _worlds.DefaultScenario, Seed = seed, Options = options });
        public void StartChase() => Request(Ask.Start);
        public void ResumeSaved() => Request(Ask.Resume);
        public void Retry(bool newSeed) { _askNewSeed = newSeed; Request(Ask.Retry); }
        public void OpenReview() => Request(Ask.Review);
        public void ToTitle() => Request(Ask.Title);

        public void Pause(bool paused)
        {
            if (paused && (_state != FlowState.Chase || (_session != null && _session.Finished))) return; if (_paused == paused) return;
            _paused = paused; _g.Controls.Release(); if (paused) { _haptics.Stop(); Gate(); if (Live && _session.Counts && _simError == null) SaveChase(false); }
        }

        public void SaveNow() { Gate(); if (_state == FlowState.Chase && Live && _session.Counts && !_session.Finished && _simError == null) SaveChase(true); }

        public void SettingsChanged()
        {
            if (!_settingsKnown) return; _writeSettingsIn = 0.8f; ApplySettings();
        }

        // ---------------------------------------------------------------- asks

        void Request(Ask ask, ChaseTicket ticket = null) { _ask = ask; _askTicket = ticket; }

        void TakeRequest()
        {
            // Everything needs the libraries and the interface; what is asked during start-up waits for them.
            if (_ask == Ask.None || (_state == FlowState.Boot && !_booted)) return; Ask ask = _ask; ChaseTicket ticket = _askTicket; _ask = Ask.None; _askTicket = null;
            switch (ask)
            {
                case Ask.Outlook: LeaveChase(); StopLoadingChase(); DropOutlook(); _paused = false; _state = FlowState.Outlook; _outlookTicket = ticket; _outlookJob = Make(ticket); break;
                case Ask.Start:
                {
                    if (_state == FlowState.Loading) return; ChaseTicket t = _outlookTicket ?? new ChaseTicket { Scenario = _worlds.DefaultScenario }; WorldJob job = _outlookJob; _outlookJob = null; DropOutlook(); LeaveChase(); Load(t, job); break;
                }
                case Ask.Resume: if (_g.Saved == null || _state == FlowState.Loading) return; LeaveChase(); DropOutlook(); Load(new ChaseTicket { Resume = true }, null); break;
                case Ask.Retry:
                {
                    ScenarioDef d = _session != null && !_session.Ticket.Backdrop ? _session.Sim.Scenario : null; ChaseTicket t = d != null ? new ChaseTicket { Scenario = d.Id, Seed = d.Seed, Options = LaunchOptions.Copy(d.Options) } : _lastTicket; if (t == null) return;
                    if (_askNewSeed) t = new ChaseTicket { Scenario = t.Scenario, Seed = NewSeed(), Options = t.Options }; Settle(); DropOutlook(); Load(t, null); break;
                }
                case Ask.Review:
                    if (_state == FlowState.Review) { _state = FlowState.Result; return; } if (!Live || _session.Ticket.Backdrop || (_state != FlowState.Result && _state != FlowState.Chase)) return;
                    if (_state == FlowState.Chase && !_session.Finished) return; Settle(); _g.Controls.Release(); _state = FlowState.Review; break;
                case Ask.Title:
                    if (_state == FlowState.Title) return; LeaveChase(); DropOutlook(); _paused = false; bool there = _session != null && _session.Ticket.Backdrop; _state = FlowState.Title; if (!there) StartWork(Open(Backdrop(), null, FlowState.Title)); break;
            }
        }

        ChaseTicket Backdrop() => new ChaseTicket { Scenario = _worlds.DefaultScenario, Backdrop = true };

        void Load(ChaseTicket ticket, WorldJob job) { _paused = false; _g.Controls.Release(); _state = FlowState.Loading; if (!ticket.Resume) _lastTicket = ticket; StartWork(Open(ticket, job, FlowState.Chase)); }

        /// <summary>Whatever is worth keeping from the chase that is about to go away.</summary>
        void LeaveChase() { if (!Live || _simError != null || !_session.Counts) return; if (_session.Finished) Settle(); else if (_state == FlowState.Chase) SaveChase(false); }

        /// <summary>Choosing another chase while one is loading: the half-built one goes. A backdrop on its way may go on.</summary>
        void StopLoadingChase() { if (_state == FlowState.Loading) { StopWork(); EndSession(); } }

        /// <summary>Six digits: short enough to read to a friend over the phone.</summary>
        static ulong NewSeed()
        {
            ulong x = (ulong)DateTime.UtcNow.Ticks * 0x9E3779B97F4A7C15UL; x ^= x >> 29; x *= 0xBF58476D1CE4E5B9UL; x ^= x >> 32; return 100000UL + x % 900000UL;
        }

        // ---------------------------------------------------------------- outlook

        /// <summary>The chosen chase is made while the player reads about it. Its sounding and options are final, so the page shows the very world that will be played.</summary>
        void PollOutlook()
        {
            if (_outlookJob == null || _g.Outlook != null) return; if (_automated) _maker.Wait(_outlookJob); if (!_outlookJob.Done) return;
            if (_outlookJob.World != null) { _g.Outlook = _outlookJob.World.Context; return; }
            Debug.LogError("The outlook for " + _outlookTicket.Scenario + " could not be prepared."); if (_outlookJob.Error != null) Debug.LogException(_outlookJob.Error);
            _g.Notices.Post("No outlook today", "That chase could not be prepared. Try another one."); _ask = Ask.Title;
        }
        void DropOutlook() { _outlookJob = null; _outlookTicket = null; _g.Outlook = null; }

        // ---------------------------------------------------------------- work in slices

        void StartWork(IEnumerator<float> work) { StopWork(); _work = work; }
        void StopWork() { if (_work == null) return; _work.Dispose(); _work = null; _warming = 0; if (_session != null && !_session.Announced) EndSession(); }

        /// <summary>
        /// Runs the current job for part of a frame. Steps yield their progress; a negative number means there is nothing more to do in this frame. Behind the title page the budget is small so that the page stays
        /// smooth, on the loading page it leaves just enough for the pen to keep moving. Automated runs finish everything at once: their pictures must not depend on the speed of the machine.
        /// </summary>
        void Work()
        {
            if (_work == null) return; long from = Stopwatch.GetTimestamp(); float budget = _automated ? 1e9f : _state == FlowState.Loading || _state == FlowState.Boot ? 11f : 4f;
            do { IEnumerator<float> now = _work; if (!now.MoveNext()) { if (_work == now) _work = null; return; } if (_work != now || now.Current < 0f) return; }
            while ((Stopwatch.GetTimestamp() - from) * 1000f / Stopwatch.Frequency < budget);
        }
        const float NextFrame = -1f;
        bool _booted;

        IEnumerator<float> Boot()
        {
            _plan.Begin("start"); SaveNode learnt = ReadNote("loading"); if (learnt != null) _plan.Read(learnt);
            _g.Settings = GameSettings.Load(ReadNote("settings")); if (_launch.Quality.HasValue) _g.Settings.Quality = _launch.Quality.Value; if (_launch.Fps > 0) _g.Settings.TargetFps = _launch.Fps; if (_launch.Overlay) _g.Settings.DeveloperOverlay = true;
            _settingsKnown = true; ApplySettings(); _photos = MakePhotos(); _overlay = MakeOverlay(); yield return 0f;
            _g.Materials.LoadAll(); yield return 0f;
            foreach (ViewCatalog.Entry e in _catalog.Entries) if (e.Persistent && Wanted(e)) { IEnumerator<float> build = Build(e); while (build.MoveNext()) yield return build.Current; }
            if (_g.Sound == null) _g.Sound = SilentSound.Instance; if (_g.Captions == null) _g.Captions = NoCaptions.Instance;
            foreach (IFramePass p in FramePasses.All) _ownPasses.Add(p);
            string absent = Absent(); if (absent != null) Debug.Log("Views missing from this build: " + absent + "."); if (_worlds is NoWorlds) Debug.LogWarning("This build has no simulation session yet, so only pages without a world can be shown.");
            try { _g.Saved = _saves.Unfinished; } catch (Exception e) { Debug.LogException(e); }
            _booted = true; _plan.Next(); if (_direct != null) { Action go = _direct; _direct = null; go(); yield break; } if (_ask != Ask.None || _auto != null) yield break;
            IEnumerator<float> open = Open(Backdrop(), null, FlowState.Title); while (open.MoveNext()) yield return open.Current; if (_state == FlowState.Boot) _state = FlowState.Title;
        }

        /// <summary>Takes one view from the catalogue, builds it in steps and leaves it switched on. A view that fails is reported and left out.</summary>
        IEnumerator<float> Build(ViewCatalog.Entry e)
        {
            var clock = Stopwatch.StartNew(); IGameView view = null; try { view = e.Make(); } catch (Exception x) { Debug.LogError("View " + e.Id + " could not be created."); Debug.LogException(x); }
            if (view == null) { _plan.Next(); yield break; }
            ViewDeck.Slot slot = _deck.Add(view, e.Persistent); IEnumerator<float> steps = null; try { steps = view.Build(_g); } catch (Exception x) { _deck.Fail(slot, x, "being built"); slot.Broken = true; }
            while (steps != null)
            {
                bool more; try { more = steps.MoveNext(); } catch (Exception x) { _deck.Fail(slot, x, "being built"); slot.Broken = true; more = false; }
                if (!more) break; _plan.Inside(steps.Current); yield return 0f;
            }
            slot.Built = !slot.Broken; _plan.Next((float)clock.Elapsed.TotalMilliseconds);
        }

        /// <summary>The way into every world: out with the old one, make the new one on its thread, build the views in slices, draw a few frames behind the page, go.</summary>
        IEnumerator<float> Open(ChaseTicket ticket, WorldJob job, FlowState then)
        {
            EndSession(); _plan.Begin(ticket.Resume || ticket.Save != null ? "resume" : "world"); foreach (ViewCatalog.Entry e in _catalog.Entries) if (!e.Persistent && Wanted(e)) _plan.Add(e.Id); _plan.Add("warm"); yield return NextFrame;
            job = job ?? Make(ticket); if (_automated) _maker.Wait(job); while (!job.Done) { _plan.ByClock(job.Waited); yield return NextFrame; }
            if (job.World == null) { OpenFailed(job); yield break; }
            _plan.Next(job.Took); _session = new GameSession(ticket, job.World, _worker); _g.Sim = _session.Sim; TakeUp(_session); if (!ticket.Backdrop) _photos.Begin(job.World.Id); if (then == FlowState.Chase) EngagePilot(_session);
            IEnumerator<float> skip = SkipAhead(); while (skip.MoveNext()) yield return skip.Current; if (_simError != null) yield break;
            if (!_openBlind) { IEnumerator<float> views = BuildViews(); while (views.MoveNext()) yield return views.Current; } _openBlind = false;
            Enter(job, then);
        }

        IEnumerator<float> BuildViews()
        {
            _session.Root = new GameObject("Session"); _session.Root.transform.SetParent(transform, false); _g.Root = _session.Root.transform; _builtFor = _g.Quality.Level; _rebuild = false;
            foreach (ViewCatalog.Entry e in _catalog.Entries) if (!e.Persistent && Wanted(e)) { IEnumerator<float> build = Build(e); while (build.MoveNext()) yield return build.Current; }
            for (_warming = WarmFrames; _warming > 0; _warming--) { _plan.Inside(1f - _warming / (float)WarmFrames); yield return NextFrame; }
            _warming = 0;
        }

        void Enter(WorldJob job, FlowState then)
        {
            GameSession s = _session; bool fresh = s.Sim.Tick == 0; s.Events.Reset(s.Sim.Events, !fresh); s.Autosave.Begin(s.Phase, true); s.SavedTick = fresh ? -1 : s.Sim.Tick; s.Settled = !s.Counts; s.Announced = true;
            s.Pump.Commands = then == FlowState.Chase ? (ICommandSource)_hands : IdleHands.Instance; if (_g.Quality.Level != _builtFor) _rebuild = true;
            if (_state != FlowState.Outlook) _state = then; _paused = false; _rest = 1f; _deck.SessionChanged(_g);
            if (_plan.Changed) { SaveNode n = SaveNode.NewObject(); _plan.Write(n); WriteNote("loading", n); }
            if (job != null && job.Repaired) _g.Notices.Post("Picked up a little earlier", "The last save was damaged, so this goes on from the one before it. Nothing else was lost.", 9f);
        }

        /// <summary>New views for the same world: for another picture quality, and after an automated run has skipped ahead.</summary>
        IEnumerator<float> Rebuild()
        {
            FlowState back = _state; _state = back == FlowState.Chase ? FlowState.Loading : back; GameSession s = _session; bool paused = _paused; s.Announced = false; DropViews(); _g.Sim = null; _deck.SessionChanged(_g); _g.Sim = s.Sim;
            _plan.Begin("redraw"); foreach (ViewCatalog.Entry e in _catalog.Entries) if (!e.Persistent && Wanted(e)) _plan.Add(e.Id); _plan.Add("warm"); _plan.Next(); yield return NextFrame;
            IEnumerator<float> skip = SkipAhead(); while (skip.MoveNext()) yield return skip.Current; if (_simError != null) yield break;
            if (!_openBlind) { IEnumerator<float> views = BuildViews(); while (views.MoveNext()) yield return views.Current; } _openBlind = false; if (s.Events != null) s.Events.Reset(s.Sim.Events, true);
            s.Announced = true; if (_state == FlowState.Loading) _state = back; _paused = paused; _deck.SessionChanged(_g);
        }

        void OpenFailed(WorldJob job)
        {
            ChaseTicket t = job.Ticket; if (job.Error is OperationCanceledException) return;
            if (t.Resume)
            {
                Debug.LogWarning("The unfinished chase could not be opened: " + job.Error?.Message); _g.Saved = null;
                _g.Notices.Post("That chase is gone", "The save was damaged and so was the one before it. Your career and everything in the journal are safe.", 10f); _ask = Ask.Title; return;
            }
            Debug.LogError("The chase " + (t.Scenario ?? "from a file") + " could not be opened."); if (job.Error != null) Debug.LogException(job.Error);
            if (t.Backdrop) { if (_state == FlowState.Boot) _state = FlowState.Title; return; }
            _g.Notices.Post("That chase would not open", "Something in it is broken. The others are not affected."); _ask = Ask.Title;
        }

        /// <summary>Everything a chase put on screen, in the scene and in the frame goes with it.</summary>
        void EndSession()
        {
            if (_session == null) return; GameSession s = _session; bool told = s.Announced; s.Announced = false; _guard.Open(); s.Pump.Stop(); DropViews(); _session = null; _g.Sim = null; _simError = null; _g.Controls.Release(); if (told) _deck.SessionChanged(_g);
        }
        void DropViews()
        {
            _deck.DropSession(); if (_session.Root != null) { _session.Root.SetActive(false); Destroy(_session.Root); _session.Root = null; } _g.Root = null;
            for (int i = FramePasses.All.Count - 1; i >= 0; i--) { IFramePass p = FramePasses.All[i]; if (_ownPasses.Contains(p)) continue; Debug.LogError("Frame pass " + p.Name + " was left behind by its view and has been removed."); FramePasses.Unregister(p); }
        }

        /// <summary>The simulation threw. The world is in an unknown state, so the chase ends here; the last save is from before it happened.</summary>
        void SimulationFailed()
        {
            Exception e = _simError; Debug.LogException(e); Debug.LogError("The simulation stopped at tick " + (_session != null ? _session.Sim.Tick : 0) + " and the chase was closed."); bool backdrop = _session == null || _session.Ticket.Backdrop; StopWork(); EndSession(); _simError = null;
            if (_automated) { AutomationFailed(); return; } if (backdrop) { if (_state != FlowState.Outlook) _state = FlowState.Title; return; }
            _g.Notices.Post("The chase had to stop", _g.Saved != null ? "Something went wrong in the storm, and it is our fault, not yours. Continue picks up from your last save." : "Something went wrong in the storm, and it is our fault, not yours.", 10f); _ask = Ask.Title;
        }

        // ---------------------------------------------------------------- hands and eyes at the start

        /// <summary>Puts the controls and the view where the world says they are: a loaded truck keeps its lights on and the player keeps looking where they looked.</summary>
        void TakeUp(GameSession s)
        {
            ControlState c = _g.Controls; ViewState v = _g.View; c.Release(); while (c.TryTakeAction(out _)) { } c.TakeLook(); var plain = new ControlState();
            VehicleControls on = new VehicleControls { Ignition = plain.Ignition, Headlights = plain.Headlights, HighBeams = plain.HighBeams, Defrost = plain.Defrost, LightBar = plain.LightBar, Wipers = plain.Wipers, Signal = plain.Signal, Drive = plain.Drive, Gear = plain.Gear };
            PlayerState p = s.Sim.Player?.State; IVehicles trucks = s.Sim.Vehicles; VehicleState truck = trucks == null || trucks.All.Count == 0 ? null : p != null && p.Vehicle >= 0 ? trucks.Get(p.Vehicle) : trucks.All[0]; if (s.Sim.Tick > 0 && truck != null) on = truck.Controls;
            c.Ignition = on.Ignition; c.Headlights = on.Headlights; c.HighBeams = on.HighBeams; c.Defrost = on.Defrost; c.LightBar = on.LightBar; c.Wipers = on.Wipers; c.Signal = on.Signal; c.Drive = on.Drive;
            c.Gear = on.Gear == GearRequest.ManualUp || on.Gear == GearRequest.ManualDown ? GearRequest.Automatic : on.Gear;
            bool riding = p != null && (p.Mode == PlayerMode.Driving || p.Mode == PlayerMode.Passenger); v.FeedId = -1; v.Refusal = null; v.Override = false; v.InsideVehicle = false; v.CabOpenness = v.Shelter = 0f; v.WorldObscured = v.InterfaceHasPad = v.CleanFrame = false;
            v.Requested = v.Active = s.Ticket.Backdrop ? CameraMode.Orbit : riding ? CameraMode.Cockpit : CameraMode.FirstPerson;
            if (p != null) { v.Yaw = p.ViewYaw; v.Pitch = p.ViewPitch; v.Photo = p.Photo.FocalLength > 0f ? p.Photo : PhotoSettings.Default; Vector3 eye = Conv.V(s.Sim.Player.EyePosition); v.Position = eye; v.Rotation = Quaternion.Euler(-v.Pitch * Mathf.Rad2Deg, v.Yaw * Mathf.Rad2Deg, 0f); _g.Camera.transform.SetPositionAndRotation(v.Position, v.Rotation); }
        }

        // ---------------------------------------------------------------- saves and settings

        /// <summary>After the views: saves, the end of the chase, and small things that wait for a quiet moment.</summary>
        void KeepUp(in FrameInfo f)
        {
            GameSession s = _session;
            if (Live && _state == FlowState.Chase && _simError == null)
            {
                if (s.Finished) { s.SinceFinish += f.RealDt; if (s.SinceFinish >= LastLook) ShowResult(); }
                else if (s.Counts && s.Autosave.Due(f.SimDt, s.Phase)) SaveChase(false);
            }
            // Behind the title the storm runs its course like any other. When it is over, begin again.
            else if (Live && _state == FlowState.Title && s.Ticket.Backdrop && _work == null && s.Sim.Time > Math.Max(600.0, s.Sim.Scenario.MaxDuration)) StartWork(Open(Backdrop(), null, FlowState.Title));
            if (_rebuild && Live && _work == null && !_g.View.WorldObscured) StartWork(Rebuild());

            if (_writeSettingsIn > 0f && _writeSettingsIn - f.RealDt <= 0f) WriteSettings(); else _writeSettingsIn -= f.RealDt;
            Exception lost = _writer.TakeFailure(); if (lost != null) { Debug.LogError("A save could not be written: " + lost.Message); _g.Notices.Post("The last save did not work", "There may be no room left on this phone. The save before it is still there."); }
            _noticeAge = _g.Notices.Count > 0 ? _noticeAge + f.RealDt : 0f; if (_noticeAge > 6f && _g.Notices.TryTake(out Notice n)) { _noticeAge = 0f; _g.Captions.Show(CaptionKind.Person, n.Title, n.Text, n.Seconds, 1); }
        }

        void ShowResult() { Settle(); _g.Controls.Release(); if (_session.Pump.Pilot == null) _session.Pump.Commands = IdleHands.Instance; _paused = false; _rest = 1f; _state = FlowState.Result; }

        void SaveChase(bool asked)
        {
            GameSession s = _session; if (s.SavedTick == s.Sim.Tick) return;
            try { SavedChase about = s.Describe(); SaveNode world = s.World.Save(); _writer.Write(world, about); _g.Saved = about; s.SavedTick = s.Sim.Tick; s.Autosave.Done(); if (asked) _g.Notices.Post(null, "Saved.", 2f); }
            catch (Exception e) { Debug.LogException(e); s.Autosave.Done(); _g.Notices.Post("That save did not work", "The one before it is still there."); }
        }

        /// <summary>Puts the result in the books. The books know the chase by its id, so being asked twice, or once more after the phone died in between, changes nothing.</summary>
        void Settle()
        {
            GameSession s = _session; if (s == null || s.Settled || !s.Finished || !s.Counts) return; _writer.Flush(5000);
            try { _saves.Settle(s.Sim.Mission.Result); s.Settled = true; _g.Saved = _saves.Unfinished; }
            catch (Exception e) { Debug.LogException(e); _g.Notices.Post("The result is not in the books yet", "There may be no room left on this phone. Make some, and it will be written when you leave this page.", 10f); }
        }

        SaveNode ReadNote(string name) { try { return _saves.ReadNote(name); } catch (Exception e) { Debug.LogWarning("The note '" + name + "' could not be read: " + e.Message); return null; } }
        void WriteNote(string name, SaveNode note) { if (!_automated) _writer.WriteNote(name, note); }
        /// <summary>Sliders report every step of a drag, so settings are written once they have been left alone for a moment, or when the game steps aside.</summary>
        void WriteSettings() { if (_writeSettingsIn <= 0f) return; _writeSettingsIn = 0f; SaveNode n = SaveNode.NewObject(); _g.Settings.Save(n); WriteNote("settings", n); }

        void ApplySettings()
        {
            GameSettings s = _g.Settings; if (!_qualityApplied || _g.Quality.Level != s.Quality) { _qualityApplied = true; _g.Quality = Quality.For(s.Quality); PlatformServices.Render.Apply(_g.Quality); if (_launch.RenderScale > 0f) PlatformServices.Render.RenderScale = _launch.RenderScale; }
            _rebuild = Live && s.Quality != _builtFor; if (_governorFps != s.TargetFps) { _governorFps = s.TargetFps; _governor.Begin(s.TargetFps); }
        }
        int _governorFps; bool _settingsKnown, _qualityApplied;
        bool Wanted(in ViewCatalog.Entry e) => e.Needed || _launch.Wants(e.Id, e.Persistent);

        WorldJob Make(ChaseTicket ticket)
        {
            ScenarioDef d = null;
            if (!ticket.Resume && ticket.Save == null && ticket.Kept == null)
            {
                d = _worlds.Scenario(ticket.Scenario);
                if (d != null) { if (ticket.Seed.HasValue) d.Seed = ticket.Seed.Value; if (ticket.Options != null) d.Options = LaunchOptions.Copy(ticket.Options); if (!ticket.Backdrop) d.Options = _launch.Applied(d.Options); }
            }
            return _maker.Begin(ticket, job =>
            {
                if (ticket.Kept != null) return _worlds.Load(ticket.Kept); if (ticket.Save != null) return _worlds.Load(SaveNode.Parse(ticket.Save));
                if (ticket.Resume) { _writer.Flush(8000); SaveNode n = _saves.ReadUnfinished(out job.Repaired); if (n == null) throw new FormatException("no complete save"); return _worlds.Load(n); }
                if (d == null) throw new ArgumentException("There is no scenario '" + ticket.Scenario + "'."); return _worlds.Create(d);
            });
        }

        string Absent()
        {
            string list = null; foreach (string id in _catalog.Absent) list = list == null ? id : list + ", " + id; return list;
        }
    }
}
