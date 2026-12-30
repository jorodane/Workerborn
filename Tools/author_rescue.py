"""Rebuild the P09 rescue pair with Blender 4.x from the repository root.

blender -b --factory-startup --python-exit-code 1 -P Tools/author_rescue.py
"""

from pathlib import Path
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


def frame(x, y):
    y = y.normalized()
    z = x.cross(y).normalized()
    return Matrix((y.cross(z), y, z)).transposed().to_quaternion()


def joints(start, target, pole, a, b):
    delta = target - start
    d = max(abs(a - b) + 0.0003, min(a + b - 0.0003, delta.length))
    direction = delta.normalized()
    along = (a * a - b * b + d * d) / (2 * d)
    bend = (pole - direction * pole.dot(direction)).normalized()
    return direction * along + bend * math.sqrt(max(0, a * a - along * along))


def before(name):
    return rest[name].translation


def span(n, k):
    return (before(n) - before(k)).length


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

    def pos(self, n):
        if n == "Hips":
            return self.hip
        p = parent[n]
        return self.pos(p) + self.turn(p) @ (before(n) - before(p))

    def aim(self, n, k, direction):
        q = self.turn(parent[n])
        self.turns[n] = (q @ (before(k) - before(n))).rotation_difference(direction) @ q

    def leg(self, sd, upper, lower, shoe):
        t, l, f = ("Upper_Leg_" + sd, "Lower_Leg_" + sd, "Foot_" + sd)
        # Rotate both sections about the same knee axis.
        normal = upper.cross(lower).normalized()
        self.turns[t] = frame(normal, -upper) @ frame(X, before(t) - before(l)).inverted()
        self.turns[l] = frame(normal, -lower) @ frame(X, before(l) - before(f)).inverted()
        self.turns[f] = shoe

    def arm_pose(self, sd, si, upper, lower, roll, curl, droop=0):
        # The P09 bind pose points both biceps toward +Z. Align the upper
        # arm to the bend plane, then flex the elbow about its single hinge.
        u = upper.normalized()
        f = lower.normalized()
        hinge = u.cross(f).normalized()
        q = frame(u * si, -hinge * si)
        flex = u.rotation_difference(f) @ q
        self.turns["Arm_" + sd] = q
        self.turns["forearm_" + sd] = rot(f, si * roll * 0.70) @ flex
        self.turns["forarm_Twist_" + sd] = rot(f, si * roll * 0.88) @ flex
        hand = rot(f, si * roll) @ flex
        vector = before("finger_middle_proximal_" + sd) - before("hand_" + sd)
        hand = (hand @ vector).rotation_difference(f) @ hand
        if droop:
            hand = rot(f.cross(-Y).normalized(), droop) @ hand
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


def transfer(i):
    t = i / 90

    def S(a, b):
        return ramp(a, b, t)

    def arc(a, b, c):
        return S(a, b) - S(b, c)

    # Lower between the knees. The heels remain loaded through the pull.
    # Do not move the passenger root until the shoulders are loaded.
    # The seating curve cancels the runtime interpolation of the two roots.
    drop = S(0.012, 0.258)
    pull = S(0.26, 0.51)
    seat = S(0.49, 0.79)
    push = S(0.735, 0.958)
    crouch = drop - push
    # Take the slack out of the arms with the hips and back first,
    # then rock forward over the planted feet as the elbows land.
    lean = (
        6
        - 19 * arc(0.25, 0.38, 0.467)
        + 13 * arc(0.01, 0.12, 0.204)
        - 13 * drop
        + 26 * pull
        + 13 * arc(0.54, 0.74, 0.93)
        + 2 * push
    )
    yaw = -18 * (1 - S(0.06, 0.29))
    angle = rot(Y, yaw)
    look = -28 * arc(0.01, 0.17, 0.35) + 7 * arc(0.42, 0.54, 0.7)
    hip = Vector(
        (
            -0.034 * arc(0.007, 0.137, 0.28) + 0.009 * arc(0.56, 0.655, 0.755),
            0.89
            - 0.619 * crouch
            - 0.064 * arc(0.33, 0.52, 0.721)
            + 0.055 * arc(0.242, 0.35, 0.469)
            + 0.034 * arc(0.158, 0.259, 0.363)
            + 0.026 * arc(0.856, 0.952, 1),
            -0.022
            - 0.101 * drop
            - 0.106 * arc(0.09, 0.324, 0.478)
            - 0.009 * arc(0.21, 0.52, 0.714)
            + 0.144 * push
            + 0.032 * arc(0.68, 0.797, 0.96),
        )
    )
    body = rot(Y, yaw + look * 0.44) @ rot(X, lean)
    helper = Pose(
        hip,
        angle @ rot(X, lean * 0.42),
        body,
        rot(Y, yaw + look) @ rot(X, lean * 0.65 + 5 + 11 * arc(0.36, 0.49, 0.64)),
    )
    for sd, si in SIDES:
        step = S(0.008, 0.112) if si < 0 else S(0.085, 0.196)
        foot = Vector((si * 0.115, 0.095, -0.04 * si)).lerp(
            Vector((si * 0.088, 0.095, 0.121 + 0.033 * si)), step
        )
        foot.y += 0.045 * math.sin(math.pi * step)
        reset = S(0.787 + 0.053 * si, 0.888 + 0.053 * si)
        foot.z += (-0.036 - 0.033 * si) * reset
        foot.y += 0.022 * math.sin(math.pi * reset)
        a, k, e = ("Upper_Leg_" + sd, "Lower_Leg_" + sd, "Foot_" + sd)
        pos = helper.pos(a)
        direction = rot(Y, yaw + si * (8 - 8.6 * crouch))
        upper = joints(pos, foot, direction @ Z, span(a, k), span(k, e))
        helper.leg(sd, upper, foot - pos - upper, direction)
    # The rider's pelvis rests on the floor until the back has made contact.
    curl = S(0.269, 0.487)
    take = S(0.494, 0.761)
    hipb = Vector((0, 0.128, -0.38)).lerp(hip + Y * 0.13 - Z * 0.218, take)
    hipb.y -= 0.056 * arc(0.493, 0.646, 0.775)
    tilt = -88 + 111 * curl - 2.8 * arc(0.369, 0.482, 0.68) - S(0.51, 0.672) + 10 * arc(0.55, 0.74, 0.94)
    b = Pose(
        hipb,
        rot(X, -88 + 94 * curl),
        rot(X, tilt) @ rot(Z, -6 * curl),
        rot(Z, -32 * curl)
        @ rot(X, tilt + 13 * arc(0.28, 0.433, 0.579) + 3 * curl + 9 * arc(0.68, 0.818, 0.98)),
    )
    for sd, si in SIDES:
        thigh, knee, boot = ("Upper_Leg_" + sd, "Lower_Leg_" + sd, "Foot_" + sd)
        root = b.pos(thigh)
        stride = 42 + 12 * arc(0.1, 0.465, 0.732) - take
        alt = (
            0.038
            + 0.102 * S(0.31, 0.47)
            + 0.062 * S(0.461, 0.643)
            - 0.010 * arc(0.407, 0.57, 0.759)
            - 0.051 * take
        )
        heading = rot(Y, si * stride)
        upper = heading @ Z * math.sqrt(span(thigh, knee) ** 2 - alt**2) + Y * alt
        heel = 0.129 + 0.003 * si
        toe = S(0.58 + si * 0.01, 0.869 + si * 0.01)
        leg = span(knee, boot)
        # Fold the knee only after unloading the heel.
        dip = math.asin(min(0.955, clamp((root.y + alt - heel) / leg)))
        bend = dip + (1.738 - dip) * S(0.696 + 0.007 * si, 0.853 + 0.007 * si)
        shin = rot(Y, si * (stride - 14)) @ Z * math.cos(bend) - Y * math.sin(bend)
        b.leg(sd, upper, shin, rot(Y, si * (stride - 14)) @ rot(X, math.degrees(bend) - 79 + 5 * toe))

    # Guide the patient by the wrists. The elbows travel outside the
    # helper's arms and the collarbones roll forward before the forearms
    # can settle across the chest. Keep the two sides slightly out of phase.
    for sd, si in SIDES:
        side = si * X
        arm, elbow, wrist, finger = [k + sd for k in ("Arm_", "forearm_", "hand_", "finger_middle_proximal_")]
        clav = "shoulder_" + sd
        draw = S(0.245, 0.427)
        gather = S(0.396 + 0.01 * si, 0.565 + 0.01 * si)
        fold = S(0.48 + 0.022 * si, 0.732 + 0.022 * si)
        tuck = S(0.55 + 0.02 * si, 0.75 + 0.02 * si)
        b.turns[clav] = b.turn(clav) @ rot(Y, -si * 29 * curl) @ rot(Z, si * 29 * arc(0.327, 0.492, 0.704))
        helper.turns[clav] = helper.turn(clav) @ rot(Y, si * (20 * arc(0.14, 0.34, 0.44) + 2 * tuck))
        start = b.pos(arm)
        shoulder = helper.pos(arm)
        pad = shoulder + side * 0.054 + Y * (0.122 if si < 0 else 0.111) + Z * 0.018
        raised = (pad - start).normalized()
        direction = (
            (Z + side * (0.55 + 0.09 * draw + 0.49 * (1 - S(0.29, 0.417))) + Y * (0.09 + 0.44 * draw))
            .normalized()
            .lerp(raised, gather)
        )
        b.aim(arm, elbow, direction)
        front = (
            shoulder
            - side * 0.108
            + Z * (0.151 + 0.050 * arc(0.5, 0.64, 0.81))
            + Y * (0.009 if si < 0 else -0.071)
            + Y * 0.032 * arc(0.4, 0.5, 0.72)
            + Y * 0.115 * arc(0.52, 0.72, 0.90)
        )
        forward = (
            Z
            + side * (0.115 - 0.185 * draw + 0.267 * (1 - S(0.29, 0.415)) + 0.17 * arc(0.343, 0.49, 0.643))
            + Y
            * (
                0.31
                - 0.31 * draw
                + 0.06 * (1 - S(0.29, 0.407))
                + 0.062 * arc(0.355, 0.443, 0.503)
                - 0.08 * arc(0.26, 0.378, 0.451)
            )
        )
        lower = forward.normalized().lerp((front - b.pos(elbow)).normalized(), fold)
        b.arm_pose(
            sd,
            si,
            direction,
            lower,
            -15 - 32 * draw + 76 * fold,
            0.34 - 0.11 * fold,
            8 * draw + 17 * S(0.49 + 0.02 * si, 0.614 + 0.02 * si) - 12 * S(0.705, 0.90),
        )
        # Move the contact around the wrist as the hand turns palm up.
        # Match the wrist and thigh pads in CharacterDeformation.Carry.
        grip = S(0.034, 0.236)
        release = S(0.516 + 0.020 * si, 0.665 + 0.020 * si)
        close = S(0.596 + 0.022 * si, 0.730 + 0.022 * si)
        scoop = S(0.248, 0.383)
        anchor = (
            b.pos(wrist)
            + Z * (-0.043 + 0.068 * scoop)
            - Y * (0.008 + 0.046 * scoop)
            - side * (0.056 - 0.037 * scoop + 0.022 * arc(0.226, 0.324, 0.405))
        )
        thigh = b.pos("Upper_Leg_" + sd).lerp(b.pos("Lower_Leg_" + sd), 0.57)
        support = thigh - Y * 0.098 + side * 0.008
        rest = shoulder + angle @ (side * 0.126 - Y * 0.421 + Z * 0.080)
        free = shoulder + side * 0.244 - Y * 0.312 + Z * 0.229
        target = rest.lerp(anchor, grip).lerp(free, release).lerp(support, close)

        # Keep the elbows low through the pull. Uncurl one hand at a
        # time and sweep outside the knees to cradle the thighs.
        lift = S(0.245, 0.37)
        cross = S(0.403, 0.49)
        pole = (side * 0.10 - Z - Y * 0.17).lerp(-side * 0.095 - Y * 1.35 - Z * 0.55, lift)
        pole = pole.lerp(side * 0.74 - Y * 1.35 - Z * 0.34, cross)
        pole = pole.lerp(side * 1.42 + Z * 0.27 - Y * 0.29, release)
        pole = pole.lerp(side * 0.77 + Z * 1.06 - Y * 0.48, close)
        length = span(arm, elbow)
        reach = span(elbow, wrist) + span(wrist, finger)
        upper = joints(shoulder, target, pole, length, reach)
        fore = target - shoulder - upper
        helper.arm_pose(
            sd,
            si,
            upper,
            fore,
            -10 - 98 * grip + 8 * scoop + 40 * release + 17 * close,
            0.20 + 0.64 * grip - 0.67 * S(0.486 + 0.020 * si, 0.565 + 0.020 * si) + 0.43 * close,
        )
    # Remove root travel owned by the shared gameplay timeline.
    helper.hip = angle.inverted() @ helper.hip
    helper.turns = {n: angle.inverted() @ q for n, q in helper.turns.items()}
    b.hip += Z * (0.38 * (1 - seat))
    return helper, b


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


if __name__ == "__main__":
    assets = Path(__file__).resolve().parents[1] / "Assets"
    output = assets / "Workerborn/Models/Actions"
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(
        filepath=str(assets / "P09_Modular_Humanoid/Model_DATA/FBX/Body/P09_Body.fbx"), anim_offset=0
    )
    (rig,) = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    rest = {b.name: WORLD @ rig.matrix_world @ b.matrix_local @ LOCAL for b in rig.data.bones}
    parent = {b.name: b.parent.name if b.parent else None for b in rig.data.bones}
    lift, ride = zip(*(transfer(i) for i in range(91)))
    write_take("LiftCarrierLimp", lift)
    write_take("LiftPassengerLimp", ride)
