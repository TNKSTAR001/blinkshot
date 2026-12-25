using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Stands in for the camera director in builds without one, so that the game can be steered and photographed. Rigid cameras at the right places: no weight, no shake, no collision.
    /// </summary>
    public sealed class PlainDirector : IGameView
    {
        GameContext _g; float _orbit;
        public string Name => "Plain camera"; public int Order => 0;
        public IEnumerator<float> Build(GameContext g) { _g = g; _orbit = 0f; yield break; }
        public void OnEvent(in SimEvent e) { }
        public void Teardown() { _g = null; }

        public void Frame(in FrameInfo f)
        {
            ViewState v = _g.View; Vector2 look = _g.Controls.TakeLook(); v.Yaw = Mathf.Repeat(v.Yaw + look.x, 2f * Mathf.PI); v.Pitch = Mathf.Clamp(v.Pitch + look.y, -1.4f, 1.4f);
            if (v.Override) { Put(v.OverridePosition, v.OverrideRotation, v.OverrideFovDeg, v.Requested); return; }
            SimContext s = _g.Sim; PlayerState p = s.Player.State; Quaternion turn = Quaternion.Euler(-v.Pitch * Mathf.Rad2Deg, v.Yaw * Mathf.Rad2Deg, 0f); VehicleState t = ShotCamera.Truck(s); bool riding = t != null && (p.Mode == PlayerMode.Driving || p.Mode == PlayerMode.Passenger);
            Vector3 feet = Vector3.Lerp(Conv.V(p.PreviousPosition), Conv.V(p.Position), (p.Position - p.PreviousPosition).SqrLength > 100f ? 1f : f.Alpha), eye = feet + Conv.V(s.Player.EyePosition - p.Position); Pose3 body = t != null ? Conv.Between(t.PreviousBody, t.Body, f.Alpha) : new Pose3(p.Position, Quat.Identity);
            CameraMode mode = v.Requested; if (!riding && (mode == CameraMode.Cockpit || mode == CameraMode.Hood)) mode = CameraMode.FirstPerson; if (riding && (mode == CameraMode.FirstPerson || mode == CameraMode.ThirdPerson)) mode = CameraMode.Cockpit; v.InsideVehicle = false; v.CabOpenness = 0f;
            switch (mode)
            {
                case CameraMode.Orbit: case CameraMode.Review: { _orbit += f.RealDt * 0.02f; Vector3 at = riding || t != null ? Conv.V(body.Position) : feet, from = at + Conv.Heading(_orbit + 0.6f) * 16f; from.y = Mathf.Max(from.y, Ground(from)) + 3.2f; Put(from, Quaternion.LookRotation(at + Vector3.up * 1.5f - from, Vector3.up), 45f, mode); return; }
                case CameraMode.Chase: { Vector3 at = Conv.V(body.Position), back = Conv.Q(body.Rotation) * Vector3.forward; back.y = 0f; Vector3 from = at - back.normalized * 8.5f + Vector3.up * 3f; from.y = Mathf.Max(from.y, Ground(from) + 0.6f); Put(from, Quaternion.LookRotation(at + Vector3.up * 1.6f - from, Vector3.up), 55f, mode); return; }
                case CameraMode.Hood: { Quaternion q = Conv.Q(body.Rotation); Put(Conv.V(body.Position) + q * new Vector3(0f, 1.45f, 1.1f), q, 60f, mode); return; }
                case CameraMode.ThirdPerson: { Vector3 from = eye - turn * Vector3.forward * 3.4f + Vector3.up * 0.3f; from.y = Mathf.Max(from.y, Ground(from) + 0.3f); Put(from, turn, 55f, mode); return; }
                case CameraMode.Viewfinder: Put(eye, turn, v.Photo.VerticalFovRadians * Mathf.Rad2Deg, mode); return;
                case CameraMode.ProbeFeed:
                {
                    IReadOnlyList<ProbeState> all = s.Instruments?.Probes; if (all == null || v.FeedId < 0 || v.FeedId >= all.Count) { v.Refusal = "No such probe."; break; } Pose3 at = all[v.FeedId].Pose; Put(Conv.V(at.Position) + Vector3.up * 0.4f, Conv.Q(at.Rotation), 70f, mode); return;
                }
                case CameraMode.TowerFeed:
                {
                    if (v.FeedId < 0 || v.FeedId >= s.District.Cameras.Length) { v.Refusal = "No such camera."; break; } TowerCameraDef c = s.District.Cameras[v.FeedId]; Put(Conv.V(c.Position), Quaternion.Euler(-c.Pitch * Mathf.Rad2Deg, c.Heading * Mathf.Rad2Deg, 0f), 60f, mode); return;
                }
            }
            v.InsideVehicle = riding; Put(eye, turn, 60f, riding ? CameraMode.Cockpit : CameraMode.FirstPerson);
        }

        float Ground(Vector3 p) => _g.Sim.Terrain != null ? _g.Sim.Terrain.Height(p.x, p.z) : 0f;
        void Put(Vector3 position, Quaternion rotation, float fov, CameraMode mode)
        {
            ViewState v = _g.View; v.Position = position; v.Rotation = rotation; v.VerticalFovDeg = fov; v.Active = mode; _g.Camera.transform.SetPositionAndRotation(position, rotation); _g.Camera.fieldOfView = fov;
        }
    }
}
