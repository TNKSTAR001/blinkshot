// Sample-rate kernels for the sound pipeline. Everything that is a feedback loop or a long sum of short things lives here;
// the rest is numpy. Built on demand by ck.py with the system C compiler. All buffers are double, mono unless noted.
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>

#define PI 3.14159265358979323846

static inline double cubic(double a, double b, double c, double d, double x)
{
    double c1 = 0.5 * (c - a), c2 = a - 2.5 * b + 2.0 * c - 0.5 * d, c3 = 0.5 * (d - a) + 1.5 * (b - c);
    return ((c3 * x + c2) * x + c1) * x + b;
}

// Adds grains from a bank to an interleaved buffer. t in samples (fractional), rate = playback speed, wrap = circular buffer.
void ps_scatter(double *out, int64_t n, int nch, const double *bank, const int64_t *off, const int64_t *len,
                const double *t, const int32_t *gi, const double *rate, const double *gl, const double *gr, int64_t ne, int wrap)
{
    for (int64_t e = 0; e < ne; e++)
    {
        const double *g = bank + off[gi[e]]; int64_t L = len[gi[e]]; double r = rate[e];
        int64_t i0 = (int64_t)ceil(t[e]); double pos = ((double)i0 - t[e]) * r;
        int64_t cnt = (int64_t)((double)(L - 1) / r) + 1; double al = gl[e], ar = gr[e];
        if (al == 0.0 && ar == 0.0) continue;
        int64_t i = i0;
        if (wrap) { i %= n; if (i < 0) i += n; }
        for (int64_t k = 0; k < cnt; k++, pos += r, i++)
        {
            int64_t p = (int64_t)pos; if (p >= L) break;
            if (wrap) { if (i >= n) i -= n; } else { if (i >= n) break; if (i < 0) continue; }
            double fr = pos - (double)p, v;
            if (r == 1.0 && fr == 0.0) v = g[p];
            else { double a = p > 0 ? g[p - 1] : 0.0, b = g[p], c = p + 1 < L ? g[p + 1] : 0.0, d = p + 2 < L ? g[p + 2] : 0.0; v = cubic(a, b, c, d, fr); }
            if (nch == 2) { out[2 * i] += al * v; out[2 * i + 1] += ar * v; } else out[i] += al * v;
        }
    }
}

// Sum of decaying partials, all starting at sample 0. sigma in 1/s, dphi = glide: f(t) = f * (1 + glide * exp(-t / tau)).
void ps_modes(double *out, int64_t n, const double *f, const double *sigma, const double *a, const double *ph, const double *glide, double tau, int nm, double sr)
{
    for (int m = 0; m < nm; m++)
    {
        double w = 2 * PI * f[m] / sr, dec = exp(-sigma[m] / sr), g = glide ? glide[m] : 0.0;
        if (w >= PI * 0.98 || a[m] == 0.0) continue;
        int64_t stop = n; if (sigma[m] > 0) { double s = sr * 13.8 / sigma[m]; if (s < (double)n) stop = (int64_t)s; }
        double zr = a[m] * cos(ph[m]), zi = a[m] * sin(ph[m]);
        if (g == 0.0)
        {
            double cr = dec * cos(w), ci = dec * sin(w);
            for (int64_t i = 0; i < stop; i++) { out[i] += zi; double x = zr * cr - zi * ci; zi = zr * ci + zi * cr; zr = x; }
        }
        else
        {
            double cr = 0, ci = 0;
            for (int64_t i = 0; i < stop; i++)
            {
                if ((i & 31) == 0) { double ww = w * (1.0 + g * exp(-(double)i / (tau * sr))); if (ww > PI * 0.98) ww = PI * 0.98; cr = dec * cos(ww); ci = dec * sin(ww); }
                out[i] += zi; double x = zr * cr - zi * ci; zi = zr * ci + zi * cr; zr = x;
            }
        }
    }
}

// Bank of driven resonators: y = sum a_m * resonator(exc). pitch (length n, may be NULL) scales every mode in time; damp likewise scales sigma.
void ps_resbank(const double *exc, double *out, int64_t n, const double *f, const double *sigma, const double *a, int nm, const double *pitch, const double *damp, double sr)
{
    for (int m = 0; m < nm; m++)
    {
        double w0 = 2 * PI * f[m] / sr, zr = 0, zi = 0, cr = 0, ci = 0; double am = a[m];
        if (w0 >= PI * 0.95 || am == 0.0) continue;
        if (!pitch && !damp) { double d = exp(-sigma[m] / sr); cr = d * cos(w0); ci = d * sin(w0); }
        for (int64_t i = 0; i < n; i++)
        {
            if ((pitch || damp) && (i & 15) == 0)
            {
                double w = w0 * (pitch ? pitch[i] : 1.0); if (w > PI * 0.95) w = PI * 0.95;
                double d = exp(-sigma[m] * (damp ? damp[i] : 1.0) / sr); cr = d * cos(w); ci = d * sin(w);
            }
            double x = zr * cr - zi * ci + am * exc[i]; zi = zr * ci + zi * cr; zr = x;
            out[i] += zi;
        }
    }
}

// Topology-preserving state-variable filter with per-sample cutoff and Q. mode 0 low, 1 band (peak gain 1), 2 high, 3 notch.
void ps_svf(const double *x, double *y, int64_t n, const double *fc, const double *q, int mode, double sr, double *state)
{
    double s1 = state ? state[0] : 0, s2 = state ? state[1] : 0;
    for (int64_t i = 0; i < n; i++)
    {
        double f = fc[i]; if (f > 0.49 * sr) f = 0.49 * sr; if (f < 1.0) f = 1.0;
        double g = tan(PI * f / sr), k = 1.0 / q[i], a1 = 1.0 / (1.0 + g * (g + k)), a2 = g * a1, a3 = g * a2;
        double v3 = x[i] - s2, v1 = a1 * s1 + a2 * v3, v2 = s2 + a2 * s1 + a3 * v3;
        s1 = 2 * v1 - s1; s2 = 2 * v2 - s2;
        y[i] = mode == 0 ? v2 : mode == 1 ? k * v1 : mode == 2 ? x[i] - k * v1 - v2 : x[i] - k * v1;
    }
    if (state) { state[0] = s1; state[1] = s2; }
}

// Envelope follower with separate rise and fall times (seconds). Two passes when wrap is set so the ends agree.
void ps_asym(const double *x, double *y, int64_t n, double up, double down, double sr, int wrap)
{
    double au = 1.0 - exp(-1.0 / (up * sr + 1e-9)), ad = 1.0 - exp(-1.0 / (down * sr + 1e-9)), s = x[0];
    for (int pass = 0; pass < (wrap ? 2 : 1); pass++)
        for (int64_t i = 0; i < n; i++) { double d = x[i] - s; s += d * (d > 0 ? au : ad); y[i] = s; }
}

// Look-ahead peak limiter: gain computed from the windowed maximum, linked across channels.
void ps_limit(double *x, int64_t n, int nch, double ceiling, int64_t look, double release, double sr, int wrap)
{
    double *pk = (double *)malloc(sizeof(double) * n), *g = (double *)malloc(sizeof(double) * n);
    for (int64_t i = 0; i < n; i++) { double m = 0; for (int c = 0; c < nch; c++) { double v = fabs(x[i * nch + c]); if (v > m) m = v; } pk[i] = m > ceiling ? ceiling / m : 1.0; }
    // sliding minimum over [i, i + look]
    int64_t *dq = (int64_t *)malloc(sizeof(int64_t) * (n + 2 * look + 4)); int64_t h = 0, tl = 0;
    int64_t total = wrap ? n + look : n;
    for (int64_t j = 0; j < total + look; j++)
    {
        double v = j < n ? pk[j] : (wrap ? pk[j % n] : 1.0);
        while (tl > h) { int64_t b = dq[tl - 1]; double bv = b < n ? pk[b] : (wrap ? pk[b % n] : 1.0); if (bv >= v) tl--; else break; }
        dq[tl++] = j;
        int64_t i = j - look; while (tl > h && dq[h] < i) h++;
        if (i >= 0 && i < n) { int64_t b = dq[h]; g[i] = b < n ? pk[b] : (wrap ? pk[b % n] : 1.0); }
    }
    double rel = 1.0 - exp(-1.0 / (release * sr)), s = 1.0; double att = 1.0 - exp(-4.0 / (double)look);
    for (int pass = 0; pass < (wrap ? 2 : 1); pass++)
        for (int64_t i = 0; i < n; i++)
        {
            double d = g[i] - s; s += d * (d < 0 ? att : rel); double k = s < g[i] ? s : s;
            if (pass == (wrap ? 1 : 0)) for (int c = 0; c < nch; c++) x[i * nch + c] *= k;
        }
    free(pk); free(g); free(dq);
}

// N-waves (shock, linear fall, shock) of given duration summed at fractional times. rise = shock thickness in samples.
void ps_nwaves(double *out, int64_t n, const double *t0, const double *dur, const double *amp, const double *rise, int64_t ne)
{
    for (int64_t e = 0; e < ne; e++)
    {
        double T = dur[e], r = rise[e], a = amp[e]; int64_t i0 = (int64_t)floor(t0[e] - 4 * r), i1 = (int64_t)ceil(t0[e] + T + 4 * r);
        if (i1 < 0 || i0 >= n) continue; if (i0 < 0) i0 = 0; if (i1 > n) i1 = n;
        for (int64_t i = i0; i < i1; i++)
        {
            double x = (double)i - t0[e];
            double s1 = 0.5 * (1 + tanh(x / r)), s2 = 0.5 * (1 + tanh((x - T) / r));
            out[i] += a * (s1 - s2) * (1.0 - 2.0 * x / T);
        }
    }
}

// Friction-driven resonator bank (LuGre bristle friction against a set of modes), 4x oversampled.
// vb = sliding speed (m/s), fn = normal force (N). Output = summed modal velocity. A stick-slip creak or squeal emerges from the parameters.
void ps_friction(double *out, int64_t n, const double *vb, const double *fn, const double *f, const double *zeta, const double *mass, const double *phi, int nm,
                 double mus, double muc, double vs, double sig0, double sig1, double sig2, const double *rough, double sr)
{
    const int OS = 4; double dt = 1.0 / (sr * OS), z = 0; double *q = (double *)calloc(nm, sizeof(double)), *v = (double *)calloc(nm, sizeof(double));
    for (int64_t i = 0; i < n; i++)
    {
        double acc = 0;
        for (int o = 0; o < OS; o++)
        {
            double vm = 0; for (int m = 0; m < nm; m++) vm += phi[m] * v[m];
            double vr = vb[i] - vm, N = fn[i] * (1.0 + rough[i]); if (N < 0) N = 0;
            double g = (muc + (mus - muc) * exp(-(vr / vs) * (vr / vs))) * N + 1e-9;
            double dz = vr - sig0 * fabs(vr) * z / g;
            // implicit-ish update keeps the stiff bristle stable
            double zn = (z + dt * vr) / (1.0 + dt * sig0 * fabs(vr) / g); dz = (zn - z) / dt; z = zn;
            double F = sig0 * z + sig1 * dz + sig2 * vr;
            for (int m = 0; m < nm; m++)
            {
                double w = 2 * PI * f[m]; double a = (phi[m] * F) / mass[m] - 2 * zeta[m] * w * v[m] - w * w * q[m];
                v[m] += dt * a; q[m] += dt * v[m];
            }
            acc += vm;
        }
        out[i] = acc / OS;
    }
    free(q); free(v);
}

// Reads x at a time-varying position (samples), cubic. wrap = circular source.
void ps_varispeed(const double *x, int64_t n, const double *pos, double *y, int64_t m, int wrap)
{
    for (int64_t i = 0; i < m; i++)
    {
        double p = pos[i]; if (wrap) { p = fmod(p, (double)n); if (p < 0) p += n; }
        int64_t k = (int64_t)floor(p); double fr = p - (double)k; double s[4];
        for (int j = -1; j <= 2; j++) { int64_t q = k + j; if (wrap) { q %= n; if (q < 0) q += n; s[j + 1] = x[q]; } else s[j + 1] = (q >= 0 && q < n) ? x[q] : 0.0; }
        y[i] = cubic(s[0], s[1], s[2], s[3], fr);
    }
}

// Circular linear upsampling of a control curve (m points over the loop) to n samples; mul != NULL multiplies and adds: out += mul * env.
void ps_upenv(const double *env, int64_t m, double *out, int64_t n, const double *mul)
{
    double step = (double)m / (double)n;
    for (int64_t i = 0; i < n; i++)
    {
        double p = (double)i * step; int64_t k = (int64_t)p; double u = p - (double)k; double a = env[k], b = env[k + 1 < m ? k + 1 : 0];
        double v = a + (b - a) * u; if (mul) out[i] += mul[i] * v; else out[i] = v;
    }
}
