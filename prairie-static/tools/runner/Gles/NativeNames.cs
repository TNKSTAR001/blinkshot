using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PrairieStatic.Runner.Gles;

/// <summary>Maps the two library names used in the imports to what the platform calls them.</summary>
static class NativeNames
{
    public const string Egl = "ps_egl", Gl = "ps_gles";
    static IntPtr egl, gl;

    [ModuleInitializer]
    internal static void Install() => NativeLibrary.SetDllImportResolver(typeof(NativeNames).Assembly, Resolve);

    static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path) => name switch
    {
        Egl => egl != 0 ? egl : egl = Open("libEGL.so", "libEGL.so.1"),
        Gl => gl != 0 ? gl : gl = Open("libGLESv3.so", "libGLESv2.so.2", "libGLESv2.so"),
        _ => 0
    };
    static IntPtr Open(params string[] candidates)
    {
        foreach (string c in candidates) if (NativeLibrary.TryLoad(c, out IntPtr handle)) return handle;
        throw new DllNotFoundException("None of " + string.Join(", ", candidates) + " could be loaded. The runner needs EGL and OpenGL ES 3.2.");
    }
}
