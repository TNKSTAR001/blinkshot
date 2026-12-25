using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering
{
    internal enum CommandKind : byte
    {
        SetTarget, Clear, Viewport, Scissor, ScissorOff, GetTemporary, ReleaseTemporary, SetGlobal, SetGlobalTexture, KeywordOn, KeywordOff, MaterialKeywordOn, MaterialKeywordOff, ViewProjection, InvertCulling, DepthBias,
        DrawMesh, DrawMeshInstanced, DrawProcedural, DrawRenderer, Blit, CopyTexture, GenerateMips, SampleBegin, SampleEnd, DisableShadowCompare
    }
    /// <summary>One recorded call. Fields are shared between kinds; the comments beside each recorder say what goes where.</summary>
    internal struct Command
    {
        public CommandKind Kind; public int A, B, C, D, E; public float F0, F1; public Rect Rect; public Color Color; public Vector4 Vector; public Matrix4x4 Matrix, Matrix2; public object Object0, Object1; public PropertySheet Block; public RenderTargetIdentifier Source, Target; public RenderTextureDescriptor Descriptor;
    }

    /// <summary>
    /// A recorded list of rendering work. Arguments are copied when recorded. Clearing keeps the storage, so a buffer that is refilled every frame stops
    /// allocating once it has seen its largest frame.
    /// </summary>
    public class CommandBuffer : IDisposable
    {
        internal Command[] commands = new Command[32]; internal int count;
        internal RenderTargetIdentifier[] targets = new RenderTargetIdentifier[16]; int targetCount;
        internal readonly PropertySheet globals = new PropertySheet(); int globalCount;
        internal Matrix4x4[] matrices = new Matrix4x4[16]; internal int matrixCount;
        readonly List<PropertySheet> sheets = new List<PropertySheet>(); int sheetsUsed;

        public CommandBuffer() { }
        public string name { get; set; } = "";
        public int sizeInBytes => count * 320;

        ref Command Add(CommandKind kind) { if (count == commands.Length) Array.Resize(ref commands, count * 2); ref Command c = ref commands[count++]; c = default; c.Kind = kind; return ref c; }
        PropertySheet Take(PropertySheet from) { if (sheetsUsed == sheets.Count) sheets.Add(new PropertySheet()); var s = sheets[sheetsUsed++]; s.CopyFrom(from); return s; }
        PropertySheet Copy(MaterialPropertyBlock b) => b == null || b.isEmpty ? null : Take(b.sheet);
        int Store(ReadOnlySpan<Matrix4x4> m) { if (matrixCount + m.Length > matrices.Length) Array.Resize(ref matrices, Math.Max(matrices.Length * 2, matrixCount + m.Length)); m.CopyTo(matrices.AsSpan(matrixCount)); int at = matrixCount; matrixCount += m.Length; return at; }

        public void Clear() { Array.Clear(commands, 0, count); count = 0; Array.Clear(targets, 0, targetCount); targetCount = 0; matrixCount = 0; sheetsUsed = 0; globalCount = 0; }
        public void Dispose() => Release();
        public void Release() => Clear();

        // ---- targets. SetTarget: A first entry in targets, B colour count, C 1 when a depth target follows, D colour load action, E depth load action

        void SetTargets(ReadOnlySpan<RenderTargetIdentifier> colors, RenderTargetIdentifier? depth, RenderBufferLoadAction colorLoad, RenderBufferLoadAction depthLoad, int mip, CubemapFace face, int slice)
        {
            int need = colors.Length + 1; if (targetCount + need > targets.Length) Array.Resize(ref targets, Math.Max(targets.Length * 2, targetCount + need)); ref Command c = ref Add(CommandKind.SetTarget); c.A = targetCount; c.B = colors.Length; c.C = depth.HasValue ? 1 : 0; c.D = (int)colorLoad; c.E = (int)depthLoad;
            foreach (var t in colors) targets[targetCount++] = mip != 0 || slice != 0 || face != CubemapFace.Unknown ? new RenderTargetIdentifier(t, mip, face, slice) : t; targets[targetCount++] = !depth.HasValue ? default : depth.Value.Slice == 0 && slice != 0 ? new RenderTargetIdentifier(depth.Value, depth.Value.Mip, face, slice) : depth.Value;
        }
        void SetOne(RenderTargetIdentifier color, RenderTargetIdentifier? depth, RenderBufferLoadAction cl, RenderBufferLoadAction dl, int mip = 0, CubemapFace face = CubemapFace.Unknown, int slice = 0) => SetTargets(MemoryMarshal.CreateReadOnlySpan(ref color, 1), depth, cl, dl, mip, face, slice);
        const RenderBufferLoadAction Load = RenderBufferLoadAction.Load;
        public void SetRenderTarget(RenderTargetIdentifier rt) => SetOne(rt, null, Load, Load);
        public void SetRenderTarget(RenderTargetIdentifier rt, RenderBufferLoadAction loadAction, RenderBufferStoreAction storeAction) => SetOne(rt, null, loadAction, loadAction);
        public void SetRenderTarget(RenderTargetIdentifier rt, RenderBufferLoadAction colorLoadAction, RenderBufferStoreAction colorStoreAction, RenderBufferLoadAction depthLoadAction, RenderBufferStoreAction depthStoreAction) => SetOne(rt, null, colorLoadAction, depthLoadAction);
        public void SetRenderTarget(RenderTargetIdentifier rt, int mipLevel) => SetOne(rt, null, Load, Load, mipLevel);
        public void SetRenderTarget(RenderTargetIdentifier rt, int mipLevel, CubemapFace cubemapFace) => SetOne(rt, null, Load, Load, mipLevel, cubemapFace);
        public void SetRenderTarget(RenderTargetIdentifier rt, int mipLevel, CubemapFace cubemapFace, int depthSlice) => SetOne(rt, null, Load, Load, mipLevel, cubemapFace, depthSlice);
        public void SetRenderTarget(RenderTargetIdentifier color, RenderTargetIdentifier depth) => SetOne(color, depth, Load, Load);
        public void SetRenderTarget(RenderTargetIdentifier color, RenderTargetIdentifier depth, int mipLevel) => SetOne(color, depth, Load, Load, mipLevel);
        public void SetRenderTarget(RenderTargetIdentifier color, RenderTargetIdentifier depth, int mipLevel, CubemapFace cubemapFace) => SetOne(color, depth, Load, Load, mipLevel, cubemapFace);
        public void SetRenderTarget(RenderTargetIdentifier color, RenderTargetIdentifier depth, int mipLevel, CubemapFace cubemapFace, int depthSlice) => SetOne(color, depth, Load, Load, mipLevel, cubemapFace, depthSlice);
        public void SetRenderTarget(RenderTargetIdentifier color, RenderBufferLoadAction colorLoadAction, RenderBufferStoreAction colorStoreAction, RenderTargetIdentifier depth, RenderBufferLoadAction depthLoadAction, RenderBufferStoreAction depthStoreAction) => SetOne(color, depth, colorLoadAction, depthLoadAction);
        public void SetRenderTarget(RenderTargetIdentifier[] colors, RenderTargetIdentifier depth) => SetTargets(colors, depth, Load, Load, 0, CubemapFace.Unknown, 0);
        public void SetRenderTarget(RenderTargetIdentifier[] colors, RenderTargetIdentifier depth, int mipLevel, CubemapFace cubemapFace, int depthSlice) => SetTargets(colors, depth, Load, Load, mipLevel, cubemapFace, depthSlice);
        public void SetRenderTarget(RenderTargetBinding binding) => SetRenderTarget(binding, 0, CubemapFace.Unknown, 0);
        public void SetRenderTarget(RenderTargetBinding binding, int mipLevel, CubemapFace cubemapFace, int depthSlice)
            => SetTargets(binding.colorRenderTargets, binding.depthRenderTarget, binding.colorLoadActions != null && binding.colorLoadActions.Length > 0 ? binding.colorLoadActions[0] : Load, binding.depthLoadAction, mipLevel, cubemapFace, depthSlice);

        /// <summary>Depth 1 is the far plane here as in Unity; the backend stores it reversed. The colour is written as given: pass linear values to HDR targets.</summary>
        public void ClearRenderTarget(bool clearDepth, bool clearColor, Color backgroundColor) => ClearRenderTarget((clearDepth ? RTClearFlags.DepthStencil : 0) | (clearColor ? RTClearFlags.Color : 0), backgroundColor, 1f, 0);
        public void ClearRenderTarget(bool clearDepth, bool clearColor, Color backgroundColor, float depth) => ClearRenderTarget((clearDepth ? RTClearFlags.DepthStencil : 0) | (clearColor ? RTClearFlags.Color : 0), backgroundColor, depth, 0);
        public void ClearRenderTarget(bool clearDepth, bool clearColor, Color backgroundColor, float depth = 1f, uint stencil = 0) => ClearRenderTarget((clearDepth ? RTClearFlags.DepthStencil : 0) | (clearColor ? RTClearFlags.Color : 0), backgroundColor, depth, stencil);
        public void ClearRenderTarget(RTClearFlags clearFlags, Color backgroundColor, float depth = 1f, uint stencil = 0) { ref Command c = ref Add(CommandKind.Clear); c.A = (int)clearFlags; c.Color = backgroundColor; c.F0 = depth; c.B = (int)stencil; }
        public void SetViewport(Rect pixelRect) => Add(CommandKind.Viewport).Rect = pixelRect;
        public void EnableScissorRect(Rect scissor) => Add(CommandKind.Scissor).Rect = scissor;
        public void DisableScissorRect() => Add(CommandKind.ScissorOff);

        // ---- temporaries. A property id, B filter

        public void GetTemporaryRT(int nameID, RenderTextureDescriptor desc) => GetTemporaryRT(nameID, desc, FilterMode.Point);
        public void GetTemporaryRT(int nameID, RenderTextureDescriptor desc, FilterMode filter) { ref Command c = ref Add(CommandKind.GetTemporary); c.A = nameID; c.B = (int)filter; c.Descriptor = Sized(desc); }
        /// <summary>A size of -1 or less means "camera target divided by": resolved when the buffer runs.</summary>
        static RenderTextureDescriptor Sized(RenderTextureDescriptor d) => d;
        public void GetTemporaryRT(int nameID, int width, int height) => GetTemporaryRT(nameID, width, height, 0, FilterMode.Point, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer) => GetTemporaryRT(nameID, width, height, depthBuffer, FilterMode.Point, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter) => GetTemporaryRT(nameID, width, height, depthBuffer, filter, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, RenderTextureFormat format) => GetTemporaryRT(nameID, width, height, depthBuffer, filter, format, RenderTextureReadWrite.Default, 1, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, RenderTextureFormat format, RenderTextureReadWrite readWrite) => GetTemporaryRT(nameID, width, height, depthBuffer, filter, format, readWrite, 1, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, RenderTextureFormat format, RenderTextureReadWrite readWrite, int antiAliasing) => GetTemporaryRT(nameID, width, height, depthBuffer, filter, format, readWrite, antiAliasing, false);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, RenderTextureFormat format, RenderTextureReadWrite readWrite, int antiAliasing, bool enableRandomWrite) => GetTemporaryRT(nameID, new RenderTextureDescriptor(width, height, format, depthBuffer, 0, readWrite) { msaaSamples = antiAliasing }, filter);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, GraphicsFormat format) => GetTemporaryRT(nameID, width, height, depthBuffer, filter, format, 1);
        public void GetTemporaryRT(int nameID, int width, int height, int depthBuffer, FilterMode filter, GraphicsFormat format, int antiAliasing) => GetTemporaryRT(nameID, new RenderTextureDescriptor(width, height, format, depthBuffer) { msaaSamples = antiAliasing }, filter);
        public void GetTemporaryRTArray(int nameID, int width, int height, int slices, int depthBuffer, FilterMode filter, RenderTextureFormat format, RenderTextureReadWrite readWrite) => GetTemporaryRT(nameID, new RenderTextureDescriptor(width, height, format, depthBuffer, 0, readWrite) { dimension = TextureDimension.Tex2DArray, volumeDepth = slices }, filter);
        public void GetTemporaryRTArray(int nameID, int width, int height, int slices, int depthBuffer, FilterMode filter, RenderTextureFormat format) => GetTemporaryRTArray(nameID, width, height, slices, depthBuffer, filter, format, RenderTextureReadWrite.Default);
        public void GetTemporaryRTArray(int nameID, int width, int height, int slices, int depthBuffer, FilterMode filter, GraphicsFormat format) => GetTemporaryRT(nameID, new RenderTextureDescriptor(width, height, format, depthBuffer) { dimension = TextureDimension.Tex2DArray, volumeDepth = slices }, filter);
        /// <summary>Temporaries that are not released are returned when the buffer has run.</summary>
        public void ReleaseTemporaryRT(int nameID) => Add(CommandKind.ReleaseTemporary).A = nameID;

        // ---- globals. The value lives in a one-entry sheet in Block

        PropertySheet Global() { if (sheetsUsed == sheets.Count) sheets.Add(new PropertySheet()); var s = sheets[sheetsUsed++]; s.Clear(); Add(CommandKind.SetGlobal).Block = s; globalCount++; return s; }
        public void SetGlobalFloat(string name, float value) => SetGlobalFloat(Shader.PropertyToID(name), value);
        public void SetGlobalFloat(int nameID, float value) => Global().SetFloat(nameID, value);
        public void SetGlobalInt(string name, int value) => SetGlobalFloat(Shader.PropertyToID(name), value);
        public void SetGlobalInt(int nameID, int value) => SetGlobalFloat(nameID, value);
        public void SetGlobalInteger(string name, int value) => SetGlobalInteger(Shader.PropertyToID(name), value);
        public void SetGlobalInteger(int nameID, int value) => Global().SetInteger(nameID, value);
        public void SetGlobalVector(string name, Vector4 value) => SetGlobalVector(Shader.PropertyToID(name), value);
        public void SetGlobalVector(int nameID, Vector4 value) => Global().SetVector(nameID, value);
        /// <summary>Converted from sRGB to linear, like Shader.SetGlobalColor.</summary>
        public void SetGlobalColor(string name, Color value) => SetGlobalColor(Shader.PropertyToID(name), value);
        public void SetGlobalColor(int nameID, Color value) => Global().SetColor(nameID, value, value.linear);
        public void SetGlobalMatrix(string name, Matrix4x4 value) => SetGlobalMatrix(Shader.PropertyToID(name), value);
        public void SetGlobalMatrix(int nameID, Matrix4x4 value) => Global().SetMatrix(nameID, value);
        public void SetGlobalFloatArray(string propertyName, float[] values) => SetGlobalFloatArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalFloatArray(int nameID, float[] values) => Global().SetFloatArray(nameID, values);
        public void SetGlobalFloatArray(string propertyName, List<float> values) => SetGlobalFloatArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalFloatArray(int nameID, List<float> values) => Global().SetFloatArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetGlobalVectorArray(string propertyName, Vector4[] values) => SetGlobalVectorArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalVectorArray(int nameID, Vector4[] values) => Global().SetVectorArray(nameID, values);
        public void SetGlobalVectorArray(string propertyName, List<Vector4> values) => SetGlobalVectorArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalVectorArray(int nameID, List<Vector4> values) => Global().SetVectorArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetGlobalMatrixArray(string propertyName, Matrix4x4[] values) => SetGlobalMatrixArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalMatrixArray(int nameID, Matrix4x4[] values) => Global().SetMatrixArray(nameID, values);
        public void SetGlobalMatrixArray(string propertyName, List<Matrix4x4> values) => SetGlobalMatrixArray(Shader.PropertyToID(propertyName), values);
        public void SetGlobalMatrixArray(int nameID, List<Matrix4x4> values) => Global().SetMatrixArray(nameID, CollectionsMarshal.AsSpan(values));
        public void SetGlobalTexture(string name, RenderTargetIdentifier value) => SetGlobalTexture(Shader.PropertyToID(name), value, RenderTextureSubElement.Default);
        public void SetGlobalTexture(int nameID, RenderTargetIdentifier value) => SetGlobalTexture(nameID, value, RenderTextureSubElement.Default);
        public void SetGlobalTexture(string name, RenderTargetIdentifier value, RenderTextureSubElement element) => SetGlobalTexture(Shader.PropertyToID(name), value, element);
        public void SetGlobalTexture(int nameID, RenderTargetIdentifier value, RenderTextureSubElement element) { ref Command c = ref Add(CommandKind.SetGlobalTexture); c.A = nameID; c.Source = value; c.B = element == RenderTextureSubElement.Depth || value.DepthPart ? 1 : 0; }

        public void EnableShaderKeyword(string keyword) => Add(CommandKind.KeywordOn).Object0 = keyword;
        public void DisableShaderKeyword(string keyword) => Add(CommandKind.KeywordOff).Object0 = keyword;
        public void EnableKeyword(in GlobalKeyword keyword) => EnableShaderKeyword(keyword.name);
        public void DisableKeyword(in GlobalKeyword keyword) => DisableShaderKeyword(keyword.name);
        public void SetKeyword(in GlobalKeyword keyword, bool value) { if (value) EnableShaderKeyword(keyword.name); else DisableShaderKeyword(keyword.name); }
        public void EnableKeyword(Material material, in LocalKeyword keyword) => SetKeyword(material, keyword, true);
        public void DisableKeyword(Material material, in LocalKeyword keyword) => SetKeyword(material, keyword, false);
        public void SetKeyword(Material material, in LocalKeyword keyword, bool value) { ref Command c = ref Add(value ? CommandKind.MaterialKeywordOn : CommandKind.MaterialKeywordOff); c.Object0 = keyword.name; c.Object1 = material; }

        // ---- view state

        /// <summary>Replaces the camera matrices for the draws that follow. The projection is given in OpenGL convention, as Camera.projectionMatrix.</summary>
        public void SetViewProjectionMatrices(Matrix4x4 view, Matrix4x4 proj) { ref Command c = ref Add(CommandKind.ViewProjection); c.A = 3; c.Matrix = view; c.Matrix2 = proj; }
        public void SetViewMatrix(Matrix4x4 view) { ref Command c = ref Add(CommandKind.ViewProjection); c.A = 1; c.Matrix = view; }
        public void SetProjectionMatrix(Matrix4x4 proj) { ref Command c = ref Add(CommandKind.ViewProjection); c.A = 2; c.Matrix2 = proj; }
        public void SetupCameraProperties(Camera camera) => SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        public void SetInvertCulling(bool invertCulling) => Add(CommandKind.InvertCulling).A = invertCulling ? 1 : 0;
        /// <summary>Positive values push away from the camera.</summary>
        public void SetGlobalDepthBias(float bias, float slopeBias) { ref Command c = ref Add(CommandKind.DepthBias); c.F0 = bias; c.F1 = slopeBias; }
        public void SetShadowSamplingMode(RenderTargetIdentifier shadowmap, ShadowSamplingMode mode) { ref Command c = ref Add(CommandKind.DisableShadowCompare); c.Source = shadowmap; c.A = (int)mode; }
        public void BeginSample(string name) => Add(CommandKind.SampleBegin).Object0 = name;
        public void EndSample(string name) => Add(CommandKind.SampleEnd).Object0 = name;

        // ---- draws. A submesh, B pass (-1 = all), Object0 mesh, Object1 material

        public void DrawMesh(Mesh mesh, Matrix4x4 matrix, Material material) => DrawMesh(mesh, matrix, material, 0, -1, null);
        public void DrawMesh(Mesh mesh, Matrix4x4 matrix, Material material, int submeshIndex) => DrawMesh(mesh, matrix, material, submeshIndex, -1, null);
        public void DrawMesh(Mesh mesh, Matrix4x4 matrix, Material material, int submeshIndex, int shaderPass) => DrawMesh(mesh, matrix, material, submeshIndex, shaderPass, null);
        public void DrawMesh(Mesh mesh, Matrix4x4 matrix, Material material, int submeshIndex, int shaderPass, MaterialPropertyBlock properties)
        {
            if (!mesh) throw new ArgumentNullException(nameof(mesh)); if (!material) throw new ArgumentNullException(nameof(material)); ref Command c = ref Add(CommandKind.DrawMesh); c.Object0 = mesh; c.Object1 = material; c.Matrix = matrix; c.A = submeshIndex; c.B = shaderPass; c.Block = Copy(properties);
        }
        /// <summary>C first matrix, D count. Any number of instances: the backend splits them.</summary>
        public void DrawMeshInstanced(Mesh mesh, int submeshIndex, Material material, int shaderPass, Matrix4x4[] matrices) => DrawMeshInstanced(mesh, submeshIndex, material, shaderPass, matrices, matrices.Length, null);
        public void DrawMeshInstanced(Mesh mesh, int submeshIndex, Material material, int shaderPass, Matrix4x4[] matrices, int count) => DrawMeshInstanced(mesh, submeshIndex, material, shaderPass, matrices, count, null);
        public void DrawMeshInstanced(Mesh mesh, int submeshIndex, Material material, int shaderPass, Matrix4x4[] matrices, int count, MaterialPropertyBlock properties)
        {
            if (!mesh) throw new ArgumentNullException(nameof(mesh)); if (!material) throw new ArgumentNullException(nameof(material)); if (!material.enableInstancing) throw new InvalidOperationException("Material needs to enable instancing for use with DrawMeshInstanced."); if (count <= 0) return;
            int at = Store(matrices.AsSpan(0, count)); ref Command c = ref Add(CommandKind.DrawMeshInstanced); c.Object0 = mesh; c.Object1 = material; c.A = submeshIndex; c.B = shaderPass; c.C = at; c.D = count; c.Block = Copy(properties);
        }
        /// <summary>A topology, B pass, C vertices, D instances.</summary>
        public void DrawProcedural(Matrix4x4 matrix, Material material, int shaderPass, MeshTopology topology, int vertexCount) => DrawProcedural(matrix, material, shaderPass, topology, vertexCount, 1, null);
        public void DrawProcedural(Matrix4x4 matrix, Material material, int shaderPass, MeshTopology topology, int vertexCount, int instanceCount) => DrawProcedural(matrix, material, shaderPass, topology, vertexCount, instanceCount, null);
        public void DrawProcedural(Matrix4x4 matrix, Material material, int shaderPass, MeshTopology topology, int vertexCount, int instanceCount, MaterialPropertyBlock properties)
        {
            if (!material) throw new ArgumentNullException(nameof(material)); if (topology == MeshTopology.Quads) throw new NotSupportedException("Quads are not available in OpenGL ES; draw triangles."); ref Command c = ref Add(CommandKind.DrawProcedural); c.Object1 = material; c.Matrix = matrix; c.A = (int)topology; c.B = shaderPass; c.C = vertexCount; c.D = instanceCount; c.Block = Copy(properties);
        }
        public void DrawRenderer(Renderer renderer, Material material) => DrawRenderer(renderer, material, 0, -1);
        public void DrawRenderer(Renderer renderer, Material material, int submeshIndex) => DrawRenderer(renderer, material, submeshIndex, -1);
        public void DrawRenderer(Renderer renderer, Material material, int submeshIndex, int shaderPass)
        {
            if (!renderer) throw new ArgumentNullException(nameof(renderer)); if (!material) throw new ArgumentNullException(nameof(material)); ref Command c = ref Add(CommandKind.DrawRenderer); c.Object0 = renderer; c.Object1 = material; c.A = submeshIndex; c.B = shaderPass;
        }

        // ---- copies. Blit: Object1 material or null, B pass, Vector scale and offset

        void Blit(RenderTargetIdentifier source, RenderTargetIdentifier dest, Material mat, int pass, Vector2 scale, Vector2 offset) { ref Command c = ref Add(CommandKind.Blit); c.Source = source; c.Target = dest; c.Object1 = mat; c.B = pass; c.Vector = new Vector4(scale.x, scale.y, offset.x, offset.y); }
        public void Blit(Texture source, RenderTargetIdentifier dest) => Blit(new RenderTargetIdentifier(source), dest, null, 0, Vector2.one, Vector2.zero);
        public void Blit(Texture source, RenderTargetIdentifier dest, Vector2 scale, Vector2 offset) => Blit(new RenderTargetIdentifier(source), dest, null, 0, scale, offset);
        public void Blit(Texture source, RenderTargetIdentifier dest, Material mat) => Blit(new RenderTargetIdentifier(source), dest, mat, -1, Vector2.one, Vector2.zero);
        public void Blit(Texture source, RenderTargetIdentifier dest, Material mat, int pass) => Blit(new RenderTargetIdentifier(source), dest, mat, pass, Vector2.one, Vector2.zero);
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier dest) => Blit(source, dest, null, 0, Vector2.one, Vector2.zero);
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier dest, Vector2 scale, Vector2 offset) => Blit(source, dest, null, 0, scale, offset);
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier dest, Material mat) => Blit(source, dest, mat, -1, Vector2.one, Vector2.zero);
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier dest, Material mat, int pass) => Blit(source, dest, mat, pass, Vector2.one, Vector2.zero);
        /// <summary>Slices and mips in the identifiers, Rect source rectangle (width 0 = everything), A and B destination corner.</summary>
        public void CopyTexture(RenderTargetIdentifier src, RenderTargetIdentifier dst) { ref Command c = ref Add(CommandKind.CopyTexture); c.Source = src; c.Target = dst; c.C = 1; }
        public void CopyTexture(RenderTargetIdentifier src, int srcElement, RenderTargetIdentifier dst, int dstElement) => CopyTexture(src, srcElement, 0, dst, dstElement, 0);
        public void CopyTexture(RenderTargetIdentifier src, int srcElement, int srcMip, RenderTargetIdentifier dst, int dstElement, int dstMip) => CopyTexture(src, srcElement, srcMip, 0, 0, 0, 0, dst, dstElement, dstMip, 0, 0);
        public void CopyTexture(RenderTargetIdentifier src, int srcElement, int srcMip, int srcX, int srcY, int srcWidth, int srcHeight, RenderTargetIdentifier dst, int dstElement, int dstMip, int dstX, int dstY)
        {
            ref Command c = ref Add(CommandKind.CopyTexture); c.Source = new RenderTargetIdentifier(src, srcMip, CubemapFace.Unknown, srcElement); c.Target = new RenderTargetIdentifier(dst, dstMip, CubemapFace.Unknown, dstElement); c.Rect = new Rect(srcX, srcY, srcWidth, srcHeight); c.A = dstX; c.B = dstY;
        }
        public void GenerateMips(RenderTargetIdentifier rt) => Add(CommandKind.GenerateMips).Source = rt;
        public void GenerateMips(RenderTexture rt) => GenerateMips(new RenderTargetIdentifier(rt));
    }
}
