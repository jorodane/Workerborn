"""Bake the P09 high step. Run blender -b --factory-startup -P Tools/author_high_step.py."""

import math
import sys
from pathlib import Path

from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rescue import Pose, SIDES, X, Y, Z, before, clamp, prepare_rig, rot, write_take

# Two 57 cm steps at 30 fps. Keep the boot still on the ground for
# 22 frames out of 40, giving two frames of double support per stride.
FRAMES = 40
STRIDE = 1.14
CONTACT = 22 / FRAMES


def transfer(t):
    return t**3 * (10 - 15 * t + 6 * t**2)


def travel(phase):
    # Same distance profile as SoftGround.Travel. Transfer weight on both
    # feet for two frames, then move the body with the advancing knee.
    whole, step = divmod(2 * phase, 1)
    swing = max(0, (step - 0.1) / 0.9)
    return (whole + 0.18 * step + 0.82 * transfer(swing)) / 2


def leg(pose, side, sign, phase):
    swing = clamp((phase - CONTACT) / (1 - CONTACT))
    lift = math.sin(math.pi * swing) ** 2
    # Quintic horizontal transfer, with most of the travel above the snow.
    z = STRIDE * (travel(CONTACT) * 0.5 - travel(phase) + transfer(swing))
    ankle = Vector((sign * (0.084 + 0.021 * lift), 0.095 + 0.448 * lift, z))
    thigh, shin, foot = (base + side for base in ("Upper_Leg_", "Lower_Leg_", "Foot_"))
    femur = before(shin) - before(thigh)
    tibia = before(foot) - before(shin)
    socket = pose.hip + pose.turn("Hips") @ (before(thigh) - before("Hips"))
    axis = ankle - socket
    reach = axis.length
    assert abs(femur.length - tibia.length) < reach < femur.length + tibia.length
    axis.normalize()
    pole = Z + X * (sign * (0.06 + 0.09 * lift))
    forward = (pole - axis * axis.dot(pole)).normalized()
    along = (femur.length_squared - tibia.length_squared + reach * reach) / (2 * reach)
    knee = socket + along * axis + math.sqrt(femur.length_squared - along * along) * forward
    # Both segments flex in the same plane. Let the toe trail on the way
    # up and flatten the sole before weight transfers to the lead foot.
    bend = forward.cross(axis).normalized()
    plane = X.rotation_difference(bend)
    for name, src, dst in ((thigh, femur, knee - socket), (shin, tibia, ankle - knee)):
        pose.turns[name] = (plane @ src).rotation_difference(dst) @ plane
    pitch = lift * (18 + 18 * math.sin(math.tau * swing))
    pose.turns[foot] = rot(Y, sign * 5) @ rot(X, pitch)
    pose.turns["Toes_" + side] = pose.turns[foot]


def step(frame):
    t = frame / FRAMES
    angle = math.tau * (t - 0.025)
    sway, lead = math.sin(angle), math.cos(angle)
    # Rise over the planted leg. The chest and free arm counter the pelvis
    # as the other knee comes through. Keep the eyes on the path.
    hip = Vector((0.046 * sway, 0.85 + 0.055 * sway**2, -0.009))
    pelvis = rot(Y, -7 * lead) @ rot(Z, -3 * sway)
    body = rot(Y, 6 * lead) @ rot(X, 9 - 2 * sway**2) @ rot(Z, -2 * sway)
    head = rot(Y, 1.5 * lead) @ rot(X, 6) @ rot(Z, -sway)
    pose = Pose(hip, pelvis, body, head)
    for side, sign in SIDES:
        leg(pose, side, sign, (t + (0.5 if side == "L" else 0)) % 1)
        swing = sign * math.cos(angle - 0.22)
        pose.turns["shoulder_" + side] = body @ rot(Y, 3 * sign * swing)
        upper = body @ rot(X, 2 + 20 * swing) @ rot(Z, sign * (12 + 3 * sway**2))
        lower = upper @ rot(X, -31 + 10 * swing)
        pose.arm_pose(side, sign, upper, lower, -54, 0.42, 4)
    return pose


if __name__ == "__main__":
    prepare_rig()
    write_take("HighStep", [step(i) for i in range(FRAMES + 1)])
