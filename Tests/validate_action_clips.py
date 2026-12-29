"""Run with blender -b --factory-startup --python-exit-code 1 -P Tests/validate_action_clips.py.

Requires PyYAML in Blender. Check FBX takes and avatar mappings before Unity retargeting.
"""
from pathlib import Path
import math
import re

import bpy
import yaml
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1] / "Assets/Workerborn"
FOLDER = ROOT / "Models/Actions"
DATA = ROOT / "Data"
REFERENCES = (DATA / "Characters/Actions.asset").read_text()
P09 = yaml.safe_load((ROOT.parent / "P09_Modular_Humanoid/Model_DATA/FBX/Body/P09_Body.fbx.meta").read_text())
AVATAR = P09["ModelImporter"]["humanDescription"]
# P09 is authored in Blender coordinates. Convert to right, up, forward in metres.
WORLD = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
LOCAL = Matrix.Diagonal((-1, 1, 1, 1))
JOINTS = ("Hips", "Head", "Arm_R", "hand_R", "hand_L", "Foot_L", "Foot_R",
          "finger_middle_proximal_R", "Upper_Leg_R", "Lower_Leg_R")


def check_avatar(path, importer, rig):
    # Copy From Other Avatar needs the serialized mapping as well as the source reference.
    assert importer["animationType"] == 3 and importer["avatarSetup"] == 2, path.name
    assert importer["lastHumanDescriptionAvatarSource"] == dict(fileID=9000000, guid=P09["guid"], type=3), path.name
    description = importer["humanDescription"]
    assert description["human"] and description["human"] == AVATAR["human"], path.name
    assert description["skeleton"] and description["skeleton"] == AVATAR["skeleton"], path.name
    parents = {node["name"]: node["parentName"] for node in description["skeleton"]}
    for mapping in description["human"]:
        bone = rig.data.bones.get(mapping["boneName"])
        assert bone is not None, (path.name, mapping["humanName"])
        while bone is not None:
            parent = bone.parent.name if bone.parent else rig.name
            assert parents[bone.name] == parent, (path.name, bone.name, parent)
            bone = bone.parent


def read_take(path):
    meta = yaml.safe_load(Path(str(path) + ".meta").read_text())
    importer = meta["ModelImporter"]
    clip, = importer["animations"]["clipAnimations"]
    assert f"fileID: {clip['internalID']}, guid: {meta['guid']}," in REFERENCES, path.name
    assert clip["takeName"] == path.stem, path.name
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), anim_offset=0)
    scene = bpy.context.scene
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    check_avatar(path, importer, rig)
    assert not any(o.type == "MESH" for o in scene.objects)
    action = rig.animation_data.action
    count = int(clip["lastFrame"])
    assert tuple(action.frame_range) == (0, count), (path.name, action.frame_range)
    assert path.stem in action.name, action.name
    names = list(JOINTS)
    if path.stem.startswith("Lift"):
        names += ["Arm_L", "forearm_R", "forearm_L", "finger_middle_proximal_L", "Lower_Leg_L",
                  "UpperChest", "Neck", "Toes_L", "Toes_R"]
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
    if clip["loopTime"]:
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
    if variant == "Limp":
        # The patient is horizontal until the hands arrive, then the shoulders
        # rise about the planted pelvis before the helper takes their weight.
        assert len(a) == 91 and abs(rate - 30) < .01
        assert b[0]["Head"].translation.y < .18 and b[0]["Hips"].translation.y < .16
        assert all((f["Hips"].translation - b[0]["Hips"].translation).length < .01 for f in b[:31])
        assert b[43]["Head"].translation.y > .5 and b[43]["Hips"].translation.y < .19
        assert a[23]["Hips"].translation.y < .36 and a[65]["Hips"].translation.y < .42
        assert b[65]["Hips"].translation.y > .48 and b[87]["Hips"].translation.y > .99
        for i, (carrier, passenger) in enumerate(zip(a, b)):
            # P09 toe joint sits 27 mm above the sole at rest. Keep support
            # through the turn, and clear the floor before tucking the heels.
            assert min(carrier["Toes_" + side].translation.y for side in "LR") < .05, i
            assert min(passenger["Foot_" + side].translation.y for side in "LR") > .08, i
            assert min(passenger["Toes_" + side].translation.y for side in "LR") > .02, i
        facing = Matrix.Rotation(math.radians(-160), 3, "Y")
        for i in range(22, 37):
            # Undo the two gameplay root frames to check the support hand.
            wrist = facing @ a[i]["hand_R"].translation
            back = b[i]["UpperChest"].translation.lerp(b[i]["Neck"].translation, .38)
            assert (wrist - (back + Vector((0, -.066, -.4)))).length < .035, (i, wrist, back)
        for name in ("Lower_Leg_L", "Lower_Leg_R", "Foot_L", "Foot_R"):
            for i in range(1, len(a)):
                assert (a[i][name].translation - a[i - 1][name].translation).length < .13, (name, i)

    palm = a[-1]["finger_middle_proximal_R"].translation
    thigh = b[-1]["Upper_Leg_R"].translation.lerp(b[-1]["Lower_Leg_R"].translation, .53)
    assert (palm - thigh).length < .17 and palm.y < thigh.y
    # The passenger leans against the back with the wrists staggered across
    # the collar. Check the actual take, including the final settling frames.
    for carrier, passenger in zip(a[-6:], b[-6:]):
        assert .17 < carrier["Hips"].translation.z - passenger["Hips"].translation.z < .23
        assert (carrier["Head"].translation - passenger["Head"].translation).length > .22
        assert .045 < passenger["hand_L"].translation.y - passenger["hand_R"].translation.y < .09
    for side in ("L", "R"):
        for part in ("Arm_", "forearm_", "hand_"):
            rotations = [frame[part + side].to_quaternion() for frame in b]
            for prev, current in zip(rotations, rotations[1:]):
                assert abs(prev.dot(current)) > math.cos(math.radians(35) / 2), (variant, side, part)
        for carrier, passenger in zip(a[-6:], b[-6:]):
            shoulder, elbow, wrist, finger = (passenger[key + side].translation for key in
                                               ("Arm_", "forearm_", "hand_", "finger_middle_proximal_"))
            upper, fore = elbow - shoulder, wrist - elbow
            center = carrier["Arm_L"].translation.lerp(carrier["Arm_R"].translation, .5)
            reach = wrist - center
            inward = 1 if side == "L" else -1
            assert upper.z > .15 and fore.x * inward > .095, (variant, side, upper, fore)
            assert abs(reach.x) < .05 and -.085 < reach.y < .03 and .09 < reach.z < .155, (variant, side, reach)
            assert 35 < math.degrees(upper.angle(fore)) < 95, (variant, side, upper, fore)
            assert math.degrees(fore.angle(finger - wrist)) < 32, (variant, side, finger - wrist)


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
