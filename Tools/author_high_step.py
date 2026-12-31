"""Bake the P09 high step. Run blender -b --factory-startup -P Tools/author_high_step.py."""

import math
import sys
from pathlib import Path

from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rescue import Pose, SIDES, X, Y, Z, before, keys, prepare_rig, rot, write_take

# At the clip's native 30 fps each 57 cm step takes 0.8 seconds.
STEP = 24
FRAMES = 2 * STEP
STRIDE = 1.14
BRACE = 8
RAMP = 6


def travel(phase):
    # Integral of the speed in SoftGround.Travel. Plant, push, coast, brake.
    whole, frame = divmod(phase * FRAMES, STEP)
    if frame <= BRACE:
        return whole / 2
    moving = STEP - BRACE
    edge = min(frame - BRACE, STEP - frame)
    u = edge / RAMP
    distance = edge * u**2 * (1 - u / 2) if edge < RAMP else edge - RAMP / 2
    progress = distance / (moving - RAMP)
    return (whole + (progress if frame - BRACE <= moving / 2 else 1 - progress)) / 2


def leg(pose, side, sign, frame):
    # Author the tip of the outsole in world space. Roll up onto that
    # point while it is still loaded. Only release it after the weight
    # has settled on the other leg. Keep the toe down through re-entry.
    pitch = keys(frame, [(0, 0), (16, 0), (20, 18), (24, 31), (28, 40), (32, 48),
                         (35, 79), (37, 84), (39, 74), (41, 44), (43, 27),
                         (46, 18), (47, 12), (48, 0)])
    height = keys(frame, [(0, 0), (32, 0), (34, .084), (36, .31), (38, .435),
                          (40, .447), (42, .432), (43, .385), (45, .168), (47, .017), (48, 0)])
    advance = keys(frame, [(0, 0), (32, 0), (35, .016), (37, .114), (38, .237),
                           (40, .57), (42, .925), (44, 1.098), (46, 1.133), (48, STRIDE)])
    yaw = rot(Y, sign * 5)
    shoe = yaw @ rot(X, pitch)
    tip = Vector((0, -.092, .164))
    contact = Vector((sign * .084, .095, .165)) + yaw @ tip
    contact += Vector((sign * .116 * height, height, advance - STRIDE * travel(frame / FRAMES)))
    ankle = contact - shoe @ tip
    thigh, shin, foot = (base + side for base in ("Upper_Leg_", "Lower_Leg_", "Foot_"))
    femur = before(shin) - before(thigh)
    tibia = before(foot) - before(shin)
    socket = pose.hip + pose.turn("Hips") @ (before(thigh) - before("Hips"))
    axis = ankle - socket
    reach = axis.length
    assert abs(femur.length - tibia.length) < reach < femur.length + tibia.length, (side, frame, reach)
    axis.normalize()
    pole = Z + X * (sign * (0.06 + 0.26 * height))
    forward = (pole - axis * axis.dot(pole)).normalized()
    along = (femur.length_squared - tibia.length_squared + reach * reach) / (2 * reach)
    knee = socket + along * axis + math.sqrt(femur.length_squared - along * along) * forward
    bend = forward.cross(axis).normalized()
    plane = X.rotation_difference(bend)
    for name, src, dst in ((thigh, femur, knee - socket), (shin, tibia, ankle - knee)):
        pose.turns[name] = (plane @ src).rotation_difference(dst) @ plane
    pose.turns[foot] = pose.turns["Toes_" + side] = shoe


def step(frame):
    # The new support knee yields under load, then the pelvis settles
    # over that foot. The torso and arms follow through during the stop.
    i = frame % STEP
    support = 1 if frame % FRAMES < STEP else -1
    sway = support * keys(i, [(0, -.023), (4, .038), (8, .048), (13, .062), (18, .051), (24, .023)])
    rise = keys(i, [(0, .888), (3, .861), (7, .867), (12, .912), (15, .925), (20, .899), (24, .888)])
    shift = keys(i, [(0, -.015), (4, .038), (8, .042), (13, .027), (18, -.035), (24, -.015)])
    lead = support * keys(i, [(0, 1), (7, .84), (12, .58), (18, -.63), (24, -1)])
    lean = keys(i, [(0, 10), (4, 14), (8, 14), (15, 7), (20, 8), (24, 10)])
    follow = support * keys(i, [(0, .92), (3, 1), (8, .88), (13, .48), (19, -.54), (24, -.92)])
    hip = Vector((sway, rise, shift))
    pelvis = rot(Y, -7 * lead) @ rot(Z, -75 * sway)
    body = rot(Y, 6 * lead) @ rot(X, lean) @ rot(Z, -40 * sway)
    head = rot(Y, 1.5 * lead) @ rot(X, 4 + lean * .24) @ rot(Z, -16 * sway)
    pose = Pose(hip, pelvis, body, head)
    for side, sign in SIDES:
        leg(pose, side, sign, (frame + (STEP if side == "L" else 0)) % FRAMES)
        swing = sign * follow
        pose.turns["shoulder_" + side] = body @ rot(Y, 3 * sign * swing)
        upper = body @ rot(X, 2 + 20 * swing) @ rot(Z, sign * (13 + 4 * (sway / .062)**2))
        lower = upper @ rot(X, -31 + 10 * swing)
        pose.arm_pose(side, sign, upper, lower, 8 + 5 * swing, .52, 4)
    return pose


if __name__ == "__main__":
    prepare_rig()
    write_take("HighStep", [step(i) for i in range(FRAMES + 1)])
