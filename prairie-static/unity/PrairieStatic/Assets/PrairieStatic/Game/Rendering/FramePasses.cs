using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>Points in the frame where the game adds its own full-screen or procedural work.</summary>
    public enum FramePassEvent
    {
        /// <summary>Before shadows and depth. No camera targets yet; render to your own textures.</summary>
        Prepare,
        /// <summary>After opaque geometry. Colour holds lit opaque pixels, DepthTexture is readable.</summary>
        AfterOpaque,
        /// <summary>After transparent geometry, still linear HDR.</summary>
        AfterTransparent,
        /// <summary>Last: read Color, write Output (display-referred). Exactly one pass should be registered here.</summary>
        Finish
    }

    /// <summary>What a pass may read and write. Identifiers are only valid inside Render.</summary>
    public struct FrameTargets
    {
        /// <summary>Linear HDR colour and the depth-stencil buffer in use for geometry.</summary>
        public RenderTargetIdentifier Color, Depth;
        /// <summary>Where the finished image goes. Equal to Color except in the Finish event.</summary>
        public RenderTargetIdentifier Output;
        /// <summary>Colour format of Color, for temporary targets that must match.</summary>
        public RenderTextureFormat ColorFormat;
        public int Width, Height;
        /// <summary>Size of Output, which differs from Width x Height when dynamic resolution is active.</summary>
        public int OutputWidth, OutputHeight;
    }

    /// <summary>
    /// One custom pass. The scene depth is bound globally as _CameraDepthTexture from AfterOpaque onward. The implementation must leave no
    /// render target assumptions behind: it sets the target it needs, and the host restores its own afterwards.
    /// </summary>
    public interface IFramePass
    {
        string Name { get; }
        FramePassEvent Event { get; }
        /// <summary>Lower runs first within an event.</summary>
        int Order { get; }
        /// <summary>Return false to skip the pass for this camera.</summary>
        bool Prepare(Camera camera, int width, int height);
        void Render(CommandBuffer cmd, Camera camera, in FrameTargets targets);
    }

    /// <summary>Registry both hosts read: the URP renderer feature in the product, the pipeline in the preview runner.</summary>
    public static class FramePasses
    {
        static readonly List<IFramePass> Passes = new List<IFramePass>();
        public static IReadOnlyList<IFramePass> All => Passes;
        public static void Register(IFramePass pass)
        {
            if (pass == null) throw new ArgumentNullException(nameof(pass)); if (Passes.Contains(pass)) return;
            int i = 0; while (i < Passes.Count && (Passes[i].Event < pass.Event || (Passes[i].Event == pass.Event && Passes[i].Order <= pass.Order))) i++;
            Passes.Insert(i, pass);
        }
        public static void Unregister(IFramePass pass) => Passes.Remove(pass);
        public static void Clear() => Passes.Clear();
    }
}
