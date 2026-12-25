using System;

namespace UnityEngine.Rendering
{
    /// <summary>Names a texture for a command buffer: a texture object, a temporary or global by property id, or one of the pipeline's own targets.</summary>
    public struct RenderTargetIdentifier : IEquatable<RenderTargetIdentifier>
    {
        public const int AllDepthSlices = -1;
        internal readonly BuiltinRenderTextureType Kind; internal readonly int NameId; internal readonly Texture Texture; internal readonly bool DepthPart; internal readonly int Mip, Slice; internal readonly CubemapFace Face;

        RenderTargetIdentifier(BuiltinRenderTextureType kind, int id, Texture texture, bool depthPart, int mip, CubemapFace face, int slice) { Kind = kind; NameId = id; Texture = texture; DepthPart = depthPart; Mip = mip; Face = face; Slice = slice; }
        public RenderTargetIdentifier(BuiltinRenderTextureType type) : this(type, 0, null, false, 0, CubemapFace.Unknown, 0) { }
        public RenderTargetIdentifier(BuiltinRenderTextureType type, int mipLevel = 0, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(type, 0, null, false, mipLevel, cubeFace, depthSlice) { }
        public RenderTargetIdentifier(string name) : this(Shader.PropertyToID(name)) { }
        public RenderTargetIdentifier(string name, int mipLevel = 0, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(Shader.PropertyToID(name), mipLevel, cubeFace, depthSlice) { }
        public RenderTargetIdentifier(int nameID) : this(BuiltinRenderTextureType.PropertyName, nameID, null, false, 0, CubemapFace.Unknown, 0) { }
        public RenderTargetIdentifier(int nameID, int mipLevel = 0, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(BuiltinRenderTextureType.PropertyName, nameID, null, false, mipLevel, cubeFace, depthSlice) { }
        public RenderTargetIdentifier(RenderTargetIdentifier renderTargetIdentifier, int mipLevel, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(renderTargetIdentifier.Kind, renderTargetIdentifier.NameId, renderTargetIdentifier.Texture, renderTargetIdentifier.DepthPart, mipLevel, cubeFace, depthSlice) { }
        public RenderTargetIdentifier(Texture tex) : this(KindOf(tex), 0, tex, false, 0, CubemapFace.Unknown, 0) { }
        public RenderTargetIdentifier(Texture tex, int mipLevel = 0, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(KindOf(tex), 0, tex, false, mipLevel, cubeFace, depthSlice) { }
        public RenderTargetIdentifier(RenderBuffer buf, int mipLevel = 0, CubemapFace cubeFace = CubemapFace.Unknown, int depthSlice = 0) : this(BuiltinRenderTextureType.BufferPtr, 0, buf.owner, buf.isDepth, mipLevel, cubeFace, depthSlice) { }
        /// <summary>A null texture means the camera target, as in Unity.</summary>
        static BuiltinRenderTextureType KindOf(Texture t) => Object.IsNull(t) ? BuiltinRenderTextureType.CameraTarget : t is RenderTexture ? BuiltinRenderTextureType.RenderTexture : BuiltinRenderTextureType.BindableTexture;

        public static implicit operator RenderTargetIdentifier(BuiltinRenderTextureType type) => new RenderTargetIdentifier(type);
        public static implicit operator RenderTargetIdentifier(string name) => new RenderTargetIdentifier(name);
        public static implicit operator RenderTargetIdentifier(int nameID) => new RenderTargetIdentifier(nameID);
        public static implicit operator RenderTargetIdentifier(Texture tex) => new RenderTargetIdentifier(tex);
        public static implicit operator RenderTargetIdentifier(RenderBuffer buf) => new RenderTargetIdentifier(buf);

        public bool Equals(RenderTargetIdentifier rhs) => Kind == rhs.Kind && NameId == rhs.NameId && ReferenceEquals(Texture, rhs.Texture) && DepthPart == rhs.DepthPart && Mip == rhs.Mip && Face == rhs.Face && Slice == rhs.Slice;
        public override bool Equals(object obj) => obj is RenderTargetIdentifier r && Equals(r);
        public override int GetHashCode() => HashCode.Combine((int)Kind, NameId, ReferenceEquals(Texture, null) ? 0 : Texture.GetInstanceID(), DepthPart, Mip, (int)Face, Slice);
        public override string ToString() => Kind == BuiltinRenderTextureType.PropertyName ? "'" + PrairieStatic.Runner.PropertyIds.Name(NameId) + "'" : ReferenceEquals(Texture, null) ? Kind.ToString() : Kind + " '" + (Texture ? Texture.name : "destroyed") + "'";
        public static bool operator ==(RenderTargetIdentifier lhs, RenderTargetIdentifier rhs) => lhs.Equals(rhs);
        public static bool operator !=(RenderTargetIdentifier lhs, RenderTargetIdentifier rhs) => !lhs.Equals(rhs);
    }

    [Flags] public enum RenderTargetFlags { None = 0, ReadOnlyDepth = 1, ReadOnlyStencil = 2, ReadOnlyDepthStencil = 3 }

    public struct RenderTargetBinding
    {
        public RenderTargetIdentifier[] colorRenderTargets { get; set; }
        public RenderTargetIdentifier depthRenderTarget { get; set; }
        public RenderBufferLoadAction[] colorLoadActions { get; set; }
        public RenderBufferStoreAction[] colorStoreActions { get; set; }
        public RenderBufferLoadAction depthLoadAction { get; set; }
        public RenderBufferStoreAction depthStoreAction { get; set; }
        public RenderTargetFlags flags { get; set; }
        public RenderTargetBinding(RenderTargetIdentifier[] colorRenderTargets, RenderBufferLoadAction[] colorLoadActions, RenderBufferStoreAction[] colorStoreActions, RenderTargetIdentifier depthRenderTarget, RenderBufferLoadAction depthLoadAction, RenderBufferStoreAction depthStoreAction) : this()
        {
            this.colorRenderTargets = colorRenderTargets; this.colorLoadActions = colorLoadActions; this.colorStoreActions = colorStoreActions; this.depthRenderTarget = depthRenderTarget; this.depthLoadAction = depthLoadAction; this.depthStoreAction = depthStoreAction;
        }
        public RenderTargetBinding(RenderTargetIdentifier colorRenderTarget, RenderBufferLoadAction colorLoadAction, RenderBufferStoreAction colorStoreAction, RenderTargetIdentifier depthRenderTarget, RenderBufferLoadAction depthLoadAction, RenderBufferStoreAction depthStoreAction)
            : this(new[] { colorRenderTarget }, new[] { colorLoadAction }, new[] { colorStoreAction }, depthRenderTarget, depthLoadAction, depthStoreAction) { }
    }
}
