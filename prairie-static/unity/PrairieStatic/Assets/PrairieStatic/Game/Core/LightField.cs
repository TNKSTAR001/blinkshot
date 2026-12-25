using System;
using PrairieStatic.Game.Rendering;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>A lamp, a fire or an arc. Colour is luminous intensity in scene units at 1 m; falls off with distance squared, windowed to Range.</summary>
    public struct LocalLight
    {
        public Vector3 Position; public Color Color; public float Range;
        /// <summary>Spot direction and cosines of the inner and outer half angles. OuterCos of -1 or less is a point light.</summary>
        public Vector3 Direction; public float InnerCos, OuterCos;
        /// <summary>Multiplies the ranking, for lights that must not drop out (the player's own headlamps).</summary>
        public float Importance;
        public static LocalLight Point(Vector3 position, Color color, float range) => new LocalLight { Position = position, Color = color, Range = range, Direction = Vector3.up, InnerCos = -1f, OuterCos = -2f, Importance = 1f };
        public static LocalLight Spot(Vector3 position, Vector3 direction, Color color, float range, float innerDeg, float outerDeg) => new LocalLight
        {
            Position = position, Direction = direction.normalized, Color = color, Range = range, InnerCos = Mathf.Cos(innerDeg * Mathf.Deg2Rad), OuterCos = Mathf.Cos(outerDeg * Mathf.Deg2Rad), Importance = 1f
        };
    }

    /// <summary>
    /// Collects the frame's small lights and keeps the ones that matter most at the camera. GameApp calls Begin before the views run (with last
    /// frame's camera) and Upload after them; views call Submit during Frame. Lightning uses its own four slots because it reaches kilometres.
    /// </summary>
    public sealed class LightField
    {
        public const int MaxLights = 16, MaxFlashes = 4;
        readonly LocalLight[] _best = new LocalLight[MaxLights]; readonly float[] _score = new float[MaxLights]; int _count, _limit = MaxLights;
        readonly Vector4[] _posRange = new Vector4[MaxLights], _colorInner = new Vector4[MaxLights], _dirOuter = new Vector4[MaxLights];
        readonly Vector4[] _flashPos = new Vector4[MaxFlashes], _flashColor = new Vector4[MaxFlashes]; int _flashes;
        Vector3 _camera;

        public int Count => _count;
        public LocalLight this[int i] => _best[i];

        public void Begin(Vector3 camera, int limit) { _camera = camera; _limit = Mathf.Clamp(limit, 0, MaxLights); _count = 0; _flashes = 0; }

        public void Submit(in LocalLight l)
        {
            float power = Mathf.Max(l.Color.r, Mathf.Max(l.Color.g, l.Color.b)); if (!(power > 1e-5f) || !(l.Range > 0.01f) || _limit == 0) return;
            // Rank by the brightness of what the lamp lights up, seen from here. The +4 keeps nearby dim lamps from beating everything.
            float d = Mathf.Max(0f, Vector3.Distance(l.Position, _camera) - l.Range * 0.5f), score = power * Mathf.Max(0.01f, l.Importance) * l.Range / (d * d + 4f);
            int at = _count; if (_count == _limit) { if (score <= _score[_limit - 1]) return; at = _limit - 1; } else _count++;
            while (at > 0 && _score[at - 1] < score) { _score[at] = _score[at - 1]; _best[at] = _best[at - 1]; at--; }
            _score[at] = score; _best[at] = l;
        }

        /// <summary>Brief far-reaching light from a lightning channel. Colour is irradiance at 1 km.</summary>
        public void SubmitFlash(Vector3 position, Color color, float range)
        {
            if (_flashes >= MaxFlashes) return;
            _flashPos[_flashes] = new Vector4(position.x, position.y, position.z, Mathf.Max(1f, range)); _flashColor[_flashes++] = new Vector4(color.r, color.g, color.b, 0f);
        }

        public void Upload()
        {
            for (int i = 0; i < MaxLights; i++)
            {
                if (i < _count)
                {
                    LocalLight l = _best[i]; _posRange[i] = new Vector4(l.Position.x, l.Position.y, l.Position.z, l.Range); _colorInner[i] = new Vector4(l.Color.r, l.Color.g, l.Color.b, l.InnerCos);
                    _dirOuter[i] = new Vector4(l.Direction.x, l.Direction.y, l.Direction.z, l.OuterCos);
                }
                else { _posRange[i] = new Vector4(0f, -1e6f, 0f, 0.01f); _colorInner[i] = Vector4.zero; _dirOuter[i] = new Vector4(0f, 1f, 0f, -2f); }
            }
            Shader.SetGlobalVectorArray(PsGlobals.LightPosRange, _posRange); Shader.SetGlobalVectorArray(PsGlobals.LightColorInner, _colorInner); Shader.SetGlobalVectorArray(PsGlobals.LightDirOuter, _dirOuter); Shader.SetGlobalInteger(PsGlobals.LightCount, _count);
            for (int i = _flashes; i < MaxFlashes; i++) { _flashPos[i] = new Vector4(0f, -1e6f, 0f, 1f); _flashColor[i] = Vector4.zero; }
            Shader.SetGlobalVectorArray(PsGlobals.FlashPosRange, _flashPos); Shader.SetGlobalVectorArray(PsGlobals.FlashColor, _flashColor); Shader.SetGlobalInteger(PsGlobals.FlashCount, _flashes);
        }
    }
}
