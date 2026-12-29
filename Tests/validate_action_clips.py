"""Run with blender -b --factory-startup --python-exit-code 1 -P Tests/validate_action_clips.py.

Check the exported takes themselves, before Unity's Humanoid retargeting.
"""
from pathlib import Path
import math
import re

import bpy
from mathutils import Matrix, Quaternion, Vector

ROOT = Path(__file__).resolve().parents[1] / "Assets/Workerborn"
FOLDER = ROOT / "Models/Actions"
DATA = ROOT / "Data"
REFERENCES = "\n".join((DATA / name).read_text() for name in (
    "Characters/Actions.asset", "Characters/Work/FirewoodChopping.asset", "TimberAssets.asset"))
# P09 is authored in Blender coordinates. Convert to right, up, forward in metres.
WORLD = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
LOCAL = Matrix.Diagonal((-1, 1, 1, 1))
JOINTS = ("Hips", "Head", "Arm_R", "hand_R", "hand_L", "Foot_L", "Foot_R",
          "finger_middle_proximal_R", "Upper_Leg_R", "Lower_Leg_R")


def read_take(path):
    meta = Path(str(path) + ".meta").read_text()
    guid = re.search(r"^guid: (\w+)", meta, re.M)[1]
    clip_id = re.search(r"internalID: (-?\d+)", meta)[1]
    assert f"fileID: {clip_id}, guid: {guid}," in REFERENCES, path.name
    assert "animationType: 3" in meta and "avatarSetup: 2" in meta, path.name
    assert "guid: c0184ec9a6c2e1041a635b1378110a03" in meta, path.name
    assert f"takeName: {path.stem}\n" in meta, path.name
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), anim_offset=0)
    scene = bpy.context.scene
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    assert not any(o.type == "MESH" for o in scene.objects)
    action = rig.animation_data.action
    count = int(re.search(r"lastFrame: (\d+)", meta)[1])
    assert tuple(action.frame_range) == (0, count), (path.name, action.frame_range)
    assert path.stem in action.name, action.name
    names = list(JOINTS)
    if path.stem in ("DaggerThrust", "SplitLog"):
        socket = "Weapon_Target_Hand_R"
        assert rig.pose.bones[socket].parent.name == "hand_R"
        names.append(socket)
    frames = []
    for index in range(count + 1):
        scene.frame_set(index)
        frame = {name: WORLD @ rig.matrix_world @ rig.pose.bones[name].matrix @ LOCAL for name in names}
        assert all(math.isfinite(v) for m in frame.values() for row in m for v in row)
        if frames:
            for name in JOINTS:
                assert (frame[name].translation - frames[-1][name].translation).length < .25, (path.name, name, index)
        frames.append(frame)
    if "loopTime: 1" in meta:
        for name in names:
            a, b = frames[0][name], frames[-1][name]
            assert (a.translation - b.translation).length < .005, (path.name, name)
            assert abs(a.to_quaternion().dot(b.to_quaternion())) > .999, (path.name, name)
    return scene.render.fps / scene.render.fps_base, frames


def check_split(frames):
    part = (DATA / "Characters/Parts/WoodcuttingAxe.asset").read_text()

    def value(name):
        line = re.search(rf"  {name}: (.*)", part)[1]
        return Vector([float(v) for v in re.findall(r"[xyz]: ([0-9.-]+)", line)])

    rotation = value("p09EulerAngles")
    assert rotation.y == rotation.z == 0
    local = Matrix.Translation(value("p09Position")) @ Quaternion(
        (1, 0, 0), math.radians(rotation.x)).to_matrix().to_4x4() @ Matrix.Diagonal((*value("localScale"), 1))
    radius = float(re.search(r"handleRadius: (.*)", part)[1])
    tips, gaps = [], []
    for index, frame in enumerate(frames):
        handle = frame["Weapon_Target_Hand_R"] @ local
        shaft = handle.to_3x3().col[1].normalized()
        front = frame["hand_R"] @ Vector((.024 + radius, .0571, .002))
        rear = frame["hand_L"] @ Vector((-.024 - radius, .0571, .002))
        for palm in (front, rear):
            assert (palm - handle.translation).cross(shaft).length < .015, index
        gaps.append((front - rear).dot(shaft))
        tips.append(handle @ value("workingPoint"))
    impact = float(re.search(r"loopImpact: (.*)", (DATA / "Characters/Work/FirewoodChopping.asset").read_text())[1])
    hit = round((len(frames) - 1) * impact)
    assert min(tip.z for tip in tips[:hit]) < -.2
    assert .085 < gaps[hit] < .125 and max(gaps) > .18
    assert (tips[hit] - Vector((0, .4, .65))).length < .025


def check_pair(takes, variant):
    rate, a = takes["LiftCarrier" + variant]
    other_rate, b = takes["LiftPassenger" + variant]
    assert rate == other_rate and len(a) == len(b)
    assert min(f["Hips"].translation.y for f in a) < .68
    assert min(f["Foot_L"].translation.y for f in a) > .075
    palm = a[-1]["finger_middle_proximal_R"].translation
    thigh = b[-1]["Upper_Leg_R"].translation.lerp(b[-1]["Lower_Leg_R"].translation, .53)
    assert (palm - thigh).length < .17 and palm.y < thigh.y
    reach = b[-1]["hand_R"].translation - a[-1]["Arm_R"].translation
    assert reach.y < 0 and reach.z > .03


takes = {p.stem: read_take(p) for p in sorted(FOLDER.glob("*.fbx"))}
check_split(takes["SplitLog"][1])
for suffix in ("", "Limp"):
    check_pair(takes, suffix)
fps, fan = takes["FanEmbers"]
assert abs((len(fan) - 1) / fps - .33) < .01
assert max((f["Hips"].translation - fan[0]["Hips"].translation).length for f in fan) < .002
assert max((f["hand_R"].translation - fan[0]["hand_R"].translation).length for f in fan) < .065
assert min(f["hand_R"].translation.y for f in takes["ScoopSnow"][1]) < .16
bellows, crucible = takes["WorkBellows"][1], takes["TipCrucible"][1]
for name in JOINTS:
    assert (bellows[0][name].translation - crucible[0][name].translation).length < .003
assert bellows[0]["hand_R"].translation.y - bellows[-1]["hand_R"].translation.y > .14
for frame in crucible:
    assert .28 < (frame["hand_R"].translation - frame["hand_L"].translation).length < .30
print(f"Validated {len(takes)} FBX takes, including both transfer pairs, socket travel, fanning and scooping.")
