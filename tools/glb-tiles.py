#!/usr/bin/env python3
"""Split a big GLB city into drawable tiles.

A triangle is never cut. Every triangle is assigned whole to one tile, so a road ribbon
or a building edge that crosses a tile line is drawn by exactly one tile: no gap, no
double-drawn sliver, no crack.

Buildings, props and the town plateau are grouped into connected objects first, and each
object goes to the tile holding its centroid, so a building is never assembled from two
tiles and can never pop in half.
"""
import json, struct, sys, os
import numpy as np

CT = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}

def load_glb(path):
    b = open(path, 'rb').read()
    magic, ver, length = struct.unpack('<III', b[:12])
    off, js, bin_ = 12, None, None
    while off < length:
        clen, ctype = struct.unpack('<II', b[off:off+8]); off += 8
        data = b[off:off+clen]; off += clen
        if ctype == 0x4E4F534A: js = json.loads(data.decode('utf-8'))
        elif ctype == 0x004E4942: bin_ = data
    return js, bin_

def accessor(js, bin_, i):
    a = js['accessors'][i]
    bv = js['bufferViews'][a['bufferView']]
    dt = np.dtype(CT[a['componentType']]).newbyteorder('<')
    n = NC[a['type']]
    start = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
    stride = bv.get('byteStride') or (dt.itemsize * n)
    if stride == dt.itemsize * n:
        arr = np.frombuffer(bin_, dtype=dt, count=a['count'] * n, offset=start).reshape(-1, n)
    else:
        out = np.empty((a['count'], n), dtype=dt)
        for k in range(a['count']):
            out[k] = np.frombuffer(bin_, dtype=dt, count=n, offset=start + k * stride)
        arr = out
    return arr

def components(idx):
    n = int(idx.max()) + 1
    parent = np.arange(n, dtype=np.int64)
    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]; a = parent[a]
        return a
    for t in idx.reshape(-1, 3):
        a, b, c = int(t[0]), int(t[1]), int(t[2])
        ra, rb, rc = find(a), find(b), find(c)
        if ra != rb: parent[rb] = ra
        if ra != rc: parent[rc] = ra
    roots = np.array([find(i) for i in range(n)], dtype=np.int64)
    uniq, inv = np.unique(roots, return_inverse=True)
    return inv

def node_world(js):
    """World matrix per node. This map puts a translation on every building node, so a primitive read in node-local
    space lands at the origin: all the buildings stack in one place and the streets look empty."""
    nodes = js['nodes']
    def local(n):
        if 'matrix' in n:
            m = n['matrix']
            return np.array([[m[c*4+r] for c in range(4)] for r in range(4)], dtype=np.float64)
        t = n.get('translation', [0.0, 0.0, 0.0]); r = n.get('rotation', [0.0, 0.0, 0.0, 1.0]); sc = n.get('scale', [1.0, 1.0, 1.0])
        x, y, z, w = r
        R = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
                      [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                      [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]], dtype=np.float64)
        M = np.eye(4); M[:3, :3] = R * np.array(sc, dtype=np.float64)[None, :]; M[:3, 3] = t
        return M
    world = {}
    kids = set()
    for n in nodes:
        for c in n.get('children', []): kids.add(c)
    def walk(i, parent):
        M = parent @ local(nodes[i]); world[i] = M
        for c in nodes[i].get('children', []): walk(c, M)
    for i in range(len(nodes)):
        if i not in kids: walk(i, np.eye(4))
    return world


def main():
    src, outdir = sys.argv[1], sys.argv[2]
    tile = float(sys.argv[3]) if len(sys.argv) > 3 else 200.0
    object_nodes = set((sys.argv[4] if len(sys.argv) > 4 else 'Buildings,Props,Town_Ground').split(','))
    os.makedirs(outdir, exist_ok=True)
    js, bin_ = load_glb(src)
    tiles = {}
    report = []
    world = node_world(js)
    for ni, node in enumerate(js['nodes']):
        name = node.get('name', '?')
        mi = node.get('mesh')
        if mi is None: continue
        for prim in js['meshes'][mi]['primitives']:
            pos = accessor(js, bin_, prim['attributes']['POSITION']).astype(np.float64)
            nrm = accessor(js, bin_, prim['attributes']['NORMAL']).astype(np.float64)
            M = world.get(ni)
            if M is not None and not np.allclose(M, np.eye(4)):
                pos = pos @ M[:3, :3].T + M[:3, 3]
                n = nrm @ M[:3, :3].T
                ln = np.linalg.norm(n, axis=1, keepdims=True)
                nrm = n / np.maximum(ln, 1e-9)
            if 'COLOR_0' in prim['attributes']:
                col = accessor(js, bin_, prim['attributes']['COLOR_0'])
            else:
                # this map carries its colour in the glTF material rather than in vertex colour, so the material's
                # base colour is baked into the vertex colour. glTF gives it linear, the tile wants display values.
                m = js['materials'][prim.get('material', 0)] if js.get('materials') else {}
                f = m.get('pbrMetallicRoughness', {}).get('baseColorFactor', [1.0, 1.0, 1.0, 1.0])
                srgb = [min(1.0, max(0.0, c)) ** (1.0 / 2.2) * 255.0 for c in f[:3]]
                col = np.tile(np.array(srgb + [255.0], dtype=np.uint8), (len(pos), 1))
            if 'indices' in prim:
                idx = accessor(js, bin_, prim['indices']).astype(np.int64).reshape(-1)
            else:
                # non-indexed primitive: every vertex triple is one triangle
                idx = np.arange(len(pos), dtype=np.int64)
            if col.dtype != np.uint8:
                col = (np.clip(col, 0, 1) * 255).astype(np.uint8) if col.max() <= 1.0 else np.clip(col, 0, 255).astype(np.uint8)
            if col.shape[1] == 3:
                col = np.concatenate([col, np.full((len(col), 1), 255, np.uint8)], axis=1)
            mat = prim.get('material', 0)
            tri = idx.reshape(-1, 3)
            cent = pos[tri].mean(axis=1)
            if name in object_nodes:
                comp = components(idx)
                tcomp = comp[tri[:, 0]]
                uniq, inv = np.unique(tcomp, return_inverse=True)
                csum = np.zeros((len(uniq), 3)); cnt = np.zeros(len(uniq))
                np.add.at(csum, inv, cent); np.add.at(cnt, inv, 1.0)
                ccent = csum / cnt[:, None]
                gxc = np.floor(ccent[:, 0] / tile).astype(np.int64)
                gzc = np.floor(ccent[:, 2] / tile).astype(np.int64)
                gx = gxc[inv]; gz = gzc[inv]
            else:
                gx = np.floor(cent[:, 0] / tile).astype(np.int64)
                gz = np.floor(cent[:, 2] / tile).astype(np.int64)
            order = np.lexsort((gz, gx))
            sx, sz = gx[order], gz[order]
            cuts = np.flatnonzero((np.diff(sx) != 0) | (np.diff(sz) != 0)) + 1
            for chunk in np.split(order, cuts):
                kx, kz = int(gx[chunk[0]]), int(gz[chunk[0]])
                sub = tri[chunk].reshape(-1)
                vmap = np.unique(sub)
                remap = np.full(pos.shape[0], -1, dtype=np.int64); remap[vmap] = np.arange(len(vmap))
                tiles.setdefault((kx, kz), []).append({
                    'node': name, 'mat': mat, 'pos': pos[vmap], 'nrm': nrm[vmap], 'col': col[vmap],
                    'idx': remap[sub].astype(np.uint32), 'tris': len(chunk)})
                report.append((name, len(chunk)))
    manifest = []; total_bytes = 0
    # One drawable per material per tile instead of one per source node: this map has 4,848 nodes, which as separate
    # meshes made 40,454 drawables and a two-minute load. Material is what the shader needs; node identity is not.
    for key in list(tiles.keys()):
        bymat = {}
        for sub in tiles[key]:
            m = bymat.get(sub['mat'])
            if m is None:
                bymat[sub['mat']] = dict(sub)
                continue
            off = len(m['pos'])
            m['pos'] = np.concatenate([m['pos'], sub['pos']])
            m['nrm'] = np.concatenate([m['nrm'], sub['nrm']])
            m['col'] = np.concatenate([m['col'], sub['col']])
            m['idx'] = np.concatenate([m['idx'], sub['idx'] + off])
            m['tris'] += sub['tris']
            if sub['node'].startswith(('Terrain', 'Sea', 'Tree', 'City_Street', 'Building')):
                m['node'] = sub['node'].split('_')[0] if not sub['node'].startswith('City_Street') else 'City_Street'
        tiles[key] = list(bymat.values())
    for (kx, kz), subs in sorted(tiles.items()):
        allp = np.concatenate([s['pos'] for s in subs])
        lo = allp.min(axis=0); hi = allp.max(axis=0)
        span = np.maximum(hi - lo, 1e-6)
        buf = bytearray()
        buf += b'OWST' + struct.pack('<II', 1, len(subs))
        for s in subs:
            nm = s['node'].encode('ascii')[:15].ljust(16, b'\0')
            buf += struct.pack('<III', s['mat'], len(s['pos']), len(s['idx']))
            buf += struct.pack('<3f', *lo); buf += struct.pack('<3f', *span)
            buf += nm
        for s in subs:
            q = np.clip((s['pos'] - lo) / span, 0, 1)
            buf += (q * 65535.0).round().astype('<u2').tobytes()
            buf += np.clip(s['nrm'] * 127.0, -127, 127).astype(np.int8).tobytes()
            buf += s['col'].astype(np.uint8).tobytes()
            buf += s['idx'].astype('<u4').tobytes()
        fn = f"tile_{kx}_{kz}.owst"
        open(os.path.join(outdir, fn), 'wb').write(buf)
        total_bytes += len(buf)
        manifest.append({'file': fn, 'gx': kx, 'gz': kz,
            'min': [round(float(v), 2) for v in lo], 'max': [round(float(v), 2) for v in hi],
            'tris': int(sum(s['tris'] for s in subs)), 'verts': int(sum(len(s['pos']) for s in subs)),
            'nodes': sorted({s['node'] for s in subs}), 'bytes': len(buf)})
    json.dump({'tile': tile, 'tiles': manifest, 'total_bytes': total_bytes},
              open(os.path.join(outdir, 'manifest.json'), 'w'), indent=1)
    from collections import Counter
    per_node = Counter()
    for name, t in report: per_node[name] += t
    print(f"TILES tiles={len(manifest)} tileSize={tile:.0f}m bytes={total_bytes/1e6:.2f}MB")
    for n, t in per_node.most_common(): print(f"TILES node={n} tris={t}")
    for m in sorted(manifest, key=lambda m: -m['tris'])[:8]:
        print(f"TILES heaviest {m['file']} tris={m['tris']} verts={m['verts']} nodes={','.join(m['nodes'])} bytes={m['bytes']}")

if __name__ == '__main__':
    main()
