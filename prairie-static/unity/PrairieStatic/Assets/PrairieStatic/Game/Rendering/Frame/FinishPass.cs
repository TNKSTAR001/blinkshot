using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// From scene light to the finished picture: a small pyramid measures the frame and collects the glow, the exposure moves (or jumps after a cut), then lens water, exposure, glow and tone curve at
    /// render resolution, stair-steps smoothed, and a sharp enlargement with dither. One instance is shared by everybody who needs a finished picture: Use, later Release.
    /// </summary>
    public sealed class FinishPass : IFramePass
    {
        const int Levels = 5;   // 1/4, 1/8, 1/16, 1/32, 1/64
        static readonly int Source = Id("_PostSource"), Texel = Id("_PostTexel"), BloomTex = Id("_PostBloomTex"), History = Id("_PostHistory"), LensTex = Id("_PsLensTex"), Graded = Id("_PsGraded"), Smoothed = Id("_PsSmoothed"),
            BloomParams = Id("_BloomParams"), MeterA = Id("_MeterA"), MeterB = Id("_MeterB"), MeterC = Id("_MeterC"), MeterD = Id("_MeterD"), Curve = Id("_ToneCurve"), Tint = Id("_ToneColor"), FinishParams = Id("_FinishParams"), PresentParams = Id("_PresentParams");
        static readonly int[] Level = { Id("_PsBloom0"), Id("_PsBloom1"), Id("_PsBloom2"), Id("_PsBloom3"), Id("_PsBloom4") };
        static readonly float[] Climb = { 0f, 1f, 0.9f, 0.75f, 0.6f };
        static int Id(string n) => Shader.PropertyToID(n);

        /// <summary>The player's camera. Other cameras keep an exposure of their own and never touch the shared one.</summary>
        public Camera Main; public PictureLook Look = new PictureLook();
        /// <summary>Seconds since the previous frame, and a number that changes with every frame.</summary>
        public float RealDt = 1f / 60f; public int FrameIndex;
        /// <summary>Exposure history of the player's camera as a 1 x 1 texture: r in use, g without the flash limiter, b slow mean brightness.</summary>
        public Texture Exposure => _main?.Now;

        sealed class Eye { public RenderTexture A, B; public bool Fresh = true; public RenderTexture Now => A; public void Swap() { RenderTexture t = A; A = B; B = t; } }
        Eye _main; readonly Dictionary<Camera, Eye> _others = new Dictionary<Camera, Eye>(); Material _bloom, _meter, _finish; Texture2D _still, _black; RenderTextureFormat _wide, _narrow; bool _ready;
        readonly int[] _w = new int[Levels], _h = new int[Levels];

        public string Name => "Finish"; public FramePassEvent Event => FramePassEvent.Finish; public int Order => 0;

        // ------------------------------------------------------------ shared instance

        static FinishPass _shared; static int _users;
        public static FinishPass Use()
        {
            if (_users++ == 0) { _shared = new FinishPass(); _shared.Open(); FramePasses.Register(_shared); }
            return _shared;
        }
        public static void Release()
        {
            if (_users == 0 || --_users > 0) return; FramePasses.Unregister(_shared); _shared.Close(); _shared = null;
        }

        void Open()
        {
            _bloom = Load("PostBloom"); _meter = Load("PostExposure"); _finish = Load("PostFinish"); _ready = _bloom != null && _meter != null && _finish != null;
            _wide = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat;
            _narrow = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB2101010) ? RenderTextureFormat.ARGB2101010 : RenderTextureFormat.ARGB32;
            _still = Solid("clear lens", new Color32(128, 128, 0, 0)); _black = Solid("no glow", new Color32(0, 0, 0, 0)); _main = NewEye("Exposure");
        }
        static Material Load(string name)
        {
            Shader s = Shader.Find("Hidden/PrairieStatic/" + name); if (s != null) return new Material(s) { name = name, hideFlags = HideFlags.DontSave };
            Debug.LogError("Shader Hidden/PrairieStatic/" + name + " is missing; the picture cannot be finished."); return null;
        }
        static Texture2D Solid(string name, Color32 c)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; var p = new Color32[16]; for (int i = 0; i < 16; i++) p[i] = c; t.SetPixels32(p); t.Apply(false, true); return t;
        }
        Eye NewEye(string name) => new Eye { A = Pixel(name + " a"), B = Pixel(name + " b") };
        RenderTexture Pixel(string name) { var t = new RenderTexture(1, 1, 0, _wide, RenderTextureReadWrite.Linear) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; t.Create(); return t; }
        void Close()
        {
            _ready = false; Free(_main); _main = null; foreach (Eye e in _others.Values) Free(e); _others.Clear(); Drop(_bloom); Drop(_meter); Drop(_finish); Drop(_still); Drop(_black); _bloom = _meter = _finish = null; Main = null; LensLayer.Clear();
        }
        static void Free(Eye e) { if (e == null) return; e.A.Release(); e.B.Release(); Drop(e.A); Drop(e.B); }
        static void Drop(Object o) { if (o != null) Object.Destroy(o); }

        // ------------------------------------------------------------ frame

        public bool Prepare(Camera camera, int width, int height) => _ready && width > 0 && height > 0;

        public void Render(CommandBuffer cmd, Camera camera, in FrameTargets t)
        {
            bool own = Main == null || camera == Main; PictureLook look = PictureLooks.Get(camera) ?? Look; Eye eye = _main;
            if (!own) { if (!_others.TryGetValue(camera, out eye)) { if (_others.Count > 6) Forget(); eye = NewEye("Exposure of " + camera.name); _others.Add(camera, eye); } }
            ExposurePlan plan = look.Exposure; bool cut = plan.Cut || eye.Fresh; eye.Fresh = false;
            cmd.SetGlobalVector(MeterA, new Vector4(plan.Base, plan.Reference, plan.Follow, plan.Highlight)); cmd.SetGlobalVector(MeterB, new Vector4(plan.Min, plan.Max, plan.Outward, plan.Gain));
            cmd.SetGlobalVector(MeterD, new Vector4(plan.Fixed, plan.Fixed > 0f ? 1f : 0f, cut ? 1f : 0f, 0f)); cmd.SetGlobalVector(MeterC, new Vector4(RealDt, plan.Close, plan.Open, plan.FlashLimit)); cmd.SetGlobalVector(Curve, FitCurve(look.Contrast));
            cmd.SetGlobalVector(Tint, new Vector4(look.HighlightColor, look.Color, 0.012f, look.KeepAlpha ? 1f : 0f));

            int w = t.Width, h = t.Height; for (int i = 0; i < Levels; i++) { w = Mathf.Max(1, i == 0 ? (w + 3) / 4 : (w + 1) / 2); h = Mathf.Max(1, i == 0 ? (h + 3) / 4 : (h + 1) / 2); _w[i] = w; _h[i] = h; cmd.GetTemporaryRT(Level[i], Target(w, h, _wide), FilterMode.Bilinear); }
            cmd.SetGlobalTexture(PsGlobals.ExposureTex, eye.Now);
            if (cut) { Shrink(cmd, t, look, false); Meter(cmd, eye); }   // after a cut the glow must already know the new exposure
            Shrink(cmd, t, look, true); if (cut) cmd.SetGlobalVector(MeterD, new Vector4(plan.Fixed, plan.Fixed > 0f ? 1f : 0f, 0f, 0f)); Meter(cmd, eye);

            bool glow = look.Bloom > 0f && !look.Plain;
            for (int i = Levels - 1; glow && i > 1; i--) { cmd.SetGlobalVector(BloomParams, new Vector4(Climb[i], 0f, 0f, 1f)); Draw(cmd, _bloom, 2, Level[i], _w[i], _h[i], Level[i - 1], true); }
            if (glow) cmd.SetGlobalTexture(BloomTex, Level[1]); else cmd.SetGlobalTexture(BloomTex, _black);

            Texture lens = own && look.Lens > 0f ? LensLayer.Texture : null; cmd.SetGlobalTexture(LensTex, lens != null ? lens : _still);
            cmd.SetGlobalVector(FinishParams, new Vector4(glow ? look.Bloom : 0f, lens != null ? look.Lens * LensLayer.Strength : 0f, Mathf.Clamp(look.Corners, 0f, 0.05f), t.Width / (float)Mathf.Max(1, t.Height)));
            RenderTextureDescriptor shape = Target(t.Width, t.Height, look.KeepAlpha ? RenderTextureFormat.ARGB32 : _narrow); cmd.GetTemporaryRT(Graded, shape, FilterMode.Bilinear); Draw(cmd, _finish, 0, t.Color, t.Width, t.Height, Graded, false);
            int last = Graded; if (!look.Plain) { cmd.GetTemporaryRT(Smoothed, shape, FilterMode.Bilinear); Draw(cmd, _finish, 1, Graded, t.Width, t.Height, Smoothed, false); last = Smoothed; }
            // The output is an sRGB target in both hosts: it encodes by itself, so the shader hands over linear values.
            cmd.SetGlobalVector(PresentParams, new Vector4(look.Plain ? 0f : look.Sharpen, 1f, FrameIndex & 63, 0f)); Draw(cmd, _finish, 2, last, t.Width, t.Height, t.Output, false);

            cmd.ReleaseTemporaryRT(Graded); if (!look.Plain) cmd.ReleaseTemporaryRT(Smoothed); for (int i = 0; i < Levels; i++) cmd.ReleaseTemporaryRT(Level[i]);
            if (!own && _main != null) cmd.SetGlobalTexture(PsGlobals.ExposureTex, _main.Now);
        }

        /// <summary>The frame in ever smaller copies. cutting keeps only what earns a glow; the plain brightness travels in alpha either way.</summary>
        void Shrink(CommandBuffer cmd, in FrameTargets t, PictureLook look, bool cutting)
        {
            Draw(cmd, _bloom, 0, t.Color, t.Width, t.Height, Level[0], false);
            for (int i = 1; i < Levels; i++) { cmd.SetGlobalVector(BloomParams, new Vector4(look.BloomFrom, look.BloomFrom * 0.5f, i == 1 && cutting ? 1f : 0f, 0f)); Draw(cmd, _bloom, 1, Level[i - 1], _w[i - 1], _h[i - 1], Level[i], false); }
        }
        void Meter(CommandBuffer cmd, Eye eye)
        {
            cmd.SetGlobalTexture(History, eye.A); eye.Swap(); Draw(cmd, _meter, 0, Level[Levels - 1], _w[Levels - 1], _h[Levels - 1], eye.A, false); cmd.SetGlobalTexture(PsGlobals.ExposureTex, eye.A);
        }
        static void Draw(CommandBuffer cmd, Material material, int pass, RenderTargetIdentifier source, int w, int h, RenderTargetIdentifier target, bool keep)
        {
            cmd.SetGlobalTexture(Source, source); cmd.SetGlobalVector(Texel, new Vector4(1f / w, 1f / h, w, h));
            cmd.SetRenderTarget(target, keep ? RenderBufferLoadAction.Load : RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3);
        }
        static RenderTextureDescriptor Target(int w, int h, RenderTextureFormat format) => new RenderTextureDescriptor(w, h, format, 0) { sRGB = false, useMipMap = false, autoGenerateMips = false, msaaSamples = 1 };

        /// <summary>Cameras come and go (a photo, a stage); drop the exposures of those that are gone.</summary>
        void Forget()
        {
            var gone = new List<Camera>(); foreach (KeyValuePair<Camera, Eye> k in _others) if (k.Key == null) gone.Add(k.Key); if (gone.Count == 0) foreach (Camera c in _others.Keys) { gone.Add(c); break; }
            foreach (Camera c in gone) { Free(_others[c]); _others.Remove(c); }
        }

        /// <summary>
        /// Curve x^c / (x^(c d) b + e): a straight middle on log paper with slope c, a long shoulder set by d. b and e follow from two demands: 0.18 stays 0.18, and Brightest lands exactly on 1.
        /// </summary>
        public static Vector4 FitCurve(float contrast)
        {
            const float shoulder = 0.97f, brightest = 28f, grey = 0.18f; float g = Mathf.Pow(grey, contrast), gd = Mathf.Pow(grey, contrast * shoulder), m = Mathf.Pow(brightest, contrast), md = Mathf.Pow(brightest, contrast * shoulder), k = (md - gd) * grey;
            return new Vector4(contrast, shoulder, (m * grey - g) / k, (md * g - m * gd * grey) / k);
        }
    }
}
