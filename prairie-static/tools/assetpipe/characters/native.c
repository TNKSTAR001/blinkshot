/* Small, dependency-free helpers for the character tools: triangle raster, BVH queries, ambient occlusion and a position-based cloth solver.
   Built on demand by native.py with the system C compiler. All geometry is float32, metres, right-handed. */
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>

typedef struct { float x, y, z; } V;
static inline V v3(const float *p) { V r = {p[0], p[1], p[2]}; return r; }
static inline V sub(V a, V b) { V r = {a.x - b.x, a.y - b.y, a.z - b.z}; return r; }
static inline V add(V a, V b) { V r = {a.x + b.x, a.y + b.y, a.z + b.z}; return r; }
static inline V mul(V a, float k) { V r = {a.x * k, a.y * k, a.z * k}; return r; }
static inline float dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline V cross(V a, V b) { V r = {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; return r; }
static inline float len(V a) { return sqrtf(dot(a, a)); }
static inline V unit(V a) { float l = len(a); return l > 1e-20f ? mul(a, 1.f / l) : a; }
static inline float minf(float a, float b) { return a < b ? a : b; }
static inline float maxf(float a, float b) { return a > b ? a : b; }
static inline uint32_t hh(int x, int y, int z) { return ((uint32_t)x * 73856093u) ^ ((uint32_t)y * 19349663u) ^ ((uint32_t)z * 83492791u); }

/* ---------------------------------------------------------------- raster
   v: x, y in pixels (centres at .5), z depth (smaller is nearer), q = 1/w for perspective-correct barycentrics (1 for flat maps). */
void ps_raster(const float *v, const int *t, int nt, int w, int h, int *id, float *zb, float *bary, int first_id, int cull)
{
    for (int k = 0; k < nt; k++) {
        const float *a = v + 4 * t[3 * k], *b = v + 4 * t[3 * k + 1], *c = v + 4 * t[3 * k + 2];
        if (a[3] <= 0 || b[3] <= 0 || c[3] <= 0) continue;
        double area = (double)(b[0] - a[0]) * (c[1] - a[1]) - (double)(b[1] - a[1]) * (c[0] - a[0]);
        if (area == 0 || (cull && area * cull < 0)) continue;
        int x0 = (int)floorf(minf(a[0], minf(b[0], c[0])) - .5f), x1 = (int)ceilf(maxf(a[0], maxf(b[0], c[0])) - .5f);
        int y0 = (int)floorf(minf(a[1], minf(b[1], c[1])) - .5f), y1 = (int)ceilf(maxf(a[1], maxf(b[1], c[1])) - .5f);
        if (x0 < 0) x0 = 0; if (y0 < 0) y0 = 0; if (x1 >= w) x1 = w - 1; if (y1 >= h) y1 = h - 1;
        double inv = 1.0 / area;
        for (int y = y0; y <= y1; y++) {
            float py = y + .5f;
            for (int x = x0; x <= x1; x++) {
                float px = x + .5f;
                double wa = ((double)(b[0] - px) * (c[1] - py) - (double)(b[1] - py) * (c[0] - px)) * inv;
                double wb = ((double)(c[0] - px) * (a[1] - py) - (double)(c[1] - py) * (a[0] - px)) * inv; double wc = 1 - wa - wb;
                if (wa < -1e-7 || wb < -1e-7 || wc < -1e-7) continue;
                float z = (float)(wa * a[2] + wb * b[2] + wc * c[2]); int i = y * w + x; if (z >= zb[i]) continue;
                double pa = wa * a[3], pb = wb * b[3], pc = wc * c[3], s = 1.0 / (pa + pb + pc);
                zb[i] = z; id[i] = first_id + k; bary[3 * i] = (float)(pa * s); bary[3 * i + 1] = (float)(pb * s); bary[3 * i + 2] = (float)(pc * s);
            }
        }
    }
}

/* same with an alpha test: uv per vertex, alpha image (row 0 at the top, v up), texels below cut are skipped. jit offsets the cut per pixel for soft edges */
void ps_raster_alpha(const float *v, const float *uv, const int *t, int nt, int w, int h, int *id, float *zb, float *bary, int first_id, const float *al, int aw, int ah, float cut, float jit)
{
    for (int k = 0; k < nt; k++) {
        const int *q = t + 3 * k; const float *a = v + 4 * q[0], *b = v + 4 * q[1], *c = v + 4 * q[2]; if (a[3] <= 0 || b[3] <= 0 || c[3] <= 0) continue;
        double area = (double)(b[0] - a[0]) * (c[1] - a[1]) - (double)(b[1] - a[1]) * (c[0] - a[0]); if (area == 0) continue;
        int x0 = (int)floorf(minf(a[0], minf(b[0], c[0])) - .5f), x1 = (int)ceilf(maxf(a[0], maxf(b[0], c[0])) - .5f), y0 = (int)floorf(minf(a[1], minf(b[1], c[1])) - .5f), y1 = (int)ceilf(maxf(a[1], maxf(b[1], c[1])) - .5f);
        if (x0 < 0) x0 = 0; if (y0 < 0) y0 = 0; if (x1 >= w) x1 = w - 1; if (y1 >= h) y1 = h - 1; double inv = 1.0 / area;
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) {
            float px = x + .5f, py = y + .5f; double wa = ((double)(b[0] - px) * (c[1] - py) - (double)(b[1] - py) * (c[0] - px)) * inv, wb = ((double)(c[0] - px) * (a[1] - py) - (double)(c[1] - py) * (a[0] - px)) * inv, wc = 1 - wa - wb;
            if (wa < -1e-7 || wb < -1e-7 || wc < -1e-7) continue; float z = (float)(wa * a[2] + wb * b[2] + wc * c[2]); int i = y * w + x; if (z >= zb[i]) continue;
            double pa = wa * a[3], pb = wb * b[3], pc = wc * c[3], s = 1.0 / (pa + pb + pc); pa *= s; pb *= s; pc *= s;
            float u = (float)(pa * uv[2 * q[0]] + pb * uv[2 * q[1]] + pc * uv[2 * q[2]]) * aw - .5f, vv = (1.f - (float)(pa * uv[2 * q[0] + 1] + pb * uv[2 * q[1] + 1] + pc * uv[2 * q[2] + 1])) * ah - .5f;
            int iu = (int)floorf(u), iv = (int)floorf(vv); float fu = u - iu, fv = vv - iv; int u0 = ((iu % aw) + aw) % aw, u1 = (u0 + 1) % aw, v0 = iv < 0 ? 0 : iv >= ah ? ah - 1 : iv, v1 = v0 + 1 >= ah ? ah - 1 : v0 + 1;
            float A = (al[v0 * aw + u0] * (1 - fu) + al[v0 * aw + u1] * fu) * (1 - fv) + (al[v1 * aw + u0] * (1 - fu) + al[v1 * aw + u1] * fu) * fv; uint32_t r = hh(x, y, 7) * 2654435761u; if (A < cut + jit * ((r >> 16) / 65536.f - .5f)) continue;
            zb[i] = z; id[i] = first_id + k; bary[3 * i] = (float)pa; bary[3 * i + 1] = (float)pb; bary[3 * i + 2] = (float)pc;
        }
    }
}

/* grow filled texels into empty ones: src[y,x] = index of the nearest filled texel, chamfer distance, up to r passes */
void ps_dilate(const uint8_t *mask, int w, int h, int *src, int r)
{
    int n = w * h; int *cur = src; int *nxt = malloc(sizeof(int) * n);
    for (int i = 0; i < n; i++) cur[i] = mask[i] ? i : -1;
    for (int p = 0; p < r; p++) {
        int changed = 0; memcpy(nxt, cur, sizeof(int) * n);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            int i = y * w + x; if (cur[i] >= 0) continue; int best = -1; long bd = 1L << 60;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) {
                int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue; int s = cur[yy * w + xx]; if (s < 0) continue;
                long ex = s % w - x, ey = s / w - y, d = ex * ex + ey * ey; if (d < bd) { bd = d; best = s; }
            }
            if (best >= 0) { nxt[i] = best; changed = 1; }
        }
        memcpy(cur, nxt, sizeof(int) * n); if (!changed) break;
    }
    free(nxt);
}

/* ---------------------------------------------------------------- BVH */
typedef struct { float lo[3], hi[3]; int left, count; } Node; /* leaf when count > 0: left = first index */
typedef struct { Node *n; int nn, *idx, nt; int *t; float *v; int nv; V *fn, *vn, *en; } Bvh;

static void bounds(Bvh *b, Node *d, int s, int c)
{
    for (int k = 0; k < 3; k++) { d->lo[k] = 1e30f; d->hi[k] = -1e30f; }
    for (int i = s; i < s + c; i++) for (int e = 0; e < 3; e++) { const float *p = b->v + 3 * b->t[3 * b->idx[i] + e]; for (int k = 0; k < 3; k++) { if (p[k] < d->lo[k]) d->lo[k] = p[k]; if (p[k] > d->hi[k]) d->hi[k] = p[k]; } }
}
static float cen(const Bvh *b, int t, int k) { return b->v[3 * b->t[3 * t] + k] + b->v[3 * b->t[3 * t + 1] + k] + b->v[3 * b->t[3 * t + 2] + k]; }
static void split(Bvh *b, int ni, int s, int c)
{
    Node *d = b->n + ni; bounds(b, d, s, c); if (c <= 4) { d->left = s; d->count = c; return; }
    int ax = 0; float lo[3] = {1e30f, 1e30f, 1e30f}, hi[3] = {-1e30f, -1e30f, -1e30f};
    for (int i = s; i < s + c; i++) for (int k = 0; k < 3; k++) { float m = cen(b, b->idx[i], k); if (m < lo[k]) lo[k] = m; if (m > hi[k]) hi[k] = m; }
    for (int k = 1; k < 3; k++) if (hi[k] - lo[k] > hi[ax] - lo[ax]) ax = k;
    /* median split by quickselect */
    int l = s, r = s + c - 1, m = s + c / 2;
    while (l < r) { float p = cen(b, b->idx[(l + r) / 2], ax); int i = l, j = r; while (i <= j) { while (cen(b, b->idx[i], ax) < p) i++; while (cen(b, b->idx[j], ax) > p) j--; if (i <= j) { int q = b->idx[i]; b->idx[i] = b->idx[j]; b->idx[j] = q; i++; j--; } } if (m <= j) r = j; else if (m >= i) l = i; else break; }
    int k = b->nn; b->nn += 2; d->left = k; d->count = 0; split(b, k, s, m - s); split(b, k + 1, m, s + c - m);
}
typedef struct { int a, b, t, e; } Edge;
static int ecmp(const void *p, const void *q) { const Edge *x = p, *y = q; return x->a != y->a ? (x->a < y->a ? -1 : 1) : x->b != y->b ? (x->b < y->b ? -1 : 1) : 0; }
static void normals(Bvh *b)
{
    for (int i = 0; i < b->nv; i++) b->vn[i] = (V){0, 0, 0};
    for (int k = 0; k < b->nt; k++) {
        V p[3]; for (int e = 0; e < 3; e++) p[e] = v3(b->v + 3 * b->t[3 * k + e]); V n = unit(cross(sub(p[1], p[0]), sub(p[2], p[0]))); b->fn[k] = n;
        for (int e = 0; e < 3; e++) { V u = unit(sub(p[(e + 1) % 3], p[e])), w = unit(sub(p[(e + 2) % 3], p[e])); float a = acosf(maxf(-1, minf(1, dot(u, w)))); b->vn[b->t[3 * k + e]] = add(b->vn[b->t[3 * k + e]], mul(n, a)); }
    }
}
static void edges(Bvh *b)
{
    int n = b->nt * 3; Edge *e = malloc(sizeof(Edge) * n);
    for (int k = 0; k < b->nt; k++) for (int j = 0; j < 3; j++) { int p = b->t[3 * k + j], q = b->t[3 * k + (j + 1) % 3]; e[3 * k + j] = (Edge){p < q ? p : q, p < q ? q : p, k, j}; }
    qsort(e, n, sizeof(Edge), ecmp);
    for (int i = 0; i < n;) { int j = i; V s = {0, 0, 0}; while (j < n && e[j].a == e[i].a && e[j].b == e[i].b) s = add(s, b->fn[e[j++].t]); for (int k = i; k < j; k++) b->en[3 * e[k].t + e[k].e] = s; i = j; }
    free(e);
}
Bvh *ps_bvh(const float *v, int nv, const int *t, int nt)
{
    Bvh *b = calloc(1, sizeof(Bvh)); b->nv = nv; b->nt = nt; b->v = malloc(sizeof(float) * 3 * nv); memcpy(b->v, v, sizeof(float) * 3 * nv); b->t = malloc(sizeof(int) * 3 * nt); memcpy(b->t, t, sizeof(int) * 3 * nt);
    b->idx = malloc(sizeof(int) * nt); for (int i = 0; i < nt; i++) b->idx[i] = i; b->n = malloc(sizeof(Node) * (2 * nt + 2)); b->nn = 1; split(b, 0, 0, nt);
    b->fn = malloc(sizeof(V) * nt); b->vn = malloc(sizeof(V) * nv); b->en = malloc(sizeof(V) * 3 * nt); normals(b); edges(b); return b;
}
static void refit(Bvh *b, int i) { Node *d = b->n + i; if (d->count) { bounds(b, d, d->left, d->count); return; } refit(b, d->left); refit(b, d->left + 1); Node *l = b->n + d->left, *r = l + 1; for (int k = 0; k < 3; k++) { d->lo[k] = minf(l->lo[k], r->lo[k]); d->hi[k] = maxf(l->hi[k], r->hi[k]); } }
void ps_bvh_refit(Bvh *b, const float *v) { memcpy(b->v, v, sizeof(float) * 3 * b->nv); refit(b, 0); normals(b); edges(b); }
void ps_bvh_free(Bvh *b) { if (!b) return; free(b->v); free(b->t); free(b->idx); free(b->n); free(b->fn); free(b->vn); free(b->en); free(b); }

/* closest point on a triangle; feature: 0-2 vertex, 3-5 edge (from vertex f-3), 6 face */
static V closest_tri(V p, V a, V b, V c, float *u, float *v, float *w, int *f)
{
    V ab = sub(b, a), ac = sub(c, a), ap = sub(p, a); float d1 = dot(ab, ap), d2 = dot(ac, ap); if (d1 <= 0 && d2 <= 0) { *u = 1; *v = *w = 0; *f = 0; return a; }
    V bp = sub(p, b); float d3 = dot(ab, bp), d4 = dot(ac, bp); if (d3 >= 0 && d4 <= d3) { *v = 1; *u = *w = 0; *f = 1; return b; }
    float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) { float k = d1 / (d1 - d3); *u = 1 - k; *v = k; *w = 0; *f = 3; return add(a, mul(ab, k)); }
    V cp = sub(p, c); float d5 = dot(ab, cp), d6 = dot(ac, cp); if (d6 >= 0 && d5 <= d6) { *w = 1; *u = *v = 0; *f = 2; return c; }
    float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) { float k = d2 / (d2 - d6); *u = 1 - k; *v = 0; *w = k; *f = 5; return add(a, mul(ac, k)); }
    float va = d3 * d6 - d5 * d4; if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) { float k = (d4 - d3) / ((d4 - d3) + (d5 - d6)); *u = 0; *v = 1 - k; *w = k; *f = 4; return add(b, mul(sub(c, b), k)); }
    float s = 1.f / (va + vb + vc); *v = vb * s; *w = vc * s; *u = 1 - *v - *w; *f = 6; return add(a, add(mul(ab, *v), mul(ac, *w)));
}
static inline float boxd(const Node *n, V p) { float dx = maxf(0, maxf(n->lo[0] - p.x, p.x - n->hi[0])), dy = maxf(0, maxf(n->lo[1] - p.y, p.y - n->hi[1])), dz = maxf(0, maxf(n->lo[2] - p.z, p.z - n->hi[2])); return dx * dx + dy * dy + dz * dz; }

typedef struct { int tri; float u, v, w, d2; V q, n; } Hit;
static int nearest(const Bvh *b, V p, float maxd, int guess, Hit *h)
{
    int st[64], sp = 0; float best = maxd * maxd; h->tri = -1; int feat = 6, f; float u, v, w;
#define TRY(T) { int t_ = (T); V q = closest_tri(p, v3(b->v + 3 * b->t[3 * t_]), v3(b->v + 3 * b->t[3 * t_ + 1]), v3(b->v + 3 * b->t[3 * t_ + 2]), &u, &v, &w, &f); V d = sub(p, q); float dd = dot(d, d); if (dd < best || (dd <= best && h->tri < 0)) { best = dd; h->tri = t_; h->u = u; h->v = v; h->w = w; h->q = q; feat = f; } }
    if (guess >= 0) TRY(guess)
    st[sp++] = 0;
    while (sp) {
        const Node *n = b->n + st[--sp]; if (boxd(n, p) > best) continue;
        if (n->count) { for (int i = n->left; i < n->left + n->count; i++) TRY(b->idx[i]) continue; }
        float l = boxd(b->n + n->left, p), r = boxd(b->n + n->left + 1, p); if (l < r) { if (r <= best) st[sp++] = n->left + 1; if (l <= best) st[sp++] = n->left; } else { if (l <= best) st[sp++] = n->left; if (r <= best) st[sp++] = n->left + 1; }
    }
    if (h->tri < 0) return 0; h->d2 = best;
    /* angle-weighted pseudo-normal gives a correct inside/outside sign at edges and corners */
    h->n = unit(feat == 6 ? b->fn[h->tri] : feat < 3 ? b->vn[b->t[3 * h->tri + feat]] : b->en[3 * h->tri + feat - 3]); return 1;
}
void ps_closest(const Bvh *b, const float *p, int n, float maxd, int *tri, float *bary, float *sd)
{
    int g = -1;
    for (int i = 0; i < n; i++) { Hit h; V q = v3(p + 3 * i); if (nearest(b, q, maxd, g, &h)) { g = tri[i] = h.tri; bary[3 * i] = h.u; bary[3 * i + 1] = h.v; bary[3 * i + 2] = h.w; float d = sqrtf(h.d2); sd[i] = dot(sub(q, h.q), h.n) < 0 ? -d : d; } else { tri[i] = -1; bary[3 * i] = 1; bary[3 * i + 1] = bary[3 * i + 2] = 0; sd[i] = maxd; } }
}

static int ray(const Bvh *b, V o, V d, float tmax, int any, int *tri, float *uv)
{
    float ix = 1.f / (fabsf(d.x) > 1e-12f ? d.x : 1e-12f), iy = 1.f / (fabsf(d.y) > 1e-12f ? d.y : 1e-12f), iz = 1.f / (fabsf(d.z) > 1e-12f ? d.z : 1e-12f); int st[64], sp = 0, hit = 0; st[sp++] = 0; float best = tmax;
    while (sp) {
        const Node *n = b->n + st[--sp]; float a = (n->lo[0] - o.x) * ix, c = (n->hi[0] - o.x) * ix, e = (n->lo[1] - o.y) * iy, f = (n->hi[1] - o.y) * iy, g = (n->lo[2] - o.z) * iz, h = (n->hi[2] - o.z) * iz;
        float t0 = maxf(maxf(minf(a, c), minf(e, f)), maxf(minf(g, h), 0)), t1 = minf(minf(maxf(a, c), maxf(e, f)), minf(maxf(g, h), best)); if (t0 > t1) continue;
        if (!n->count) { st[sp++] = n->left; st[sp++] = n->left + 1; continue; }
        for (int i = n->left; i < n->left + n->count; i++) {
            int t = b->idx[i]; V p0 = v3(b->v + 3 * b->t[3 * t]), e1 = sub(v3(b->v + 3 * b->t[3 * t + 1]), p0), e2 = sub(v3(b->v + 3 * b->t[3 * t + 2]), p0), pv = cross(d, e2); float det = dot(e1, pv); if (fabsf(det) < 1e-18f) continue;
            float inv = 1.f / det; V tv = sub(o, p0); float u = dot(tv, pv) * inv; if (u < 0 || u > 1) continue; V qv = cross(tv, e1); float v = dot(d, qv) * inv; if (v < 0 || u + v > 1) continue; float tt = dot(e2, qv) * inv;
            if (tt > 1e-6f && tt < best) { best = tt; hit = 1; if (tri) *tri = t; if (uv) { uv[0] = u; uv[1] = v; uv[2] = tt; } if (any) return 1; }
        }
    }
    return hit;
}
void ps_cast(const Bvh *b, const float *o, const float *d, int n, float tmax, int *tri, float *uvt)
{
#pragma omp parallel for schedule(dynamic, 1024) num_threads(2)
    for (int i = 0; i < n; i++) { tri[i] = -1; uvt[3 * i + 2] = tmax; ray(b, v3(o + 3 * i), v3(d + 3 * i), tmax, 0, tri + i, uvt + 3 * i); }
}

/* 1 where something lies in the way */
void ps_blocked(const Bvh *b, const float *o, const float *d, int n, float tmax, uint8_t *out)
{
#pragma omp parallel for schedule(dynamic, 1024) num_threads(2)
    for (int i = 0; i < n; i++) { float uv[3]; out[i] = (uint8_t)ray(b, v3(o + 3 * i), v3(d + 3 * i), tmax, 1, 0, uv); }
}

/* cosine-weighted openness: 1 = nothing within maxd. falloff counts near blockers more. */
void ps_ao(const Bvh *b, const float *p, const float *nr, int n, int rays, float maxd, float bias, float *out)
{
#pragma omp parallel for schedule(dynamic, 256) num_threads(2)
    for (int i = 0; i < n; i++) {
        V nn = unit(v3(nr + 3 * i)), t = unit(fabsf(nn.y) < .9f ? cross((V){0, 1, 0}, nn) : cross((V){1, 0, 0}, nn)), bt = cross(nn, t), o = add(v3(p + 3 * i), mul(nn, bias)); float s = 0; uint32_t seed = (uint32_t)i * 2654435761u; float r1 = (seed >> 8) / 16777216.f, r2 = ((seed * 1664525u + 1013904223u) >> 8) / 16777216.f;
        for (int k = 0; k < rays; k++) {
            float u = fmodf((k + .5f) / rays + r1, 1.f), a = 6.2831853f * fmodf(k * .61803399f + r2, 1.f), r = sqrtf(u), z = sqrtf(maxf(0, 1 - u)); V d = add(add(mul(t, r * cosf(a)), mul(bt, r * sinf(a))), mul(nn, z)); float uv[3];
            if (!ray(b, o, d, maxd, 0, 0, uv)) s += 1; else { float q = uv[2] / maxd; s += q * q; }
        }
        out[i] = s / rays;
    }
}

/* ---------------------------------------------------------------- cloth
   Extended position-based dynamics. c: pairs, rest lengths, compliance against stretching and against squeezing (m/N scaled by mass 1).
   sew: pairs drawn together with their own compliance and rest length. Collision against one closed or open body mesh with friction, plus
   optional particle self-repulsion. lay (per particle) is the distance kept from the body. body velocity comes from two vertex sets. */
typedef struct { int n, nc, nsew, nground; float gravity, dt, damping, thickness, friction, self_radius, sew_rest, sew_compliance, air, ground; int substeps, self_every, collide_every; } ClothP;


void ps_cloth(ClothP *P, float *x, float *vel, const float *im, const int *c, const float *rest, const float *cs, const float *cc, const int *sew, const float *sewk, Bvh *body, const float *body1, const float *lay, const int *skip, float *pin, const float *pink, int *cache)
{
    int n = P->n; float h = P->dt / P->substeps, ih2 = 1.f / (h * h); float *q = malloc(sizeof(float) * 3 * n); float *b0 = 0, *bv = 0;
    if (body && body1) { b0 = malloc(sizeof(float) * 3 * body->nv); bv = malloc(sizeof(float) * 3 * body->nv); memcpy(b0, body->v, sizeof(float) * 3 * body->nv); }
    int hs = 1; while (hs < n * 2) hs <<= 1; int *head = P->self_radius > 0 ? malloc(sizeof(int) * hs) : 0, *next = head ? malloc(sizeof(int) * n) : 0;
    V *cn = body ? malloc(sizeof(V) * n) : 0, *cq = body ? malloc(sizeof(V) * n) : 0; V *cvb = body ? calloc(n, sizeof(V)) : 0;
    for (int s = 0; s < P->substeps; s++) {
        float damp = maxf(0, 1 - P->damping * h);
        for (int i = 0; i < n; i++) { float *p = x + 3 * i, *v = vel + 3 * i, *o = q + 3 * i; o[0] = p[0]; o[1] = p[1]; o[2] = p[2]; if (im[i] <= 0) continue; v[1] -= P->gravity * h; for (int k = 0; k < 3; k++) { v[k] *= damp; p[k] += v[k] * h; } }
        if (body && body1 && s % P->collide_every == 0) { float f = minf(1.f, (float)(s + P->collide_every) / P->substeps); for (int i = 0; i < 3 * body->nv; i++) { float nv = b0[i] + (body1[i] - b0[i]) * f; bv[i] = nv; } ps_bvh_refit(body, bv); }
        for (int k = 0; k < P->nc; k++) {
            int a = c[2 * k], b = c[2 * k + 1]; float wa = im[a], wb = im[b], ws = wa + wb; if (ws <= 0) continue; float *pa = x + 3 * a, *pb = x + 3 * b; V d = {pb[0] - pa[0], pb[1] - pa[1], pb[2] - pa[2]}; float l = len(d); if (l < 1e-9f) continue;
            float e = l - rest[k], comp = e > 0 ? cs[k] : cc[k]; if (comp < 0) continue; float lam = e / (ws + comp * ih2) / l; V g = mul(d, lam); pa[0] += g.x * wa; pa[1] += g.y * wa; pa[2] += g.z * wa; pb[0] -= g.x * wb; pb[1] -= g.y * wb; pb[2] -= g.z * wb;
        }
        for (int k = 0; k < P->nsew; k++) {
            int a = sew[2 * k], b = sew[2 * k + 1]; float wa = im[a], wb = im[b], ws = wa + wb; if (ws <= 0) continue; float *pa = x + 3 * a, *pb = x + 3 * b; V d = {pb[0] - pa[0], pb[1] - pa[1], pb[2] - pa[2]}; float l = len(d); if (l <= P->sew_rest || l < 1e-9f) continue;
            float lam = (l - P->sew_rest) / (ws + P->sew_compliance * sewk[k] * ih2) / l; V g = mul(d, lam); pa[0] += g.x * wa; pa[1] += g.y * wa; pa[2] += g.z * wa; pb[0] -= g.x * wb; pb[1] -= g.y * wb; pb[2] -= g.z * wb;
        }
        if (pin) for (int i = 0; i < n; i++) if (pink[i] > 0) { float k = pink[i]; for (int e = 0; e < 3; e++) x[3 * i + e] += (pin[3 * i + e] - x[3 * i + e]) * k; }
        if (head && s % P->self_every == 0) {
            float r = P->self_radius, cell = r * 1.01f, ic = 1.f / cell; memset(head, -1, sizeof(int) * hs);
            for (int i = 0; i < n; i++) { uint32_t k = hh((int)floorf(x[3 * i] * ic), (int)floorf(x[3 * i + 1] * ic), (int)floorf(x[3 * i + 2] * ic)) & (hs - 1); next[i] = head[k]; head[k] = i; }
            for (int i = 0; i < n; i++) {
                if (im[i] <= 0) continue; V p = v3(x + 3 * i); int cx = (int)floorf(p.x * ic), cy = (int)floorf(p.y * ic), cz = (int)floorf(p.z * ic);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    for (int j = head[hh(cx + dx, cy + dy, cz + dz) & (hs - 1)]; j >= 0; j = next[j]) {
                        if (j <= i) continue; V d = sub(v3(x + 3 * j), p); float l2 = dot(d, d); if (l2 >= r * r || l2 < 1e-14f) continue;
                        /* grid neighbours carry the same block id within a few cells: skip pairs that are close on the pattern */
                        if (skip && skip[4 * i] == skip[4 * j] && abs(skip[4 * i + 1] - skip[4 * j + 1]) <= skip[4 * i + 3] && abs(skip[4 * i + 2] - skip[4 * j + 2]) <= skip[4 * i + 3]) continue;
                        if (skip && skip[4 * i] != skip[4 * j] && (skip[4 * i + 3] < 0 || skip[4 * j + 3] < 0)) continue;
                        float l = sqrtf(l2), k = .5f * (r - l) / l; V g = mul(d, k); float wa = im[i], wb = im[j], ws = wa + wb; wa /= ws * .5f; wb /= ws * .5f; x[3 * i] -= g.x * wa; x[3 * i + 1] -= g.y * wa; x[3 * i + 2] -= g.z * wa; x[3 * j] += g.x * wb; x[3 * j + 1] += g.y * wb; x[3 * j + 2] += g.z * wb;
                    }
            }
        }
        if (body) {
            if (s % P->collide_every == 0) {
#pragma omp parallel for schedule(static) num_threads(2)
                for (int i = 0; i < n; i++) { Hit hi; if (nearest(body, v3(x + 3 * i), .06f, cache[i], &hi)) { cache[i] = hi.tri; cn[i] = hi.n; cq[i] = hi.q; if (b0) { const int *t = body->t + 3 * hi.tri; float w[3] = {hi.u, hi.v, hi.w}; V bvv = {0, 0, 0}; for (int e = 0; e < 3; e++) { bvv.x += w[e] * (body1[3 * t[e]] - b0[3 * t[e]]); bvv.y += w[e] * (body1[3 * t[e] + 1] - b0[3 * t[e] + 1]); bvv.z += w[e] * (body1[3 * t[e] + 2] - b0[3 * t[e] + 2]); } cvb[i] = mul(bvv, 1.f / P->substeps); } } else cache[i] = -1; }
            }
            for (int i = 0; i < n; i++) {
                if (cache[i] < 0 || im[i] <= 0) continue; V p = v3(x + 3 * i); float d = dot(sub(p, cq[i]), cn[i]), th = P->thickness + (lay ? lay[i] : 0); if (d >= th) continue;
                float push = minf(th - d, .004f); p = add(p, mul(cn[i], push)); V mv = sub(sub(p, v3(q + 3 * i)), cvb[i]); V tg = sub(mv, mul(cn[i], dot(mv, cn[i]))); float tl = len(tg), mf = P->friction * push; tg = tl <= mf ? tg : mul(tg, mf / tl); p = sub(p, tg); x[3 * i] = p.x; x[3 * i + 1] = p.y; x[3 * i + 2] = p.z;
            }
        }
        if (P->nground) for (int i = 0; i < n; i++) if (im[i] > 0 && x[3 * i + 1] < P->ground) { x[3 * i + 1] = P->ground; x[3 * i] = q[3 * i]; x[3 * i + 2] = q[3 * i + 2]; }
        float ih = 1.f / h, vm = 3.0f;
        for (int i = 0; i < n; i++) { V v = mul(sub(v3(x + 3 * i), v3(q + 3 * i)), ih); float l = len(v); if (l > vm) v = mul(v, vm / l); vel[3 * i] = v.x; vel[3 * i + 1] = v.y; vel[3 * i + 2] = v.z; }
    }
    free(q); free(b0); free(bv); free(head); free(next); free(cn); free(cq); free(cvb);
}

/* ---------------------------------------------------------------- noise in 3D, for painting without seams */
static inline float h01(uint32_t h) { h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16; return (h >> 8) * (1.f / 16777216.f); }
static inline uint32_t hc(int x, int y, int z, uint32_t s) { return ((uint32_t)x * 73856093u) ^ ((uint32_t)y * 19349663u) ^ ((uint32_t)z * 83492791u) ^ (s * 2654435761u); }
static float grad(uint32_t h, float x, float y, float z) { h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; switch ((h >> 8) % 12) { case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y; case 4: return x + z; case 5: return -x + z; case 6: return x - z; case 7: return -x - z; case 8: return y + z; case 9: return -y + z; case 10: return y - z; default: return -y - z; } }
/* gradient noise, about -1..1, octaves summed with gain */
void ps_noise(const float *p, int n, int oct, float gain, int seed, float *out)
{
#pragma omp parallel for schedule(static) num_threads(2)
    for (int i = 0; i < n; i++) {
        float x = p[3 * i], y = p[3 * i + 1], z = p[3 * i + 2], a = 1, s = 0, t = 0;
        for (int o = 0; o < oct; o++) {
            int X = (int)floorf(x), Y = (int)floorf(y), Z = (int)floorf(z); float fx = x - X, fy = y - Y, fz = z - Z, u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10), w = fz * fz * fz * (fz * (fz * 6 - 15) + 10), c[8];
            for (int k = 0; k < 8; k++) c[k] = grad(hc(X + (k & 1), Y + (k >> 1 & 1), Z + (k >> 2), seed + o), fx - (k & 1), fy - (k >> 1 & 1), fz - (k >> 2));
            float r = ((c[0] * (1 - u) + c[1] * u) * (1 - v) + (c[2] * (1 - u) + c[3] * u) * v) * (1 - w) + ((c[4] * (1 - u) + c[5] * u) * (1 - v) + (c[6] * (1 - u) + c[7] * u) * v) * w; s += a * r; t += a; a *= gain; x = x * 2.03f + 11.7f; y = y * 2.03f + 5.3f; z = z * 2.03f + 7.9f;
        }
        out[i] = s / t;
    }
}
/* cells: distance to the nearest and second nearest of one random point per unit cell, and a random value for the nearest */
void ps_cells(const float *p, int n, float jitter, int seed, float *f1, float *f2, float *id)
{
#pragma omp parallel for schedule(static) num_threads(2)
    for (int i = 0; i < n; i++) {
        float x = p[3 * i], y = p[3 * i + 1], z = p[3 * i + 2]; int X = (int)floorf(x), Y = (int)floorf(y), Z = (int)floorf(z); float a = 9, b = 9; uint32_t best = 0;
        for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) {
            uint32_t h = hc(X + dx, Y + dy, Z + dz, seed); float qx = X + dx + .5f + (h01(h) - .5f) * jitter - x, qy = Y + dy + .5f + (h01(h ^ 0x9e3779b9u) - .5f) * jitter - y, qz = Z + dz + .5f + (h01(h ^ 0x7f4a7c15u) - .5f) * jitter - z, d = qx * qx + qy * qy + qz * qz;
            if (d < a) { b = a; a = d; best = h; } else if (d < b) b = d;
        }
        f1[i] = sqrtf(a); f2[i] = sqrtf(b); id[i] = h01(best ^ 0x51ed270bu);
    }
}
/* distance from points to polylines given as segments a-b, with the running parameter of the nearest place */
void ps_segments(const float *p, int n, const float *a, const float *b, const float *ta, const float *tb, int m, float maxd, float *dist, float *par, int *which)
{
#pragma omp parallel for schedule(static) num_threads(2)
    for (int i = 0; i < n; i++) {
        V q = v3(p + 3 * i); float best = maxd * maxd; int w = -1; float bt = 0;
        for (int k = 0; k < m; k++) { V A = v3(a + 3 * k), d = sub(v3(b + 3 * k), A), e = sub(q, A); float l = dot(d, d), u = l > 0 ? minf(1, maxf(0, dot(e, d) / l)) : 0; V r = sub(e, mul(d, u)); float s = dot(r, r); if (s < best) { best = s; w = k; bt = ta[k] + (tb[k] - ta[k]) * u; } }
        dist[i] = sqrtf(best); par[i] = bt; which[i] = w;
    }
}
/* anti-aliased tapered strokes: seg = x0 y0 x1 y1 w0 w1 value tint; out channels: coverage, value, tint, depth-from-root */
void ps_strokes(const float *seg, const float *par, int m, int w, int h, float *cov, float *val, float *tint, float *root)
{
    for (int k = 0; k < m; k++) {
        const float *s = seg + 8 * k; float x0 = s[0], y0 = s[1], x1 = s[2], y1 = s[3], r = maxf(s[4], s[5]) + 1; int ax = (int)floorf(minf(x0, x1) - r), bx = (int)ceilf(maxf(x0, x1) + r), ay = (int)floorf(minf(y0, y1) - r), by = (int)ceilf(maxf(y0, y1) + r); if (ax < 0) ax = 0; if (ay < 0) ay = 0; if (bx >= w) bx = w - 1; if (by >= h) by = h - 1;
        float dx = x1 - x0, dy = y1 - y0, l = dx * dx + dy * dy;
        for (int y = ay; y <= by; y++) for (int x = ax; x <= bx; x++) {
            float ex = x + .5f - x0, ey = y + .5f - y0, u = l > 0 ? minf(1, maxf(0, (ex * dx + ey * dy) / l)) : 0, rx = ex - dx * u, ry = ey - dy * u, d = sqrtf(rx * rx + ry * ry), hw = s[4] + (s[5] - s[4]) * u, c = minf(1, maxf(0, hw + .5f - d)) * minf(1, hw * 2 + .25f); if (c <= 0) continue;
            int i = y * w + x; float a = c, o = cov[i]; cov[i] = o + (1 - o) * a; val[i] = val[i] * (1 - a) + s[6] * a; tint[i] = tint[i] * (1 - a) + s[7] * a; root[i] = root[i] * (1 - a) + (par[2 * k] + (par[2 * k + 1] - par[2 * k]) * u) * a;
        }
    }
}
