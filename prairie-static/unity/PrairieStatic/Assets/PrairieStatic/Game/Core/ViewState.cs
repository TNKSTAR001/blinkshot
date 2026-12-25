using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    public enum CameraMode : byte { Cockpit, Hood, Chase, FirstPerson, ThirdPerson, Viewfinder, ProbeFeed, TowerFeed, Orbit, Review }

    /// <summary>What the player is looking at and through. The interface sets the requests; the camera director fills in the results.</summary>
    public sealed class ViewState
    {
        /// <summary>Wanted view. ProbeFeed and TowerFeed use FeedId. The director may refuse (no signal, door shut) and says why in Refusal.</summary>
        public CameraMode Requested = CameraMode.Cockpit; public int FeedId = -1;
        public CameraMode Active = CameraMode.Cockpit; public string Refusal;
        /// <summary>Where the player's head is turned: compass yaw and pitch (up positive), radians. Kept by the camera director from Controls.TakeLook and sent with every PlayerCommand.</summary>
        public float Yaw, Pitch;
        /// <summary>Set by an automated run to hold the camera at a fixed pose; the director obeys it before anything else.</summary>
        public bool Override; public Vector3 OverridePosition; public Quaternion OverrideRotation = Quaternion.identity; public float OverrideFovDeg = 50f;
        /// <summary>Camera actually used this frame.</summary>
        public Vector3 Position; public Quaternion Rotation = Quaternion.identity; public float VerticalFovDeg = 60f;
        /// <summary>True while the ears are inside a cab, and how open it is (doors, windows, broken glass), 0..1.</summary>
        public bool InsideVehicle; public float CabOpenness;
        /// <summary>0..1 how sheltered the listener is by a building.</summary>
        public float Shelter;
        /// <summary>Handheld camera controls, shown in the viewfinder and copied into the photo command.</summary>
        public PhotoSettings Photo = PhotoSettings.Default;
        /// <summary>The interface is covering most of the screen: the world may drop to a cheaper frame.</summary>
        public bool WorldObscured;
        /// <summary>Set by the interface while a page, sheet or list has the gamepad: the application then sends nothing from the pad or keyboard to the player's hands.</summary>
        public bool InterfaceHasPad;
        /// <summary>Hides every overlay for clean pictures.</summary>
        public bool CleanFrame;
    }

    public struct ActionRequest { public PlayerAction Action; public int Arg; public SpotterReport Report; public PhotoSettings Photo; public float PhotoAspect; }

    /// <summary>
    /// What the player's hands are doing, whatever the device. Touch controls and pads write it each frame; the session turns it into one
    /// PlayerCommand per tick, so replays and the scripted driver use the same path.
    /// </summary>
    public sealed class ControlState
    {
        /// <summary>-1..1, right positive; pedals 0..1.</summary>
        public float Steer, Throttle, Brake, Handbrake;
        /// <summary>Strafe and forward, -1..1, in the view frame.</summary>
        public Vector2 Move;
        public bool Sprint, Crouch, Brace, Horn;

        // Switches stay where they are put.
        public bool Ignition = true, Headlights = true, HighBeams, Defrost, LightBar;
        public WiperMode Wipers; public TurnSignal Signal; public DriveMode Drive; public GearRequest Gear = GearRequest.Automatic;

        Vector2 _look;
        /// <summary>Radians since the camera last took them: x yaw right, y pitch up.</summary>
        public void AddLook(Vector2 radians) => _look += radians;
        public Vector2 TakeLook() { Vector2 l = _look; _look = Vector2.zero; return l; }

        readonly Queue<ActionRequest> _actions = new Queue<ActionRequest>(8);
        /// <summary>One-shot actions, delivered one per tick in order. Presses beyond a small backlog are dropped rather than replayed late.</summary>
        public void Do(PlayerAction action, int arg = 0) => Do(new ActionRequest { Action = action, Arg = arg });
        public void Do(in ActionRequest request) { if (_actions.Count < 6) _actions.Enqueue(request); }
        public bool TryTakeAction(out ActionRequest request) { if (_actions.Count == 0) { request = default; return false; } request = _actions.Dequeue(); return true; }

        /// <summary>Lets go of everything held. Called when the app loses focus, a page opens, or the player changes from wheel to feet.</summary>
        public void Release() { Steer = Throttle = Brake = Handbrake = 0f; Move = _look = Vector2.zero; Sprint = Crouch = Brace = Horn = false; }
    }
}
