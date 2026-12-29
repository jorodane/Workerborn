"""Run with blender -b --factory-startup --python-exit-code 1 -P Tests/validate_action_clips.py.

Check the exported takes themselves, before Unity's Humanoid retargeting.
"""
from pathlib import Path
import math
import re

import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1] / "Assets/Workerborn"
FOLDER = ROOT / "Models/Actions"
DATA = ROOT / "Data"
REFERENCES = (DATA / "Characters/Actions.asset").read_text()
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
    if path.stem == "DaggerThrust":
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


def check_chop(work, number, blade_direction):
    folder = ROOT.parent / "Kevin Iglesias/Human Animations/Animations/Male/Work/Chopping"
    path = folder / f"HumanM@TreeChopping{number} - Loop.fbx"
    meta = Path(str(path) + ".meta").read_text()
    guid = re.search(r"^guid: (\w+)", meta, re.M)[1]
    clip_id = re.search(r"internalID: (-?\d+)", meta)[1]
    asset = (DATA / f"Characters/Work/{work}.asset").read_text()
    assert f"loop: {{fileID: {clip_id}, guid: {guid}," in asset, work
    impact = float(re.search(r"loopImpact: (.*)", asset)[1])
    count = int(re.search(r"lastFrame: (\d+)", meta)[1])

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), anim_offset=0)
    scene = bpy.context.scene
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    start, end = rig.animation_data.action.frame_range

    def prop(frame):
        time = start + (end - start) * frame / count
        scene.frame_set(int(time), subframe=time % 1)
        return (rig.matrix_world @ rig.pose.bones["B-handProp.R"].matrix).to_quaternion()

    # The original axe runs along local Y with the blade facing -X. At contact
    # the swing has just ended and the axe stays in the cut for the next frame.
    hit = round(impact * count)
    before, contact, after = [prop(frame) for frame in (hit - 1, hit, hit + 1)]
    assert (contact @ Vector((-1, 0, 0))).dot(Vector(blade_direction)) > .95, work
    assert abs(contact.dot(before)) < .95 and abs(contact.dot(after)) > .995, work
    print(f"{work}: {path.stem}, impact {hit}/{count}")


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
check_chop("TreeChopping", "02", (-1, 0, 0))
check_chop("FirewoodChopping", "01", (0, 0, -1))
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
print(f"Validated both original axe swings and {len(takes)} authored FBX takes, including both transfer pairs, socket travel, fanning and scooping.")
