using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// One building of the district as it stands now. Reads the state of its components, keeps the state texture up to date and decides which layers are drawn. Everything
    /// shown follows from the saved state; events only make a change visible a little sooner.
    /// </summary>
    public sealed class BuildingInstance
    {
        public readonly StructureInstance S; public readonly BuildingMeshes M; public readonly BuildingState State; public readonly Transform Root;
        /// <summary>Metres from the camera to the nearest part of the building that is still somewhere.</summary>
        public float Distance = 1e6f; public bool Near, RoomsShown; public int Moving => _moving.Count;
        public bool Shows(Layer l) { MeshRenderer r = _render[(int)l]; return r != null && r.enabled && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly; }

        readonly MeshRenderer[] _render = new MeshRenderer[(int)Layer.Count]; readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>(StringComparer.Ordinal); readonly GameContext _g; readonly StructuresMaterials _kit;
        readonly ComponentStatus[] _status; readonly Vector3[] _shift, _before, _now; readonly Quaternion[] _turn, _beforeTurn, _nowTurn; readonly float[] _changed; readonly bool[] _active; readonly List<int> _moving = new List<int>(); readonly int[][] _covers; readonly int[] _behind; readonly float[] _roomLight; readonly float[] _roomArea;
        int _version = -1, _tick = -1, _wetAt; bool _fresh = true, _missing; Bounds _home, _bounds; float _clock;

        public BuildingInstance(GameContext g, StructureInstance s, BuildingMeshes m, StructuresMaterials kit, Transform parent)
        {
            _g = g; S = s; M = m; _kit = kit; int n = s.Components.Length, pieces = m.Pieces; State = new BuildingState(pieces, "state of " + s.Placement.Name); _status = new ComponentStatus[n]; _shift = new Vector3[n]; _before = new Vector3[n]; _now = new Vector3[n]; _turn = new Quaternion[n]; _beforeTurn = new Quaternion[n]; _nowTurn = new Quaternion[n]; _changed = new float[n]; _active = new bool[n];
            for (int i = 0; i < n; i++) { _turn[i] = _beforeTurn[i] = _nowTurn[i] = Quaternion.identity; _changed[i] = -10f; } Root = new GameObject(s.Placement.Name ?? s.Archetype.Id).transform; Root.SetParent(parent, false); Conv.Place(Root, s.Pose);
            Color[] paints = StructuresPaint.For(s); for (int i = 0; i < paints.Length; i++) State.Paint(i, paints[i]); for (int i = 0; i < m.FarLooks.Length; i++) State.Paint(BuildingState.FarPaints + i, kit.FarColor(m.FarLooks[i], paints));
            for (int l = 0; l < m.Layers.Length; l++)
            {
                MeshLayer layer = m.Layers[l]; if (layer.Mesh == null) continue; var o = new GameObject(((Layer)l).ToString()); o.transform.SetParent(Root, false); o.AddComponent<MeshFilter>().sharedMesh = layer.Mesh; MeshRenderer r = o.AddComponent<MeshRenderer>(); _render[l] = r;
                var set = new Material[layer.Finishes.Count]; for (int k = 0; k < set.Length; k++) set[k] = Own(layer.Finishes[k]); r.sharedMaterials = set; r.shadowCastingMode = l == (int)Layer.Far || l == (int)Layer.FarCore ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true; r.enabled = false;
            }
            // what lies in front of a piece of the frame: when that goes, daylight falls on it
            var covers = new List<int>[n]; foreach (ComponentDef c in s.Archetype.Components) if (ComponentMesher.IsCover(c.Kind)) foreach (int below in c.SupportedBy) if (below >= 0 && below < n) (covers[below] ??= new List<int>()).Add(c.Id); _covers = new int[n][]; for (int i = 0; i < n; i++) _covers[i] = covers[i]?.ToArray();
            _behind = m.RoomOf; _roomLight = new float[s.Archetype.Rooms.Length]; _roomArea = new float[_roomLight.Length]; foreach (ComponentDef c in s.Archetype.Components) if (c.Room >= 0 && c.Room < _roomArea.Length) _roomArea[c.Room] += c.OpeningArea;
            _home = _bounds = m.Bounds;
        }
        Material Own(string finish) { if (_materials.TryGetValue(finish, out Material m)) return m; m = _kit.Create(finish, State.Texture, S.Archetype); _materials[finish] = m; return m; }

        // ------------------------------------------------------------ every frame

        public void Frame(in FrameInfo f, Vector3 camera, float detail, bool inside)
        {
            _clock += f.SimDt; if (S.Version != _version) { Scan(); _version = S.Version; } bool tick = f.Tick != _tick; _tick = f.Tick; if (_moving.Count > 0) { Move(f, tick); Followers(); } if (_fresh || (f.FrameIndex + S.Id * 7) % 40 == 0) Weather();
            Measure(camera); float reach = detail * (Near ? 1.08f : 1f); Near = Distance < reach; RoomsShown = !M.Open && Near && (inside || Distance < (RoomsShown ? 26f : 22f) || _missing && Distance < detail * 0.7f);
            Show(Layer.Shell, Near); Show(Layer.Glass, Near); Show(Layer.Core, Near && (M.Open || _missing || RoomsShown)); Show(Layer.Rooms, RoomsShown); bool shade = Distance < _g.Quality.ShadowDistance + 30f; Far(Layer.Far, !Near, shade); Far(Layer.FarCore, !Near && (M.Open || _missing), shade && (M.Open || _missing)); State.Upload(); _fresh = false;
        }
        void Show(Layer l, bool on) { MeshRenderer r = _render[(int)l]; if (r != null && r.enabled != on) r.enabled = on; }
        /// <summary>The coarse version is drawn from afar and throws the shadow at every distance.</summary>
        void Far(Layer l, bool seen, bool shade) { MeshRenderer r = _render[(int)l]; if (r == null) return; if (r.enabled != (seen || shade)) r.enabled = seen || shade; ShadowCastingMode m = seen ? shade ? ShadowCastingMode.On : ShadowCastingMode.Off : ShadowCastingMode.ShadowsOnly; if (r.shadowCastingMode != m) r.shadowCastingMode = m; }

        void Measure(Vector3 camera)
        {
            Vector3 c = Root.InverseTransformPoint(camera); Distance = Mathf.Sqrt(_home.SqrDistance(c)); if (!_missing) return; Bounds b = _home;
            for (int i = 0; i < _status.Length; i++) { if (_status[i] != ComponentStatus.Detached || !State.Shown(i)) continue; Vector3 p = State.Position(i); float r = BuildingMeshes.Reach(S.Archetype.Components[i]); Distance = Mathf.Min(Distance, Vector3.Distance(p, c) - r); b.Encapsulate(new Bounds(p, Vector3.one * (r * 2f))); }
            if (b.min != _bounds.min || b.max != _bounds.max) { _bounds = b; foreach (MeshRenderer r in _render) if (r != null) r.localBounds = b; }
        }

        /// <summary>Compares every component with what was last drawn. A few hundred comparisons, only when the simulation says that something changed.</summary>
        void Scan()
        {
            int n = _status.Length; _missing = false; for (int i = 0; i < n; i++)
            {
                ref ComponentState c = ref S.Components[i]; if (c.Status != _status[i] || _fresh) { bool was = _fresh; _status[i] = c.Status; _changed[i] = was ? -10f : _clock; _now[i] = _before[i] = Conv.V(c.Offset.Position); _nowTurn[i] = _beforeTurn[i] = Conv.Q(c.Offset.Rotation); if (was) { _shift[i] = _now[i]; _turn[i] = _nowTurn[i]; } Pose(i, 1f); Activate(i); }
                else if (!_active[i] && c.Status != ComponentStatus.Destroyed && c.Status != ComponentStatus.Burned && c.Status != ComponentStatus.Detached && (Conv.V(c.Offset.Position) - _shift[i]).sqrMagnitude > 1e-8f) Activate(i); if (c.Status > ComponentStatus.Loosened) _missing = true;
            }
            Light();
        }
        void Activate(int i) { if (_active[i] || _status[i] == ComponentStatus.Destroyed || _status[i] == ComponentStatus.Burned) return; _active[i] = true; _moving.Add(i); }

        void Move(in FrameInfo f, bool tick)
        {
            float follow = Conv.Follow(f.SimDt, 0.05f);
            for (int k = _moving.Count - 1; k >= 0; k--)
            {
                int i = _moving[k]; ref ComponentState c = ref S.Components[i]; bool still = false;
                switch (_status[i])
                {
                    case ComponentStatus.Attached: case ComponentStatus.Loosened:
                        Vector3 to = Conv.V(c.Offset.Position); Quaternion q = Conv.Q(c.Offset.Rotation); _shift[i] = Vector3.Lerp(_shift[i], to, follow); _turn[i] = Quaternion.Slerp(_turn[i], q, follow); still = _status[i] == ComponentStatus.Attached && (_shift[i] - to).sqrMagnitude < 1e-8f && Quaternion.Dot(_turn[i], q) > 0.9999999f; if (still) { _shift[i] = to; _turn[i] = q; } break;
                    case ComponentStatus.Collapsed: if (tick) { _before[i] = _now[i]; _beforeTurn[i] = _nowTurn[i]; _now[i] = Conv.V(c.Offset.Position); _nowTurn[i] = Conv.Q(c.Offset.Rotation); still = _clock - _changed[i] > 0.5f && (_before[i] - _now[i]).sqrMagnitude < 1e-10f; } break;
                    case ComponentStatus.Detached: still = _clock - _changed[i] > 1f && (!_g.Sim.Debris.TryGet(c.DebrisId, out DebrisBody body) || body.Resting && (Conv.V(body.Body.Position) - Conv.V(body.PreviousBody.Position)).sqrMagnitude < 1e-8f); break;
                }
                Pose(i, f.Alpha); if (still) { _active[i] = false; _moving[k] = _moving[_moving.Count - 1]; _moving.RemoveAt(_moving.Count - 1); }
            }
        }

        /// <summary>Works out where a piece is now and writes it down. Uses the state only, so a loaded game looks as it was left.</summary>
        void Pose(int i, float alpha)
        {
            ref ComponentState c = ref S.Components[i]; ComponentDef d = S.Archetype.Components[i]; Vector3 p; Quaternion q; float bent = 0f;
            switch (_status[i])
            {
                case ComponentStatus.Destroyed: case ComponentStatus.Burned: State.Hide(i); return;
                case ComponentStatus.Detached:
                    if (!_g.Sim.Debris.TryGet(c.DebrisId, out DebrisBody body)) { State.Hide(i); return; }
                    Pose3 w = Conv.Between(body.PreviousBody, body.Body, alpha); Quaternion home = Quaternion.Inverse(Root.rotation), wq = Conv.Q(w.Rotation); p = home * (Conv.V(w.Position) + wq * Conv.V(c.Offset.Position) - Root.position); q = home * (wq * Conv.Q(c.Offset.Rotation)); bent = Mathf.Clamp01((_clock - _changed[i]) * 2.5f); break;
                case ComponentStatus.Collapsed: { Vector3 o = Vector3.Lerp(_before[i], _now[i], alpha); Quaternion t = Quaternion.Slerp(_beforeTurn[i], _nowTurn[i], alpha); p = Conv.V(d.Local.Position) + o; q = t * Conv.Q(d.Local.Rotation); bent = 0.4f; break; }
                default:
                {
                    Vector3 o = _shift[i]; Quaternion t = _turn[i]; q = t * Conv.Q(d.Local.Rotation); p = Conv.V(d.Local.Position) + o;
                    if (_status[i] == ComponentStatus.Loosened)
                    {
                        // it rattles against what still holds it, faster and harder the more wind there is
                        float push = Mathf.Min(1f, c.LocalWind * c.LocalWind / 3600f) * (0.3f + 0.7f * c.Damage), a = _clock * (31f + (i % 7) * 3.1f) + i * 1.7f; float shake = push * (0.6f * Mathf.Sin(a) + 0.4f * Mathf.Sin(a * 1.71f + 1.3f)); p += q * new Vector3(0f, 0f, 0.012f * (1f + shake)) * push; q = q * Quaternion.Euler(shake * 1.1f, shake * 0.5f * Mathf.Sin(i), 0f); bent = 0.25f * push;
                    }
                    break;
                }
            }
            State.Place(i, p, q); Bend(i, d, bent);
        }
        /// <summary>Thin sheets do not stay flat. How they bend is a property of the piece, so it is the same every time.</summary>
        void Bend(int i, ComponentDef d, float amount)
        {
            float curl = 0f, fold = 0f, flutter = 0f; uint h = ComponentMesher.Hash((uint)i * 977u + 13u); float r = (h & 1023) / 511.5f - 1f, s = (h >> 10 & 1023) / 511.5f - 1f, y = Mathf.Max(0.3f, d.HalfExtents.Y);
            switch (d.Material)
            {
                case MaterialKind.CorrugatedSteel: case MaterialKind.Tin: case MaterialKind.Aluminium: case MaterialKind.StandingSeam: if (d.Kind == ComponentKind.MetalRoofPanel || d.Kind == ComponentKind.MetalWallPanel || d.Kind == ComponentKind.RoofCover) { curl = r * 0.16f / y; fold = s * 0.55f; } break;
                case MaterialKind.AsphaltShingle: curl = r * 0.07f / y; fold = s * 0.12f; break; case MaterialKind.VinylSiding: curl = r * 0.10f / y; fold = s * 0.2f; break;
            }
            if (_status[i] >= ComponentStatus.Loosened) flutter = Mathf.Min(1f, S.Components[i].LocalWind / 30f) * 0.03f; Vector4 was = State.ShapeOf(i); State.Shape(i, was.x, curl * amount, fold * amount, flutter);
        }

        // ------------------------------------------------------------ daylight, rain, soot

        /// <summary>Daylight in rooms and on the frame, from what is missing around them.</summary>
        void Light()
        {
            int n = _status.Length; for (int r = 0; r < _roomLight.Length; r++) _roomLight[r] = 0f; for (int i = 0; i < n; i++) { ComponentDef c = S.Archetype.Components[i]; if (c.Room >= 0 && c.Room < _roomLight.Length && Gone(i)) _roomLight[c.Room] += c.OpeningArea; }
            for (int r = 0; r < _roomLight.Length; r++) _roomLight[r] = Mathf.Clamp01((S.Archetype.Rooms[r].Attic ? 0.03f : 0.16f) + 2.2f * _roomLight[r] / Mathf.Max(1f, _roomArea[r]));
            for (int i = 0; i < n; i++)
            {
                float day = 1f; if (!M.Open && M.LayerOf[i] != Layer.Shell && _status[i] < ComponentStatus.Detached) { int r = _behind[i]; day = r >= 0 && r < _roomLight.Length ? _roomLight[r] : 0.12f; int[] over = _covers[i]; if (over != null) { int gone = 0; foreach (int c in over) if (Gone(c)) gone++; if (gone > 0) day = Mathf.Max(day, 0.55f + 0.45f * gone / over.Length); } }
                Vector4 s = State.ShapeOf(i); State.Shape(i, day, s.y, s.z, s.w);
            }
            Followers();
        }
        bool Gone(int i) => _status[i] >= ComponentStatus.Detached;

        /// <summary>Casings and frames whose window or door has gone stay on the wall; until then they move with it.</summary>
        void Followers()
        {
            int n = _status.Length; for (int k = 0; k < M.Remainders.Length; k++)
            {
                Remainder r = M.Remainders[k]; ComponentDef own = S.Archetype.Components[r.Component]; int piece = n + k, at = r.Holder; bool glass = own.Kind == ComponentKind.Window; if (_status[r.Component] == ComponentStatus.Burned || at < 0 || !State.Shown(at)) { State.Hide(piece); continue; }
                ComponentDef h = S.Archetype.Components[at]; Quaternion back = Quaternion.Inverse(Conv.Q(h.Local.Rotation)); Vector3 arm = back * (Conv.V(own.Local.Position) - Conv.V(h.Local.Position)); Quaternion hq = State.Rotation(at); State.Place(piece, State.Position(at) + hq * arm, hq * (back * Conv.Q(own.Local.Rotation))); Vector4 light = State.ShapeOf(at); State.Shape(piece, 1f, 0f, 0f, glass && Gone(r.Component) ? 0.05f : 0f);
            }
        }

        void Weather()
        {
            int n = _status.Length; for (int i = 0; i < n; i++) { ref ComponentState c = ref S.Components[i]; State.Weather(i, c.Wetness, Mathf.Max(c.Char, c.Heat * 0.3f), _status[i] == ComponentStatus.Collapsed ? 0.25f : 0f, _status[i] == ComponentStatus.Detached ? 0.2f : 0f); }
            for (int k = 0; k < M.Remainders.Length; k++) { Vector4 w = State.WeatherOf(M.Remainders[k].Component); State.Weather(n + k, w.x, w.y, 0f, 0f); }
        }

        public void Destroy() { foreach (Material m in _materials.Values) UnityEngine.Object.Destroy(m); State.Destroy(); if (Root != null) UnityEngine.Object.Destroy(Root.gameObject); }
    }
}
