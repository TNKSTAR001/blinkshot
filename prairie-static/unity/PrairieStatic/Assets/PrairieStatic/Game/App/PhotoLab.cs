using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PrairieStatic.Game.Platform;
using PrairieStatic.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Turns the press of the shutter into a picture. The frame in the viewfinder is drawn once more without the interface into a texture of the same size (the storm's history belongs to that size), a print is
    /// kept for the pages, and a JPEG goes to disk a frame later on another thread. The facts and the score are the simulation's; this only keeps what it looked like.
    /// </summary>
    public sealed class PhotoLab : IPhotoAlbum, IDisposable
    {
        /// <summary>Prints kept in memory, and their width in pixels. Older ones stay on disk.</summary>
        const int MostPrints = 24, PrintWidth = 1024;
        const int JpegQuality = 90;

        sealed class Entry { public int Id; public RenderTexture Print; public string File; public bool Written; }
        readonly IPlatformInfo _info; readonly string _folder; readonly List<Entry> _entries = new List<Entry>(); readonly Queue<int> _wanted = new Queue<int>();
        RenderTexture _negative; Entry _developing; int _wait; string _run = "run";

        /// <summary>folder null keeps nothing on disk.</summary>
        public PhotoLab(IPlatformInfo info, string folder) { _info = info; _folder = folder; }

        /// <summary>Forgets the last chase's pictures and files the next ones under a name of their own.</summary>
        public void Begin(string run) { Clear(); _run = Safe(run); }
        public Texture Picture(int photoId) { Entry e = Find(photoId); return e != null ? e.Print : null; }
        public string FileOf(int photoId) { Entry e = Find(photoId); if (e != null) return e.Written ? e.File : null; string path = PathOf(photoId); return path != null && File.Exists(path) ? path : null; }
        public bool Busy => _wanted.Count > 0 || _developing != null;

        public void Event(in SimEvent e) { if (e.Type == SimEventType.PhotoTaken && e.Subject.Kind == EntityKind.Photo && _wanted.Count < 4) _wanted.Enqueue(e.Subject.Id); }

        /// <summary>End of the frame, when views have placed everything and the camera has not rendered yet. exposing(true/false) frames the extra picture so that the world is not handed over early.</summary>
        public void Frame(GameContext g, Action<bool> exposing)
        {
            if (_developing != null && --_wait <= 0) Develop();
            if (_developing != null || _wanted.Count == 0 || g.Sim == null || g.Camera == null) return; int id = _wanted.Dequeue(); PhotoRecord facts = null; IReadOnlyList<PhotoRecord> all = g.Sim.Photos?.Photos; if (all != null) for (int i = all.Count - 1; i >= 0; i--) if (all[i].Id == id) { facts = all[i]; break; }
            Camera c = g.Camera; int w = Mathf.Max(16, c.pixelWidth), h = Mathf.Max(16, c.pixelHeight); Vector3 position = c.transform.position; Quaternion rotation = c.transform.rotation; float fov = c.fieldOfView; bool clean = g.View.CleanFrame;
            if (_negative == null || _negative.width != w || _negative.height != h) { Free(ref _negative); _negative = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Photo negative" }; }
            // In the viewfinder the view is the picture. When something else is on screen, a remote camera for instance, stand where the picture was taken from.
            if (facts != null && g.View.Active != CameraMode.Viewfinder) { Vector3 at = Conv.V(facts.Camera.Position); Quaternion turn = Conv.Q(facts.Camera.Rotation); if (Quaternion.Angle(turn, rotation) > 2f || (at - position).sqrMagnitude > 1f) c.transform.SetPositionAndRotation(at, turn); c.fieldOfView = facts.Settings.VerticalFovRadians * Mathf.Rad2Deg; }
            exposing(true);
            try { g.View.CleanFrame = true; c.targetTexture = _negative; c.Render(); _developing = new Entry { Id = id, File = PathOf(id) }; _wait = 2; }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException) { Debug.LogWarning("No picture could be made of photo " + id + ": " + e.Message); }
            finally { c.targetTexture = null; c.fieldOfView = fov; c.transform.SetPositionAndRotation(position, rotation); g.View.CleanFrame = clean; exposing(false); }
        }

        void Develop()
        {
            Entry e = _developing; _developing = null; int w = Mathf.Min(PrintWidth, _negative.width), h = Mathf.Max(1, Mathf.RoundToInt(w * (float)_negative.height / _negative.width));
            e.Print = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "Photo " + e.Id }; Graphics.Blit(_negative, e.Print); _entries.Add(e); int prints = 0;
            for (int i = _entries.Count - 1; i >= 0; i--) if (_entries[i].Print != null && ++prints > MostPrints) Free(ref _entries[i].Print);
            if (e.File == null) return; byte[] jpeg = null; try { jpeg = _info.EncodeJpeg(_negative, JpegQuality); } catch (Exception x) { Debug.LogWarning("Photo " + e.Id + " could not be encoded: " + x.Message); } if (jpeg == null) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(e.File)); string part = e.File + ".part"; File.WriteAllBytes(part, jpeg); if (File.Exists(e.File)) File.Delete(e.File); File.Move(part, e.File); e.Written = true; }
                catch (Exception x) { Debug.LogWarning("Photo " + e.Id + " could not be written: " + x.Message); }
            });
        }

        string PathOf(int id) => _folder == null ? null : Path.Combine(_folder, _run, id.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".jpg");
        Entry Find(int id) { for (int i = _entries.Count - 1; i >= 0; i--) if (_entries[i].Id == id) return _entries[i]; return null; }
        static string Safe(string s) { char[] c = (string.IsNullOrEmpty(s) ? "run" : s).ToCharArray(); for (int i = 0; i < c.Length; i++) if (!char.IsLetterOrDigit(c[i]) && c[i] != '-' && c[i] != '_') c[i] = '-'; return new string(c); }
        static void Free(ref RenderTexture t) { if (t == null) return; t.Release(); UnityEngine.Object.Destroy(t); t = null; }
        void Clear() { foreach (Entry e in _entries) Free(ref e.Print); _entries.Clear(); _wanted.Clear(); _developing = null; }
        public void Dispose() { Clear(); Free(ref _negative); }
    }
}
