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

    def leg(self, sd, upper, lower, shoe):
        t, l, f = ("Upper_Leg_" + sd, "Lower_Leg_" + sd, "Foot_" + sd)
        # Rotate both sections about the same knee axis.
        normal = upper.cross(lower).normalized()
        self.turns[t] = frame(normal, -upper) @ frame(X, before(t) - before(l)).inverted()
        self.turns[l] = frame(normal, -lower) @ frame(X, before(l) - before(f)).inverted()
        # Keep ankle flexion about the shin's hinge. A world-flat shoe
        # would roll through the calf when the knee sweeps sideways.
        lower_frame = self.turns[l]
        forward = lower_frame.inverted() @ (shoe @ Z)
        pitch = math.degrees(math.atan2(-forward.y, forward.z))
        neutral = lower_frame @ rot(X, max(-32, min(38, pitch)))
        angle = 2 * math.acos(min(1, abs(neutral.dot(shoe))))
        self.turns[f] = neutral.slerp(shoe, min(1, math.radians(16) / max(angle, 0.001)))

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


# Author both skeletons in the patient's frame, in metres. +X is the
# patient's right, +Z points to the feet. Frame numbers are at 30 fps.
LAST = 144
SPACING = 0.38


def keys(i, *points):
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


def track(i, *points):
    times, *axes = zip(*points)
    return Vector(tuple(keys(i, *zip(times, axis)) for axis in axes))


def yaw_at(i):
    return 103 * (1 - ramp(56, 79, i))


def seat_at(i):
    return ramp(90, 121, i)


def carrier_legs(a, i):
    # Step over the near leg with the right boot only. Pivot on that
    # heel while the left knee walks around the outside of the pair.
    for sd, si in SIDES:
        thigh, shin, ankle = (n + sd for n in ("Upper_Leg_", "Lower_Leg_", "Foot_"))
        p = a.pos(thigh)
        length = span(thigh, shin)
        calf = span(shin, ankle)
        start = Vector((-0.56, 0.095, SPACING)) + rot(Y, 103) @ Vector((si * 0.112, 0, -0.04 * si))
        if sd == "R":
            step = ramp(8, 25, i)
            foot = start.lerp(Vector((0.079, 0.095, 0.656)), step)
            foot.y += 0.26 * math.sin(math.pi * step)
            plant = ramp(126, 138, i)
            toe = keys(i, (0, 105), (26, 55), (56, 55), (83, 13), (125, 13), (138, 7))
            pole = (
                rot(
                    Y,
                    keys(i, (0, 103), (23, 115), (56, 107), (77, 6), (84, 1), (101, 3), (116, 9), (138, 8)),
                )
                @ Z
            )
            pitch = 0
        else:
            # Solve the kneel from knee height. The free heel rises and
            # rolls onto the toe, then clears the mat on the step out.
            bend = ramp(9, 29, i)
            heading = rot(
                Y,
                keys(
                    i,
                    (0, 99),
                    (25, 12),
                    (55, 2),
                    (69, 10),
                    (76, 11),
                    (81, 10),
                    (89, 1),
                    (97, 5),
                    (106, 4),
                    (124, 0),
                ),
            )
            pole = heading @ Z
            swing = ramp(56, 66, i) - ramp(79, 85, i)
            drop = min(length - 0.001, p.y - 0.084 - 0.226 * swing)
            knee = p + pole * math.sqrt(length**2 - drop**2) - Y * drop
            shin_path = (
                (0, 98),
                (26, 37),
                (55, 36),
                (69, 42),
                (75, 38),
                (80, 36),
                (88, 24),
                (97, 19),
                (106, 11),
            )
            back = rot(Y, keys(i, *shin_path)) @ Z
            rise = 0.046 - 0.024 * swing
            rest_foot = knee - back * math.sqrt(calf**2 - rise**2) + Y * rise
            foot = start.lerp(Vector((-0.69, 0.095, 0.59)), ramp(1, 12, i)).lerp(rest_foot, bend)
            foot.y += 0.066 * math.sin(math.pi * ramp(1, 12, i)) + 0.012 * math.sin(math.pi * bend)
            toe = keys(i, *shin_path, (126, -7))
            pitch = 76 * bend
            pole = pole.lerp((knee - p).normalized(), bend * (1 - ramp(106, 121, i)))
            plant = ramp(105, 124, i)
        foot = foot.lerp(Vector((si * 0.099, 0.095, 0.465)), plant)
        foot.y += 0.075 * math.sin(math.pi * plant)
        pitch *= 1 - plant
        upper = joints(p, foot, pole, length, calf)
        shoe = rot(Y, toe) @ rot(X, pitch)
        a.leg(sd, upper, foot - p - upper, shoe)
        a.turns["Toes_" + sd] = a.turn("Foot_" + sd) @ rot(X, -pitch * 0.68)


def patient_legs(b, i):
    for sd, si in SIDES:
        thigh, knee, boot = (n + sd for n in ("Upper_Leg_", "Lower_Leg_", "Foot_"))
        root = b.pos(thigh)
        length = span(thigh, knee)
        if sd == "R":
            # The back of the knee rolls over the support. Keeping this
            # point welded to the kneecap would twist the hip on the turn.
            alt = keys(
                i,
                (28, 0.04),
                (40, 0.312),
                (53, 0.308),
                (66, 0.315),
                (80, 0.345),
                (94, 0.32),
                (106, 0.196),
                (124, 0.151),
            )
            azimuth = keys(i, (28, 19), (41, 4), (54, 8), (75, 47), (89, 49), (123, 41))
            shin_yaw = keys(i, (25, 20), (40, 59), (57, 57), (80, 48), (117, 27))
            fold = ramp(99, 118, i)
        else:
            alt = keys(
                i,
                (56, 0.04),
                (66, 0.031),
                (75, 0.003),
                (83, 0.044),
                (97, 0.091),
                (106, 0.082),
                (117, 0.194),
                (130, 0.151),
            )
            azimuth = keys(
                i, (24, 9), (56, 10), (65, 12), (78, 65), (86, 66), (105, 46), (115, 57), (130, 41)
            )
            shin_yaw = keys(i, (25, 5), (65, 9), (78, 58), (86, 48), (99, 28), (115, 44), (130, 27))
            fold = ramp(111, 127, i)
        upper = rot(Y, si * azimuth) @ Z * math.sqrt(length**2 - alt**2) + Y * alt
        dip = math.asin(min(0.966, clamp((root.y + alt - 0.126) / span(knee, boot))))
        bend = dip + (1.738 - dip) * fold
        swivel = rot(Y, si * shin_yaw)
        shin = swivel @ Z * math.cos(bend) - Y * math.sin(bend)
        b.leg(sd, upper, shin, swivel @ rot(X, math.degrees(bend) - 79 + 5 * fold))


def arms(a, b, i, sd, si):
    side = si * X
    right = sd == "R"
    arm, elbow, wrist, finger = [k + sd for k in ("Arm_", "forearm_", "hand_", "finger_middle_proximal_")]
    clav = "shoulder_" + sd
    # First guide the far arm over the right shoulder. Only once the
    # back bears the load can the near arm be brought across the chest.
    lift = ramp(42, 65, i) if right else ramp(73, 90, i)
    hang = ramp(68, 78, i) if right else ramp(86, 96, i)
    cross = ramp(83, 99, i) if right else ramp(95, 108, i)
    shrug = ramp(39, 62, i) - ramp(66, 92, i) if right else ramp(74, 89, i) - ramp(89, 105, i)
    b.turns[clav] = b.turn(clav) @ rot(Y, -si * 29 * lift) @ rot(Z, si * 27 * shrug)
    a.turns[clav] = a.turn(clav) @ rot(Y, -si * (21 * (ramp(13, 29, i) - ramp(55, 78, i)) - 2 * hang))
    start, shoulder = b.pos(arm), a.pos(arm)
    pad = shoulder + side * 0.054 + Y * (0.111 if right else 0.122) + Z * 0.018
    if right:
        # Sweep the elbow wide before turning the wrist inward so both
        # forearms clear the carrier's head during the duck at 62.
        target = track(
            i,
            (41, 0.23, 0.124, -0.14),
            (47, 0.179, 0.157, -0.13),
            (56, 0.062, 0.337, 0.005),
            (62, 0.334, 0.58, 0.038),
            (68, 0.352, 0.767, 0.209),
            (73, 0.222, 0.738, 0.317),
            (80, 0.16, 0.662, 0.368),
        )
    else:
        target = track(
            i,
            (42, -0.175, 0.103, -0.125),
            (61, -0.372, 0.186, -0.084),
            (74, -0.331, 0.503, 0.103),
            (83, -0.383, 0.536, 0.256),
            (90, -0.284, 0.696, 0.314),
            (98, -0.18, 0.72, 0.37),
        )
    upper = (target.lerp(pad, hang) - start).normalized()
    elbow_point = start + upper * span(arm, elbow)
    # The near wrist crosses below the chin while the head is down.
    height = -0.071 if right else 0.009 - 0.04 * (1 - ramp(113, 134, i))
    front = shoulder - side * 0.108 + Z * 0.151 + Y * height
    front += (Z * 0.061 - Y * 0.018) * (ramp(77, 94, i) - ramp(111, 132, i))
    if right:
        axis = track(
            i,
            (41, -0.86, 0.65, 0.33),
            (48, -0.85, 0.67, 0.48),
            (56, -0.21, 1.02, 1),
            (61, 0.31, 0.51, 1),
            (64, 0.36, 0.41, 1),
            (68, 0.24, 0.20, 1),
            (73, 0.119, 0.125, 1),
            (80, -0.05, -0.16, 1),
        )
    else:
        axis = track(
            i,
            (45, -0.40, 0.28, 1),
            (63, -0.7, 0.7, 0.6),
            (75, -0.40, 0.58, 1),
            (84, -0.17, 0.32, 1),
            (90, 0.22, 0.08, 1),
            (97, 0.38, -0.49, 1),
        )
    fore = axis.normalized().lerp((front - elbow_point).normalized(), cross).normalized()
    b.arm_pose(sd, si, upper, fore, -15 - 32 * lift + 76 * cross, 0.34 - 0.11 * cross, 8 * lift + 5 * cross)

    # Reach to the moving patient, in order: knee, forearm, thigh.
    grip = ramp(35, 46, i) if right else ramp(70, 81, i)
    release = ramp(82, 95, i) if right else ramp(97, 109, i)
    close = ramp(95, 106, i) if right else ramp(109, 121, i)
    support = b.pos("Upper_Leg_" + sd).lerp(b.pos("Lower_Leg_" + sd), 0.57) - Y * 0.098 + side * 0.008
    cup = b.pos(wrist) + (
        track(
            i,
            (44, -0.065, -0.012, -0.043),
            (54, -0.049, -0.062, -0.016),
            (63, 0.047, -0.062, 0.011),
            (78, 0.059, -0.033, 0.024),
        )
        if right
        else Vector((-0.032, -0.052, 0.049))
    )
    loose = shoulder + a.turn("Hips") @ (side * 0.126 - Y * 0.421 + Z * 0.080)
    knee = b.pos("Lower_Leg_R")
    if right:
        scoop = knee + Vector((-0.053, 0.031, -0.16))
        free = shoulder + side * 0.259 - Y * 0.235 + Z * 0.154
    else:
        scoop = knee + Vector((-0.036, 0.046, 0.087))
        scoop = scoop.lerp(
            shoulder
            + track(
                i,
                (40, -0.067, -0.33, 0.22),
                (56, 0.008, -0.198, 0.29),
                (66, -0.139, -0.103, 0.291),
                (76, -0.242, -0.198, 0.166),
            ),
            ramp(38, 52, i),
        )
        free = shoulder + side * 0.26 - Y * 0.261 + Z * 0.155
    reach = ramp(8, 27, i)
    loose += (ramp(1, 12, i) - ramp(16, 27, i)) * (
        Vector((0.13, 0.12, -0.17)) if right else Vector((0.14, 0.084, 0.184))
    )
    goal = loose.lerp(scoop, reach).lerp(cup, grip).lerp(free, release).lerp(support, close)
    goal += (ramp(8, 17, i) - ramp(17, 31, i)) * (
        Vector((0.0, 0.118, -0.15)) if right else Vector((0.0, 0.073, 0.13))
    )
    if right:
        goal -= X * 0.092 * (ramp(35, 42, i) - ramp(42, 47, i))
    pole = (a.turn("Hips") @ (side * 0.68 - Z - Y * 0.2)).lerp(side * 0.99 - Y * 1.5 - Z * 0.26, lift)
    if not right:
        pole = pole.lerp(
            track(
                i,
                (42, -1, 0.24, 0.76),
                (54, -1, -0.34, 0.74),
                (62, -0.835, -0.51, 1.00),
                (72, -1.38, -1.28, 0.09),
                (80, -1.44, -1.495, -0.58),
                (92, -1, -1.2, -0.16),
            ),
            ramp(39, 50, i),
        )
    pole = pole.lerp(side * 1.32 + Z * 0.58 - Y * 0.075, ramp(78, 91, i) if right else release)
    pole = pole.lerp(side * 0.77 + Z * 1.06 - Y * 0.48, close)
    upper = joints(shoulder, goal, pole, span(arm, elbow), span(elbow, wrist) + span(wrist, finger))
    fore = goal - shoulder - upper
    roll = -10 - 76 * reach + 20 * grip + 15 * close - (23 if right else 41) * (grip - release)
    if not right:
        roll += 37 * (reach - ramp(40, 67, i))
    a.arm_pose(sd, si, upper, fore, roll, 0.2 + 0.35 * reach + 0.26 * grip - 0.66 * release + 0.43 * close)


def sling(i):
    yaw = yaw_at(i)
    # 29 kneel, 40 knee support, 56 draw, 62 duck under the raised arm.
    # After the pivot brake at 78, compress under the new load at 83.
    # The right hand takes the thigh at 106 and the left follows at 121.
    hip = track(
        i,
        (0, -0.56, 0.89, 0.38),
        (11, -0.585, 0.728, 0.38),
        (24, -0.422, 0.412, 0.372),
        (30, -0.36, 0.339, 0.36),
        (40, -0.355, 0.375, 0.346),
        (48, -0.353, 0.345, 0.31),
        (56, -0.318, 0.404, 0.255),
        (62, -0.302, 0.318, 0.266),
        (70, -0.173, 0.393, 0.277),
        (78, -0.046, 0.340, 0.242),
        (83, -0.025, 0.247, 0.264),
        (92, -0.011, 0.278, 0.277),
        (100, 0, 0.317, 0.284),
        (109, 0, 0.401, 0.295),
        (119, 0, 0.581, 0.356),
        (136, 0, 0.915, 0.399),
        (144, 0, 0.89, 0.401),
    )
    lean = keys(
        i,
        (0, 6),
        (14, 27),
        (28, 76),
        (39, 43),
        (47, 62),
        (56, 37),
        (62, 68),
        (71, 34),
        (78, 32),
        (83, 46),
        (92, 34),
        (101, 40),
        (111, 45),
        (137, 18),
        (144, 21),
    )
    twist = keys(i, (0, 0), (28, -16), (40, 6), (49, 29), (59, 18), (69, 11), (79, 0))
    tilt = keys(i, (10, 0), (28, -9), (46, -8), (61, -13), (74, -16), (82, -5), (105, 0))
    pelvis = rot(Y, yaw * 0.77) @ rot(X, lean * 0.36)
    body = rot(Y, yaw + twist) @ rot(X, lean) @ rot(Z, tilt)
    head = (
        rot(Y, yaw + twist * 1.34 - 47 * (ramp(51, 64, i) - ramp(64, 79, i)))
        @ rot(X, lean * 0.69 + 5)
        @ rot(Z, tilt * 0.6)
    )
    a = Pose(hip, pelvis, body, head)
    carrier_legs(a, i)

    # Raise the far shoulder first, with the pelvis resting on the mat through 62.
    # The rider's weight settles onto the back before the legs are lifted.
    ground = Vector((0, 0.128, 0))
    take = ramp(71, 108, i)
    seat = hip + Y * 0.13 - Z * 0.218
    hipb = ground.lerp(seat, take)
    hipb.y += keys(i, (63, 0), (78, 0.103), (84, 0.056), (100, 0))
    hipb.z += keys(i, (62, 0), (78, 0.046), (100, 0))
    pitch = keys(
        i,
        (45, -88),
        (50, -66),
        (60, -31),
        (69, 6),
        (78, 27),
        (83, 40),
        (93, 32),
        (108, 37),
        (137, 17),
        (144, 22),
    )
    roll = keys(i, (45, 0), (53, 26), (66, 18), (77, 7), (92, -4), (120, -6))
    turn = keys(i, (45, 0), (57, -14), (71, -9), (84, 0))
    neck = keys(i, (45, 0), (55, 11), (72, 3), (100, 9), (128, 3))
    b = Pose(
        hipb,
        rot(X, keys(i, (45, -88), (69, -13), (86, 2), (110, 6))),
        rot(Z, roll) @ rot(Y, turn) @ rot(X, pitch),
        rot(Z, roll - 26 * ramp(57, 89, i)) @ rot(X, pitch + neck),
    )
    patient_legs(b, i)
    for sd, si in SIDES:
        arms(a, b, i, sd, si)
    return a, b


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
    lift, ride = zip(*(transfer(i) for i in range(LAST + 1)))
    write_take("LiftCarrierLimp", lift)
    write_take("LiftPassengerLimp", ride)
