/* Small ray caster for the prop pipeline: occlusion, rain shelter and quick previews. Built by rt.py, no dependencies.
   Triangles are double-sided. Positions are floats in metres. */
#include <math.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <omp.h>

typedef struct { float lo[3], hi[3]; int32_t first, count; } Node;            /* count > 0: leaf over tris[first..]; else children first, first + 1 */
typedef struct { Node *node; float *tri; int32_t *id; int32_t nodes, tris; } Bvh; /* tri: v0, e1, e2 */
typedef struct { float lo[3], hi[3], c[3]; int32_t id; } Prim;

static inline float mn(float a, float b) { return a < b ? a : b; }
static inline float mx(float a, float b) { return a > b ? a : b; }
static float area(const float *lo, const float *hi) { float x = hi[0] - lo[0], y = hi[1] - lo[1], z = hi[2] - lo[2]; return x * y + y * z + z * x; }

static void split(Bvh *b, Prim *p, int at, int first, int count)
{
    Node *n = &b->node[at]; float clo[3] = {1e30f, 1e30f, 1e30f}, chi[3] = {-1e30f, -1e30f, -1e30f};
    for (int k = 0; k < 3; k++) { n->lo[k] = 1e30f; n->hi[k] = -1e30f; }
    for (int i = first; i < first + count; i++) for (int k = 0; k < 3; k++) { n->lo[k] = mn(n->lo[k], p[i].lo[k]); n->hi[k] = mx(n->hi[k], p[i].hi[k]); clo[k] = mn(clo[k], p[i].c[k]); chi[k] = mx(chi[k], p[i].c[k]); }
    n->first = first; n->count = count; if (count <= 3) return;
    float best = 1e30f; int axis = -1, cut = 0; enum { B = 16 };
    for (int k = 0; k < 3; k++)
    {
        float w = chi[k] - clo[k]; if (w < 1e-7f) continue; float lo[B][3], hi[B][3]; int c[B] = {0}; for (int i = 0; i < B; i++) for (int j = 0; j < 3; j++) { lo[i][j] = 1e30f; hi[i][j] = -1e30f; }
        for (int i = first; i < first + count; i++) { int q = (int)((p[i].c[k] - clo[k]) / w * B); q = q >= B ? B - 1 : q; c[q]++; for (int j = 0; j < 3; j++) { lo[q][j] = mn(lo[q][j], p[i].lo[j]); hi[q][j] = mx(hi[q][j], p[i].hi[j]); } }
        float ra[B]; int rc[B]; float l[3] = {1e30f, 1e30f, 1e30f}, h[3] = {-1e30f, -1e30f, -1e30f}; int s = 0;
        for (int i = B - 1; i > 0; i--) { s += c[i]; for (int j = 0; j < 3; j++) { l[j] = mn(l[j], lo[i][j]); h[j] = mx(h[j], hi[i][j]); } ra[i] = s ? area(l, h) : 0; rc[i] = s; }
        for (int j = 0; j < 3; j++) { l[j] = 1e30f; h[j] = -1e30f; } s = 0;
        for (int i = 0; i < B - 1; i++) { s += c[i]; for (int j = 0; j < 3; j++) { l[j] = mn(l[j], lo[i][j]); h[j] = mx(h[j], hi[i][j]); } if (!s || !rc[i + 1]) continue; float cost = area(l, h) * s + ra[i + 1] * rc[i + 1]; if (cost < best) { best = cost; axis = k; cut = i; } }
    }
    if (axis < 0 || (best >= area(n->lo, n->hi) * count && count <= 8)) return;
    float w = chi[axis] - clo[axis]; int i = first, j = first + count - 1;
    while (i <= j) { int q = (int)((p[i].c[axis] - clo[axis]) / w * B); q = q >= B ? B - 1 : q; if (q <= cut) i++; else { Prim t = p[i]; p[i] = p[j]; p[j] = t; j--; } }
    int left = i - first; if (left == 0 || left == count) return;
    int kid = b->nodes; b->nodes += 2; n->first = kid; n->count = 0; split(b, p, kid, first, left); split(b, p, kid + 1, first + left, count - left);
}

void *rt_build(int nt, const float *t9)
{
    Bvh *b = calloc(1, sizeof *b); b->tris = nt; b->node = malloc(sizeof(Node) * (2 * (size_t)nt + 2)); b->tri = malloc(sizeof(float) * 9 * (size_t)(nt + 1)); b->id = malloc(sizeof(int32_t) * (size_t)(nt + 1)); Prim *p = malloc(sizeof(Prim) * (size_t)(nt + 1));
    for (int i = 0; i < nt; i++) { const float *t = t9 + 9 * i; p[i].id = i; for (int k = 0; k < 3; k++) { p[i].lo[k] = mn(t[k], mn(t[3 + k], t[6 + k])); p[i].hi[k] = mx(t[k], mx(t[3 + k], t[6 + k])); p[i].c[k] = 0.5f * (p[i].lo[k] + p[i].hi[k]); } }
    b->nodes = 1; if (nt) split(b, p, 0, 0, nt); else { memset(b->node, 0, sizeof(Node)); b->node[0].count = 0; b->nodes = 0; }
    for (int i = 0; i < nt; i++) { const float *t = t9 + 9 * p[i].id; b->id[i] = p[i].id; for (int k = 0; k < 3; k++) { b->tri[9 * i + k] = t[k]; b->tri[9 * i + 3 + k] = t[3 + k] - t[k]; b->tri[9 * i + 6 + k] = t[6 + k] - t[k]; } }
    free(p); return b;
}
void rt_free(void *h) { Bvh *b = h; if (!b) return; free(b->node); free(b->tri); free(b->id); free(b); }

/* closest hit; any = 1 returns at the first one */
static int cast(const Bvh *b, const float *o, const float *d, float t0, float t1, int any, float *ht, float *hu, float *hv)
{
    if (!b->nodes) return -1; float inv[3]; for (int k = 0; k < 3; k++) inv[k] = 1.0f / (fabsf(d[k]) < 1e-9f ? (d[k] < 0 ? -1e-9f : 1e-9f) : d[k]);
    int stack[64], sp = 0, hit = -1; stack[sp++] = 0;
    while (sp)
    {
        const Node *n = &b->node[stack[--sp]]; float a = t0, c = t1;
        for (int k = 0; k < 3; k++) { float x = (n->lo[k] - o[k]) * inv[k], y = (n->hi[k] - o[k]) * inv[k]; a = mx(a, mn(x, y)); c = mn(c, mx(x, y)); }
        if (a > c * 1.0000004f) continue;
        if (!n->count) { int near = d[0] * (b->node[n->first + 1].lo[0] - b->node[n->first].lo[0]) + d[1] * (b->node[n->first + 1].lo[1] - b->node[n->first].lo[1]) + d[2] * (b->node[n->first + 1].lo[2] - b->node[n->first].lo[2]) >= 0 ? 0 : 1; if (sp < 62) { stack[sp++] = n->first + 1 - near; stack[sp++] = n->first + near; } continue; }
        for (int i = n->first; i < n->first + n->count; i++)
        {
            const float *t = b->tri + 9 * i, *e1 = t + 3, *e2 = t + 6; float p[3] = {d[1] * e2[2] - d[2] * e2[1], d[2] * e2[0] - d[0] * e2[2], d[0] * e2[1] - d[1] * e2[0]}, det = e1[0] * p[0] + e1[1] * p[1] + e1[2] * p[2];
            if (fabsf(det) < 1e-14f) continue; float f = 1.0f / det, s[3] = {o[0] - t[0], o[1] - t[1], o[2] - t[2]}, u = f * (s[0] * p[0] + s[1] * p[1] + s[2] * p[2]); if (u < -1e-6f || u > 1.000001f) continue;
            float q[3] = {s[1] * e1[2] - s[2] * e1[1], s[2] * e1[0] - s[0] * e1[2], s[0] * e1[1] - s[1] * e1[0]}, v = f * (d[0] * q[0] + d[1] * q[1] + d[2] * q[2]); if (v < -1e-6f || u + v > 1.000002f) continue;
            float r = f * (e2[0] * q[0] + e2[1] * q[1] + e2[2] * q[2]); if (r <= t0 || r >= t1) continue; t1 = r; hit = b->id[i]; if (hu) { *hu = u; *hv = v; } if (any) { *ht = r; return hit; }
        }
    }
    *ht = t1; return hit;
}

void rt_trace(void *h, int n, const float *o, const float *d, const float *t0, const float *t1, int any, float *t, int32_t *id, float *uv, int threads)
{
#pragma omp parallel for schedule(dynamic, 512) num_threads(threads)
    for (int i = 0; i < n; i++) { float u = 0, v = 0; id[i] = cast(h, o + 3 * i, d + 3 * i, t0[i], t1[i], any, &t[i], &u, &v); if (uv) { uv[2 * i] = u; uv[2 * i + 1] = v; } }
}

static inline uint32_t rnd(uint32_t *s) { uint32_t x = *s; x ^= x << 13; x ^= x >> 17; x ^= x << 5; return *s = x; }
static inline float rf(uint32_t *s) { return (rnd(s) >> 8) * (1.0f / 16777216.0f); }

/* Cosine-weighted visibility around each normal. Hits fade out toward t1. The ground plane y = gy counts with weight gw. Returns 1 for open. */
void rt_ao(void *h, int n, const float *p, const float *nrm, int rays, float t0, float t1, float gy, float gw, float *out, int threads)
{
#pragma omp parallel for schedule(dynamic, 256) num_threads(threads)
    for (int i = 0; i < n; i++)
    {
        const float *N = nrm + 3 * i; uint32_t s = 2654435761u * (uint32_t)(i + 1) ^ 0x9E3779B9u; if (!s) s = 1; float a[3] = {0, 0, 0}; a[fabsf(N[0]) < 0.6f ? 0 : 1] = 1; float X[3] = {a[1] * N[2] - a[2] * N[1], a[2] * N[0] - a[0] * N[2], a[0] * N[1] - a[1] * N[0]}, l = 1.0f / sqrtf(X[0] * X[0] + X[1] * X[1] + X[2] * X[2] + 1e-20f);
        for (int k = 0; k < 3; k++) X[k] *= l; float Y[3] = {N[1] * X[2] - N[2] * X[1], N[2] * X[0] - N[0] * X[2], N[0] * X[1] - N[1] * X[0]}, o[3], acc = 0, spin = rf(&s); for (int k = 0; k < 3; k++) o[k] = p[3 * i + k] + N[k] * 0.0012f;
        for (int r = 0; r < rays; r++)
        {
            float u = (r + rf(&s)) / rays, f = 6.2831853f * (r * 0.61803399f + spin), c = sqrtf(1 - u), q = sqrtf(u), d[3], t; for (int k = 0; k < 3; k++) d[k] = X[k] * q * cosf(f) + Y[k] * q * sinf(f) + N[k] * c; float block = 0;
            if (cast(h, o, d, t0, t1, 0, &t, 0, 0) >= 0) { float w = t / t1; block = 1 - w * w; }
            if (gw > 0 && d[1] < -1e-4f) { float g = (gy - o[1]) / d[1]; if (g > 0 && g < t1 && g >= t0) { float w = g / t1; block = mx(block, gw * (1 - w * w)); } }
            acc += block;
        }
        out[i] = 1 - acc / rays;
    }
}

/* Share of a cone about the vertical that is open to the sky: how much falling, wind-slanted rain can arrive. */
void rt_rain(void *h, int n, const float *p, const float *nrm, int rays, float half_deg, float *out, int threads)
{
    float cm = cosf(half_deg * 0.0174532925f);
#pragma omp parallel for schedule(dynamic, 256) num_threads(threads)
    for (int i = 0; i < n; i++)
    {
        const float *N = nrm + 3 * i; uint32_t s = 2246822519u * (uint32_t)(i + 7) | 1u; float o[3], acc = 0; for (int k = 0; k < 3; k++) o[k] = p[3 * i + k] + N[k] * 0.003f;
        for (int r = 0; r < rays; r++) { float c = 1 - (1 - cm) * (r + rf(&s)) / rays, q = sqrtf(1 - c * c), f = 6.2831853f * (r * 0.61803399f + rf(&s) * 0.1f), d[3] = {q * cosf(f), c, q * sinf(f)}, t, nd = d[0] * N[0] + d[1] * N[1] + d[2] * N[2]; if (nd <= 0) continue; if (cast(h, o, d, 1e-4f, 30.0f, 1, &t, 0, 0) < 0) acc += nd; }
        out[i] = acc / rays;
    }
}

/* Fills id and barycentrics of triangles given in pixel coordinates (x right, y down). Only empty pixels (id < 0) are written, so the first triangle wins. */
void uv_raster(int nt, const float *xy, int w, int h, int32_t *id, float *bc)
{
    for (int i = 0; i < nt; i++)
    {
        const float *a = xy + 6 * i, *b = a + 2, *c = a + 4; float det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1]); if (fabsf(det) < 1e-9f) continue; float f = 1 / det;
        int x0 = (int)floorf(mn(a[0], mn(b[0], c[0])) - 0.5f), x1 = (int)ceilf(mx(a[0], mx(b[0], c[0])) + 0.5f), y0 = (int)floorf(mn(a[1], mn(b[1], c[1])) - 0.5f), y1 = (int)ceilf(mx(a[1], mx(b[1], c[1])) + 0.5f); x0 = x0 < 0 ? 0 : x0; y0 = y0 < 0 ? 0 : y0; x1 = x1 > w ? w : x1; y1 = y1 > h ? h : y1;
        for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++)
        {
            float px = x + 0.5f - a[0], py = y + 0.5f - a[1], u = f * (px * (c[1] - a[1]) - (c[0] - a[0]) * py), v = f * ((b[0] - a[0]) * py - px * (b[1] - a[1])); if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
            int k = y * w + x; if (id[k] >= 0) continue; id[k] = i; bc[2 * k] = u; bc[2 * k + 1] = v;
        }
    }
}
