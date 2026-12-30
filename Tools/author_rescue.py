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

    def hand(self, sd, side, direction, back, curl):
        wrist = "hand_" + sd
        axis = direction.normalized()
        q = frame(axis.cross(back) * side, axis)
        finger = "finger_middle_proximal_" + sd
        r = q @ rest[wrist].to_quaternion().inverted()
        self.turns[wrist] = (r @ (before(finger) - before(wrist))).rotation_difference(axis) @ r
        qfore = self.turns["forearm_" + sd]
        self.turns["forearm_" + sd] = (self.turns[wrist] @ X).rotation_difference(qfore @ X) @ self.turns[
            wrist
        ]
        for finger, amount in zip(("index", "middle", "ring", "little"), (47, 58, 65, 69)):
            q = self.turns[wrist]
            for joint, degrees in zip(("proximal", "intermediate", "distal"), (amount, 67, 48)):
                n = "finger_" + finger + "_" + joint + "_" + sd
                q = q @ rot(Y, side * degrees * curl)
                self.turns[n] = q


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
    lean = 6 + 13 * arc(0.01, 0.12, 0.204) - 13 * drop + 26 * pull + 13 * arc(0.54, 0.74, 0.93) + 2 * push
    yaw = -18 * (1 - S(0.06, 0.29))
    angle = rot(Y, yaw)
    look = -28 * arc(0.01, 0.17, 0.35) + 7 * arc(0.42, 0.54, 0.7)
    hip = Vector(
        (
            -0.034 * arc(0.007, 0.137, 0.28) + 0.009 * arc(0.56, 0.655, 0.755),
            0.89 - 0.619 * crouch - 0.079 * arc(0.33, 0.52, 0.721) + 0.026 * arc(0.856, 0.952, 1),
            -0.022
            - 0.101 * drop
            - 0.004 * arc(0.21, 0.443, 0.625)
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
            Vector((si * 0.101, 0.095, 0.195 - 0.008 * si)), step
        )
        foot.y += 0.045 * math.sin(math.pi * step)
        reset = S(0.787 + 0.053 * si, 0.888 + 0.053 * si)
        foot.z += (0.024 + 0.006 * si) * step - 0.112 * reset
        foot.y += 0.022 * math.sin(math.pi * reset)
        a, k, e = ("Upper_Leg_" + sd, "Lower_Leg_" + sd, "Foot_" + sd)
        pos = helper.pos(a)
        direction = rot(Y, yaw + si * (8 - 6.1 * crouch))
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

    # Both forearms are guided up the outside of the shoulders.
    for sd, si in SIDES:
        side = X * si
        arm, elbow, wrist, finger = [k + sd for k in ("Arm_", "forearm_", "hand_", "finger_middle_proximal_")]
        clav = "shoulder_" + sd
        gather = S(0.257 + 0.009 * si, 0.514 + 0.009 * si)
        fold = S(0.50 + 0.014 * si, 0.8 + 0.014 * si)
        b.turns[clav] = b.turn(clav) @ rot(Y, -si * 29 * curl)
        start = b.pos(arm)
        pad = (
            helper.pos(arm)
            + side * (0.054 + 0.012 * arc(0.39, 0.52, 0.687))
            + Y * (0.122 if si < 0 else 0.111)
            + Z * 0.018
        )
        raised = (pad - start).normalized()
        direction = (Z + 0.33 * side + Y * 0.34).normalized().lerp(raised, gather)
        direction += side * 0.35 * arc(0.23, 0.385, 0.515)
        b.aim(arm, elbow, direction)
        front = (
            helper.pos(arm)
            - side * 0.108
            + Z * (0.151 + 0.064 * arc(0.5, 0.68, 0.866))
            + Y * (0.009 if si < 0 else -0.071)
            + Y * 0.053 * arc(0.36, 0.646, 0.834)
        )
        forward = (
            Z + side * 0.12 + Y * (-0.075 + 1.13 * arc(0.241, 0.365, 0.457) - 0.26 * arc(0.438, 0.56, 0.665))
        )
        lower = forward.normalized().lerp((front - b.pos(elbow)).normalized(), fold)
        b.aim(elbow, wrist, lower)
        b.hand(sd, si, lower, side * 0.82 + Z * fold, 0.47 - 0.12 * fold)
        # Maintain the first grasp until the elbow is supported. Slide one
        # hand at a time down the outside before turning palm up.
        handoff = S(0.478 + 0.021 * si, 0.732 + 0.021 * si)
        grasp = S(0.02, 0.238)
        anchor = b.pos(wrist).lerp(b.pos(elbow), 0.18) + side * 0.067
        anchor += (Z * 0.040 - Y * 0.012 + side * 0.021) * S(0.365, 0.465)
        thigh = b.pos("Upper_Leg_" + sd).lerp(b.pos("Lower_Leg_" + sd), 0.53)
        support = thigh - Y * 0.093 + side * 0.008
        shoulder = helper.pos(arm)
        free = shoulder + angle @ (side * 0.126 - Y * 0.439 + Z * 0.092)
        target = free.lerp(anchor, grasp)
        pole = (side * 0.88 - Z * 0.33 - Y * 0.39).lerp(side * 0.96 - Y * 0.95 + Z * 0.38, S(0.30, 0.425))
        length = span(arm, elbow)
        reach = span(elbow, wrist) + span(wrist, finger)
        lead = joints(shoulder, target, pole, length, reach)
        tuck = joints(shoulder, support, side * 0.18 + Z * 1.15 - Y * 0.13, length, reach)
        opening = ramp(0, 0.60, handoff)
        closing = ramp(0.33, 1, handoff)
        low = (side * 0.86 - Y + Z * 0.15).normalized() * length
        upper = lead.lerp(low, opening).lerp(tuck, closing)
        helper.aim(arm, elbow, upper)
        initial = (target - shoulder - lead).normalized()
        final = (support - shoulder - tuck).normalized()
        pass_knee = (side * 0.34 - Y * 0.32 + Z).normalized()
        fore = initial.lerp(pass_knee, ramp(0, 0.47, handoff))
        fore = fore.lerp((side * 0.14 - Y).normalized(), ramp(0.285, 0.719, handoff))
        fore = fore.lerp(final, ramp(0.54, 1, handoff)).normalized()
        helper.aim(elbow, wrist, fore)
        helper.hand(
            sd,
            si,
            fore,
            side * (1 - 0.47 * closing) - Y * closing + Z * 0.23,
            0.17 + 0.43 * grasp - 0.19 * handoff,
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
