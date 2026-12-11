"""Angel that carries a shot goose's spirit to heaven (cosmetic): SM_Angel_Body and SM_Angel_Wing.

SM_Angel_Body   small cherub in a white robe with a gold hem, golden curls and a glowing halo (M_Glow), arms held
                out to carry the spirit. Pivot at the robe's hem (z = 0). Faces Blender -Y, which is Unity -Z, so it
                faces the chase camera (see the axis note in obstacles/common.py). SOCKET_Hands is the carry point;
                SOCKET_WingL / SOCKET_WingR are the wing roots on its back.
SM_Angel_Wing   one feathered wing spanning exactly 1 m along +X from its root (pivot), used twice in Unity (the right
                wing is the same mesh turned 180 degrees about the vertical axis) and flapped by GooseAscension.cs.
"""
import math
import random

from mathutils import Matrix, Vector

from lib import shapes
from obstacles import checks, common, preview_sheets
from obstacles.common import BASE, DARK, LIGHT

NOTE = "cosmetic: carries a shot goose's spirit up out of frame"
ROBE = "Chinstrap"
TRIM = "HarvestGold"
SKIN = "WallCream"
HAIR = "HarvestGold"

ROBE_PROFILE = ((0.62, 0.0), (0.55, 0.35), (0.42, 0.9), (0.3, 1.35), (0.2, 1.48))   # (radius, z), hem up to collar
ROBE_SIDES = 10
HEM = (0.64, 0.12)                  # radius, height
HEAD = (0.3, 1.78)                  # radius, center z
HAIR_BLOB = (0.33, (0.0, 0.08, 1.86))
CURLS = ((0.22, 0.1, 2.02), (-0.22, 0.1, 2.0), (0.0, 0.2, 2.1), (0.26, 0.14, 1.78), (-0.26, 0.14, 1.78))
CURL_RADIUS = 0.11
HALO = (0.34, 2.32, 0.06, 14)       # ring radius, z, bar width, segments
ARM = (((0.28, -0.02, 1.32), (0.32, -0.42, 1.05)), ((-0.28, -0.02, 1.32), (-0.32, -0.42, 1.05)))
SLEEVE_WIDTH = (0.2, 0.15)
HAND_SIZE = 0.13
HANDS_SOCKET = (0.0, -0.5, 0.98)
WING_SOCKETS = {"SOCKET_WingL": (0.14, 0.22, 1.25), "SOCKET_WingR": (-0.14, 0.22, 1.25)}
# Parts are laid out facing -Y directly: face, arms and hands toward -Y, hair, curls and wings toward +Y (the back).

WING_FEATHERS = 6                   # long feathers fanning out from the root
WING_THICKNESS = 0.05

RULES = {
    "SM_Angel_Body": common.AssetRules(common.PIVOT_BASE, (2.0, 2.8), sockets=("SOCKET_Hands", "SOCKET_WingL",
                                                                               "SOCKET_WingR"), band_note=NOTE),
    "SM_Angel_Wing": common.AssetRules(common.PIVOT_SPAN_START, (0.3, 1.0), band_note=NOTE),
}


def _body(builder, rng):
    robe = common.lathe(ROBE_PROFILE, ROBE_SIDES, angle_offset=math.pi / ROBE_SIDES)
    common.add(builder, robe, ROBE, uv_for_face=common.shaded(rng, ROBE, (BASE, BASE, LIGHT, DARK)))
    hem_radius, hem_height = HEM
    hem = common.lathe(((hem_radius, -0.01), (hem_radius, hem_height)), ROBE_SIDES, angle_offset=math.pi / ROBE_SIDES)
    common.add(builder, hem, TRIM, uv_for_face=common.shaded(rng, TRIM, (BASE, LIGHT)))

    radius, head_z = HEAD
    common.add(builder, shapes.blob(7, 5, radius), SKIN, matrix=Matrix.Translation((0.0, 0.0, head_z)),
               uv_for_face=common.shaded(rng, SKIN, (BASE, BASE, LIGHT)))
    hair_radius, hair_center = HAIR_BLOB
    common.add(builder, shapes.blob(6, 4, hair_radius), HAIR, matrix=Matrix.Translation(hair_center),
               uv_for_face=common.shaded(rng, HAIR, (BASE, LIGHT, DARK)))
    for curl in CURLS:
        common.add(builder, shapes.blob(5, 3, CURL_RADIUS), HAIR, matrix=Matrix.Translation(curl),
                   uv_for_face=common.shaded(rng, HAIR, (BASE, LIGHT)))
    for side in (-1.0, 1.0):
        common.add(builder, common.centered_box(0.06, 0.04, 0.06, head_z + 0.03, x=side * 0.11, y=-radius * 0.97),
                   "GooseCharcoal")
        common.add(builder, common.centered_box(0.08, 0.03, 0.05, head_z - 0.08, x=side * 0.17, y=-radius * 0.9),
                   "MapleRed", LIGHT)

    ring_radius, ring_z, bar, segments = HALO
    points = [Vector((ring_radius * math.cos(2 * math.pi * k / segments),
                      ring_radius * math.sin(2 * math.pi * k / segments), ring_z)) for k in range(segments)]
    for start, end in zip(points, points[1:] + points[:1]):
        common.add(builder, common.beam(start, end, bar), TRIM, material=common.GLOW)

    for shoulder, hand in ARM:
        common.add(builder, common.beam(shoulder, hand, *SLEEVE_WIDTH), ROBE,
                   uv_for_face=common.shaded(rng, ROBE, (BASE, LIGHT)))
        common.add(builder, common.centered_box(HAND_SIZE, HAND_SIZE, HAND_SIZE, hand[2] - HAND_SIZE * 0.5,
                                                x=hand[0], y=hand[1] - 0.04), SKIN, DARK)


def _wing(builder, rng):
    """Feathers fanning out along +X from the root, from short and upswept to long and level."""
    for index in range(WING_FEATHERS):
        t = index / (WING_FEATHERS - 1)
        length = 0.55 + 0.45 * t                      # the last feather reaches exactly 1 m
        angle = math.radians(38.0 * (1.0 - t))        # upswept near the shoulder, level at the tip
        tip = Vector((length * math.cos(angle) if index < WING_FEATHERS - 1 else 1.0, 0.0,
                      length * math.sin(angle) - 0.06 * t))
        width = 0.2 - 0.06 * t
        root = Vector((0.0, 0.0, 0.04 * (1.0 - t)))
        feather = common.beam(root, tip, width, width * 0.35)
        shade = rng.choice((BASE, LIGHT)) if index % 2 else BASE
        common.add(builder, feather, ROBE, shade)
    # Flatten to a thin, front-to-back symmetric wing so the mirrored copy matches.
    for vertex in builder.vertices:
        vertex.y = max(-WING_THICKNESS, min(WING_THICKNESS, vertex.y))
        vertex.x = max(0.0, min(1.0, vertex.x))


def build(spec, seed):
    rng = random.Random(seed)
    if spec.mesh_name == "SM_Angel_Body":
        builder = common.new_builder((common.MATERIAL, common.GLOW))
        _body(builder, rng)
        obj = common.finish(builder, spec)
        common.add_socket(obj, "SOCKET_Hands", Vector(HANDS_SOCKET))
        for name, location in WING_SOCKETS.items():
            common.add_socket(obj, name, Vector(location))
        return obj
    builder = common.new_builder()
    _wing(builder, rng)
    return common.finish(builder, spec)


def validate(obj, spec):
    return checks.validate_asset(obj, spec, RULES[spec.mesh_name])


def export(obj, spec, filepath):
    return checks.export_asset(obj, spec, RULES[spec.mesh_name], filepath)


def preview(spec, seed):
    return preview_sheets.contact_sheet(spec, RULES[spec.mesh_name])
