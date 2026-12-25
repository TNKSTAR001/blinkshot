using System;

namespace PrairieStatic.Runner.Gles;

/// <summary>
/// One OpenGL ES 3.2 context with an optional window. The headless form has no surface at all. A window can come and go while the context, and
/// with it every texture and program, stays alive, which is what Android needs across pauses.
/// </summary>
public sealed unsafe class EglContext : IDisposable
{
    nint display, config, context, surface; bool ownsDisplay;
    /// <summary>The window's framebuffer converts linear colour to sRGB on write.</summary>
    public bool WindowIsSrgb { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool HasWindow => surface != 0;
    public bool Debug { get; }

    EglContext(bool debug) { Debug = debug; }

    /// <summary>Without any window system: Mesa's surfaceless platform on Linux, or a 1 x 1 pbuffer where that does not exist.</summary>
    public static EglContext CreateHeadless(bool debug)
    {
        var c = new EglContext(debug); nint get = Egl.Proc("eglGetPlatformDisplayEXT"); nint d = 0;
        if (get != 0 && Text.From(Egl.eglQueryString(0, Egl.EXTENSIONS)).Contains("surfaceless")) d = ((delegate* unmanaged<int, void*, int*, nint>)get)(Egl.PLATFORM_SURFACELESS, null, null);
        c.Open(d != 0 ? d : Egl.eglGetDisplay(0), false); if (d == 0) { int* a = stackalloc int[] { Egl.WIDTH, 1, Egl.HEIGHT, 1, Egl.NONE }; c.surface = Egl.eglCreatePbufferSurface(c.display, c.config, a); }
        c.Bind(); return c;
    }
    /// <summary>For a native window handle (ANativeWindow* on Android). The window can also be attached later.</summary>
    public static EglContext CreateForWindow(nint window, bool debug)
    {
        var c = new EglContext(debug); c.Open(Egl.eglGetDisplay(0), true); if (window != 0) c.AttachWindow(window); return c;
    }

    void Open(nint d, bool forWindow)
    {
        if (d == 0) throw Fail("no EGL display"); display = d; int major, minor; if (Egl.eglInitialize(display, &major, &minor) == 0) throw Fail("eglInitialize"); ownsDisplay = true; Egl.eglBindAPI(Egl.OPENGL_ES_API);
        // The 3D scene has its own targets; the window needs colour only.
        int* want = stackalloc int[] { Egl.RENDERABLE_TYPE, Egl.OPENGL_ES3_BIT, Egl.SURFACE_TYPE, forWindow ? Egl.WINDOW_BIT : 0, Egl.RED_SIZE, 8, Egl.GREEN_SIZE, 8, Egl.BLUE_SIZE, 8, Egl.ALPHA_SIZE, 0, Egl.DEPTH_SIZE, 0, Egl.STENCIL_SIZE, 0, Egl.NONE };
        nint* found = stackalloc nint[64]; int count; if (Egl.eglChooseConfig(display, want, found, 64, &count) == 0 || count == 0) throw Fail("no EGL config with 8-bit colour for OpenGL ES 3"); config = found[0];
        for (int i = 0; i < count; i++) { int r, depth, samples; Egl.eglGetConfigAttrib(display, found[i], Egl.RED_SIZE, &r); Egl.eglGetConfigAttrib(display, found[i], Egl.DEPTH_SIZE, &depth); Egl.eglGetConfigAttrib(display, found[i], Egl.SAMPLES, &samples); if (r == 8 && depth == 0 && samples == 0) { config = found[i]; break; } }
        string ext = Text.From(Egl.eglQueryString(display, Egl.EXTENSIONS)); int* a = stackalloc int[10]; int n = 0; a[n++] = Egl.CONTEXT_MAJOR; a[n++] = 3; a[n++] = Egl.CONTEXT_MINOR; a[n++] = 2; int core = n;
        if (Debug && ext.Contains("EGL_KHR_create_context")) { a[n++] = 0x30FC; a[n++] = 1; } // EGL_CONTEXT_FLAGS_KHR = debug bit
        a[n] = Egl.NONE; context = Egl.eglCreateContext(display, config, 0, a); if (context == 0) { a[core] = Egl.NONE; context = Egl.eglCreateContext(display, config, 0, a); }
        if (context == 0) throw Fail("could not create an OpenGL ES 3.2 context");
    }

    /// <summary>Starts presenting to a window and makes the context current on this thread.</summary>
    public void AttachWindow(nint window)
    {
        DetachWindow(); WindowIsSrgb = Text.From(Egl.eglQueryString(display, Egl.EXTENSIONS)).Contains("EGL_KHR_gl_colorspace"); int* a = stackalloc int[] { Egl.GL_COLORSPACE, Egl.GL_COLORSPACE_SRGB, Egl.NONE };
        if (WindowIsSrgb) surface = Egl.eglCreateWindowSurface(display, config, window, a); if (surface == 0) { WindowIsSrgb = false; surface = Egl.eglCreateWindowSurface(display, config, window, a + 2); }
        if (surface == 0) throw Fail("could not create a window surface"); Bind(); RefreshSize();
    }
    public void DetachWindow() { if (surface == 0) return; Egl.eglMakeCurrent(display, 0, 0, 0); Egl.eglDestroySurface(display, surface); surface = 0; Width = Height = 0; }
    void RefreshSize() { int w, h; Egl.eglQuerySurface(display, surface, Egl.WIDTH, &w); Egl.eglQuerySurface(display, surface, Egl.HEIGHT, &h); Width = w; Height = h; }
    /// <summary>Makes the context current on the calling thread, with the window if there is one.</summary>
    public void Bind() { if (Egl.eglMakeCurrent(display, surface, surface, context) == 0) throw Fail("eglMakeCurrent"); }
    public void Unbind() => Egl.eglMakeCurrent(display, 0, 0, 0);
    /// <summary>Shows the frame. False means the window or the context is gone; see <see cref="ContextLost"/>.</summary>
    public bool Swap()
    {
        if (surface == 0) return false; if (Egl.eglSwapBuffers(display, surface) != 0) { RefreshSize(); return true; } ContextLost = Egl.eglGetError() == Egl.CONTEXT_LOST; return false;
    }
    public bool ContextLost { get; private set; }
    /// <summary>0 presents at once, 1 waits for one display refresh, 2 halves the rate.</summary>
    public void SetSwapInterval(int refreshes) => Egl.eglSwapInterval(display, refreshes);

    static GlException Fail(string what) => new($"EGL: {what} (error 0x{Egl.eglGetError():X4})");
    public void Dispose()
    {
        if (display == 0) return; Egl.eglMakeCurrent(display, 0, 0, 0); if (surface != 0) Egl.eglDestroySurface(display, surface); if (context != 0) Egl.eglDestroyContext(display, context); if (ownsDisplay) Egl.eglTerminate(display); display = surface = context = 0;
    }
}
