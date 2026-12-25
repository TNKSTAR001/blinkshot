using System;
using System.Collections.Generic;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public class Renderer : Component
    {
        /// <summary>Every renderer the pipeline has to consider. Order is arbitrary.</summary>
        internal static readonly List<Renderer> Live = new List<Renderer>(1024); int liveIndex = -1;

        bool on = true; Material[] mats = Array.Empty<Material>(); PropertySheet block; PropertySheet[] slotBlocks;
        Bounds worldBox, localOverride; bool hasLocalOverride; int boxVersion = -1; internal int boxSource;
        internal int lastVisibleFrame = -10;
        /// <summary>Per-renderer state of the backend.</summary>
        internal object gpu;

        internal override bool SelfEnabled => on;
        internal override void OnLive() { liveIndex = Live.Count; Live.Add(this); }
        internal override void OnNotLive()
        {
            int last = Live.Count - 1; var moved = Live[last]; Live[liveIndex] = moved; moved.liveIndex = liveIndex; Live.RemoveAt(last); liveIndex = -1;
        }
        internal override void ReleaseResources() { GraphicsBackend.Current?.Release(this); gpu = null; }

        public bool enabled { get => on; set { if (on == value) return; on = value; if (!destroyed) RefreshLive(); } }
        public bool isVisible => Time.frameCount - lastVisibleFrame <= 1;
        public ShadowCastingMode shadowCastingMode { get; set; } = ShadowCastingMode.On;
        public bool receiveShadows { get; set; } = true;
        public bool forceRenderingOff { get; set; }
        public bool staticShadowCaster { get; set; }
        public MotionVectorGenerationMode motionVectorGenerationMode { get; set; } = MotionVectorGenerationMode.Object;
        public LightProbeUsage lightProbeUsage { get; set; } = LightProbeUsage.BlendProbes;
        public ReflectionProbeUsage reflectionProbeUsage { get; set; } = ReflectionProbeUsage.BlendProbes;
        public uint renderingLayerMask { get; set; } = 1;
        public int rendererPriority { get; set; }
        public int sortingOrder { get; set; }
        public int sortingLayerID { get; set; }
        public string sortingLayerName { get; set; } = "Default";
        public bool allowOcclusionWhenDynamic { get; set; } = true;

        /// <summary>Bounds of the geometry in the space of <see cref="BoundsSpace"/>.</summary>
        internal virtual Bounds NaturalBounds => default;
        internal virtual Transform BoundsSpace => go.tr;
        /// <summary>Changes when the natural bounds may have changed.</summary>
        internal virtual int BoundsVersion => 0;
        public Bounds localBounds { get => hasLocalOverride ? localOverride : NaturalBounds; set { localOverride = value; hasLocalOverride = true; boxVersion = -1; } }
        public void ResetLocalBounds() { hasLocalOverride = false; boxVersion = -1; }
        public Bounds bounds
        {
            get { ThrowIfDestroyed(); return WorldBounds; }
            set { worldBox = value; boxVersion = int.MinValue; }
        }
        public void ResetBounds() => boxVersion = -1;
        internal ref readonly Bounds WorldBounds
        {
            get
            {
                // int.MinValue marks a box the game set by hand; it stays until ResetBounds.
                if (boxVersion == int.MinValue) return ref worldBox; var space = BoundsSpace; int v = space.version & int.MaxValue, source = BoundsVersion; if (v == boxVersion && source == boxSource) return ref worldBox;
                worldBox = Bounds.Transform(localBounds, space.LocalToWorld); boxVersion = v; boxSource = source; return ref worldBox;
            }
        }
        public Matrix4x4 localToWorldMatrix => transform.localToWorldMatrix;
        public Matrix4x4 worldToLocalMatrix => transform.worldToLocalMatrix;

        internal Material[] MaterialsRaw => mats;
        public Material sharedMaterial { get => mats.Length > 0 ? mats[0] : null; set { if (mats.Length == 0) mats = new Material[1]; mats[0] = value; } }
        public Material[] sharedMaterials { get => (Material[])mats.Clone(); set => mats = value == null ? Array.Empty<Material>() : (Material[])value.Clone(); }
        public void GetSharedMaterials(List<Material> m) { m.Clear(); m.AddRange(mats); }
        public void SetSharedMaterials(List<Material> materials) => mats = materials.ToArray();
        /// <summary>The first access makes a private copy of the shared material, which the caller then owns.</summary>
        public Material material { get { if (mats.Length == 0) return null; Own(0); return mats[0]; } set => sharedMaterial = value; }
        public Material[] materials { get { for (int i = 0; i < mats.Length; i++) Own(i); return (Material[])mats.Clone(); } set => sharedMaterials = value; }
        public void GetMaterials(List<Material> m) { m.Clear(); m.AddRange(materials); }
        public void SetMaterials(List<Material> materials) => SetSharedMaterials(materials);
        HashSet<Material> owned;
        void Own(int i) { if (IsNull(mats[i]) || owned != null && owned.Contains(mats[i])) return; string n = mats[i].name; mats[i] = new Material(mats[i]) { name = n + " (Instance)" }; (owned ??= new HashSet<Material>()).Add(mats[i]); }

        internal PropertySheet BlockFor(int slot) => slotBlocks != null && slot < slotBlocks.Length && slotBlocks[slot] != null ? slotBlocks[slot] : block;
        public bool HasPropertyBlock() => block != null || slotBlocks != null;
        /// <summary>Copies the block. Null removes it.</summary>
        public void SetPropertyBlock(MaterialPropertyBlock properties)
        {
            if (properties == null || properties.isEmpty) { block = null; return; } (block ??= new PropertySheet()).CopyFrom(properties.sheet);
        }
        public void SetPropertyBlock(MaterialPropertyBlock properties, int materialIndex)
        {
            if (properties == null || properties.isEmpty) { if (slotBlocks != null && materialIndex < slotBlocks.Length) slotBlocks[materialIndex] = null; return; }
            if (slotBlocks == null || slotBlocks.Length <= materialIndex) Array.Resize(ref slotBlocks, Math.Max(materialIndex + 1, mats.Length)); (slotBlocks[materialIndex] ??= new PropertySheet()).CopyFrom(properties.sheet);
        }
        public void GetPropertyBlock(MaterialPropertyBlock properties) { if (block != null) properties.sheet.CopyFrom(block); else properties.Clear(); }
        public void GetPropertyBlock(MaterialPropertyBlock properties, int materialIndex) { if (slotBlocks != null && materialIndex < slotBlocks.Length && slotBlocks[materialIndex] != null) properties.sheet.CopyFrom(slotBlocks[materialIndex]); else properties.Clear(); }

        internal override void CopyTo(Component target, Cloner.Map map)
        {
            var r = (Renderer)target; r.mats = (Material[])mats.Clone(); r.enabled = on; r.shadowCastingMode = shadowCastingMode; r.receiveShadows = receiveShadows; r.forceRenderingOff = forceRenderingOff; r.sortingOrder = sortingOrder; r.renderingLayerMask = renderingLayerMask; r.rendererPriority = rendererPriority;
            r.localOverride = localOverride; r.hasLocalOverride = hasLocalOverride; if (block != null) { r.block = new PropertySheet(); r.block.CopyFrom(block); }
        }
    }

    [RequireComponent(typeof(Transform))]
    public sealed class MeshFilter : Component
    {
        Mesh shared; bool own;
        public Mesh sharedMesh { get => shared; set { shared = value; own = false; } }
        /// <summary>The first access copies the shared mesh; the copy belongs to this filter.</summary>
        public Mesh mesh
        {
            get { if (!own) { shared = IsNull(shared) ? new Mesh() : (Mesh)Instantiate((Object)shared); shared.name = shared.name.Replace("(Clone)", " Instance"); own = true; } return shared; }
            set { shared = value; own = true; }
        }
        internal override void CopyTo(Component target, Cloner.Map map) => ((MeshFilter)target).shared = shared;
    }

    [RequireComponent(typeof(Transform))]
    public class MeshRenderer : Renderer
    {
        MeshFilter filter;
        internal Mesh Mesh { get { if (IsNull(filter) || filter.go != go) filter = go.GetComponent<MeshFilter>(); return IsNull(filter) || IsNull(filter.sharedMesh) ? null : filter.sharedMesh; } }
        internal override Bounds NaturalBounds => Mesh?.bounds ?? default;
        internal override int BoundsVersion { get { var m = Mesh; return ReferenceEquals(m, null) ? 0 : m.vertexVersion * 31 + m.indexVersion * 7 + m.GetInstanceID() * 65599 + m.bounds.GetHashCode(); } }
        public Mesh additionalVertexStreams { get; set; }
        public int subMeshStartIndex => 0;
    }

    /// <summary>
    /// Skinned on the CPU. Vertices are written relative to the root bone's position and rotation, so the object matrix carries no scale and
    /// local bounds mean what they mean in Unity.
    /// </summary>
    [RequireComponent(typeof(Transform))]
    public class SkinnedMeshRenderer : Renderer
    {
        Transform[] boneList = Array.Empty<Transform>(); Transform rootT;
        public Mesh sharedMesh { get; set; }
        public Transform rootBone { get => rootT; set { rootT = value; ResetBounds(); } }
        public Transform[] bones { get => (Transform[])boneList.Clone(); set => boneList = value == null ? Array.Empty<Transform>() : (Transform[])value.Clone(); }
        internal Transform[] BonesRaw => boneList;
        public SkinQuality quality { get; set; } = SkinQuality.Auto;
        public bool updateWhenOffscreen { get; set; }
        public bool forceMatrixRecalculationPerRender { get; set; }
        public bool skinnedMotionVectors { get; set; } = true;
        internal override Transform BoundsSpace => IsNull(rootT) ? go.tr : rootT;
        internal override Bounds NaturalBounds => IsNull(sharedMesh) ? default : sharedMesh.bounds;
        internal override int BoundsVersion => IsNull(sharedMesh) ? 0 : sharedMesh.vertexVersion + sharedMesh.GetInstanceID() * 65599;
        /// <summary>Morph targets are not supported by the runner.</summary>
        public float GetBlendShapeWeight(int index) => 0f;
        public void SetBlendShapeWeight(int index, float value) { }
        /// <summary>World transform of the space that skinned vertices are expressed in.</summary>
        internal Matrix4x4 SkinSpace { get { var t = BoundsSpace; return Matrix4x4.TRS(t.position, t.rotation, Vector3.one); } }

        public void BakeMesh(Mesh mesh) => BakeMesh(mesh, false);
        /// <summary>Freezes the pose into a mesh in this object's space, without its scale unless asked for.</summary>
        public void BakeMesh(Mesh mesh, bool useScale)
        {
            if (IsNull(sharedMesh)) { mesh.Clear(); return; } Matrix4x4 space = useScale ? go.tr.localToWorldMatrix : Matrix4x4.TRS(go.tr.position, go.tr.rotation, Vector3.one); Skinning.Bake(this, space, mesh);
        }
        internal override void CopyTo(Component target, Cloner.Map map)
        {
            base.CopyTo(target, map); var s = (SkinnedMeshRenderer)target; s.sharedMesh = sharedMesh; s.quality = quality; s.updateWhenOffscreen = updateWhenOffscreen; s.rootBone = map.Get(rootT); s.boneList = Array.ConvertAll(boneList, map.Get);
        }
    }
}
