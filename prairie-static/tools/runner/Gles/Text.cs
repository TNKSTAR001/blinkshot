using System;
using System.Runtime.InteropServices;
using System.Text;

namespace PrairieStatic.Runner.Gles;

/// <summary>Zero-terminated UTF-8 in both directions.</summary>
public static unsafe class Text
{
    public static byte[] Bytes(string s) { var b = new byte[Encoding.UTF8.GetByteCount(s) + 1]; Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0); return b; }
    public static string From(byte* p) => p == null ? "" : Marshal.PtrToStringUTF8((IntPtr)p) ?? "";
}

/// <summary>A graphics error with enough context to act on.</summary>
public sealed class GlException : Exception { public GlException(string message) : base(message) { } }
