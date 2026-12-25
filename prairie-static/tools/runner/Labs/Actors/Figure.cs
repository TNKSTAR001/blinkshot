using System;
using UnityEngine;
using PrairieStatic.Game;
using PrairieStatic.Game.Actors;

namespace PrairieStatic.Runner.ActorsLab
{
    /// <summary>A model with a rig, drawn by the rasteriser.</summary>
    public sealed class Figure
    {
        public readonly ModelInstance Model; public readonly PersonRig Rig; readonly Mesh _bake = new Mesh(); static MaterialLibrary _materials; static ModelLibrary _models;
        public Figure(string name)
        {
            if (_models == null) { ShaderNames.Load(); _materials = new MaterialLibrary(); _models = new ModelLibrary(_materials); }
            Model = _models.Place(name, null) ?? throw new Exception("no model " + name); Rig = new PersonRig(Model.Asset); Rig.Bind(Model);
        }
        public void At(Vector3 place, float heading) => Model.Root.transform.SetPositionAndRotation(place, PoseMath.RotY(heading));
        public void Draw(Raster r, bool shadow = true, Func<string, bool> skip = null)
        {
            for (int i = 0; i < Model.Renderers.Length; i++)
            {
                Renderer x = Model.Renderers[i]; if (x == null || !x.enabled || !x.gameObject.activeInHierarchy) continue; if (skip != null && skip(Model.Asset.Nodes[i].Name)) continue; Vector3[] tint = null;
                if (x is SkinnedMeshRenderer s) { s.BakeMesh(_bake); r.Mesh(_bake, Matrix4x4.TRS(x.transform.position, x.transform.rotation, Vector3.one), tint == null ? null : k => tint[k], shadow); }
                else { var f = x.GetComponent<MeshFilter>(); if (f != null) r.Mesh(f.sharedMesh, x.transform.localToWorldMatrix, null, shadow); }
            }
        }
    }
}
