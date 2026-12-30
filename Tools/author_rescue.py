"""Rebuild the P09 rescue pair with Blender 4.x from the repository root.

blender -b --factory-startup --python-exit-code 1 -P Tools/author_rescue.py
"""

from pathlib import Path
import csv
import math
import bpy
from mathutils import Matrix, Quaternion, Vector

X, Y, Z = (Vector(v) for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)))
WORLD = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
LOCAL = Matrix.Diagonal((-1, 1, 1, 1))
SIDES = (("L", -1), ("R", 1))


def rot(axis, angle):
    return Quaternion(axis, math.radians(angle))


def clamp(u):
    return max(0.0, min(1.0, u))


def ramp(a, b, t):
    u = clamp((t - a) / (b - a))
    return u * u * (3 - 2 * u)


def before(name):
    return rest[name].translation


class Pose:
    def __init__(self, hip, pelvis, body, head):
        self.hip = hip
        self.turns = {
            "Hips": pelvis,
            "Spine": pelvis.slerp(body, 0.65),
            "Chest": body,
            "UpperChest": body,
            "Neck": body.slerp(head, 0.58),
            "Head": head,
        }

    def turn(self, n):
        return self.turns[n] if n in self.turns else self.turn(parent[n]) if parent[n] else Quaternion()

    def arm_pose(self, sd, si, upper, lower, roll, curl, cup):
        # P09 is bound in a T-pose. The authored neutral hangs down,
        # with the biceps forward. Only the forearm pronates.
        bind = rot(Z, -si * 90)
        self.turns["Arm_" + sd] = upper @ bind
        flex = lower @ bind
        axis = lower @ (-Y)
        self.turns["forearm_" + sd] = rot(axis, si * roll * 0.70) @ flex
        self.turns["forarm_Twist_" + sd] = rot(axis, si * roll * 0.88) @ flex
        hand = rot(axis, si * roll) @ flex
        finger_axis = before("finger_middle_proximal_" + sd) - before("hand_" + sd)
        palm = hand @ (-Y)
        bend = rot(axis.cross(palm).normalized(), cup)
        hand = bend @ (hand @ finger_axis).rotation_difference(axis) @ hand
        self.turns["hand_" + sd] = hand
        for finger, amount in zip(("index", "middle", "ring", "little"), (50, 58, 62, 66)):
            q = hand
            for joint, degrees in (("proximal", amount), ("intermediate", 74), ("distal", 46)):
                q = q @ rot(Z, -si * degrees * curl)
                self.turns["finger_" + finger + "_" + joint + "_" + sd] = q
        self.turns["finger_thumbs_proximal_" + sd] = hand @ rot(Z, -si * 33 * curl) @ rot(Y, si * 24 * curl)
        self.turns["finger_thumbs_intermediate_" + sd] = self.turns["finger_thumbs_proximal_" + sd] @ rot(
            Y, si * 21 * curl
        )


# Author both skeletons in the patient's frame, in metres. +X is the
# patient's right, +Z points to the feet. Frame numbers are at 30 fps.
LAST = 144
SPACING = 0.38


def keys(i, points):
    """Shape-preserving cubic. Pass through moving keys, brake at reversals."""

    def slope(a, b):
        return (b[1] - a[1]) / (b[0] - a[0])

    def tangent(k):
        if k == 0 or k == len(points) - 1:
            return 0
        a, b = slope(points[k - 1], points[k]), slope(points[k], points[k + 1])
        return 2 * a * b / (a + b) if a * b > 0 else 0

    for k, (end, value) in enumerate(points):
        if i <= end:
            if not k:
                return value
            start, previous = points[k - 1]
            t = (i - start) / (end - start)
            return (
                previous
                + (value - previous) * t * t * (3 - 2 * t)
                + (end - start) * t * (1 - t) * ((1 - t) * tangent(k - 1) - t * tangent(k))
            )
    return points[-1][1]


def yaw_at(i):
    return 103 * (1 - ramp(56, 79, i))


def seat_at(i):
    return ramp(90, 121, i)


# Positions are in metres, angles in degrees. Rotations start at the
# parent segment: the elbow and knee are hinges, never world-space poles.
def read_keys():
    tracks = {"carrier": {}, "passenger": {}}
    with Path(__file__).with_name("rescue_poses.csv").open(newline="") as source:
        for row in csv.DictReader(source):
            actor = tracks[row.pop("actor")]
            i = int(row.pop("frame"))
            for name, value in row.items():
                actor.setdefault(name, []).append((i, float(value)))
    for actor in tracks.values():
        for points in actor.values():
            assert points[0][0] == 0 and points[-1][0] == LAST
            assert all(a[0] < b[0] for a, b in zip(points, points[1:]))
    return tracks


def body_at(actor, i):
    channels = {name: keys(i, points) for name, points in tracks[actor].items()}
    p = channels.__getitem__
    hip = Vector((p("x"), p("y"), p("z")))
    pelvis = rot(Z, p("rock")) @ rot(Y, p("yaw")) @ rot(X, p("tilt"))
    body = (
        rot(Z, p("rock") * 0.52)
        @ rot(Y, p("yaw") + p("turn"))
        @ rot(X, p("tilt") + p("lean"))
        @ rot(Z, p("roll"))
    )
    head = body @ rot(Y, p("look")) @ rot(X, p("nod")) @ rot(Z, p("bank"))
    pose = Pose(hip, pelvis, body, head)
    for side, sign in SIDES:

        def at(channel):
            return p(side + "_" + channel)

        # Aim the thigh from the pelvis, then bend the shin around its
        # transverse axis. Compensate for the P09 bind knee's small offset.
        thigh = pelvis @ rot(X, -at("lift")) @ rot(Z, sign * at("out")) @ rot(Y, sign * at("twist"))
        lower = thigh @ rot(X, at("knee"))
        shoe = lower @ rot(X, at("ankle")) @ rot(Y, sign * at("toe")) @ rot(Z, sign * at("bank"))
        for bone, child, turn in (("Upper_Leg_", "Lower_Leg_", thigh), ("Lower_Leg_", "Foot_", lower)):
            axis = before(child + side) - before(bone + side)
            pose.turns[bone + side] = turn @ axis.rotation_difference(-Y)
        pose.turns["Foot_" + side] = shoe
        pose.turns["Toes_" + side] = shoe @ rot(X, -max(0, at("ankle") - 12))

        # Open the shoulder before drawing the forearm in. Align the
        # elbow axis in the chest frame, distributing roll down the arm.
        pose.turns["shoulder_" + side] = body @ rot(Y, -sign * at("protract")) @ rot(Z, sign * at("shrug"))
        upper = body @ rot(X, -at("flex")) @ rot(Z, sign * at("open")) @ rot(Y, sign * at("spin"))
        lower = upper @ rot(X, -at("elbow"))
        if actor == "carrier":
            right = side == "R"
            # The right hand goes straight to the wrist. The left palm
            # braces on the helper's own knee, then opens for the swing.
            if right:
                curl = 0.20 + 0.61 * ramp(30, 34, i)
            else:
                curl = 0.20 + 0.06 * ramp(16, 26, i) - 0.10 * ramp(44, 58, i) + 0.65 * ramp(83, 88, i)
            loose = ramp(82, 95, i) if right else ramp(99, 109, i)
            under = ramp(95, 106, i) if right else ramp(109, 121, i)
            curl += 0.48 * under - 0.66 * loose
        else:
            curl = 0.34 - 0.11 * (ramp(83, 99, i) if side == "R" else ramp(95, 108, i))
        pose.arm_pose(side, sign, upper, lower, -at("supination"), curl, at("cup"))
    return pose


tracks = read_keys()


def sling(i):
    return body_at("carrier", i), body_at("passenger", i)


def transfer(i):
    a, b = sling(i)
    # Strip only the translation and rotation already applied by gameplay.
    inverse = rot(Y, -yaw_at(i))
    centre = Z * SPACING - X * (0.56 * (1 - 0.5 * (ramp(1, 12, i) + ramp(8, 25, i))))
    a.hip = inverse @ (a.hip - centre)
    a.turns = {n: inverse @ q for n, q in a.turns.items()}
    b.hip -= Z * (SPACING * seat_at(i))
    return a, b


def write_take(name, poses):
    scene = bpy.context.scene
    rig.animation_data_clear()
    scene.name = name
    scene.frame_start = 0
    scene.frame_end = len(poses) - 1
    scene.render.fps = 30
    scene.render.fps_base = 1.0
    for bone in rig.pose.bones:
        bone.rotation_mode = "QUATERNION"
        bone.matrix_basis = Matrix.Identity(4)
    last = {}
    for i, pose in enumerate(poses):
        for n, q in pose.turns.items():
            bone = rig.pose.bones[n]
            # Convert armature-space deltas to local bind coordinates. Only the
            # pelvis has translation keys, so the clip cannot stretch a limb.
            basis = rest[n].to_quaternion()
            rel = basis.inverted() @ pose.turn(parent[n]).inverted() @ q @ basis
            local = (LOCAL @ rel.to_matrix().to_4x4() @ LOCAL).to_quaternion()
            if n in last and last[n].dot(local) < 0:
                local.negate()
            last[n] = local
            bone.rotation_quaternion = local
            bone.keyframe_insert("rotation_quaternion", frame=i, group=n)
            if n == "Hips":
                bone.location = LOCAL @ (basis.inverted() @ (pose.hip - before(n)))
                bone.keyframe_insert("location", frame=i, group=n)
    for n in last:
        bone = rig.pose.bones[n]
        bone.matrix_basis = Matrix.Identity(4)
        bone.keyframe_insert("rotation_quaternion", frame=-1, group=n)
        if n == "Hips":
            bone.keyframe_insert("location", frame=-1, group=n)
    action = rig.animation_data.action
    action.name = name
    for channel in action.fcurves:
        for key in channel.keyframe_points:
            key.interpolation = "LINEAR"
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    scene.frame_set(-1)
    bpy.ops.export_scene.fbx(
        filepath=str(output / (name + ".fbx")),
        use_selection=True,
        object_types={"ARMATURE"},
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_ALL",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        bake_anim_use_all_bones=True,
        bake_anim_simplify_factor=0.1,
        use_metadata=False,
    )
    print("Wrote", name, len(poses))


def prepare_rig():
    global rig, rest, parent, output
    assets = Path(__file__).resolve().parents[1] / "Assets"
    output = assets / "Workerborn/Models/Actions"
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(
        filepath=str(assets / "P09_Modular_Humanoid/Model_DATA/FBX/Body/P09_Body.fbx"), anim_offset=0
    )
    (rig,) = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    rest = {b.name: WORLD @ rig.matrix_world @ b.matrix_local @ LOCAL for b in rig.data.bones}
    parent = {b.name: b.parent.name if b.parent else None for b in rig.data.bones}


if __name__ == "__main__":
    prepare_rig()
    lift, ride = zip(*(transfer(i) for i in range(LAST + 1)))
    write_take("LiftCarrierLimp", lift)
    write_take("LiftPassengerLimp", ride)
