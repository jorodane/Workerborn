"""Bake readable P09 rod and float meshes. Run with Python 3 and numpy."""
from pathlib import Path
import re
import uuid
import numpy as np

ROOT = Path(__file__).resolve().parents[1] / "Assets/Workerborn"
DEST = ROOT / "Models/Fishing"
WOOD, LEATHER, STEEL, THREAD, RED = (.224, .46), (.224, .39), (.387, .66), (.237, .45), (.334, .613)
GUIDES = [(.095, .46), (.080, 1.20), (.067, 1.99), (.054, 2.69), (.044, 3.23), (.032, 3.58)]


def meta(path, importer):
    uid = uuid.uuid5(uuid.NAMESPACE_URL, "workerborn/" + path.relative_to(ROOT).as_posix()).hex
    Path(str(path) + ".meta").write_text(f"fileFormatVersion: 2\nguid: {uid}\n" + importer)
    return uid


class Mesh:
    def __init__(self):
        self.vertices = []
        self.triangles = []

    def lathe(self, profile, uv, n=12, origin=(0, 0, 0), angle=0):
        # The profile is a list of (axial height, radius) in the XY plane.
        a, b = np.cos(angle), np.sin(angle)
        start = len(self.vertices)
        for j, (height, radius) in enumerate(profile):
            for i in range(n):
                t = 2 * np.pi * i / n
                x, z = radius * np.cos(t), radius * np.sin(t)
                self.vertices.append((origin[0] + a*x + b*height, origin[1] + a*height - b*x, origin[2] + z, *uv))
                if j == 0:
                    continue
                lo = start + (j-1)*n + i
                nxt = start + (j-1)*n + (i+1) % n
                self.triangles.extend([(lo, lo+n, nxt+n), (lo, nxt+n, nxt)])
        if profile[0] == profile[-1]:
            return
        last = start + (len(profile)-1)*n
        for i in range(1, n-1):
            self.triangles.extend([(start, start+i, start+i+1), (last, last+i+1, last+i)])

    def beam(self, a, b, radius, uv):
        x, y = np.subtract(b, a)
        self.lathe([(0, radius), (np.hypot(x, y), radius)], uv, 8, (*a, 0), np.arctan2(x, y))

    def save(self, name):
        path = DEST / (name + ".asset")
        data = np.array(self.vertices)
        pos = data[:, :3]
        faces = np.array(self.triangles)
        assert 0 <= faces.min() <= faces.max() < len(pos) < 65536
        a, b, c = pos[faces].transpose(1, 0, 2)
        normal = np.zeros_like(pos)
        for indices in faces.T:
            np.add.at(normal, indices, np.cross(b-a, c-a))
        normal /= np.linalg.norm(normal, axis=1, keepdims=True)
        buf = np.column_stack((pos, normal, data[:, 3:])).astype("<f4")
        assert np.isfinite(buf).all()
        template = (ROOT / "Models/EquipmentDrops/field_coat.asset").read_text()
        lo, hi = pos.min(axis=0), pos.max(axis=0)

        def xyz(v):
            return "{x: %.8f, y: %.8f, z: %.8f}" % tuple(v)

        for key, value in [("m_Name", name), ("indexCount", faces.size), ("vertexCount", len(pos)),
                           ("m_VertexCount", len(pos)), ("m_DataSize", buf.nbytes), ("m_Center", xyz((lo+hi)/2)),
                           ("m_Extent", xyz((hi-lo)/2)), ("m_IndexBuffer", faces.astype("<u2").tobytes().hex()),
                           ("_typelessdata", buf.tobytes().hex())]:
            template = re.sub(r"(\b" + key + r": ).*", lambda m: m[1] + str(value), template)
        layout = [(0, 3), (12, 3), (0, 0), (0, 0), (24, 2)] + [(0, 0)]*9
        channels = "".join(f"    - stream: 0\n      offset: {o}\n      format: 0\n      dimension: {d}\n" for o, d in layout)
        path.write_text(template[:template.index("    m_Channels:")] + "    m_Channels:\n" +
                        channels + template[template.index("    m_DataSize:"):])
        uid = meta(path, "NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 4300000\n")
        print(name, uid, len(faces), "triangles")


def rod():
    m = Mesh()
    m.lathe([(-.24,.038), (-.216,.049), (-.19,.046), (.17,.046), (.21,.038), (.32,.032)], LEATHER)
    m.lathe([(-.25,.035), (-.236,.05), (-.197,.05)], STEEL)
    for i in range(11):
        h = -.186 + i*.032
        m.lathe([(h,.0465), (h+.004,.048), (h+.008,.0465)], WOOD)
    m.lathe([(.16,.047), (.185,.05), (.20,.044)], THREAD)
    m.beam((0,.237), (.12,.237), .036, STEEL)
    m.lathe([(y,.030-.023*(y-.3)/3.28) for y in np.linspace(.3,3.58,46)], WOOD)
    for x, y in GUIDES:
        r = .030-.023*(y-.3)/3.28
        eye = x*.41
        m.beam((0,y), (x-eye,y), .006, STEEL)
        m.lathe([(y-.045,r+.004), (y-.015,r+.004)], RED)
        m.lathe([(y-.015,r+.005), (y+.006,r+.005)], STEEL)
        ring = [(.005*np.sin(t), eye+.005*np.cos(t)) for t in np.arange(6)*np.pi/3]
        m.lathe(ring + [ring[0]], STEEL, 12, (x,y,0))
    m.save("RodBlank")
    line = Mesh()
    points = [(.133,.272), *GUIDES, (.42348,.7362)]
    for a, b in zip(points, points[1:]):
        line.beam(a,b,.0035,THREAD)
    line.save("RodCord")


def bobber():
    # One continuous silhouette. Colour boundaries share exactly the same rings.
    body, cap, stem = Mesh(), Mesh(), Mesh()
    body.lathe([(-.094,.004), (-.091,.006), (-.055,.007), (-.029,.019),
                (-.018,.027), (-.006,.032), (.005,.033)], THREAD, 20)
    cap.lathe([(.005,.033), (.013,.032), (.023,.028), (.033,.019), (.041,.008)], RED, 20)
    body.lathe([(.041,.008), (.048,.0055), (.074,.0055)], THREAD, 20)
    stem.lathe([(.074,.0055), (.083,.0075), (.12,.0075), (.125,.0055), (.127,.002)], RED, 20)
    body.save("FloatBelly")
    cap.save("FloatCap")
    stem.save("FloatStem")


if __name__ == "__main__":
    DEST.mkdir(exist_ok=True)
    meta(DEST, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    rod()
    bobber()
