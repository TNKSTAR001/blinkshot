using System;
using System.Collections.Generic;
using PrairieStatic.Game.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// One point in the frame. Records one render graph pass per game pass, named after it, so each shows up by itself in the profiler, the
    /// frame debugger and the render graph viewer. The passes are "unsafe" in render graph terms because the game sets its own targets, and
    /// may use several, inside one pass.
    /// </summary>
    sealed class PsFramePass : ScriptableRenderPass
    {
        sealed class PassData
        {
            public IFramePass Pass;
            public Camera Camera;
            public FrameTargets Targets;
            public TextureHandle Color, Depth, Output;
            public Matrix4x4 View, Projection;
        }

        static readonly HashSet<IFramePass> Broken = new HashSet<IFramePass>();
        readonly FramePassEvent _event;

        public PsFramePass(FramePassEvent gameEvent, RenderPassEvent urpEvent)
        {
            _event = gameEvent; renderPassEvent = urpEvent;
            if (gameEvent == FramePassEvent.Prepare) return;
            // The back buffer cannot be sampled, so the frame has to live in a texture. Asking for depth here makes URP copy it straight after
            // the opaque pass and publish it as _CameraDepthTexture before anything below runs.
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public bool HasWork
        {
            get { IReadOnlyList<IFramePass> all = FramePasses.All; for (int i = 0; i < all.Count; i++) if (all[i].Event == _event) return true; return false; }
        }

        /// <summary>Forgets which passes failed. Needed when play mode starts without a domain reload.</summary>
        internal static void ForgetFailures() => Broken.Clear();

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>(); var camera = frameData.Get<UniversalCameraData>();
            RenderTextureDescriptor target = camera.cameraTargetDescriptor;
            IReadOnlyList<IFramePass> all = FramePasses.All;
            for (int i = 0; i < all.Count; i++)
            {
                IFramePass pass = all[i]; if (pass.Event != _event || Broken.Contains(pass) || !Wanted(pass, camera.camera, target)) continue;
                using (IUnsafeRenderGraphBuilder builder = renderGraph.AddUnsafePass(pass.Name, out PassData data))
                {
                    data.Pass = pass; data.Camera = camera.camera; data.View = camera.GetViewMatrix(); data.Projection = camera.GetProjectionMatrix();
                    data.Color = data.Depth = data.Output = TextureHandle.nullHandle;
                    data.Targets = new FrameTargets
                    {
                        ColorFormat = target.colorFormat, Width = target.width, Height = target.height, OutputWidth = camera.camera.pixelWidth, OutputHeight = camera.camera.pixelHeight
                    };
                    if (_event != FramePassEvent.Prepare)
                    {
                        AccessFlags access = _event == FramePassEvent.Finish ? AccessFlags.Read : AccessFlags.ReadWrite;
                        data.Color = resources.cameraColor; builder.UseTexture(data.Color, access);
                        data.Depth = resources.cameraDepth; builder.UseTexture(data.Depth, access);
                        TextureHandle depthCopy = resources.cameraDepthTexture; if (depthCopy.IsValid()) builder.UseTexture(depthCopy);
                    }
                    if (_event == FramePassEvent.Finish)
                    {
                        // URP's last blit shows whatever cameraColor refers to and takes care of display rotation, flipping and the overlay
                        // interface, so the finished picture takes its place instead of going to the back buffer directly.
                        data.Output = CreateOutput(renderGraph, data.Targets.OutputWidth, data.Targets.OutputHeight); builder.UseTexture(data.Output, AccessFlags.WriteAll);
                        resources.cameraColor = data.Output;
                    }
                    builder.UseAllGlobalTextures(true);         // shadow maps and the game's own globals
                    builder.AllowGlobalStateModification(true); // later passes and materials read what these publish
                    builder.AllowPassCulling(false);            // the graph cannot see writes to the game's own textures
                    builder.SetRenderFunc(static (PassData d, UnsafeGraphContext context) => Execute(d, context));
                }
            }
        }

        static bool Wanted(IFramePass pass, Camera camera, in RenderTextureDescriptor target)
        {
            try { return pass.Prepare(camera, target.width, target.height); }
            catch (Exception e) { Fail(pass, e); return false; }
        }

        static TextureHandle CreateOutput(RenderGraph renderGraph, int width, int height) => renderGraph.CreateTexture(new TextureDesc(width, height)
        {
            name = "_PsFinishedFrame", format = SystemInfo.GetGraphicsFormat(DefaultFormat.LDR), filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, clearBuffer = false
        });

        static void Execute(PassData data, UnsafeGraphContext context)
        {
            CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd); FrameTargets targets = data.Targets;
            if (data.Color.IsValid()) { targets.Color = data.Color; targets.Depth = data.Depth; targets.Output = data.Output.IsValid() ? data.Output : data.Color; }
            try { data.Pass.Render(cmd, data.Camera, in targets); }
            catch (Exception e) { Fail(data.Pass, e); }
            cmd.SetViewProjectionMatrices(data.View, data.Projection); // every URP pass binds its own targets, but the camera matrices are set only once
        }

        /// <summary>One faulty effect must not cost the player the whole picture: report it with its name and leave it out from now on.</summary>
        static void Fail(IFramePass pass, Exception e)
        {
            Broken.Add(pass); Debug.LogError("Frame pass '" + pass.Name + "' failed and is switched off until the next start."); Debug.LogException(e);
        }
    }
}
