using System;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>One moment of a body: a local rotation per bone and the hips, measured in hip heights from the point between the feet.</summary>
    public sealed class Pose
    {
        public readonly Quaternion[] Q = new Quaternion[PoseBones.Count]; public Vector3 Hips;
        public Pose() { Reset(); }
        public void Reset() { for (int i = 0; i < Q.Length; i++) Q[i] = Quaternion.identity; Hips = Vector3.up; }
        public void Set(Pose p) { Array.Copy(p.Q, Q, Q.Length); Hips = p.Hips; }

        /// <summary>Start of a weighted sum; follow with Add and close with Finish.</summary>
        public void Clear() { Array.Clear(Q, 0, Q.Length); Hips = Vector3.zero; }
        public void Add(Pose p, float w)
        {
            Quaternion[] a = Q, b = p.Q;
            for (int i = 0; i < a.Length; i++)
            {
                Quaternion x = a[i], y = b[i]; float k = x.x * y.x + x.y * y.y + x.z * y.z + x.w * y.w < 0f ? -w : w;
                a[i] = new Quaternion(x.x + y.x * k, x.y + y.y * k, x.z + y.z * k, x.w + y.w * k);
            }
            Hips += p.Hips * w;
        }
        public void Finish(float total) { for (int i = 0; i < Q.Length; i++) Q[i] = PoseMath.Unit(Q[i]); if (total > 1e-5f) Hips *= 1f / total; }

        /// <summary>Moves this pose toward another by weight, bone by bone when a mask is given. The hips' place moves only without a mask.</summary>
        public void Blend(Pose p, float weight, float[] mask = null)
        {
            if (weight <= 0.0005f) return;
            for (int i = 0; i < Q.Length; i++) { float w = mask == null ? weight : weight * mask[i]; if (w > 0.0005f) Q[i] = PoseMath.Blend(Q[i], p.Q[i], w); }
            if (mask == null) Hips = Vector3.Lerp(Hips, p.Hips, weight);
        }
    }

    /// <summary>
    /// Hides the seam when the source of a pose changes. The new motion plays at once; what separates it from the old one, with the speed it had, dies
    /// away like a damped spring. Nothing is blended against a pose that no longer moves, so feet and hands keep their momentum.
    /// </summary>
    public sealed class PoseInertia
    {
        readonly Vector3[] _x = new Vector3[PoseBones.Count], _v = new Vector3[PoseBones.Count]; readonly Quaternion[] _last = new Quaternion[PoseBones.Count], _before = new Quaternion[PoseBones.Count];
        Vector3 _hx, _hv, _hLast, _hBefore; float _dt = 1f / 60f, _rest = 99f, _half = 0.1f; int _known;

        /// <summary>Seconds since the last change of source.</summary>
        public float Age => _rest;
        public void Forget() { _known = 0; _rest = 99f; }

        /// <summary>Call when the source changes, with the first pose of the new source, before Apply.</summary>
        public void Change(Pose next, float halfLife)
        {
            _half = Mathf.Max(0.01f, halfLife); if (_known == 0) return; _rest = 0f; float per = _known > 1 && _dt > 1e-4f ? 1f / _dt : 0f;
            for (int i = 0; i < _x.Length; i++)
            {
                _x[i] = PoseMath.Log(_last[i] * PoseMath.Conj(next.Q[i])); Vector3 v = PoseMath.Log(_last[i] * PoseMath.Conj(_before[i])) * per; float m = v.sqrMagnitude; if (m > 144f) v *= 12f / Mathf.Sqrt(m); _v[i] = v;
            }
            _hx = _hLast - next.Hips; _hv = Vector3.ClampMagnitude((_hLast - _hBefore) * per, 4f);
        }

        public void Apply(Pose p, float dt)
        {
            if (_known > 0 && _rest < _half * 9f)
            {
                _rest += dt; float y = 1.3862944f / _half, e = Mathf.Exp(-y * dt);
                for (int i = 0; i < _x.Length; i++)
                {
                    Vector3 x = _x[i], j = _v[i] + x * y; if (x.sqrMagnitude + j.sqrMagnitude * 0.001f < 1e-9f) continue;
                    _x[i] = x = (x + j * dt) * e; _v[i] = (_v[i] - j * (y * dt)) * e; p.Q[i] = PoseMath.Exp(x) * p.Q[i];
                }
                Vector3 h = _hv + _hx * y; _hx = (_hx + h * dt) * e; _hv = (_hv - h * (y * dt)) * e; p.Hips += _hx;
            }
            Array.Copy(_last, _before, _last.Length); Array.Copy(p.Q, _last, _last.Length); _hBefore = _hLast; _hLast = p.Hips; if (dt > 0f) _dt = dt; if (_known < 2) _known++;
        }
    }
}
