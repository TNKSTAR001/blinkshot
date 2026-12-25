/* Ambient occlusion over a triangle soup (binned BVH, any-hit rays) and attribute rasterising in UV space. Called from bake.py. */
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
typedef struct { float lo[3], hi[3]; int a, n; } Nd;                 /* n > 0: leaf over n triangles from a; n == 0: children a, a + 1 */
typedef struct { Nd *nd; int nn; int *ix; float *t; int nt; } Bvh;  /* t: 9 floats per ordered triangle, v0 e1 e2 */
static void grow(Nd *d, const float *b) { for (int k = 0; k < 3; k++) { if (b[k] < d->lo[k]) d->lo[k] = b[k]; if (b[k + 3] > d->hi[k]) d->hi[k] = b[k + 3]; } }
static float area(const float *lo, const float *hi) { float x = hi[0] - lo[0], y = hi[1] - lo[1], z = hi[2] - lo[2]; return x < 0 ? 0 : x * y + y * z + z * x; }
static void build(Bvh *b, int node, int a, int n, const float *bx) {
  Nd *d = b->nd + node; for (int k = 0; k < 3; k++) { d->lo[k] = 1e30f; d->hi[k] = -1e30f; } float cl[3] = {1e30f, 1e30f, 1e30f}, ch[3] = {-1e30f, -1e30f, -1e30f};
  for (int i = a; i < a + n; i++) { const float *q = bx + 6 * b->ix[i]; grow(d, q); for (int k = 0; k < 3; k++) { float c = (q[k] + q[k + 3]) * .5f; if (c < cl[k]) cl[k] = c; if (c > ch[k]) ch[k] = c; } }
  d->a = a; d->n = n; if (n <= 4) return; int ax = 0; for (int k = 1; k < 3; k++) if (ch[k] - cl[k] > ch[ax] - cl[ax]) ax = k; float w = ch[ax] - cl[ax]; if (w < 1e-7f) return;
  enum { B = 12 }; Nd bn[B]; int cnt[B] = {0}; for (int i = 0; i < B; i++) for (int k = 0; k < 3; k++) { bn[i].lo[k] = 1e30f; bn[i].hi[k] = -1e30f; }
  #define BIN(i) ({ const float *q_ = bx + 6 * b->ix[i]; int j_ = (int)(((q_[ax] + q_[ax + 3]) * .5f - cl[ax]) / w * B); j_ < 0 ? 0 : j_ >= B ? B - 1 : j_; })
  for (int i = a; i < a + n; i++) { int j = BIN(i); cnt[j]++; grow(bn + j, bx + 6 * b->ix[i]); }
  float ra[B]; int rc[B]; Nd r = bn[B - 1]; int c = cnt[B - 1]; ra[B - 1] = area(r.lo, r.hi); rc[B - 1] = c; for (int i = B - 2; i > 0; i--) { float q[6]; for (int k = 0; k < 3; k++) { q[k] = bn[i].lo[k]; q[k + 3] = bn[i].hi[k]; } grow(&r, q); c += cnt[i]; ra[i] = area(r.lo, r.hi); rc[i] = c; }
  Nd l = bn[0]; c = cnt[0]; float best = 1e30f; int cut = -1; for (int i = 0; i < B - 1; i++) { if (i) { float q[6]; for (int k = 0; k < 3; k++) { q[k] = bn[i].lo[k]; q[k + 3] = bn[i].hi[k]; } grow(&l, q); c += cnt[i]; } if (!c || !rc[i + 1]) continue; float s = area(l.lo, l.hi) * c + ra[i + 1] * rc[i + 1]; if (s < best) { best = s; cut = i; } }
  if (cut < 0) return; int i = a, j = a + n - 1; while (i <= j) { if (BIN(i) <= cut) i++; else { int t = b->ix[i]; b->ix[i] = b->ix[j]; b->ix[j] = t; j--; } } int nl = i - a; if (!nl || nl == n) return;
  int c0 = b->nn; b->nn += 2; d->a = c0; d->n = 0; build(b, c0, a, nl, bx); build(b, c0 + 1, a + nl, n - nl, bx); }
Bvh *bvh_new(const float *v, int nt) {
  Bvh *b = malloc(sizeof(Bvh)); b->nt = nt; b->nd = malloc(sizeof(Nd) * (2 * (size_t)nt + 2)); b->ix = malloc(sizeof(int) * (nt + 1)); float *bx = malloc(sizeof(float) * 6 * (nt + 1));
  for (int i = 0; i < nt; i++) { b->ix[i] = i; const float *p = v + 9 * i; for (int k = 0; k < 3; k++) { bx[6 * i + k] = fminf(p[k], fminf(p[k + 3], p[k + 6])); bx[6 * i + k + 3] = fmaxf(p[k], fmaxf(p[k + 3], p[k + 6])); } }
  b->nn = 1; build(b, 0, 0, nt, bx); b->t = malloc(sizeof(float) * 9 * (nt + 1)); for (int i = 0; i < nt; i++) { const float *p = v + 9 * b->ix[i]; float *t = b->t + 9 * i; for (int k = 0; k < 3; k++) { t[k] = p[k]; t[k + 3] = p[k + 3] - p[k]; t[k + 6] = p[k + 6] - p[k]; } } free(bx); return b; }
void bvh_free(Bvh *b) { free(b->nd); free(b->ix); free(b->t); free(b); }
/* nearest hit distance below tmax, or tmax */
static float cast(const Bvh *b, const float *o, const float *d, float tmax) {
  float inv[3]; for (int k = 0; k < 3; k++) inv[k] = 1.f / (fabsf(d[k]) < 1e-9f ? (d[k] < 0 ? -1e-9f : 1e-9f) : d[k]); int st[64], sp = 0; st[sp++] = 0; float best = tmax;
  while (sp) { const Nd *n = b->nd + st[--sp]; float t0 = 0, t1 = best; for (int k = 0; k < 3; k++) { float a = (n->lo[k] - o[k]) * inv[k], c = (n->hi[k] - o[k]) * inv[k]; if (a > c) { float q = a; a = c; c = q; } if (a > t0) t0 = a; if (c < t1) t1 = c; } if (t0 > t1) continue;
    if (!n->n) { st[sp++] = n->a; st[sp++] = n->a + 1; continue; }
    for (int i = n->a; i < n->a + n->n; i++) { const float *t = b->t + 9 * i, *e1 = t + 3, *e2 = t + 6; float px = d[1] * e2[2] - d[2] * e2[1], py = d[2] * e2[0] - d[0] * e2[2], pz = d[0] * e2[1] - d[1] * e2[0], det = e1[0] * px + e1[1] * py + e1[2] * pz; if (fabsf(det) < 1e-14f) continue; float id = 1 / det, tx = o[0] - t[0], ty = o[1] - t[1], tz = o[2] - t[2], u = (tx * px + ty * py + tz * pz) * id; if (u < 0 || u > 1) continue; float qx = ty * e1[2] - tz * e1[1], qy = tz * e1[0] - tx * e1[2], qz = tx * e1[1] - ty * e1[0], v = (d[0] * qx + d[1] * qy + d[2] * qz) * id; if (v < 0 || u + v > 1) continue; float s = (e2[0] * qx + e2[1] * qy + e2[2] * qz) * id; if (s > 1e-5f && s < best) best = s; } }
  return best; }
static uint32_t hash(uint32_t x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
/* occ: openness 0..1; ground: half extents of a shadowed ground patch under the vehicle (0 = none) */
void ao(const Bvh *b, const float *pos, const float *nor, int n, int rays, float reach, float bias, const float *ground, float *occ, int threads) {
  #pragma omp parallel for num_threads(threads) schedule(dynamic, 256)
  for (int i = 0; i < n; i++) { const float *p = pos + 3 * i, *m = nor + 3 * i; float l = m[0] * m[0] + m[1] * m[1] + m[2] * m[2]; if (l < .25f) { occ[i] = -1; continue; } float t[3], s[3]; if (fabsf(m[1]) < .9f) { t[0] = m[2]; t[1] = 0; t[2] = -m[0]; } else { t[0] = 0; t[1] = -m[2]; t[2] = m[1]; } l = 1 / sqrtf(t[0] * t[0] + t[1] * t[1] + t[2] * t[2]); for (int k = 0; k < 3; k++) t[k] *= l; s[0] = m[1] * t[2] - m[2] * t[1]; s[1] = m[2] * t[0] - m[0] * t[2]; s[2] = m[0] * t[1] - m[1] * t[0];
    float o[3] = {p[0] + m[0] * bias, p[1] + m[1] * bias, p[2] + m[2] * bias}, r0 = hash(i) * 2.3283064e-10f, sum = 0; for (int j = 0; j < rays; j++) { float u1 = (j + .5f) / rays, u2 = r0 + j * .61803399f; u2 -= floorf(u2); float r = sqrtf(u1), f = 6.2831853f * u2, a = r * cosf(f), c = r * sinf(f), z = sqrtf(1 - u1); float d[3] = {t[0] * a + s[0] * c + m[0] * z, t[1] * a + s[1] * c + m[1] * z, t[2] * a + s[2] * c + m[2] * z}; float h = cast(b, o, d, reach); float q = h >= reach ? 1 : h / reach; q *= q;
      if (h >= reach && ground && ground[0] > 0 && d[1] < -1e-3f) { float g = (o[1]) / -d[1], x = o[0] + d[0] * g, zz = o[2] + d[2] * g, ex = fmaxf(fabsf(x) - ground[0], 0), ez = fmaxf(fabsf(zz) - ground[1], 0), e = sqrtf(ex * ex + ez * ez); q = fminf(1, .18f + e * 1.6f); } sum += q; } occ[i] = sum / rays; } }
/* rasterise per-corner attributes into a W x H map; cover is 1 inside, ids give the owning triangle */
void uvraster(const float *uv, const float *att, int na, int nt, int W, int H, float *out, int *id, float pad) {
  for (int t = 0; t < nt; t++) { const float *q = uv + 6 * t; float x[3], y[3]; for (int k = 0; k < 3; k++) { x[k] = q[2 * k] * W - .5f; y[k] = (1 - q[2 * k + 1]) * H - .5f; } float det = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]); if (fabsf(det) < 1e-12f) continue; int x0 = (int)floorf(fminf(x[0], fminf(x[1], x[2])) - pad), x1 = (int)ceilf(fmaxf(x[0], fmaxf(x[1], x[2])) + pad), y0 = (int)floorf(fminf(y[0], fminf(y[1], y[2])) - pad), y1 = (int)ceilf(fmaxf(y[0], fmaxf(y[1], y[2])) + pad); if (x0 < 0) x0 = 0; if (y0 < 0) y0 = 0; if (x1 > W - 1) x1 = W - 1; if (y1 > H - 1) y1 = H - 1;
    float s = fabsf(det), hx[3], e; for (int k = 0; k < 3; k++) { int a = (k + 1) % 3, c = (k + 2) % 3; hx[k] = hypotf(x[c] - x[a], y[c] - y[a]) / s; }
    for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { float b1 = ((i - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (j - y[0])) / det, b2 = ((x[1] - x[0]) * (j - y[0]) - (i - x[0]) * (y[1] - y[0])) / det, b0 = 1 - b1 - b2; e = fminf(b0 / hx[0], fminf(b1 / hx[1], b2 / hx[2])); if (e < -pad) continue; int o = j * W + i; if (e < 0 && id[o] >= 0) continue; id[o] = e < 0 ? -2 : t; for (int k = 0; k < na; k++) out[(size_t)o * na + k] = b0 * att[(3 * t) * na + k] + b1 * att[(3 * t + 1) * na + k] + b2 * att[(3 * t + 2) * na + k]; } } }
