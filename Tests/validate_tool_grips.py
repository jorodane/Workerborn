"""Check P09 palm alignment in the shipped socket, without a Unity import."""
import math
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
from unity_asset_geometry import GUIDS, documents, multiply, transform, trs

DATA = ROOT / "Assets/Workerborn/Data/Characters"
RIG = ROOT / "Assets/P09_Modular_Humanoid/Model_DATA/Prefab/P09_Human.prefab"


def socket_matrix():
    scene = {d["_id"]: d for d in documents(RIG)}
    socket = next(d["GameObject"] for d in scene.values()
                  if d.get("GameObject", {}).get("m_Name") == "Weapon_Target_Hand_R")
    node = scene[socket["m_Component"][0]["component"]["fileID"]]["Transform"]
    parent = scene[node["m_Father"]["fileID"]]["Transform"]
    # The imported hand bone is a stripped transform in the modular prefab.
    assert GUIDS[parent["m_CorrespondingSourceObject"]["guid"]].name == "P09_Body.fbx"
    return trs(node["m_LocalPosition"], node["m_LocalRotation"], node["m_LocalScale"])


def in_hand(socket, part):
    # Unity's Quaternion.Euler applies Z, X and then Y.
    matrix = multiply(socket, trs(part["p09Position"], {}, {}))
    for axis in "yxz":
        half = math.radians(part["p09EulerAngles"][axis]) / 2
        matrix = multiply(matrix, trs({}, {axis: math.sin(half), "w": math.cos(half)}, {}))
    return multiply(matrix, trs({}, {}, part["localScale"]))


def xyz(v):
    return [v[k] for k in "xyz"]


# Centres sampled from the handles in each source mesh's local coordinates.
TOOLS = {
    "WoodcuttingAxe": (1, (-.003, 0, 0)),
    "LegendAxe": (1, (0, 0, 0)),
    "FishingRod": (2, (0, .035, 0)),
    "Hoe": (3, (-.003, -.05, 0)),
    "HuntingDagger": (4, (.114, .024, .002)),
}
socket = socket_matrix()
for name, (grip, centre) in TOOLS.items():
    part = documents(DATA / "Parts" / (name + ".asset"))[0]["MonoBehaviour"]
    assert part["useP09Grip"] and part["toolGrip"] == grip, name
    radius = part["handleRadius"]
    assert .01 <= radius <= .022, name
    matrix = in_hand(socket, part)
    palm = transform(centre, matrix)
    assert math.dist(palm, (.024 + radius, .057, .002)) < .003, (name, palm)
    # Shaft runs across the four fingers, away from the little finger.
    direction = (-1, 0, 0) if grip == 4 else (0, 1, 0)
    axis = [a - b for a, b in zip(transform(direction, matrix), transform((0, 0, 0), matrix))]
    assert axis[2] / math.hypot(*axis) > .99, (name, axis)
    tip = transform(xyz(part["workingPoint"]), matrix)
    assert tip[2] - palm[2] > .2, (name, tip)
    if grip in (1, 2):
        other = transform(xyz(part["supportPoint"]), matrix)
        assert .07 < math.dist(palm, other) < .16 and math.dist(other[:2], palm[:2]) < .01, (name, other)
        assert (other[2] < palm[2]) == (grip == 2), name

for key, grip in {"TreeChopping": 1, "FirewoodChopping": 1, "Fishing": 2, "Gathering": 0}.items():
    clip = documents(DATA / "Work" / (key + ".asset"))[0]["MonoBehaviour"]
    assert clip.get("toolGrip", 0) == grip, key
print("Validated five P09 grips and four work clip assignments.")


# The flexible rod is a private clone of a readable mesh. Check both the
# mesh and the landmarks used by the line before importing the Unity project.
def native_points(link):
    import struct
    assert link["fileID"] == 4300000
    mesh = documents(GUIDS[link["guid"]])[0]["Mesh"]
    assert mesh["m_IsReadable"]
    data = mesh["m_VertexData"]
    buf = bytes.fromhex(data["_typelessdata"])
    assert len(buf) == 32 * data["m_VertexCount"]
    points = [row[:3] for row in struct.iter_unpack("<8f", buf)]
    indices = bytes.fromhex(mesh["m_IndexBuffer"])
    assert all(i < len(points) for i, in struct.iter_unpack("<H", indices))
    return points


rod = documents(DATA / "Parts/FishingRod.asset")[0]["MonoBehaviour"]
shaft = native_points(rod["rodBlank"])
line = native_points(rod["rodCord"])
end = xyz(rod["workingPoint"])
assert math.isclose(math.dist(end, TOOLS["FishingRod"][1]) * rod["localScale"]["y"], 1.49, abs_tol=.005)
assert len({round(y, 3) for x, y, z in shaft if y > .36}) > 40
assert min(math.dist(end, p) for p in shaft) < .015
assert min(math.dist(end, p) for p in line) < .005

# Adjacent colours of the float share full rings of vertices at each join.
prefab = documents(ROOT / "Assets/Workerborn/Prefabs/Effects/FishingBobber.prefab")
sections = [set(native_points(doc["MeshFilter"]["m_Mesh"])) for doc in prefab if "MeshFilter" in doc]
assert len(sections) == 3
body, cap, stem = sections
assert len(body & cap) == 40 and len(body & stem) == 20
assert math.isclose(max(y for x, y, z in stem), .127, abs_tol=.0001)
print("Validated flexible blank, packed line and all three joins of the fishing float.")
