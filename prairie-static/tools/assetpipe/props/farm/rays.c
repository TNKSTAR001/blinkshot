/* Ray casts and texture-space raster for the farm props: occlusion baking, atlas baking and the preview renderer.
   Built on first use by rays.py. float32, metres. */
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>

typedef struct { float lo[3], hi[3]; int first, count; } Node;      /* count 0: children are first and first + 1 */
typedef struct { Node *n; int nn, nt, *id, *rev; float *a, *e1, *e2; } Bvh;

static inline float mn(float a, float b) { return a < b ? a : b; }
static inline float mx(float a, float b) { return a > b ? a : b; }

static void box(const Bvh *b, const float *lo, const float *hi, int s, int c, Node *d)
{
    for (int k = 0; k < 3; k++) { d->lo[k] = 1e30f; d->hi[k] = -1e30f; }
    for (int i = s; i < s + c; i++) for (int k = 0; k < 3; k++) { d->lo[k] = mn(d->lo[k], lo[3 * b->id[i] + k]); d->hi[k] = mx(d->hi[k], hi[3 * b->id[i] + k]); }
}
static float area(const float *lo, const float *hi) { float x = hi[0] - lo[0], y = hi[1] - lo[1], z = hi[2] - lo[2]; return x < 0 ? 0 : x * y + y * z + z * x; }

#define BINS 12
static void build(Bvh *b, const float *lo, const float *hi, int ni, int s, int c)
{
    Node *d = b->n + ni; box(b, lo, hi, s, c, d); d->first = s; d->count = c; if (c <= 4) return;
    float clo[3] = {1e30f, 1e30f, 1e30f}, chi[3] = {-1e30f, -1e30f, -1e30f};
    for (int i = s; i < s + c; i++) for (int k = 0; k < 3; k++) { float m = lo[3 * b->id[i] + k] + hi[3 * b->id[i] + k]; clo[k] = mn(clo[k], m); chi[k] = mx(chi[k], m); }
    float best = 1e30f; int ba = -1, bs = 0;
    for (int k = 0; k < 3; k++) {
        float w = chi[k] - clo[k]; if (w < 1e-9f) continue;
        float bl[BINS][3], bh[BINS][3]; int bc[BINS] = {0}; for (int q = 0; q < BINS; q++) for (int e = 0; e < 3; e++) { bl[q][e] = 1e30f; bh[q][e] = -1e30f; }
        for (int i = s; i < s + c; i++) { int t = b->id[i]; int q = (int)((lo[3 * t + k] + hi[3 * t + k] - clo[k]) / w * BINS); if (q >= BINS) q = BINS - 1; if (q < 0) q = 0; bc[q]++; for (int e = 0; e < 3; e++) { bl[q][e] = mn(bl[q][e], lo[3 * t + e]); bh[q][e] = mx(bh[q][e], hi[3 * t + e]); } }
        float ra[BINS]; int rc[BINS]; float l[3] = {1e30f, 1e30f, 1e30f}, h[3] = {-1e30f, -1e30f, -1e30f}; int n = 0;
        for (int q = BINS - 1; q > 0; q--) { for (int e = 0; e < 3; e++) { l[e] = mn(l[e], bl[q][e]); h[e] = mx(h[e], bh[q][e]); } n += bc[q]; ra[q] = area(l, h); rc[q] = n; }
        for (int e = 0; e < 3; e++) { l[e] = 1e30f; h[e] = -1e30f; } n = 0;
        for (int q = 0; q < BINS - 1; q++) { for (int e = 0; e < 3; e++) { l[e] = mn(l[e], bl[q][e]); h[e] = mx(h[e], bh[q][e]); } n += bc[q]; if (!n || !rc[q + 1]) continue; float cost = area(l, h) * n + ra[q + 1] * rc[q + 1]; if (cost < best) { best = cost; ba = k; bs = q; } }
    }
    int m = s;
    if (ba >= 0) { float w = chi[ba] - clo[ba]; int j = s + c - 1; while (m <= j) { int t = b->id[m]; int q = (int)((lo[3 * t + ba] + hi[3 * t + ba] - clo[ba]) / w * BINS); if (q >= BINS) q = BINS - 1; if (q <= bs) m++; else { b->id[m] = b->id[j]; b->id[j--] = t; } } }
    if (m == s || m == s + c) m = s + c / 2;
    int l = b->nn; b->nn += 2; d->first = l; d->count = 0; build(b, lo, hi, l, s, m - s); build(b, lo, hi, l + 1, m, s + c - m);
}

void *rt_build(const float *v, const int *t, int nt)
{
    Bvh *b = calloc(1, sizeof(Bvh)); b->nt = nt; b->id = malloc(sizeof(int) * (nt + 1)); b->n = malloc(sizeof(Node) * (2 * nt + 2)); b->a = malloc(12 * (size_t)(nt + 1)); b->e1 = malloc(12 * (size_t)(nt + 1)); b->e2 = malloc(12 * (size_t)(nt + 1));
    float *lo = malloc(12 * (size_t)(nt + 1)), *hi = malloc(12 * (size_t)(nt + 1));
    for (int i = 0; i < nt; i++) { b->id[i] = i; for (int k = 0; k < 3; k++) { float p = v[3 * t[3 * i] + k], q = v[3 * t[3 * i + 1] + k], r = v[3 * t[3 * i + 2] + k]; lo[3 * i + k] = mn(p, mn(q, r)); hi[3 * i + k] = mx(p, mx(q, r)); } }
    b->nn = 1; if (nt) build(b, lo, hi, 0, 0, nt); else { memset(b->n, 0, sizeof(Node)); }
    for (int j = 0; j < nt; j++) { int i = b->id[j]; for (int k = 0; k < 3; k++) { float p = v[3 * t[3 * i] + k]; b->a[3 * j + k] = p; b->e1[3 * j + k] = v[3 * t[3 * i + 1] + k] - p; b->e2[3 * j + k] = v[3 * t[3 * i + 2] + k] - p; } }
    b->rev = malloc(sizeof(int) * (nt + 1)); for (int j = 0; j < nt; j++) b->rev[b->id[j]] = j;
    free(lo); free(hi); return b;
}
void rt_free(void *p) { Bvh *b = p; if (!b) return; free(b->id); free(b->rev); free(b->n); free(b->a); free(b->e1); free(b->e2); free(b); }

static inline int slab(const Node *d, const float *o, const float *inv, float tmax, float *tn)
{
    float t0 = 0, t1 = tmax; for (int k = 0; k < 3; k++) { float a = (d->lo[k] - o[k]) * inv[k], b = (d->hi[k] - o[k]) * inv[k]; if (a > b) { float s = a; a = b; b = s; } t0 = mx(t0, a); t1 = mn(t1, b * 1.0000004f); } *tn = t0; return t0 <= t1;
}
/* closest hit, or any hit when any != 0. Returns the triangle, -1 for none. */
static int trace(const Bvh *b, const float *o, const float *d, float tmax, int any, float *ot, float *ou, float *ov)
{
    if (!b->nt) return -1; float inv[3]; for (int k = 0; k < 3; k++) inv[k] = 1.f / (fabsf(d[k]) < 1e-12f ? (d[k] < 0 ? -1e-12f : 1e-12f) : d[k]);
    int st[96], sp = 0, hit = -1; float tn; if (!slab(b->n, o, inv, tmax, &tn)) return -1; st[sp++] = 0;
    while (sp) {
        const Node *n = b->n + st[--sp];
        if (n->count) {
            for (int j = n->first; j < n->first + n->count; j++) {
                const float *a = b->a + 3 * j, *e = b->e1 + 3 * j, *f = b->e2 + 3 * j; float p[3] = {d[1] * f[2] - d[2] * f[1], d[2] * f[0] - d[0] * f[2], d[0] * f[1] - d[1] * f[0]}; float det = e[0] * p[0] + e[1] * p[1] + e[2] * p[2];
                if (fabsf(det) < 1e-20f) continue; float id = 1.f / det, s[3] = {o[0] - a[0], o[1] - a[1], o[2] - a[2]}, u = (s[0] * p[0] + s[1] * p[1] + s[2] * p[2]) * id; if (u < -1e-6f || u > 1.000001f) continue;
                float q[3] = {s[1] * e[2] - s[2] * e[1], s[2] * e[0] - s[0] * e[2], s[0] * e[1] - s[1] * e[0]}, v = (d[0] * q[0] + d[1] * q[1] + d[2] * q[2]) * id; if (v < -1e-6f || u + v > 1.000001f) continue;
                float t = (f[0] * q[0] + f[1] * q[1] + f[2] * q[2]) * id; if (t <= 0 || t >= tmax) continue; tmax = t; hit = b->id[j]; if (any) return hit; if (ot) { *ot = t; *ou = u; *ov = v; }
            }
            continue;
        }
        float ta, tb; int l = n->first, ha = slab(b->n + l, o, inv, tmax, &ta), hb = slab(b->n + l + 1, o, inv, tmax, &tb);
        if (ha && hb) { if (ta < tb) { st[sp++] = l + 1; st[sp++] = l; } else { st[sp++] = l; st[sp++] = l + 1; } } else if (ha) st[sp++] = l; else if (hb) st[sp++] = l + 1;
    }
    return hit;
}

void rt_hit(void *p, const float *o, const float *d, const float *tmax, int n, int *tri, float *t, float *uv)
{
#pragma omp parallel for schedule(dynamic, 512)
    for (int i = 0; i < n; i++) { float a = 0, u = 0, v = 0; tri[i] = trace(p, o + 3 * i, d + 3 * i, tmax[i], 0, &a, &u, &v); t[i] = a; uv[2 * i] = u; uv[2 * i + 1] = v; }
}
void rt_any(void *p, const float *o, const float *d, const float *tmax, int n, uint8_t *hit)
{
#pragma omp parallel for schedule(dynamic, 512)
    for (int i = 0; i < n; i++) hit[i] = tmax[i] > 0 && trace(p, o + 3 * i, d + 3 * i, tmax[i], 1, 0, 0, 0) >= 0;
}

static inline float radical(uint32_t i) { i = (i << 16) | (i >> 16); i = ((i & 0x55555555u) << 1) | ((i & 0xAAAAAAAAu) >> 1); i = ((i & 0x33333333u) << 2) | ((i & 0xCCCCCCCCu) >> 2); i = ((i & 0x0F0F0F0Fu) << 4) | ((i & 0xF0F0F0F0u) >> 4); i = ((i & 0x00FF00FFu) << 8) | ((i & 0xFF00FF00u) >> 8); return i * 2.3283064365386963e-10f; }
/* inside: share of rays that meet the back of a triangle first, near 1 for points buried in another part.
   open sky share over the hemisphere, cosine weighted; a hit at distance t counts (1 - t / reach)^fall. ground: hits on the plane y = ground count as half open */
void rt_ao(void *p, const float *o, const float *nrm, int n, int rays, float reach, float bias, float fall, float ground, float *out, float *inside)
{
#pragma omp parallel for schedule(dynamic, 128)
    for (int i = 0; i < n; i++) {
        const float *N = nrm + 3 * i; float a[3], b[3]; float s = N[2] >= 0 ? 1.f : -1.f, k = -1.f / (s + N[2]), m = N[0] * N[1] * k; a[0] = 1 + s * N[0] * N[0] * k; a[1] = s * m; a[2] = -s * N[0]; b[0] = m; b[1] = s + N[1] * N[1] * k; b[2] = -N[1];
        uint32_t h = (uint32_t)i * 2654435761u; h ^= h >> 15; float rot = (h & 0xffff) / 65536.f, sum = 0, back = 0; float q[3] = {o[3 * i] + N[0] * bias, o[3 * i + 1] + N[1] * bias, o[3 * i + 2] + N[2] * bias};
        for (int r = 0; r < rays; r++) {
            float u = (r + .5f) / rays, v = radical(r) + rot; v -= floorf(v); float rr = sqrtf(u), ph = 6.2831853f * v, x = rr * cosf(ph), y = rr * sinf(ph), z = sqrtf(mx(0, 1 - u)); float d[3]; for (int c = 0; c < 3; c++) d[c] = a[c] * x + b[c] * y + N[c] * z;
            float t = 0, uu, vv; int hit = trace(p, q, d, reach, 0, &t, &uu, &vv); float open = 1; if (hit >= 0) { open = 1 - powf(1 - t / reach, fall); const Bvh *b_ = p; int j = b_->rev[hit]; const float *e = b_->e1 + 3 * j, *f = b_->e2 + 3 * j; if (d[0] * (e[1] * f[2] - e[2] * f[1]) + d[1] * (e[2] * f[0] - e[0] * f[2]) + d[2] * (e[0] * f[1] - e[1] * f[0]) > 0) back += 1; }
            if (ground > -1e8f && d[1] < 0) { float tg = (ground - q[1]) / d[1]; if (tg > 0 && (hit < 0 || tg < t)) open = mn(open, .45f + .55f * mn(1, tg / 1.2f)); }
            sum += open;
        }
        out[i] = sum / rays; if (inside) inside[i] = back / rays;
    }
}

/* uv triangles into an image: triangle index and barycentrics per texel (row 0 = top, uv v up). Later triangles do not overwrite. */
void rt_raster(const float *uv, int nt, int w, int h, int *id, float *bary)
{
    for (int k = 0; k < nt; k++) {
        const float *q = uv + 6 * k; float ax = q[0] * w, ay = (1 - q[1]) * h, bx = q[2] * w, by = (1 - q[3]) * h, cx = q[4] * w, cy = (1 - q[5]) * h; double A = (double)(bx - ax) * (cy - ay) - (double)(by - ay) * (cx - ax); if (fabs(A) < 1e-12) continue;
        int x0 = (int)floorf(mn(ax, mn(bx, cx)) - .5f), x1 = (int)ceilf(mx(ax, mx(bx, cx)) - .5f), y0 = (int)floorf(mn(ay, mn(by, cy)) - .5f), y1 = (int)ceilf(mx(ay, mx(by, cy)) - .5f); if (x0 < 0) x0 = 0; if (y0 < 0) y0 = 0; if (x1 >= w) x1 = w - 1; if (y1 >= h) y1 = h - 1;
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) {
            float px = x + .5f, py = y + .5f; double wa = ((double)(bx - px) * (cy - py) - (double)(by - py) * (cx - px)) / A, wb = ((double)(cx - px) * (ay - py) - (double)(cy - py) * (ax - px)) / A, wc = 1 - wa - wb; if (wa < -1e-6 || wb < -1e-6 || wc < -1e-6) continue;
            int i = y * w + x; if (id[i] >= 0) continue; id[i] = k; bary[3 * i] = (float)wa; bary[3 * i + 1] = (float)wb; bary[3 * i + 2] = (float)wc;
        }
    }
}

/* nearest filled texel for every empty one within r steps: src holds flat indices, -1 where nothing is near */
void rt_dilate(const uint8_t *mask, int w, int h, int r, int *src)
{
    int n = w * h; int *nx = malloc(sizeof(int) * n); for (int i = 0; i < n; i++) src[i] = mask[i] ? i : -1;
    for (int p = 0; p < r; p++) {
        memcpy(nx, src, sizeof(int) * n); int ch = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            int i = y * w + x; if (src[i] >= 0) continue; int best = -1; long bd = 1L << 60;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue; int s = src[yy * w + xx]; if (s < 0) continue; long ex = s % w - x, ey = s / w - y, d = ex * ex + ey * ey; if (d < bd) { bd = d; best = s; } }
            if (best >= 0) { nx[i] = best; ch = 1; }
        }
        memcpy(src, nx, sizeof(int) * n); if (!ch) break;
    }
    free(nx);
}

/* skyline bottom-left packing. w, h in texels, sorted by the caller; rot out: 1 when turned a quarter. Returns how many did not fit. */
int rt_pack(const int *w, const int *h, int n, int W, int H, int *x, int *y, uint8_t *rot)
{
    typedef struct { int x, y, w; } Seg; Seg *s = malloc(sizeof(Seg) * (n + W + 8)); int ns = 1, fail = 0; s[0].x = 0; s[0].y = 0; s[0].w = W;
    for (int i = 0; i < n; i++) {
        int bi = -1, br = 0; long bs = 1L << 60;
        for (int r = 0; r < 2; r++) {
            int a = r ? h[i] : w[i], b = r ? w[i] : h[i]; if (a > W || (r && w[i] == h[i])) continue;
            for (int k = 0; k < ns; k++) {
                if (s[k].x + a > W) break; int top = 0, left = a, j = k; long waste = 0; while (left > 0) { if (s[j].y > top) { waste += (long)(s[j].y - top) * (a - left); top = s[j].y; } int u = s[j].w < left ? s[j].w : left; waste += (long)(top - s[j].y) * u; left -= s[j].w; j++; }
                if (top + b > H) continue; long score = (long)(top + b) * 4096 + waste / 4; if (score < bs) { bs = score; bi = k; br = r; }
            }
        }
        if (bi < 0) { fail++; x[i] = y[i] = -1; continue; }
        int a = br ? h[i] : w[i], b = br ? w[i] : h[i], top = 0, left = a, j = bi; while (left > 0) { if (s[j].y > top) top = s[j].y; left -= s[j].w; j++; }
        x[i] = s[bi].x; y[i] = top; rot[i] = br; int x0 = s[bi].x, x1 = x0 + a, e = bi; Seg tail = {0, 0, 0}; int has = 0;
        while (e < ns && s[e].x < x1) { if (s[e].x + s[e].w > x1) { tail.x = x1; tail.y = s[e].y; tail.w = s[e].x + s[e].w - x1; has = 1; } e++; }
        int add = 1 + has, del = e - bi; memmove(s + bi + add, s + e, sizeof(Seg) * (ns - e)); ns += add - del; s[bi].x = x0; s[bi].y = top + b; s[bi].w = a; if (has) s[bi + 1] = tail;
        for (int k = 0; k + 1 < ns;) { if (s[k].y == s[k + 1].y) { s[k].w += s[k + 1].w; memmove(s + k + 1, s + k + 2, sizeof(Seg) * (ns - k - 2)); ns--; } else k++; }
    }
    free(s); return fail;
}
