"""Rebuild the forty fitted P09 meshes from the supplied Alma OBJ files.

Run from the project root with Blender, NumPy, SciPy, Pillow and PyYAML.
No Blender or Python dependency at runtime. The original FBX and OBJs are read only.
"""
import heapq
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

import numpy as np
from PIL import Image
from scipy.spatial import ConvexHull, cKDTree
import yaml

ROOT = Path('Assets/Workerborn')
CENTER = np.array([0., 1.459, -.012])


def unit(v):
    return v / np.maximum(1e-12, np.linalg.norm(v, axis=-1, keepdims=True))


def smooth(a, b, value):
    s = np.clip((value - a) / (b - a), 0., 1.)
    return s * s * (3. - 2. * s)


class Skull:
    def __init__(self, folder):
        # P09 splits the cranium and the face. Use their shared outer envelope,
        # not a sphere. Exclude the lower face, mouth, ears and neck.
        parts = []
        for sex in ('Female', 'Male'):
            scalp = np.load(folder / f'SkinHead_{sex}.npz')['v']
            face = np.load(folder / f'{sex}_Face_01.npz')['v']
            parts += [scalp, face[(face[:, 1] > 1.409) & (abs(face[:, 0]) < .076)]]
        planes = ConvexHull(np.concatenate(parts) - CENTER).equations
        self.planes = (planes[:, :3] / -planes[:, 3:4]).T

    def radius(self, direction):
        return 1 / np.max(direction @ self.planes, axis=1, keepdims=True)

    def fit(self, v, source=None):
        # A collapsed triangle can put its new vertex far beyond either end
        # of the strand. Snap only these outliers back to the source surface.
        if source is not None:
            distance, nearest = cKDTree(source).query(v)
            v[distance > 1.4] = source[nearest[distance > 1.4]]
        # The source mannequin is in centimetres and has a longer forehead.
        radial = (v - [0., 181., -24.5]) / [9.45, 10.5, 11.45]
        direction = unit(radial)
        depth = np.linalg.norm(radial, axis=1, keepdims=True)
        # Preserve relief between locks, compressing occluded roots more
        # than the visible silhouette. The ends keep their authored length.
        relief = .005 + .070 * np.logaddexp(0., (depth - 1.) * 18.) / 18.
        crown = CENTER + direction * (self.radius(direction) + relief)
        hanging = CENTER + (v - [0., 181., -24.5]) * [.0078, .0075, .0079]
        influence = smooth(163., 176., v[:, 1:2]) * (1. - smooth(1.36, 2.05, depth))
        result = hanging + (crown - hanging) * influence
        # Lay long rear locks over the nape, without pulling bangs backwards.
        rear = smooth(.05, .10, -result[:, 2]) * (1. - smooth(1.26, 1.40, result[:, 1]))
        result[:, 2] -= rear * .018
        return result

    def hairline(self, segments=56, rings=15):
        # A close-fitting underlayer follows the forehead, temples and nape
        # between open locks. A single pole and welded rings avoid splits.
        theta = np.arange(segments) * 2 * np.pi / segments
        front = np.cos(theta)
        end = 1.61 - .36 * smooth(.15, .86, front) + .76 * smooth(.05, .90, -front)
        end += .16 * np.exp(-((front - .36) / .15) ** 2) + .022 * np.cos(theta * 7)
        phi = np.arange(1, rings + 1)[:, None] * end / rings
        dirs = np.stack([np.sin(phi) * np.sin(theta), np.cos(phi), np.sin(phi) * front], axis=-1)
        dirs = np.vstack([[0, 1, 0], dirs.reshape(-1, 3)])
        v = CENTER + dirs * (self.radius(dirs) + .0022)
        t = []
        for j in range(segments):
            a, b = j + 1, 1 + (j + 1) % segments
            t.append([0, a, b])
            for _ in range(1, rings):
                t.extend([[a, a + segments, b], [b, a + segments, b + segments]])
                a, b = a + segments, b + segments
        return v, np.array(t)


def normals(v, t):
    tri = v[t]
    a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
    cross = np.cross(b - a, c - a)
    ns = np.zeros_like(v)
    # Angle weighting keeps a long, narrow triangle from dominating a curl.
    for i in range(3):
        origin = tri[:, i]
        arms = [unit(tri[:, j] - origin) for j in range(3) if j != i]
        angle = np.arccos(np.clip(np.sum(arms[0] * arms[1], axis=1), -1., 1.))
        np.add.at(ns, t[:, i], unit(cross) * angle[:, None])
    tiny = np.linalg.norm(ns, axis=1) < 1e-7
    ns[tiny] = v[tiny] - CENTER
    return unit(ns)


def rings_to_keep(locks, budget):
    """Spend triangles on bends across the hairstyle, always retaining complete sections."""
    keep = [{0, len(lock) - 1} for lock in locks]
    spans = []

    def enqueue(i, a, b):
        if b - a < 2:
            return
        lock = locks[i]
        u = np.arange(1, b - a)[:, None, None] / (b - a)
        delta = lock[a + 1:b] - (lock[a] + u * (lock[b] - lock[a]))
        error = np.sum(delta ** 2, axis=2).max(axis=1)
        mid = error.argmax()
        heapq.heappush(spans, (-error[mid], i, a, b, a + 1 + mid))

    for i, lock in enumerate(locks):
        # Keep a middle section even on a straight lock with tapered tips.
        mid = len(lock) // 2
        keep[i].add(mid)
        budget -= 4 * lock.shape[1]
        enqueue(i, 0, mid)
        enqueue(i, mid, len(lock) - 1)
    while spans and budget > 0:
        error, i, a, b, mid = heapq.heappop(spans)
        if -error < .0003 ** 2:
            break
        cost = 2 * locks[i].shape[1]
        if cost > budget:
            continue
        budget -= cost
        keep[i].add(mid)
        enqueue(i, a, mid)
        enqueue(i, mid, b)
    return [np.array(sorted(rows)) for rows in keep]


def profile_columns(lock, count):
    # Fine flyaways need more samples along their length than around them.
    # Simplify the same profile corners on every row so the edges still flow
    # along the lock. Keep corners with the largest silhouette contribution.
    columns = np.arange(lock.shape[1])
    while len(columns) > count:
        p = lock[:, columns]
        a = np.roll(p, 1, axis=1)
        edge = unit(np.roll(p, -1, axis=1) - a)
        height = np.cross(p - a, edge)
        columns = np.delete(columns, np.sum(height ** 2, axis=(0, 2)).argmin())
    return columns


def sections(lock):
    grid = np.arange(len(lock) * lock.shape[1]).reshape(lock.shape[:2])
    following = np.roll(grid, -1, axis=1)
    quad = np.stack([grid[:-1], following[:-1], following[1:], grid[1:]], axis=-1)
    return quad[..., [[0, 1, 2], [2, 3, 0]]].reshape(-1, 3)


def strand_coordinates(lock, i):
    # Project the widest part across the P09 texture strip. Each column
    # follows the same fibres from root to tip, including around braids.
    centered = lock - lock.mean(axis=1, keepdims=True)
    profile = centered[np.argmax(np.sum(centered ** 2, axis=(1, 2)))]
    axis = np.linalg.svd(profile, full_matrices=False)[2][0]
    u = profile @ axis
    if u[np.argmax(abs(u))] < 0:  # SVD axis signs vary between implementations.
        u = -u
    span = np.clip(np.ptp(u) * 5., .045, .29)
    offset = .025 + (.95 - span) * ((i * .61803398875) % 1.)
    return offset + span * (u - u.min()) / max(np.ptp(u), 1e-8)


def reduced_geometry(obj, skull):
    # Free-form ornaments retain the OBJ UVs and the Blender reduction.
    vertices, triangles, texcoords, shading, across = [], [], [], [], []
    budget = int(obj['budget'])
    start = 0
    if 't' in obj:
        v = skull.fit(obj['v'], obj['source'])
        t = obj['t']
        vertices.append(v)
        triangles.append(t)
        texcoords.append(obj['uv'])
        shading.append(normals(v, t))
        across.append(np.clip(.5 + v[:, 0] * 3, .02, .98))
        budget -= len(t)
        start = len(v)

    raw = [obj[f'lock{i}'] for i in range(sum(k.startswith('lock') for k in obj.files))]
    if raw:
        dense = np.vstack([lock.reshape(-1, 3) for lock in raw])
        fitted = skull.fit(dense)
        lengths = [lock.size // 3 for lock in raw]
        locks = [v.reshape(lock.shape) for v, lock in zip(np.split(fitted, np.cumsum(lengths)[:-1]), raw)]
        # Aim for ten intervals along each lock before adding more sides.
        detail = max(4, round(budget / (len(locks) * 2 * 10)))
        profiles = [profile_columns(lock, detail) for lock in locks]
        sampled = [lock[:, cols] for lock, cols in zip(locks, profiles)]
        for i, (lock, cols, rows) in enumerate(zip(locks, profiles, rings_to_keep(sampled, budget))):
            # Sample the normals of the original fitted surface, before any
            # sections disappear. Preserve OBJ loop UVs on both sides of a seam.
            full = lock.reshape(-1, 3)
            n = normals(full, sections(lock)).reshape(lock.shape)
            kept = sampled[i][rows]
            v = kept.reshape(-1, 3)
            uv = obj[f'uv{i}']
            following = np.roll(cols, -1) - 1
            first, last = uv[rows[:-1]], uv[rows[1:] - 1]
            quad = np.stack([first[:, cols, 0], first[:, following, 1],
                             last[:, following, 2], last[:, cols, 3]], axis=2)
            texcoords.append(quad[:, :, [[0, 1, 2], [2, 3, 0]]].reshape(-1, 3, 2))
            vertices.append(v)
            triangles.append(sections(kept) + start)
            shading.append(n[rows][:, cols].reshape(-1, 3))
            across.append(np.tile(strand_coordinates(lock, i)[cols], len(rows)))
            start += len(v)
    return (np.vstack(vertices), np.vstack(triangles), np.vstack(texcoords),
            np.vstack(shading), np.concatenate(across))


def make_mesh(obj, skull):
    v, t, corner_uv, n, across = reduced_geometry(obj, skull)
    # Test in Unity's stored precision. Narrow tip rings can still collapse
    # when the double-precision fit is rounded to float.
    a, b, c = v.astype('<f4')[t].transpose(1, 0, 2)
    valid = np.linalg.norm(np.cross(b - a, c - a), axis=1) > 1.e-10
    t = t[valid]
    # UV0 retains per-loop strand islands and their seams. Repair invalid
    # coordinates on the affected corners only. UV1 is seamless across islands.
    uv = corner_uv[valid].reshape(-1, 2)
    broken = ~np.isfinite(uv).all(axis=1) | (abs(uv - .5) > .52).any(axis=1)
    uv[broken] = .5 + .8 * (v[t.ravel()[broken]][:, :2] - CENTER[:2])
    corners, inverse = np.unique(np.column_stack([t.ravel(), np.clip(uv, 0, 1)]), axis=0, return_inverse=True)
    indices = corners[:, 0].astype(int)
    v, n, t = v[indices], n[indices], inverse.reshape(-1, 3)
    uv = corners[:, 1:]
    cap, faces = skull.hairline()
    t = np.vstack([t, faces + len(v)])
    uv = np.vstack([uv, .5 + (cap[:, [0, 2]] - CENTER[[0, 2]]) * 4])
    n = np.vstack([n, normals(cap, faces)])
    v = np.vstack([v, cap])
    # Distance from the crown includes swept-back strands as well as
    # hanging hair. The cap follows the root tint and stays fixed in cloth.
    delta = v - [0., 1.553, -.012]
    length = np.linalg.norm(delta * [.6, 1., .65], axis=1)
    root_tip = np.clip(length / max(.17, np.percentile(length, 99)), 0, 1)
    root_tip[-len(cap):] = 0.
    across = np.concatenate([across[indices], np.zeros(len(cap))])
    data = np.column_stack([v, n, uv, across, root_tip]).astype('<f4')
    assert len(v) < 65536 and np.isfinite(data).all() and t.max() < len(v)
    assert np.allclose(np.linalg.norm(n, axis=1), 1.)
    # P09CurlGuides routes only the dense set away from mesh cloth.
    assert (len(t) > 20000) == (int(obj['budget']) > 20000)
    return data, t.astype('<u2')


def write_asset(index, data, triangles):
    from unity_yaml import write, vec
    template = ROOT / 'Models/EquipmentDrops/field_belt.asset'
    mesh = yaml.safe_load(template.read_text().split('--- !u!43 &4300000\n')[1])['Mesh']
    mesh['m_Name'] = f'AlmaHair_{index:02}'
    v = data[:, :3]
    low, high = v.min(0), v.max(0)
    bounds = dict(m_Center=vec(*map(float, (low + high) * .5)), m_Extent=vec(*map(float, (high - low) * .5)))
    mesh['m_LocalAABB'] = bounds
    mesh['m_SubMeshes'] = [dict(serializedVersion=2, firstByte=0, indexCount=triangles.size, topology=0,
                                baseVertex=0, firstVertex=0, vertexCount=len(v), localAABB=bounds)]
    mesh['m_IndexBuffer'] = triangles.tobytes().hex()
    vertices = mesh['m_VertexData']
    # No normal map: store position, normal and two UV channels in one stream.
    for i, channel in enumerate(vertices['m_Channels']):
        offset, size = {0: (0, 3), 1: (12, 3), 4: (24, 2), 5: (32, 2)}.get(i, (0, 0))
        channel.update(offset=offset, dimension=size)
    vertices.update(m_VertexCount=len(v), m_DataSize=data.nbytes, _typelessdata=data.tobytes().hex())
    write(ROOT / f'Models/StylizedHair/AlmaHair_{index:02}.asset', [(43, 4300000, 'Mesh', mesh, False)])


def preview_head(folder, body='Female'):
    parts = [np.load(folder / (name + '.npz')) for name in (f'SkinHead_{body}', body + '_Face_01')]
    p = np.vstack([part['v'] for part in parts])
    triangles = np.vstack([parts[0]['t'], parts[1]['t'] + len(parts[0]['v'])])
    return np.column_stack([p, normals(p, triangles), np.zeros((len(p), 4))]), triangles


def portrait(head, hair, yaw=.58, size=112, extent=None, center=None):
    # Orthographic, depth-tested render of the same triangles used in game.
    v, idx = hair
    bottom = min(1.324, v[:, 1].min())
    top = v[:, 1].max()
    extent = extent or max(.253, top - bottom, np.ptp(v[:, 0])) * 1.13
    center = center or (top + bottom) / 2.
    data = np.vstack([head[0], v])
    triangles = np.vstack([head[1], idx.astype(int) + len(head[0])])
    front = unit(np.array([np.sin(yaw), .07, np.cos(yaw)]))
    right = unit(np.cross(front, [0., 1., 0.]))
    axes = np.array([right, np.cross(front, right), front])
    dim = size * 2
    p = (data[:, :3] - [0., center, -.015]) @ axes.T
    p[:, :2] = (p[:, :2] / extent + .5) * dim
    xy = p[triangles, :2]
    lo = np.clip(np.floor(xy.min(1)).astype(int), 0, dim)
    hi = np.clip(np.ceil(xy.max(1)).astype(int), 0, dim)
    span = hi - lo
    counts = span[:, 0] * span[:, 1]
    ids = np.repeat(np.arange(len(xy)), counts)
    index = np.arange(len(ids)) - np.repeat(np.cumsum(counts) - counts, counts)
    x = lo[ids, 0] + index % span[ids, 0]
    y = lo[ids, 1] + index // span[ids, 0]
    a, b, c = xy.transpose(1, 0, 2)
    ba, ca = b - a, c - a
    denom = ba[:, 0] * ca[:, 1] - ca[:, 0] * ba[:, 1]
    px, py = x + .5 - a[ids, 0], y + .5 - a[ids, 1]
    valid = abs(denom[ids]) > 1e-9
    denom[abs(denom) < 1e-9] = 1
    u = (px * ca[ids, 1] - py * ca[ids, 0]) / denom[ids]
    w = (py * ba[ids, 0] - px * ba[ids, 1]) / denom[ids]
    inside = valid & (u >= 0) & (w >= 0) & (u + w <= 1)
    u, w, x, y, ids = [a[inside] for a in (u, w, x, y, ids)]
    weights = np.column_stack([1 - u - w, u, w])
    tri = triangles[ids]
    depth = (p[tri, 2] * weights).sum(1)
    z = np.full((dim, dim), -np.inf)
    np.maximum.at(z, (y, x), depth)
    visible = depth == z[y, x]
    values = (weights[visible, :, None] * data[tri[visible]]).sum(1)
    normal = unit(values[:, 3:6])
    normal *= np.where(normal @ front < 0, -1, 1)[:, None]
    light = unit([-.45, .8, .54])
    shade = .72 + .28 * smooth(-.35, .85, normal @ light)
    glint = np.clip(normal @ unit(front + light), 0, 1) ** 18
    rgb = np.tile([237., 197., 169.], (len(values), 1))
    locks = ids[visible] >= len(head[1])
    rgb[locks] = [113., 65., 48.] + smooth(.19, .95, values[locks, 9:10]) * [40., 24., 10.]
    rgb = rgb * shade[:, None] + (glint * np.where(locks, 33., 7.))[:, None]
    image = np.zeros((dim, dim, 4), np.uint8)
    image[y[visible], x[visible], :3] = np.clip(rgb, 0, 255)
    image[y[visible], x[visible], 3] = 255
    return Image.fromarray(image).resize((size, size), Image.Resampling.LANCZOS)


def build(folder):
    skull = Skull(folder)
    head = preview_head(folder)
    atlas = Image.new('RGBA', (8 * 112, 5 * 112))
    for i in range(1, 41):
        with np.load(folder / f'{i}.npz') as obj:
            hair = make_mesh(obj, skull)
        write_asset(i, *hair)
        atlas.paste(portrait(head, hair), ((i - 1) % 8 * 112, (i - 1) // 8 * 112))
    atlas.save(ROOT / 'Resources/P09Previews/StylizedHair.png')


if __name__ == '__main__':
    with TemporaryDirectory() as directory:
        subprocess.run(['blender', '-b', '--factory-startup', '--python-exit-code', '1',
                        '-P', 'Tools/extract_stylized_hair.py', '--', directory], check=True)
        build(Path(directory))
