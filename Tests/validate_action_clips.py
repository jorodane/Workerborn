"""Run with blender -b --factory-startup --python-exit-code 1 -P Tests/validate_action_clips.py.

Requires PyYAML in Blender. Check FBX takes and avatar mappings before Unity retargeting.
"""
from pathlib import Path
import math
import re

import bpy
import yaml
from mathutils import Matrix, Vector
from mathutils.geometry import convex_hull_2d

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


def check_joint_ranges(take, i, frame, bind):
    # Measure relative to the moving pelvis and rib cage. An elbow or a
    # contact can look fine in world space even with a half-twisted limb.
    def delta(bone):
        return frame[bone].to_quaternion() @ bind[bone].to_quaternion().inverted()

    def check_angles(bone, rotation, limits):
        m = rotation.to_matrix()
        # Flexion, abduction and axial rotation in the P09 hanging pose.
        angles = (-math.atan2(m[2][1], m[1][1]),
                  sign * math.asin(max(-1, min(1, -m[0][1]))),
                  sign * math.atan2(m[0][2], m[0][0]))
        for angle, (lo, hi) in zip(angles, limits):
            assert lo <= math.degrees(angle) <= hi, (take, i, bone, math.degrees(angle), lo, hi)

    for side, sign in (("L", -1), ("R", 1)):
        arm = "Arm_" + side
        if take == "LiftCarrierLimp" and side == "L" and 59 <= i <= 96:
            # The helper turns through the pickup. Project into the moving
            # chest plane to detect an elbow reaching behind the back.
            forward = delta("UpperChest") @ Vector((0, 0, 1))
            for bone, depth in (("forearm_L", .035), ("hand_L", .105)):
                reach = frame[bone].translation - frame[arm].translation
                assert reach.dot(forward) > depth, (take, i, bone, "reaching back")
        neutral = Matrix.Rotation(sign * math.pi / 2, 3, "Z").to_quaternion()
        check_angles(arm, delta("UpperChest").inverted() @ delta(arm) @ neutral,
                     ((-48, 147), (-18, 78), (-100, 70)))
        thigh, shin, foot = (k + side for k in ("Upper_Leg_", "Lower_Leg_", "Foot_"))
        rest = bind[shin].translation - bind[thigh].translation
        neutral = Vector((0, -1, 0)).rotation_difference(rest)
        check_angles(thigh, delta("Hips").inverted() @ delta(thigh) @ neutral,
                     ((-14, 122), (-12, 49), (-30, 41)))
        upper = frame[shin].translation - frame[thigh].translation
        lower = frame[foot].translation - frame[shin].translation
        assert 3 < math.degrees(upper.angle(lower)) < 141, (take, i, side, "knee flexion")
        axis = frame[thigh].to_quaternion() @ Vector((1, 0, 0))
        assert axis.dot(upper.cross(lower).normalized()) > .99, (take, i, side, "knee direction")
        shin_axis = frame[shin].to_quaternion() @ Vector((1, 0, 0))
        assert math.degrees(axis.angle(shin_axis)) < 2, (take, i, side, "shin twist")


def add_rescue_markers(frame, bind):
    # The takes contain bones only. Rotate P09 surface offsets from the
    # bind pose so the heels follow the boots even when the toes point up.
    def mark(name, bone, offset):
        turn = frame[bone].to_quaternion() @ bind[bone].to_quaternion().inverted()
        frame[name] = Matrix.Translation(frame[bone].translation + turn @ Vector(offset))

    mark("Sternum", "Chest", (0, .061, .112))
    mark("Skull", "Head", (0, .088, .004))
    mark("LowBack", "Chest", (0, -.18, -.07))
    mark("HighBack", "Chest", (0, .11, -.125))
    for side, sign in (("L", -1), ("R", 1)):
        mark("Heel_" + side, "Foot_" + side, (-sign * .005, -.092, -.043))
        for end, z, width in (("Rear", -.036, .026), ("Ball", .111, .035)):
            for edge in (-1, 1):
                mark((side, end, edge), "Foot_" + side, (edge * width - sign * .005, -.092, z))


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
                  "Upper_Leg_L", "UpperChest", "Neck", "Toes_L", "Toes_R"]
    high_step = path.stem == "HighStep"
    if high_step:
        names += ["Upper_Leg_L", "Lower_Leg_L", "Toes_L", "Toes_R"]
    if path.stem == "DaggerThrust":
        socket = "Weapon_Target_Hand_R"
        assert rig.pose.bones[socket].parent.name == "hand_R"
        names.append(socket)
    rescue = path.stem in ("LiftCarrierLimp", "LiftPassengerLimp")
    if rescue:
        names.append("Chest")
    if rescue or high_step:
        bind = {name: WORLD @ rig.matrix_world @ rig.data.bones[name].matrix_local @ LOCAL for name in names}
    frames = []
    for index in range(count + 1):
        scene.frame_set(index)
        frame = {name: WORLD @ rig.matrix_world @ rig.pose.bones[name].matrix @ LOCAL for name in names}
        assert all(math.isfinite(v) for m in frame.values() for row in m for v in row)
        if rescue:
            check_joint_ranges(path.stem, index, frame, bind)
            add_rescue_markers(frame, bind)
        if high_step:
            # The P09 toe joint ends well inside the boot. Test the front
            # edge of the outsole and heel, including the pitch of the foot.
            for side in ("L", "R"):
                foot = "Foot_" + side
                turn = frame[foot].to_quaternion() @ bind[foot].to_quaternion().inverted()
                for mark, z in (("Tip_", .164), ("Heel_", -.043)):
                    frame[mark + side] = frame[foot].translation + turn @ Vector((0, -.092, z))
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


def sling_space(i, carrier, passenger):
    # Reconstruct a pickup from the left flank with the patient at the
    # origin. Include the two different entry footfalls and the root merge.
    def ramp(start, end):
        u = min(1, max(0, (i - start) / (end - start)))
        return u * u * (3 - 2 * u)

    yaw = Matrix.Rotation(math.radians(103 * (1 - ramp(56, 79))), 3, "Y")
    entry = -.56 * (1 - .5 * (ramp(1, 12) + ramp(8, 25)))
    a = {k: Vector((entry, 0, .38)) + yaw @ m.translation for k, m in carrier.items()}
    b = {k: Vector((0, 0, .38 * ramp(90, 121))) + m.translation for k, m in passenger.items()}
    return a, b, yaw


def check_rescue_frame(i, carrier, passenger):
    a, b, yaw = sling_space(i, carrier, passenger)

    def gap(start, end, other, far):
        # Closest points on finite segments, including parallel limbs.
        u, v, w = end - start, far - other, start - other
        uu, uv, vv = u.dot(u), u.dot(v), v.dot(v)
        uw, vw = u.dot(w), v.dot(w)
        s = min(1, max(0, (uv * vw - vv * uw) / max(1e-10, uu * vv - uv * uv)))
        t = min(1, max(0, (vw + uv * s) / vv))
        s = min(1, max(0, (uv * t - uw) / uu))
        return (w + s * u - t * v).length

    assert (a["Head"] - b["Head"]).length > .21, i
    # P09's Head pivot is at the base of the skull. Test the moving
    # head volume, including the frames between the two elbow key poses.
    head = a["Head"] + yaw @ (carrier["Head"].to_quaternion() @ Vector((0, .088, -.004)))
    for side, sign in (("L", -1), ("R", 1)):
        arm, fore, wrist, finger = (k + side for k in ("Arm_", "forearm_", "hand_", "finger_middle_proximal_"))
        for other in "LR":
            assert gap(a["Lower_Leg_" + side], a["Foot_" + side],
                       b["Lower_Leg_" + other], b["Foot_" + other]) > .12, (i, side, other)
        for start, end in ((arm, fore), (fore, wrist)):
            for near, far in ((arm, fore), (fore, wrist)):
                assert gap(a[start], a[end], b[near], b[far]) > .05, (i, side, start, near)
        for pose, rig, facing in ((a, carrier, yaw), (b, passenger, Matrix.Identity(3))):
            for start, end in ((fore, wrist), (wrist, finger)):
                segment = pose[end] - pose[start]
                along = (head - pose[start]).dot(segment) / segment.length_squared
                closest = pose[start] + segment * max(0, min(1, along))
                assert (head - closest).length > .135, (i, side, start, "carrier head clearance")
            upper = (pose[fore] - pose[arm]).normalized()
            lower = (pose[wrist] - pose[fore]).normalized()
            assert math.degrees(lower.angle(pose[finger] - pose[wrist])) < 35, (i, side, "wrist")
            assert math.degrees(lower.angle(upper)) < 135, (i, side, "elbow")
            # A plausible flexion magnitude can still be a backwards or
            # sideways elbow. P09's biceps face local +Z on both sides.
            bend = lower - upper * upper.dot(lower)
            biceps = facing @ (rig[arm].to_quaternion() @ Vector((0, 0, 1)))
            if bend.length > .06:
                assert math.degrees(bend.angle(biceps)) < 5, (i, side, "elbow direction")
            axis = Vector((1, 0, 0))
            twist = (rig[arm].to_quaternion() @ axis).angle(rig[fore].to_quaternion() @ axis)
            assert math.degrees(twist) < 60, (i, side, "forearm twist")
            # The shin and boot share a lateral axis at rest. A boot can
            # land on its marker while rotating 90 degrees against the calf.
            shin_axis = rig["Lower_Leg_" + side].to_quaternion() @ axis
            boot_axis = rig["Foot_" + side].to_quaternion() @ axis
            assert math.degrees(shin_axis.angle(boot_axis)) < 18, (i, side, "ankle roll")
            assert gap(pose[fore], pose[wrist], pose["Hips"], pose["UpperChest"]) > .07, (
                i, side, "forearm through torso")
        palm = yaw @ (carrier[wrist].to_quaternion() @ Vector((sign, 0, 0)))
        assert gap(a[fore], a[wrist], a["Upper_Leg_" + side], a["Lower_Leg_" + side]) > .075, (
            i, side, "own knee")
        assert gap(a[fore], a[wrist], b["Upper_Leg_" + side], b["Lower_Leg_" + side]) > .095, (
            i, side, "forearm through patient's thigh")
        start, release, shoulder, support = (88, 99, 98, 121) if side == "L" else (34, 82, 77, 106)
        if start <= i <= release:
            assert gap(a[wrist], a[finger], b["Upper_Leg_" + side], b["Lower_Leg_" + side]) > .12, (
                i, side, "hand inside patient's thigh")
            contact = b[wrist] - a[finger]
            assert .05 < contact.length < .085, (i, side, "wrist support")
            assert palm.dot(contact.normalized()) > .55, (i, side, "palm facing")
        if i >= shoulder:
            pad = b[fore] - a[arm]
            assert .025 < pad.y < .145 and .02 < sign * pad.x < .085 and abs(pad.z) < .075, (
                i, side, "shoulder")
        if i >= support:
            thigh = b["Upper_Leg_" + side].lerp(b["Lower_Leg_" + side], .57)
            contact = thigh - a[finger]
            assert .085 < contact.length < .14 and contact.y > .05 and -sign * contact.x > .05, (
                i, side, "cup outside of thigh")
            assert palm.y > .22 and palm.dot(contact.normalized()) > .82, (i, side, "thigh support")


def body_center(pose):
    # Approximate adult segment masses. Both P09 characters use the same
    # proportions. A hip midpoint alone misses the load of the trailing legs.
    center = .497 * pose["Hips"].lerp(pose["Neck"], .5) + .081 * pose["Neck"].lerp(pose["Skull"], .78)
    for side in "LR":
        for start, end, fraction, mass in (
            ("Arm_", "forearm_", .436, .028),
            ("forearm_", "hand_", .43, .016),
            ("hand_", "finger_middle_proximal_", .78, .006),
            ("Upper_Leg_", "Lower_Leg_", .433, .1),
            ("Lower_Leg_", "Foot_", .433, .0465),
            ("Foot_", "Toes_", .5, .0145),
        ):
            center += mass * pose[start + side].lerp(pose[end + side], fraction)
    return center


def check_balance(i, carrier, passenger):
    # Count only the planted parts of the carrier's boots. Include the
    # lateral transfer between steps, even when one whole sole is in the air.
    soles = [carrier[side, end, edge] for side in "LR" for end in ("Rear", "Ball") for edge in (-1, 1)]
    points = [p.xz for p in soles if p.y < .018]
    assert len(points) >= 3, (i, "no planted boot")
    hull = [points[k] for k in convex_hull_2d(points)]
    inside = sum(hull, Vector((0, 0))) / len(hull)
    a, b = body_center(carrier).xz, body_center(passenger).xz
    for ratio in (.75, 1., 1.25):
        load = (a + ratio * b) / (1 + ratio)
        for start, end in zip(hull, hull[1:] + hull[:1]):
            edge = (end - start).normalized()
            inward = math.copysign(1, edge.cross(inside - start))
            assert inward * edge.cross(load - start) > 0, (i, ratio, "load outside planted soles")


def check_sling(a, b):
    poses = [sling_space(i, h, p) for i, (h, p) in enumerate(zip(a, b))]

    def helper(i, bone):
        return poses[i][0][bone]

    def rider(i, bone):
        return poses[i][1][bone]

    # Face across the supine body. Only the right foot steps inside.
    for i in (29, 40, 50, 56):
        assert helper(i, "Hips").x < -.29
        assert helper(i, "Lower_Leg_L").x < rider(i, "Lower_Leg_L").x
        assert helper(i, "Lower_Leg_L").y < .1
        assert rider(i, "Foot_L").x < helper(i, "Foot_R").x < rider(i, "Foot_R").x
        assert helper(i, "Arm_R").z < helper(i, "Arm_L").z - .1
    for i in range(26, 130):
        assert (helper(i, "Foot_R") - helper(26, "Foot_R")).length < .005, (i, "right pivot")
    # Stack the loaded knee above the planted ankle until the pivot.
    # The neck advances toward the patient, past the kneeling hip.
    for i in range(25, 63):
        shin = helper(i, "Lower_Leg_R") - helper(i, "Foot_R")
        assert math.degrees(shin.angle(Vector((0, 1, 0)))) < 6, (i, "right shin")
        assert helper(i, "Neck").x - helper(i, "Hips").x > .15, (i, "side entry lean")
    # The outside leg steps over the patient's shin and lands on the
    # foot. A second kneel here would twist the planted hip.
    assert helper(68, "Foot_L").y > .25 and helper(68, "Lower_Leg_L").y > .2
    assert helper(91, "Foot_L").y < .11 and helper(91, "Lower_Leg_L").y > .35
    assert helper(83, "Arm_R").x > helper(83, "Arm_L").x + .16

    # Step over the near leg and reach directly for the far wrist. The
    # passenger's heels stay put until the shoulder starts rolling up.
    assert rider(0, "Head").y < .18 and rider(0, "Hips").y < .16
    assert rider(40, "Head").y < .18
    for i in range(15, 19):
        assert helper(i, "Heel_R").y > rider(i, "Lower_Leg_L").y + .09, (i, "entry boot clearance")
    for side in "LR":
        heel = "Heel_" + side
        for i in range(45):
            assert (rider(i, heel) - rider(0, heel)).length < .015, (i, side, "early heel slide")
        for i in range(63):
            assert rider(i, "Lower_Leg_" + side).y < .20, (i, side, "early knee lift")
            palm = helper(i, "finger_middle_proximal_" + side)
            assert (palm - rider(i, "Lower_Leg_R")).length > .25, (i, side, "reaching for knee")
    assert rider(56, "Arm_R").y > rider(56, "Arm_L").y + .09
    for i in range(63):
        drift = rider(i, "Hips") - rider(0, "Hips")
        assert math.hypot(drift.x, drift.z) < .01 and rider(i, "Upper_Leg_L").y < .14, (i, "hip roll")

    # Duck under the arm, clear the shin, then sink to meet the patient.
    # The patient should not have to lift their seat to reach the back.
    assert rider(62, "Hips").y < .16 and rider(62, "Head").y > .45
    assert helper(62, "Neck").y < helper(55, "Neck").y - .09
    assert helper(78, "Neck").y < helper(70, "Neck").y - .10
    assert helper(78, "Hips").y < helper(70, "Hips").y - .16
    assert helper(80, "Neck").y < helper(104, "Neck").y - .035
    for i in range(63, 79):
        assert rider(i, "Hips").y < .16, (i, "premature hip lift")

    # The sternum first meets the lower back, then travels up the moving
    # back as the pelvis follows. Check the whole slide, including descent.
    for i in range(76, len(poses)):
        low = helper(i, "LowBack")
        back = helper(i, "HighBack") - low
        chest = rider(i, "Sternum") - low
        along = max(0, min(1, chest.dot(back) / back.length_squared))
        assert (chest - along * back).length < .04, (i, "chest off back")
        if i == 76:
            assert along < .2, "first contact too high"
        if i >= 90:
            assert along > .45, (i, "weight still below shoulder blades")
    for i in range(79, 91):
        lift = rider(i, "Hips").y - rider(i-1, "Hips").y
        assert 0 < lift < .05, (i, "hip transfer", lift)
    assert rider(90, "Hips").y > .4
    assert rider(83, "forearm_L").x < helper(83, "Arm_L").x - .12
    # Weight comes onto the back before the second grip. The free wrist
    # swings past the shoulder while the helper's hand stays out in front.
    def free_wrist(i):
        return rider(i, "hand_L").z - helper(i, "Arm_L").z

    assert free_wrist(76) < -.08 and abs(free_wrist(79)) < .045
    assert all(free_wrist(i + 1) > free_wrist(i) for i in range(76, 85))
    for i in range(83, 93):
        assert helper(i, "Neck").z - helper(i, "Hips").z > .20, (i, "lean into load")
        assert free_wrist(i) > .145, (i, "wrist not through")

    # Each heel stays on the mat until its thigh is supported. Reversing
    # the take must also leave both feet down through the final release.
    for side, support in (("R", 106), ("L", 121)):
        heel = "Heel_" + side
        for i in range(support + 1):
            assert -.005 < rider(i, heel).y < .03, (i, side, "loose heel off mat")
        travel = rider(support, heel) - rider(90, heel)
        assert math.hypot(travel.x, travel.z) > .10, (side, "heel stuck in place")
        assert rider(support + 8, heel).y > .07, (side, "leg not gathered")
    assert rider(116, "Lower_Leg_R").y > rider(116, "Lower_Leg_L").y + .09
    # Stay folded over the knees while gathering the legs. Let the
    # second hand take the load before straightening the trunk.
    for i in range(88, len(poses)):
        check_balance(i, *poses[i][:2])
    for i in range(106, 122):
        trunk = helper(i, "Neck") - helper(i, "Hips")
        assert trunk.z > .8 * trunk.y, (i, "stood up before both thigh grips")
    assert helper(124, "Foot_L").y > .12 and helper(124, "Foot_R").y < .11
    assert helper(134, "Foot_R").y > .12 and helper(134, "Foot_L").y < .11
    assert rider(144, "Hips").y > .99

    for i, (carrier, passenger) in enumerate(zip(a, b)):
        assert min(carrier["Toes_" + side].translation.y for side in "LR") < .05, i
        assert min(passenger["Foot_" + side].translation.y for side in "LR") > .08, i
        assert min(passenger["Toes_" + side].translation.y for side in "LR") > .02, i
        check_rescue_frame(i, carrier, passenger)
        if not i:
            continue
        for side in "LR":
            for name in ("Lower_Leg_", "Foot_"):
                joint = name + side
                assert (helper(i, joint) - helper(i-1, joint)).length < .13, (joint, i)
            for part in ("Arm_", "forearm_", "hand_", "Upper_Leg_", "Lower_Leg_", "Foot_"):
                joint = part + side
                for actor in (a, b):
                    prev = actor[i-1][joint].to_quaternion()
                    rotation = actor[i][joint].to_quaternion()
                    assert abs(prev.dot(rotation)) > math.cos(math.radians(22) / 2), (i, side, part)


def check_pair(takes, variant):
    rate, a = takes["LiftCarrier" + variant]
    other_rate, b = takes["LiftPassenger" + variant]
    assert rate == other_rate and len(a) == len(b)
    assert min(f["Hips"].translation.y for f in a) < .68
    assert min(f["Foot_L"].translation.y for f in a) > .075
    if variant == "Limp":
        assert len(a) == 145 and abs(rate - 30) < .01
        check_sling(a, b)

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
            if variant == "Limp":
                # The palms cross, with the left forearm resting above
                # the right. Forcing both wrists down turns the shoulder.
                height = .075 if side == "L" else .02
                assert abs(reach.x) < .04 and abs(reach.y - height) < .025 and .13 < reach.z < .19, (
                    variant, side, reach)
                assert .005 < (finger.x - center.x) * inward < .05, (variant, side, finger)
            else:
                assert abs(reach.x) < .05 and -.085 < reach.y < .03 and .09 < reach.z < .155, (variant, side, reach)
            assert 35 < math.degrees(upper.angle(fore)) < 95, (variant, side, upper, fore)
            assert math.degrees(fore.angle(finger - wrist)) < 32, (variant, side, finger - wrist)


def check_high_step(fps, steps):
    assert len(steps) == 49 and fps == 30

    def speed(frame):
        edge = min(frame - 8, 24 - frame)
        u = max(0, min(1, edge / 6))
        return 1.71 * u * u * (3 - 2 * u)

    # Integrate one push at a time. Simpson's rule is exact on each
    # cubic ramp, so this checks the export independently of the baker.
    distance = [0]
    for i in range(24):
        distance.append(distance[-1] + (speed(i) + 4 * speed(i + .5) + speed(i + 1)) / (6 * fps))
    assert abs(distance[-1] - .57) < .00001
    distance += [distance[-1]] * 8

    for side, sign, start in (("R", 1, 0), ("L", -1, 24)):
        cycle = [steps[(start + i) % 48] for i in range(48)]
        tip = [f["Tip_" + side] for f in cycle]
        heel = [f["Heel_" + side] for f in cycle]
        hips = [f["Hips"].translation for f in cycle]
        # Yield on landing and shift over the loaded foot before lifting.
        assert hips[0].y - hips[3].y > .02 and sign * (hips[8].x - hips[0].x) > .05
        assert (hips[7] - hips[4]).length < .015
        drift = 0
        for i, z in enumerate(distance):
            for marker in (tip, heel) if i <= 16 else (tip,):
                assert abs(marker[i].y) < .005, (side, i, "lost contact")
                drift = max(drift, (marker[i] - marker[0] + Vector((0, 0, z))).length)
        assert drift < .004, (side, "sliding support", drift)
        for i, f in enumerate(cycle):
            knee = f["Lower_Leg_" + side].translation
            upper = knee - f["Upper_Leg_" + side].translation
            shin = f["Foot_" + side].translation - knee
            assert 3 < math.degrees(upper.angle(shin)) < 141, (side, i, "knee")
            sole = tip[i] - heel[i]
            assert 64 < math.degrees((-shin).angle(sole)) < 115, (side, i, "ankle")
            if i > 32:
                pitch = math.degrees(sole.angle(Vector((0, -1, 0))))
                assert pitch < 80, (side, i, "flat sole in flight")
                if 35 <= i <= 38:
                    assert pitch < 16, (side, i, "lifting snow on the instep")
        assert min(min(tip[i].y, heel[i].y) for i in range(38, 43)) > .42, (side, "boot caught in snow")
        print(f"High step {side}: boot clears {max(p.y for p in tip):.3f}m, support drift {drift*1000:.2f}mm")


takes = {p.stem: read_take(p) for p in sorted(FOLDER.glob("*.fbx"))}
check_chop("TreeChopping", "02", (-1, 0, 0))
check_chop("FirewoodChopping", "01", (0, 0, -1))
for suffix in ("", "Limp"):
    check_pair(takes, suffix)
check_high_step(*takes["HighStep"])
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
