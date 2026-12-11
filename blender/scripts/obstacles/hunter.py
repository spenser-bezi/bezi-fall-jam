"""Hunter blind (Low band hazard), in three assets so the hunter can turn and aim in Unity:
    SM_HunterBlind  straw-bundle duck blind, grass-mat roof, Canada goose decoys and cattails; SOCKET_Hunter marks
                    where the hunter stands (torso base)
    SM_Hunter_Body  bearded hunter in camo and a blaze-orange cap with ear flaps (pivot at the torso base, turns to
                    face a target); SOCKET_Gun marks the shoulder pivot
    SM_Hunter_Body_F  female hunter: same camo and vest, a blaze-orange knit beanie with a pom-pom, hair at the
                    sides and a ponytail down the back; same pivot and SOCKET_Gun, so both share SM_Hunter_Gun
    SM_Hunter_Gun   both arms and the double-barrel shotgun (pivot at the shoulders, tilts to aim); SOCKET_Muzzle
                    marks the barrel tip

Pivot at the base center (z = 0). Parts are laid out facing +Y, then the whole model is turned 180 degrees so it
faces Blender -Y: checked in Unity, Blender +Y comes out as Unity +Z (the flight direction, the opposite of the
note in common.py), so -Y is the side the oncoming flock sees. SOCKET_Muzzle
marks the barrel tip so the Unity prefab can put its aim light and muzzle flash there. The hunter's range (the Low
band above the blind) is a trigger on the Unity logic prefab, not part of this model.
"""
import math
import random

from mathutils import Matrix, Vector

from lib import palette, shapes
from obstacles import checks, common, preview_sheets
from obstacles.common import BASE, DARK, EXTRA_DARK, LIGHT

BAND_NOTE = "Low band 4-12 m: the hunter shoots geese flying low over the blind"
MUZZLE_SOCKET = "SOCKET_Muzzle"
HUNTER_SOCKET = "SOCKET_Hunter"
GUN_SOCKET = "SOCKET_Gun"

STRAW_STRIP = "CornRows"           # DryGrass / Mustard bands: reads as bundled straw
STRAW_STRIPE_SPAN = 0.35           # fraction of the strip mapped across one bundle (about 3-4 stripes)
CAMO_COLORS = ("Moss", "Pine", "DryGrass", "Moss", "LightMoss", "Soil")
CAMO_SHADES = (BASE, DARK, LIGHT)

# ---------------------------------------------------------------- blind
BLIND_SIZE = (5.2, 3.6, 2.1)       # x width, y depth, z height
BLIND_FRONT_BUNDLES = 8            # straw bundles along the front and back walls
BLIND_SIDE_BUNDLES = 5             # straw bundles along each side wall
BUNDLE_DEPTH = 0.32
BUNDLE_RIM = (0.3, 0.6)          # straw rises this far above the roof, so the walls read as a brushy rim
BUNDLE_TIP_HEIGHT = (0.25, 0.45)   # frayed pyramid tip on top of each bundle
LASHING_HEIGHTS = (0.55, 1.45)
LASHING_THICKNESS = 0.12
LASHING_OUTSET = 0.05
ROOF_CELLS = (3, 2)                # grass-mat patches across x, y (inside the straw walls)
ROOF_STRIP = "GreenRows"
ROOF_STRIPE_SPAN = 0.5
ROOF_THICKNESS = 0.2
SLOT_SIZE = (2.4, 0.8)             # dark shooting slot under the roof line on the front wall

ROOF_TUFTS = ((-1.9, -0.9), (-1.6, 1.0), (1.8, -1.0), (2.0, 0.9), (0.9, -1.2))
TUFT_BLADES = 4
TUFT_BLADE_HEIGHT = (0.8, 1.3)
TUFT_BLADE_LEAN = 0.45
TUFT_BLADE_WIDTH = 0.13
TUFT_COLORS = ("DryGrass", "LightMoss", "Mustard")

# ---------------------------------------------------------------- cattails (x, y of each clump)
CATTAIL_CLUMPS = ((-3.0, -1.9), (3.0, -1.7), (-3.1, 1.6))
CATTAIL_STALKS = 3
CATTAIL_HEIGHT = (1.8, 2.6)
CATTAIL_STALK_WIDTH = 0.08
CATTAIL_HEAD = (0.1, 0.5)          # radius, length
CATTAIL_LEAF_WIDTH = 0.16

# ---------------------------------------------------------------- hunter (local space: origin at torso base, +Y forward)
HUNTER_POSITION = (-0.3, 0.35)     # x, y on the blind
HUNTER_SCALE = 1.15
HUNTER_SINK = 0.25                 # torso base sits this far below the blind top
TORSO_PROFILE = ((0.62, 0.0), (0.66, 0.7), (0.5, 1.25))
TORSO_DEPTH_SCALE = 0.72
TORSO_SIDES = 8
VEST_BAND = (0.66, 0.78, 1.08)     # radius, z0, z1 (chest height)
HEAD_RADIUS = 0.4
HEAD_Z = 1.63
CAP_Z = 1.82
CAP = (0.44, 0.36, 0.3)            # bottom radius, top radius, height
CAP_BRIM = (0.6, 0.38, 0.07)
EAR_FLAP = (0.08, 0.3, 0.32)
HAIR = "Wood"
BEANIE_PROFILE = ((0.44, 0.0), (0.45, 0.12), (0.4, 0.3), (0.27, 0.44), (0.0, 0.5))   # (radius, z) above CAP_Z - 0.06
BEANIE_BAND = (0.46, 0.13)          # radius, height of the folded rib band
POM_POM_RADIUS = 0.13
SIDE_HAIR = (0.1, 0.22, 0.34)       # x, y, z size of the hair showing under the beanie at each temple
PONYTAIL = ((0.0, -0.36, 1.72), (0.0, -0.5, 1.45), (0.0, -0.48, 1.12))   # back of the head, down
PONYTAIL_WIDTH = (0.24, 0.13)
ARM_WIDTH = 0.24
HAND_SIZE = 0.18
RIGHT_ARM = ((0.46, 0.05, 1.12), (0.62, 0.3, 0.98), (0.32, 0.52, 1.28))   # shoulder, elbow, hand
LEFT_ARM = ((-0.45, 0.1, 1.15), (-0.2, 0.75, 1.25), (0.25, 1.15, 1.62))

# ---------------------------------------------------------------- double-barrel shotgun (hunter local space)
GUN_BUTT = Vector((0.32, 0.05, 1.12))
GUN_RECEIVER = Vector((0.3, 0.55, 1.35))
GUN_TIP = Vector((0.25, 2.3, 2.45))
GUN_STOCK_WIDTH = (0.22, 0.14)
GUN_RECEIVER_LENGTH = 0.3
GUN_RECEIVER_WIDTH = 0.17
GUN_BARREL_WIDTH = 0.08
GUN_BARREL_SPACING = 0.1
GUN_FORE_END = (0.45, 0.95)        # fraction along the gun from the receiver
GUN_FORE_END_WIDTH = (0.15, 0.13)
GUN_PIVOT = Vector((0.0, 0.08, 1.13))   # midpoint between the shoulders: arms and gun tilt about this point

# ---------------------------------------------------------------- Canada goose decoys (x, y, yaw degrees, feeding)
DECOYS = ((-1.9, 3.5, 20.0, False), (0.7, 4.4, -35.0, True), (2.3, 3.1, 60.0, False))
DECOY_BODY = (0.55, 0.6, (0.8, 1.35, 1.0))   # radius, squash, (x, y, z) stretch
DECOY_HEAD_RADIUS = 0.17
DECOY_HEAD_STRETCH = (0.85, 1.35, 0.9)

RULES = {
    "SM_HunterBlind": common.AssetRules(common.PIVOT_BASE, (2.5, 5.0), sockets=(HUNTER_SOCKET,), band_note=BAND_NOTE),
    "SM_Hunter_Body": common.AssetRules(common.PIVOT_BASE, (1.8, 3.2), sockets=(GUN_SOCKET,), band_note=BAND_NOTE),
    "SM_Hunter_Body_F": common.AssetRules(common.PIVOT_BASE, (1.8, 3.2), sockets=(GUN_SOCKET,), band_note=BAND_NOTE),
    # SM_Hunter_Gun pivots at the shoulders, not its bounds center; _gun_rules() supplies the expected center.
}
FACE_FLOCK = Matrix.Rotation(math.pi, 4, "Z")  # built facing +Y, turned to face -Y (= Unity -Z, the oncoming flock)


def _scale(x, y, z):
    return Matrix.Diagonal((x, y, z, 1.0))


def _striped(rng, strip, span, stripe_top=False):
    """UV callback for a common.box: stripes across every wall face (and the top face when stripe_top)."""
    start = rng.uniform(0.0, 1.0 - span)
    low = palette.strip_uv(strip, start)
    high = palette.strip_uv(strip, start + span)
    mid = palette.strip_uv(strip, start + span * 0.5)

    def uv_for_face(face, centroid):
        if face == 0:                        # bottom cap
            return mid
        if face == 1:                        # top cap: corners x0y0, x1y0, x1y1, x0y1
            return [low, high, high, low] if stripe_top else mid
        return [low, high, high, low]        # walls: first two corners at the bottom
    return uv_for_face


def _straw(rng):
    return _striped(rng, STRAW_STRIP, STRAW_STRIPE_SPAN)


def _camo(rng):
    """UV callback painting each facet a random camo color and shade."""
    return lambda face, centroid: palette.flat_uv(rng.choice(CAMO_COLORS), rng.choice(CAMO_SHADES))


# ------------------------------------------------------------------------------------------------ blind


def _bundle(builder, rng, size_x, size_y, x, y, height):
    common.add(builder, common.centered_box(size_x, size_y, height, -0.1, x=x, y=y), STRAW_STRIP,
               uv_for_face=_straw(rng))
    tip_radius = max(size_x, size_y) * 0.5 * 1.25
    tip = common.pyramid(4, tip_radius, rng.uniform(*BUNDLE_TIP_HEIGHT), angle_offset=math.pi * 0.25)
    color = rng.choice(("DryGrass", "Mustard"))
    common.add(builder, tip, color, matrix=Matrix.Translation((x, y, height - 0.1)),
               uv_for_face=common.shaded(rng, color, (BASE, LIGHT)))


def _blind(builder, rng):
    width, depth, height = BLIND_SIZE
    common.add(builder, common.centered_box(width - 0.4, depth - 0.4, height, -0.1), "Wood", DARK)

    step = width / BLIND_FRONT_BUNDLES
    for side in (-1.0, 1.0):
        y = side * (depth * 0.5 - BUNDLE_DEPTH * 0.5)
        for index in range(BLIND_FRONT_BUNDLES):
            x = -width * 0.5 + step * (index + 0.5)
            _bundle(builder, rng, step * 1.02, BUNDLE_DEPTH, x, y, height + rng.uniform(*BUNDLE_RIM))
    side_step = (depth - 2.0 * BUNDLE_DEPTH) / BLIND_SIDE_BUNDLES
    for side in (-1.0, 1.0):
        x = side * (width * 0.5 - BUNDLE_DEPTH * 0.5)
        for index in range(BLIND_SIDE_BUNDLES):
            y = -depth * 0.5 + BUNDLE_DEPTH + side_step * (index + 0.5)
            _bundle(builder, rng, BUNDLE_DEPTH, side_step * 1.02, x, y, height + rng.uniform(*BUNDLE_RIM))

    for z in LASHING_HEIGHTS:
        common.add(builder, common.centered_box(width + LASHING_OUTSET * 2, depth + LASHING_OUTSET * 2,
                                                LASHING_THICKNESS, z), "Wood", DARK)

    roof_z = height - 0.05
    cells_x, cells_y = ROOF_CELLS
    roof_w, roof_d = width - BUNDLE_DEPTH * 2, depth - BUNDLE_DEPTH * 2
    cell_w, cell_d = roof_w / cells_x, roof_d / cells_y
    for ix in range(cells_x):
        for iy in range(cells_y):
            x = -roof_w * 0.5 + cell_w * (ix + 0.5)
            y = -roof_d * 0.5 + cell_d * (iy + 0.5)
            thickness = ROOF_THICKNESS + rng.uniform(0.0, 0.08)
            common.add(builder, common.centered_box(cell_w, cell_d, thickness, roof_z, x=x, y=y), ROOF_STRIP,
                       uv_for_face=_striped(rng, ROOF_STRIP, ROOF_STRIPE_SPAN, stripe_top=True))

    slot_w, slot_h = SLOT_SIZE
    slot_y = depth * 0.5 + 0.02
    common.add(builder, common.box(-slot_w * 0.5, slot_w * 0.5, slot_y - 0.05, slot_y + 0.05,
                                   roof_z - slot_h, roof_z - 0.1), "GooseCharcoal")

    tuft_z = roof_z + ROOF_THICKNESS
    for x, y in ROOF_TUFTS:
        for blade in range(TUFT_BLADES):
            angle = 2.0 * math.pi * (blade + rng.uniform(0.0, 0.6)) / TUFT_BLADES
            lean = TUFT_BLADE_LEAN * rng.uniform(0.5, 1.0)
            tip = (x + math.cos(angle) * lean, y + math.sin(angle) * lean, tuft_z + rng.uniform(*TUFT_BLADE_HEIGHT))
            color = rng.choice(TUFT_COLORS)
            common.add(builder, common.beam((x, y, tuft_z - 0.05), tip, TUFT_BLADE_WIDTH, 0.02), color,
                       rng.choice((BASE, LIGHT, DARK)))


def _cattails(builder, rng):
    head_radius, head_length = CATTAIL_HEAD
    head = shapes.prism(5, head_radius, head_length, top_radius=head_radius * 0.8, cap_bottom=True)
    for x, y in CATTAIL_CLUMPS:
        for stalk in range(CATTAIL_STALKS):
            base = (x + rng.uniform(-0.3, 0.3), y + rng.uniform(-0.3, 0.3), -0.05)
            height = rng.uniform(*CATTAIL_HEIGHT)
            top = (base[0] + rng.uniform(-0.25, 0.25), base[1] + rng.uniform(-0.25, 0.25), height)
            common.add(builder, common.beam(base, top, CATTAIL_STALK_WIDTH, CATTAIL_STALK_WIDTH * 0.6), "Moss",
                       rng.choice((BASE, DARK)))
            if stalk < CATTAIL_STALKS - 1:
                head_base = Vector(base).lerp(Vector(top), 0.72)
                common.add(builder, head, "Wood", DARK, Matrix.Translation(head_base))
        leaf_tip = (x + rng.uniform(-0.8, 0.8), y + rng.uniform(-0.8, 0.8), rng.uniform(1.0, 1.6))
        common.add(builder, common.beam((x, y, -0.05), leaf_tip, CATTAIL_LEAF_WIDTH, 0.02), "LightMoss")


# ------------------------------------------------------------------------------------------------ hunter


def _limb(builder, rng, points, width, place):
    for start, end in zip(points, points[1:]):
        common.add(builder, common.beam(start, end, width, width * 0.85), "Moss", matrix=place,
                   uv_for_face=_camo(rng))
    hand = common.centered_box(HAND_SIZE, HAND_SIZE, HAND_SIZE, points[-1][2] - HAND_SIZE * 0.5,
                               x=points[-1][0], y=points[-1][1])
    common.add(builder, hand, "WallCream", DARK, place)


def _shotgun(builder, place):
    direction = (GUN_TIP - GUN_RECEIVER).normalized()
    length = (GUN_TIP - GUN_RECEIVER).length
    common.add(builder, common.beam(GUN_BUTT, GUN_RECEIVER, *GUN_STOCK_WIDTH), "Wood", matrix=place)
    receiver_end = GUN_RECEIVER + direction * GUN_RECEIVER_LENGTH
    common.add(builder, common.beam(GUN_RECEIVER, receiver_end, GUN_RECEIVER_WIDTH), "Slate", matrix=place)
    side = direction.cross(Vector((0.0, 0.0, 1.0))).normalized() * (GUN_BARREL_SPACING * 0.5)
    for offset in (side, -side):
        common.add(builder, common.beam(receiver_end + offset, GUN_TIP + offset, GUN_BARREL_WIDTH), "GooseCharcoal",
                   matrix=place)
    below = Vector((0.0, 0.0, -0.07))
    fore_start = GUN_RECEIVER + direction * (length * GUN_FORE_END[0]) + below
    fore_end = GUN_RECEIVER + direction * (length * GUN_FORE_END[1]) + below
    common.add(builder, common.beam(fore_start, fore_end, *GUN_FORE_END_WIDTH), "Wood", DARK, place)


def _hunter_base():
    """Hunter torso base in blind space (before recentering)."""
    x, y = HUNTER_POSITION
    return Vector((x, y, BLIND_SIZE[2] - HUNTER_SINK))


def _hunter_body(builder, rng, female=False):
    """Torso, vest, head and headwear (beard and ear-flap cap, or beanie and ponytail), pivot at the torso base."""
    place = Matrix.Scale(HUNTER_SCALE, 4)

    torso = common.lathe(TORSO_PROFILE, TORSO_SIDES, angle_offset=math.pi / TORSO_SIDES)
    common.add(builder, torso, "Moss", matrix=place @ _scale(1.0, TORSO_DEPTH_SCALE, 1.0), uv_for_face=_camo(rng))
    radius, z0, z1 = VEST_BAND
    vest = common.lathe(((radius, z0), (radius * 0.94, z1)), TORSO_SIDES, angle_offset=math.pi / TORSO_SIDES)
    common.add(builder, vest, "Pumpkin", matrix=place @ _scale(1.0, TORSO_DEPTH_SCALE + 0.04, 1.0),
               uv_for_face=common.shaded(rng, "Pumpkin", (BASE, LIGHT)))

    head = shapes.blob(7, 5, HEAD_RADIUS)
    common.add(builder, head, "WallCream", matrix=place @ Matrix.Translation((0.0, 0.0, HEAD_Z)),
               uv_for_face=common.shaded(rng, "WallCream", (BASE, BASE, DARK)))
    common.add(builder, common.centered_box(0.12, 0.14, 0.14, HEAD_Z - 0.04, y=HEAD_RADIUS * 0.95), "WallCream",
               DARK, place)
    for side in (-1.0, 1.0):
        common.add(builder, common.centered_box(0.07, 0.04, 0.07, HEAD_Z + 0.06, x=side * 0.14,
                                                y=HEAD_RADIUS * 0.98), "GooseCharcoal", matrix=place)
    if female:
        _beanie_and_ponytail(builder, rng, place)
    else:
        _beard_and_cap(builder, rng, place)


def _beard_and_cap(builder, rng, place):
    beard = shapes.blob(6, 3, HEAD_RADIUS * 0.82, squash=0.8)
    common.add(builder, beard, "Wood", matrix=place @ Matrix.Translation((0.0, 0.17, HEAD_Z - 0.17)),
               uv_for_face=common.shaded(rng, "Wood", (BASE, DARK)))
    bottom, top, cap_height = CAP
    common.add(builder, shapes.prism(8, bottom, cap_height, top_radius=top), "Pumpkin",
               matrix=place @ Matrix.Translation((0.0, 0.0, CAP_Z)),
               uv_for_face=common.shaded(rng, "Pumpkin", (BASE, LIGHT)))
    brim_x, brim_y, brim_z = CAP_BRIM
    common.add(builder, common.centered_box(brim_x, brim_y, brim_z, CAP_Z + 0.02, y=bottom * 0.85), "Pumpkin", DARK,
               place)
    flap_x, flap_y, flap_z = EAR_FLAP
    for side in (-1.0, 1.0):
        common.add(builder, common.centered_box(flap_x, flap_y, flap_z, CAP_Z - flap_z + 0.04, x=side * bottom * 0.95),
                   "Pumpkin", DARK, place)


def _beanie_and_ponytail(builder, rng, place):
    beanie_z = CAP_Z - 0.06
    beanie = common.lathe(BEANIE_PROFILE, 8, angle_offset=math.pi / 8)
    common.add(builder, beanie, "Pumpkin", matrix=place @ Matrix.Translation((0.0, 0.0, beanie_z)),
               uv_for_face=common.shaded(rng, "Pumpkin", (BASE, LIGHT)))
    band_radius, band_height = BEANIE_BAND
    band = common.lathe(((band_radius, 0.0), (band_radius, band_height)), 8, angle_offset=math.pi / 8)
    common.add(builder, band, "Pumpkin", DARK, place @ Matrix.Translation((0.0, 0.0, beanie_z - 0.02)))
    pom = shapes.blob(6, 4, POM_POM_RADIUS)
    common.add(builder, pom, "Pumpkin", LIGHT,
               place @ Matrix.Translation((0.0, 0.0, beanie_z + BEANIE_PROFILE[-1][1] + POM_POM_RADIUS * 0.6)))
    hair_x, hair_y, hair_z = SIDE_HAIR
    for side in (-1.0, 1.0):
        common.add(builder, common.centered_box(hair_x, hair_y, hair_z, HEAD_Z - 0.2, x=side * (HEAD_RADIUS - 0.02),
                                                y=-0.04), HAIR, matrix=place,
                   uv_for_face=common.shaded(rng, HAIR, (BASE, DARK)))
    for start, end in zip(PONYTAIL, PONYTAIL[1:]):
        common.add(builder, common.beam(start, end, *PONYTAIL_WIDTH), HAIR, matrix=place,
                   uv_for_face=common.shaded(rng, HAIR, (BASE, DARK, LIGHT)))



def _hunter_gun(builder, rng):
    """Both arms and the shotgun, with the pivot at the shoulders. Returns the barrel tip."""
    place = Matrix.Scale(HUNTER_SCALE, 4) @ Matrix.Translation(-GUN_PIVOT)
    _limb(builder, rng, RIGHT_ARM, ARM_WIDTH, place)
    _limb(builder, rng, LEFT_ARM, ARM_WIDTH, place)
    _shotgun(builder, place)
    return place @ GUN_TIP


def _gun_rules():
    """Gun rules with the bounds center its shoulder pivot implies (geometry is seed-independent)."""
    builder = common.new_builder()
    _hunter_gun(builder, random.Random(0))
    vertices = [FACE_FLOCK @ v for v in builder.vertices]
    low = Vector(tuple(min(v[i] for v in vertices) for i in range(3)))
    high = Vector(tuple(max(v[i] for v in vertices) for i in range(3)))
    return common.AssetRules(common.PIVOT_CENTER, (1.0, 2.6), expected_center=tuple((low + high) * 0.5),
                             sockets=(MUZZLE_SOCKET,), band_note=BAND_NOTE)


def _rules(spec):
    return _gun_rules() if spec.mesh_name == "SM_Hunter_Gun" else RULES[spec.mesh_name]


# ------------------------------------------------------------------------------------------------ decoys


def _decoys(builder, rng):
    radius, squash, (sx, sy, sz) = DECOY_BODY
    body = shapes.blob(7, 4, radius, squash=squash)
    head = shapes.blob(5, 3, DECOY_HEAD_RADIUS)
    tail = common.pyramid(4, 0.2, 0.35, angle_offset=math.pi * 0.25)
    body_z = radius * squash
    for x, y, yaw, feeding in DECOYS:
        place = Matrix.Translation((x, y, 0.0)) @ Matrix.Rotation(math.radians(yaw), 4, "Z")
        common.add(builder, body, "GooseTaupe", matrix=place @ Matrix.Translation((0.0, 0.0, body_z)) @ _scale(sx, sy, sz),
                   uv_for_face=common.shaded(rng, "GooseTaupe", (BASE, DARK, LIGHT)))
        common.add(builder, common.centered_box(0.42, 0.22, 0.2, body_z * 0.55, y=-radius * sy * 0.82), "Chinstrap",
                   matrix=place)
        common.add(builder, tail, "GooseCharcoal",
                   matrix=place @ Matrix.Translation((0.0, -radius * sy * 0.9, body_z * 1.2))
                   @ Matrix.Rotation(math.radians(80.0), 4, "X"))  # +Z tip -> back, tilted up

        neck_base = Vector((0.0, radius * sy * 0.6, body_z * 1.3))
        if feeding:
            head_center = Vector((0.0, radius * sy * 1.45, 0.18))
        else:
            head_center = Vector((0.0, radius * sy * 1.1, body_z + 0.85))
        neck_top = head_center - Vector((0.0, 0.08, 0.05))
        common.add(builder, common.beam(neck_base, neck_top, 0.16, 0.13), "GooseCharcoal", matrix=place)
        common.add(builder, head, "GooseCharcoal",
                   matrix=place @ Matrix.Translation(head_center) @ _scale(*DECOY_HEAD_STRETCH))
        common.add(builder, common.centered_box(0.3, 0.16, 0.1, head_center.z - 0.1, y=head_center.y - 0.02),
                   "Chinstrap", matrix=place)
        common.add(builder, common.centered_box(0.08, 0.14, 0.07, head_center.z - 0.03, y=head_center.y + 0.24),
                   "GooseCharcoal", EXTRA_DARK, place)


def _face_flock(builder):
    builder.vertices = [FACE_FLOCK @ vertex for vertex in builder.vertices]


def build(spec, seed):
    """Builds one hunter piece (chosen by spec.mesh_name) and returns its mesh object with its socket."""
    rng = random.Random(seed)
    builder = common.new_builder()
    if spec.mesh_name == "SM_HunterBlind":
        _blind(builder, rng)
        _cattails(builder, rng)
        _decoys(builder, rng)
        offset = common.recenter(builder, keep_z=True)  # decoys sit out front; keep the footprint centered
        _face_flock(builder)
        obj = common.finish(builder, spec)
        common.add_socket(obj, HUNTER_SOCKET, FACE_FLOCK @ (_hunter_base() - offset))
    elif spec.mesh_name in ("SM_Hunter_Body", "SM_Hunter_Body_F"):
        _hunter_body(builder, rng, female=spec.mesh_name == "SM_Hunter_Body_F")
        _face_flock(builder)
        obj = common.finish(builder, spec)
        common.add_socket(obj, GUN_SOCKET, FACE_FLOCK @ (GUN_PIVOT * HUNTER_SCALE))
    else:
        muzzle = _hunter_gun(builder, rng)
        _face_flock(builder)
        obj = common.finish(builder, spec)
        common.add_socket(obj, MUZZLE_SOCKET, FACE_FLOCK @ muzzle)
    return obj


def validate(obj, spec):
    """Generic + obstacle checks (pivot, height, socket, winding)."""
    return checks.validate_asset(obj, spec, _rules(spec))


def export(obj, spec, filepath):
    """Plain FBX export (sockets export as empties)."""
    return checks.export_asset(obj, spec, _rules(spec), filepath)


def preview(spec, seed):
    """Auto-framed contact sheet with goose-size marker and altitude bands."""
    return preview_sheets.contact_sheet(spec, _rules(spec))
