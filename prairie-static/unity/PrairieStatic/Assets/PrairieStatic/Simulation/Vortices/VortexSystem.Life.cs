using System;

namespace PrairieStatic.Sim
{
    // Names for what a vortex is doing, and the log entries that Chase Review, the radio desk and damage causes are built on.
    public sealed partial class VortexSystem
    {
        /// <summary>A touchdown is damaging wind reaching the surface; the vortex has lifted once it has stayed below this for a few seconds.</summary>
        const float LiftSpeed = 20f, LiftDelay = 4f, GapDelay = 3f;

        /// <summary>Remembers the newest logged event about each storm's rotation, so that a vortex can name what led to it.</summary>
        void ReadStormEvents()
        {
            IEventLog log = _ctx.Events; if (log == null) return;
            for (; _eventCursor < log.Count; _eventCursor++)
            {
                SimEvent e = log[_eventCursor]; if (e.Subject.Kind != EntityKind.StormCell || (e.Type != SimEventType.MesocycloneTightened && e.Type != SimEventType.WallCloudFormed && e.Type != SimEventType.StormPhaseChanged)) continue;
                VortexWatch w = WatchOf(e.Subject.Id); if (w == null) { w = new VortexWatch { CellId = e.Subject.Id, Need = NextNeed() }; _watches.Add(w); } w.CauseEvent = e.Id;
            }
        }

        int Raise(SimEventType type, VortexBody b, float value0, float value1, EntityRef source, CauseKind cause, int causeId, string note)
        {
            if (_ctx.Events == null) return 0; int at = b.Kind == VortexKind.HorizontalTube ? b.Nodes / 2 : b.FloorHeight > 0f ? TipOf(b) : 0;
            return _ctx.Events.Add(new SimEvent { Type = type, Cause = cause, Subject = new EntityRef(EntityKind.Vortex, b.Id), Source = source, CauseId = causeId, Position = new Vec3((float)b.X[at], b.Y[at], (float)b.Z[at]), Value0 = value0, Value1 = value1, Note = note });
        }
        static int TipOf(VortexBody b) { int i = 0; while (i < b.Nodes - 1 && VortexFrame.HeightFraction(i, b.Nodes) * b.TopHeight < b.Bottom) i++; return i; }

        /// <summary>What brought a vortex about: its parent vortex, its storm, or a scenario that asked for it.</summary>
        void Origin(VortexBody b, out EntityRef source, out CauseKind cause, out int causeId)
        {
            VortexBody p = Find(b.ParentId); cause = b.Natural ? CauseKind.None : CauseKind.Schedule; causeId = 0;
            if (p != null) { source = new EntityRef(EntityKind.Vortex, p.Id); causeId = p.ContactEvent != 0 ? p.ContactEvent : p.FormedEvent; return; }
            VortexWatch w = WatchOf(b.CellId); if (w != null) causeId = w.CauseEvent; source = b.CellId != 0 ? new EntityRef(EntityKind.StormCell, b.CellId) : new EntityRef(EntityKind.World, 0);
        }
        /// <summary>For events that a vortex brings about itself.</summary>
        EntityRef ParentRef(VortexBody b) => b.ParentId != 0 ? new EntityRef(EntityKind.Vortex, b.ParentId) : b.CellId != 0 ? new EntityRef(EntityKind.StormCell, b.CellId) : new EntityRef(EntityKind.World, 0);

        void FollowLife(VortexBody b, double time, float dt)
        {
            Name_(b, dt);
            // A vortex enters the log once it is more than a stir of the air. A subvortex does so only when it adds damaging wind of its own.
            float notable = b.Kind == VortexKind.Subvortex ? 14f : b.Kind == VortexKind.HorizontalTube ? 8f : 10f;
            if (b.FormedEvent == 0 && b.Speed > notable && !b.Ended) { Origin(b, out EntityRef source, out CauseKind cause, out int causeId); b.FormedEvent = Raise(SimEventType.VortexFormed, b, (float)b.Kind, b.Speed, source, cause, causeId, FormedNote(b)); }

            if (b.Kind == VortexKind.Tornado || b.Kind == VortexKind.Satellite) { FollowContact(b, dt); FollowGap(b, dt); FollowSurge(b, dt); }

            // its circulation is spent; the body stays until the last dust has settled
            bool spent = b.Kind == VortexKind.Subvortex || b.Kind == VortexKind.HorizontalTube ? b.Finished || (b.Age > 3f && b.Speed < 1.5f && b.Trend <= 0f) : b.Age > 20f && b.Trend <= 0f && b.Speed < 3f && (b.Coupling < 0.6f || b.Feed < 0.12f);
            if (spent && !b.Ended)
            {
                if (b.Down) Lift(b, "surface circulation spun down"); b.Ended = true;
                if (b.FormedEvent != 0) Raise(SimEventType.VortexDissipated, b, (float)b.Kind, b.Path, ParentRef(b), CauseKind.None, b.LiftedEvent != 0 ? b.LiftedEvent : b.FormedEvent, b.Absorbed ? "taken up by a stronger circulation" : b.Kind == VortexKind.HorizontalTube ? "broke up and evaporated" : "spun down");
            }
            if (b.IsColumn && b.Ended && b.Speed < 0.8f && b.Load < 0.015f && Faded(b)) b.Finished = true;
        }
        static bool Faded(VortexBody b) { for (int i = 0; i < b.Nodes; i++) if (b.CondOpacity[i] > 0.01f) return false; return true; }

        static string FormedNote(VortexBody b) => b.Kind switch
        {
            VortexKind.Subvortex => "suction vortex on the core wall", VortexKind.Satellite => "separate circulation beside the main tornado", VortexKind.HorizontalTube => "roll of cloud along sheared outflow",
            VortexKind.ElevatedFunnel => "funnel aloft with no circulation at the ground", VortexKind.Gustnado => "whirl on the outflow edge, not connected to the cloud", _ => "circulation organising near the ground"
        };

        void FollowContact(VortexBody b, float dt)
        {
            if (!b.Down)
            {
                if (b.DamageRadius <= 0f || b.SurfaceSpeed < LiftSpeed || b.Contact < 0.3f || b.Ended) return; b.Down = true; b.LiftTimer = 0f; bool hidden = b.CondOpacity[0] < 0.1f && b.CondOpacity[b.Nodes / 3] < 0.1f;
                b.ContactEvent = Raise(SimEventType.TornadoTouchdown, b, b.SurfaceSpeed, 2f * b.DamageRadius, ParentRef(b), CauseKind.None, b.FormedEvent, hidden ? "damaging wind at the ground before the funnel has come down" : "damaging wind at the ground"); return;
            }
            b.LiftTimer = b.DamageRadius <= 0f || b.SurfaceSpeed < LiftSpeed || b.Contact < 0.25f ? b.LiftTimer + dt : 0f; if (b.LiftTimer > LiftDelay) Lift(b, "damaging wind has left the ground");
        }
        void Lift(VortexBody b, string note)
        {
            if (b.GapOpen) { b.GapOpen = false; b.GapTimer = 0f; Raise(SimEventType.CondensationGapClosed, b, b.SurfaceSpeed, 0f, ParentRef(b), CauseKind.None, b.GapEvent, "the surface circulation ended first"); }
            b.Down = false; b.LiftTimer = 0f; b.LiftedEvent = Raise(SimEventType.TornadoLifted, b, b.Path, b.PeakReached, ParentRef(b), CauseKind.None, b.ContactEvent, note);
        }

        /// <summary>Share of the depth between the ground and the lowered cloud base where nothing has condensed, while the wind at the surface is damaging.</summary>
        static float Unseen(VortexBody b)
        {
            float clear = 0f, all = 0f; for (int i = 0; i < b.Nodes - 1; i++) { float d = VortexFrame.HeightFraction(i + 1, b.Nodes) - VortexFrame.HeightFraction(i, b.Nodes); all += d; clear += d * (1f - MathX.SmoothStep(0.06f, 0.2f, 0.5f * (b.CondOpacity[i] + b.CondOpacity[i + 1]))); } return clear / all;
        }
        void FollowGap(VortexBody b, float dt)
        {
            if (!b.Down) return; float gap = Unseen(b); bool change = b.GapOpen ? gap < 0.05f : gap > 0.15f; b.GapTimer = change ? b.GapTimer + dt : 0f; if (b.GapTimer < GapDelay) return; b.GapTimer = 0f; b.GapOpen = !b.GapOpen;
            if (b.GapOpen) b.GapEvent = Raise(SimEventType.CondensationGapOpened, b, b.SurfaceSpeed, gap, ParentRef(b), CauseKind.None, b.ContactEvent, "damaging wind continues where no cloud shows it");
            else Raise(SimEventType.CondensationGapClosed, b, b.SurfaceSpeed, gap, ParentRef(b), CauseKind.None, b.GapEvent, "the funnel has filled in to the ground");
        }

        /// <summary>Reports a jump in strength of more than 15 m/s within half a minute, at most once a minute and not for the first spin-up.</summary>
        void FollowSurge(VortexBody b, float dt)
        {
            b.SurgeReady = MathF.Max(0f, b.SurgeReady - dt); if ((_ticks + b.Id) % SimConstants.TickRate != 0) return; float then = b.SpeedLog[(b.SpeedLogAt + 1) % VortexBody.SpeedMemory]; b.SpeedLogAt = (b.SpeedLogAt + 1) % VortexBody.SpeedMemory; b.SpeedLog[b.SpeedLogAt] = b.Speed;
            if (then < 25f || b.Speed - then < 15f || b.SurgeReady > 0f || !b.Down) return; b.SurgeReady = 60f; Raise(SimEventType.RapidIntensification, b, b.Speed - then, b.Speed, ParentRef(b), CauseKind.None, b.ContactEvent, "tightening quickly");
        }

        /// <summary>
        /// A name for the present state, read off afterwards. Nothing in the simulation branches on it. Names are held for a few
        /// seconds so that a state on the edge between two does not flicker.
        /// </summary>
        static void Name_(VortexBody b, float dt)
        {
            b.StageFor += dt; VortexStage s; float most = MathF.Max(b.PeakReached, 1f);
            if (b.Ended || (b.Absorbed && b.Speed < 3f)) s = VortexStage.Dissipated;
            else if (b.IsColumn && b.Loose > 0.4f && b.Core < 0.55f * b.MatureCore) s = VortexStage.RopeOut;
            else if (b.PeakReached < 0.3f * b.PeakSpeed && b.Trend >= -0.02f) s = VortexStage.Forming;
            else if (b.Trend > 0.004f * most + 0.04f) s = VortexStage.Intensifying;
            else if ((b.IsColumn && b.Loose > 0.25f && b.Core < 0.9f * b.MatureCore) || (b.Speed < 0.8f * most && b.Trend < -0.004f * most)) s = VortexStage.Shrinking;
            else s = VortexStage.Mature;
            if (s != b.Stage && (b.StageFor > (b.IsColumn ? 5f : 1.5f) || s == VortexStage.Dissipated)) { b.Stage = s; b.StageFor = 0f; }
        }
    }
}
