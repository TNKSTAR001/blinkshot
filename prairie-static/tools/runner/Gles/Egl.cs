using System.Runtime.InteropServices;

namespace PrairieStatic.Runner.Gles;

/// <summary>EGL 1.4 entry points and the extension values in use.</summary>
public static unsafe class Egl
{
    const string Lib = NativeNames.Egl;
    public const int SUCCESS = 0x3000, NONE = 0x3038, CONTEXT_LOST = 0x300E, BAD_SURFACE = 0x300D, BAD_NATIVE_WINDOW = 0x300B;
    public const int ALPHA_SIZE = 0x3021, BLUE_SIZE = 0x3022, GREEN_SIZE = 0x3023, RED_SIZE = 0x3024, DEPTH_SIZE = 0x3025, STENCIL_SIZE = 0x3026, SURFACE_TYPE = 0x3033, RENDERABLE_TYPE = 0x3040, SAMPLES = 0x3031, NATIVE_VISUAL_ID = 0x302E;
    public const int WINDOW_BIT = 0x0004, PBUFFER_BIT = 0x0001, OPENGL_ES3_BIT = 0x0040, OPENGL_ES_API = 0x30A0, CONTEXT_MAJOR = 0x3098, CONTEXT_MINOR = 0x30FB, CONTEXT_DEBUG = 0x31B0, HEIGHT = 0x3056, WIDTH = 0x3057, EXTENSIONS = 0x3055, VENDOR = 0x3053;
    public const int GL_COLORSPACE = 0x309D, GL_COLORSPACE_SRGB = 0x3089, PLATFORM_SURFACELESS = 0x31DD, CONTEXT_PRIORITY_LEVEL = 0x3100, CONTEXT_PRIORITY_HIGH = 0x3101;

    [DllImport(Lib)] public static extern int eglGetError();
    [DllImport(Lib)] public static extern nint eglGetDisplay(nint native);
    [DllImport(Lib)] public static extern int eglInitialize(nint display, int* major, int* minor);
    [DllImport(Lib)] public static extern int eglTerminate(nint display);
    [DllImport(Lib)] public static extern int eglBindAPI(int api);
    [DllImport(Lib)] public static extern int eglChooseConfig(nint display, int* attributes, nint* configs, int size, int* count);
    [DllImport(Lib)] public static extern int eglGetConfigAttrib(nint display, nint config, int name, int* value);
    [DllImport(Lib)] public static extern nint eglCreateContext(nint display, nint config, nint share, int* attributes);
    [DllImport(Lib)] public static extern int eglDestroyContext(nint display, nint context);
    [DllImport(Lib)] public static extern nint eglCreateWindowSurface(nint display, nint config, nint window, int* attributes);
    [DllImport(Lib)] public static extern nint eglCreatePbufferSurface(nint display, nint config, int* attributes);
    [DllImport(Lib)] public static extern int eglDestroySurface(nint display, nint surface);
    [DllImport(Lib)] public static extern int eglQuerySurface(nint display, nint surface, int name, int* value);
    [DllImport(Lib)] public static extern int eglMakeCurrent(nint display, nint draw, nint read, nint context);
    [DllImport(Lib)] public static extern int eglSwapBuffers(nint display, nint surface);
    [DllImport(Lib)] public static extern int eglSwapInterval(nint display, int interval);
    [DllImport(Lib)] public static extern byte* eglQueryString(nint display, int name);
    [DllImport(Lib)] static extern nint eglGetProcAddress(byte* name);

    /// <summary>Address of an extension function, or 0.</summary>
    public static nint Proc(string name) { fixed (byte* p = Text.Bytes(name)) return eglGetProcAddress(p); }
}
