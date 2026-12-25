using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// Everything that grows: wheat, stubble, milo, pasture and roadside grass, trees and shrubs. Where a plant stands, how the wind bends it and what a tornado, hail or fire has done
    /// to it all come from the simulation, through the land textures or straight from TreeState; this view only decides what is worth drawing.
    /// </summary>
    public sealed class Vegetation : IGameView
    {
        GameContext _g; PlantLand _land; CropField _crop; Quality _quality; float _lean;

        public string Name => "Vegetation"; public int Order => 31;
        /// <summary>For the cost report: triangles and draw calls sent this frame, not counting shadow and depth passes.</summary>
        public int Triangles => _crop?.Triangles ?? 0; public int Draws => _crop?.Draws ?? 0;

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; _quality = g.Quality; _land = new PlantLand(g.Sim.District, g.Sim.Terrain); _crop = new CropField(_land); yield return 0.02f;
            for (IEnumerator<float> s = _crop.Build(_quality); s.MoveNext();) yield return 0.02f + 0.5f * s.Current; yield return 1f;
        }

        public void OnEvent(in SimEvent e) { }

        public void Frame(in FrameInfo f)
        {
            if (_quality != _g.Quality) { _quality = _g.Quality; _crop.SetQuality(_quality); }
            Camera c = _g.Camera; var view = PlantView.From(_g.View, c != null ? c.aspect : 19.5f / 9f, c != null ? c.pixelHeight : 1080);
            // How far plants lean out of their square: from the wind at the eye, with room for the gusts between here and there.
            Vec3 w = _g.Sim.Weather.SampleWind(Conv.S(view.Eye), 2f, f.Time); float speed = Mathf.Sqrt(w.X * w.X + w.Z * w.Z) * 1.5f, p = speed * speed / 361f; _lean = Mathf.Lerp(_lean, 1.25f * p / (1f + p), 0.1f);
            _crop.Frame(view, _lean);
        }

        public void Teardown() { _crop?.Release(); _crop = null; }

        internal static Material NewMaterial(string shader) => new Material(Shader.Find("PrairieStatic/" + shader)) { name = shader, enableInstancing = true };
    }
}
