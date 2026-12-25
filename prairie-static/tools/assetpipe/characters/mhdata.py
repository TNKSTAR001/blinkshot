"""Reader for the packed MakeHuman CC0 data shipped in the npm package `ara3d-data` 1.4.0.

A pack is gzip( magic 'PSP1'-style u32, u32 json length, json header, raw arrays ). The header lists typed arrays by name, offset and length plus a
free-form `meta` object. Target data is delta coded per target: vertex
indices always, displacement components (format 2) after joining their low and high bytes.

Base mesh coordinates are MakeHuman's own: decimetres, +Y up, facing +Z, the character's left is +X. That matches the glTF file frame of this project
(metres, +Y up, +Z forward, +X left) apart from the factor of ten.
"""
import gzip, json, os, struct
import numpy as np

DATA = os.environ.get('MH_DATA', '/tmp/claude-0/s/995252868865/scratchpad/npmprobe/ara3d-data/package/assets')
_TYPES = {'Float32Array': np.float32, 'Uint32Array': np.uint32, 'Uint16Array': np.uint16, 'Int16Array': np.int16, 'Uint8Array': np.uint8}
_MAGIC = 827344973


def read_pack(path):
    raw = open(path if os.path.isabs(path) else os.path.join(DATA, path), 'rb').read()
    if raw[:2] == b'\x1f\x8b':
        raw = gzip.decompress(raw)
    magic, n = struct.unpack('<II', raw[:8])
    if magic != _MAGIC:
        raise ValueError(f'{path}: not an asset pack')
    head = json.loads(raw[8:8 + n])
    body = raw[8 + n:]
    arrays = {e['name']: np.frombuffer(body, _TYPES[e['type']], e['length'], e['offset']).copy() for e in head['arrays']}
    return head['meta'], arrays


class Base:
    """hm08 base mesh: 13 380 body vertices followed by helper geometry used to fit clothes, eyes and hair."""
    def __init__(self):
        meta, a = read_pack('base.pack')
        self.meta = meta
        self.verts = a['positions'].reshape(-1, 3).astype(np.float64)
        self.faces = a['faceVerts'].reshape(-1, 4).astype(np.int64)      # body quads only
        self.face_uvs = a['faceUVs'].reshape(-1, 4).astype(np.int64)
        self.uvs = a['uvs'].reshape(-1, 2).astype(np.float64)
        self.regions = a['regions']
        self.joints = meta['joints']
        self.bones = meta['bones']
        off = a['wOff'].astype(np.int64)
        w = np.zeros((len(self.verts), len(self.bones)), np.float32)
        rows = np.repeat(np.arange(len(self.verts)), np.diff(off))
        w[rows, a['wBone']] = a['wVal']
        self.weights = w

    def joint(self, verts, name):
        return verts[np.asarray(self.joints[name])].mean(0)


class Targets:
    def __init__(self):
        meta, a = read_pack('targets.pack')
        self.index = meta['targets']
        self.idx = a['idx'].astype(np.int64)
        self._b = {c: (a[c + 'lo'].astype(np.uint16) | (a[c + 'hi'].astype(np.uint16) << 8)) for c in 'xyz'}
        self._cache = {}

    def get(self, name):
        """(vertex indices, deltas in decimetres)"""
        if name not in self._cache:
            off, n, scale = self.index[name]
            d = np.stack([np.cumsum(self._b[c][off:off + n], dtype=np.uint16).astype(np.int16) for c in 'xyz'], 1).astype(np.float64) * scale
            self._cache[name] = (np.cumsum(self.idx[off:off + n]), d)
        return self._cache[name]

    def __contains__(self, name):
        return name in self.index


class Proxy:
    """A mesh fitted to the base by three reference vertices, weights and a scaled offset per vertex (MakeHuman .mhclo)."""
    def __init__(self, path):
        meta, a = read_pack(path)
        self.meta = meta
        n = meta['vertexCount']
        self.refs = a['refs'].reshape(n, 3).astype(np.int64)
        self.w = a['weights'].reshape(n, 3).astype(np.float64)
        self.off = a['offsets'].reshape(n, 3).astype(np.float64)
        self.sizes = a['faceSizes']
        if (self.sizes != 4).any():
            raise ValueError('non-quad proxy')
        self.faces = a['faceVerts'].reshape(-1, 4).astype(np.int64)
        self.face_uvs = a['faceUVs'].reshape(-1, 4).astype(np.int64)
        self.uvs = a['uvs'].reshape(-1, 2).astype(np.float64)
        self.delete = a['deleteVerts'].astype(np.int64)

    def fit(self, verts):
        s = np.ones(3)
        for i, e in enumerate(self.meta.get('scale') or []):
            s[i] = abs(verts[int(e[0])][i] - verts[int(e[1])][i]) / e[2]
        return (verts[self.refs] * self.w[:, :, None]).sum(1) + self.off * s
