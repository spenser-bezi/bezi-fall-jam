"""Skyscraper obstacles: towers that sit on top of any hex tile (pivot at the base center, footprint inside one hex).

Most rise past the 40 m flight ceiling, so they are steered around rather than climbed over. The twin towers and the
downtown cluster add narrow slots to thread (goose wingspan is 2.5 m):

    SM_Skyscraper_Tall     58 m glass tower with antenna beacon; 14 m podium.
    SM_Skyscraper_Deco     53 m stepped brick art-deco tower with a gold crown.
    SM_Skyscraper_Block    31 m wide brick block (17 x 13 m) with a rooftop water tower: blocks Low + Mid, the
                           only way over is the High band (31-40 m).
    SM_Skyscraper_Twin     48 m + 42 m towers 7 m apart, joined by a skybridge at 16-19.5 m: thread the slot under
                           the bridge (Low band) or above it.
    SM_Skyscraper_Cluster  three towers (34-50 m) on one plaza with ~4-5 m alleys between them.

Floors read as glass cores wrapped by thin floor slabs and corner piers (cheap, crisp at gameplay distance).
"""
import math
import random

from mathutils import Matrix

from lib import materials, palette
from obstacles import checks, common, preview_sheets
from obstacles.common import BASE, DARK, LIGHT

CEILING_NOTE = "rises past the 40 m ceiling: steer around"
FLOOR_HEIGHT = 3.4
SLAB_THICKNESS = 0.45
GLASS_INSET = 0.3
PIER_SIZE = 0.7
PARAPET_HEIGHT = 0.6
GLASS_SHADES = (BASE, BASE, LIGHT, DARK)
FACADE_DEPTH = 0.16
BEACON_SIZE = 0.6

# ---------------------------------------------------------------- tall
TALL_PODIUM = (14.0, 5.0)
TALL_SHAFT = (10.0, 40.0)
TALL_SETBACK = (8.0, 47.0)
TALL_CROWN = (6.0, 50.0)
TALL_ANTENNA_TOP = 57.5

# ---------------------------------------------------------------- deco
DECO_STAGES = ((13.0, 22.0, 4), (10.0, 33.0, 3), (7.5, 40.0, 2))   # width, top z, window strips per face
DECO_LEDGE = (0.4, 0.5)                                             # outset, thickness
DECO_STRIP_WIDTH = 1.1
DECO_STRIP_MARGIN = 1.4
DECO_CROWN_STEPS = ((5.5, 1.5), (4.0, 1.5))
DECO_PYRAMID_HEIGHT = 3.0
DECO_SPIRE_HEIGHT = 7.0

# ---------------------------------------------------------------- block
BLOCK_SIZE = (17.0, 13.0, 24.0)
BLOCK_FLOOR_HEIGHT = 3.0
WATER_TOWER_AT = (4.6, -2.4)
WATER_TOWER_LEGS = 3.0
WATER_TOWER_TANK = (1.7, 3.0)
WATER_TOWER_ROOF = 1.4

# ---------------------------------------------------------------- twin
TWIN_TOWER_WIDTH = 7.0
TWIN_GAP = 7.0
TWIN_HEIGHTS = (48.0, 42.0)
TWIN_PODIUM = (8.2, 4.0)
TWIN_BRIDGE = (16.0, 19.5, 3.0)   # bottom z, top z, depth

# ---------------------------------------------------------------- cluster
CLUSTER_PLAZA_RADIUS = 8.8
CLUSTER_PLAZA_HEIGHT = 0.25
CLUSTER_RING_RADIUS = 5.4
CLUSTER_TOWER_WIDTH = 4.2
# (angle deg, height, glass color, frame color, setback z or 0)
CLUSTER_TOWERS = (
    (90.0, 50.0, "SkyBlue", "Chinstrap", 38.0),
    (210.0, 34.0, "NavyRoof", "Brick", 0.0),
    (330.0, 42.0, "SkyBlue", "Slate", 30.0),
)
FOUNTAIN = (1.3, 0.6)

RULES = {
    "SM_Skyscraper_Tall": common.AssetRules(common.PIVOT_BASE, (54.0, 62.0), band_note=CEILING_NOTE,
                                            extra={"game_distance": 80.0}),
    "SM_Skyscraper_Deco": common.AssetRules(common.PIVOT_BASE, (48.0, 58.0), band_note=CEILING_NOTE,
                                            extra={"game_distance": 80.0}),
    "SM_Skyscraper_Block": common.AssetRules(common.PIVOT_BASE, (28.0, 34.0),
                                             band_note="blocks Low + Mid; fly over in the High band",
                                             extra={"game_distance": 65.0}),
    "SM_Skyscraper_Twin": common.AssetRules(common.PIVOT_BASE, (44.0, 57.0),
                                            band_note="7 m slot: under the bridge (<16 m) or above it (>19.5 m)",
                                            extra={"game_distance": 80.0}),
    "SM_Skyscraper_Cluster": common.AssetRules(common.PIVOT_BASE, (50.0, 58.0),
                                               band_note="~4-5 m alleys between towers past the ceiling",
                                               extra={"game_distance": 80.0}),
}


# ------------------------------------------------------------------------------------------------ building blocks


def tower(builder, rng, x, y, width, depth, z0, z1, glass, frame, floor_height=FLOOR_HEIGHT, piers=True,
          glass_shades=GLASS_SHADES):
    """Glass core wrapped by floor slabs (every floor_height) and optional corner piers, from z0 to z1."""
    common.add(builder, common.centered_box(width - 2.0 * GLASS_INSET, depth - 2.0 * GLASS_INSET, z1 - z0, z0, x, y),
               glass, uv_for_face=common.shaded(rng, glass, glass_shades))
    floors = max(1, round((z1 - z0) / floor_height))
    step = (z1 - z0) / floors
    for k in range(floors):
        z = z0 + k * step
        common.add(builder, common.centered_box(width, depth, SLAB_THICKNESS, z, x, y), frame,
                   uv_for_face=common.shaded(rng, frame, (BASE, BASE, LIGHT)))
    common.add(builder, common.centered_box(width, depth, SLAB_THICKNESS + PARAPET_HEIGHT, z1 - SLAB_THICKNESS, x, y),
               frame, LIGHT)
    if piers:
        hx, hy = width * 0.5 - PIER_SIZE * 0.5, depth * 0.5 - PIER_SIZE * 0.5
        for sx in (-1.0, 1.0):
            for sy in (-1.0, 1.0):
                common.add(builder, common.centered_box(PIER_SIZE, PIER_SIZE, z1 - z0, z0, x + sx * hx, y + sy * hy),
                           frame, DARK)


def antenna(builder, x, y, z0, z1):
    """Tapered mast with a glowing beacon on top."""
    common.add(builder, common.beam((x, y, z0), (x, y, z1), 0.45, 0.18), "GooseCharcoal")
    common.add(builder, common.centered_box(BEACON_SIZE, BEACON_SIZE, BEACON_SIZE, z1, x, y), "HarvestGold",
               material=common.GLOW)


def _four_faces(builder, part, color, shade, half_width, z, x=0.0, y=0.0):
    for side in range(4):
        rotation = Matrix.Rotation(side * math.pi * 0.5, 4, "Z")
        common.add(builder, part, color, shade,
                   Matrix.Translation((x, y, 0.0)) @ rotation @ Matrix.Translation((0.0, half_width, z)))


# ------------------------------------------------------------------------------------------------ recipes


def _tall(builder, rng):
    podium_w, podium_top = TALL_PODIUM
    tower(builder, rng, 0.0, 0.0, podium_w, podium_w, -0.1, podium_top, "SkyBlue", "Stone", floor_height=5.0)
    shaft_w, shaft_top = TALL_SHAFT
    tower(builder, rng, 0.0, 0.0, shaft_w, shaft_w, podium_top, shaft_top, "SkyBlue", "WallCream", floor_height=3.5)
    setback_w, setback_top = TALL_SETBACK
    tower(builder, rng, 0.0, 0.0, setback_w, setback_w, shaft_top, setback_top, "SkyBlue", "Slate",
          floor_height=3.5)
    crown_w, crown_top = TALL_CROWN
    common.add(builder, common.centered_box(crown_w, crown_w, crown_top - setback_top, setback_top), "Slate",
               uv_for_face=common.shaded(rng, "Slate", (BASE, LIGHT, DARK)))
    antenna(builder, 0.0, 0.0, crown_top, TALL_ANTENNA_TOP)
    common.add(builder, common.box(-1.6, 1.6, podium_w * 0.5, podium_w * 0.5 + FACADE_DEPTH * 2.0, 0.0, 3.2),
               "GooseCharcoal")


def _deco(builder, rng):
    z0 = -0.1
    ledge_out, ledge_t = DECO_LEDGE
    for width, top, strips in DECO_STAGES:
        common.add(builder, common.centered_box(width, width, top - z0, z0), "Brick",
                   uv_for_face=common.shaded(rng, "Brick", (BASE, BASE, LIGHT, DARK)))
        common.add(builder, common.centered_box(width + 2.0 * ledge_out, width + 2.0 * ledge_out, ledge_t,
                                                top - ledge_t * 0.5), "Stone", LIGHT)
        strip_h = top - z0 - 2.0 * DECO_STRIP_MARGIN
        spacing = width / (strips + 1)
        for k in range(strips):
            sx = -width * 0.5 + spacing * (k + 1)
            strip = common.box(sx - DECO_STRIP_WIDTH * 0.5, sx + DECO_STRIP_WIDTH * 0.5, -FACADE_DEPTH, FACADE_DEPTH,
                               -strip_h * 0.5, strip_h * 0.5)
            _four_faces(builder, strip, "NavyRoof", DARK, width * 0.5, (z0 + top) * 0.5)
        z0 = top
    z = z0 + ledge_t * 0.5
    for width, height in DECO_CROWN_STEPS:
        common.add(builder, common.centered_box(width, width, height, z), "HarvestGold",
                   uv_for_face=common.shaded(rng, "HarvestGold", (BASE, DARK)))
        z += height
    last_w = DECO_CROWN_STEPS[-1][0]
    common.add(builder, common.pyramid(4, last_w * 0.5 * math.sqrt(2.0), DECO_PYRAMID_HEIGHT, math.pi * 0.25),
               "HarvestGold", matrix=Matrix.Translation((0.0, 0.0, z)),
               uv_for_face=common.shaded(rng, "HarvestGold", (BASE, LIGHT, DARK)))
    common.add(builder, common.beam((0.0, 0.0, z + DECO_PYRAMID_HEIGHT - 0.5),
                                    (0.0, 0.0, z + DECO_PYRAMID_HEIGHT + DECO_SPIRE_HEIGHT), 0.5, 0.1),
               "HarvestGold", LIGHT)
    front = DECO_STAGES[0][0] * 0.5
    common.add(builder, common.box(-1.5, 1.5, front, front + FACADE_DEPTH * 2.0, 0.0, 3.6), "Wood", DARK)
    common.add(builder, common.box(-2.2, 2.2, front, front + 1.2, 3.6, 4.0), "HarvestGold")


def _water_tower(builder, x, y, z):
    leg_r = WATER_TOWER_TANK[0] * 0.7
    for k in range(4):
        a = math.pi * 0.25 + k * math.pi * 0.5
        common.add(builder, common.beam((x + leg_r * math.cos(a), y + leg_r * math.sin(a), z),
                                        (x + leg_r * 0.8 * math.cos(a), y + leg_r * 0.8 * math.sin(a),
                                         z + WATER_TOWER_LEGS + 0.2), 0.22), "GooseCharcoal")
    radius, height = WATER_TOWER_TANK
    tank_z = z + WATER_TOWER_LEGS
    at = Matrix.Translation((x, y, 0.0))
    common.add(builder, common.lathe(((radius, tank_z), (radius * 1.03, tank_z + height * 0.5),
                                      (radius, tank_z + height)), 8), "Wood", matrix=at)
    common.add(builder, common.lathe(((radius * 1.12, tank_z + height), (0.0, tank_z + height + WATER_TOWER_ROOF)),
                                     8), "Slate", DARK, matrix=at)


def _block(builder, rng):
    width, depth, top = BLOCK_SIZE
    tower(builder, rng, 0.0, 0.0, width, depth, -0.1, top, "NavyRoof", "Brick", floor_height=BLOCK_FLOOR_HEIGHT,
          glass_shades=(BASE, DARK, LIGHT))
    common.add(builder, common.centered_box(3.2, 3.2, 3.0, top, -5.0, 2.2), "Stone",
               uv_for_face=common.shaded(rng, "Stone", (BASE, LIGHT, DARK)))
    for ax, ay in ((-1.0, -3.4), (1.4, 3.6)):
        common.add(builder, common.centered_box(2.2, 1.6, 1.2, top, ax, ay), "Cloud", DARK)
    _water_tower(builder, WATER_TOWER_AT[0], WATER_TOWER_AT[1], top)
    common.add(builder, common.box(-2.0, 2.0, depth * 0.5, depth * 0.5 + FACADE_DEPTH * 2.0, 0.0, 3.0), "Wood",
               DARK)


def _twin(builder, rng):
    offset = (TWIN_GAP + TWIN_TOWER_WIDTH) * 0.5
    podium_w, podium_h = TWIN_PODIUM
    for side, height in zip((-1.0, 1.0), TWIN_HEIGHTS):
        x = side * offset
        common.add(builder, common.centered_box(podium_w, podium_w, podium_h + 0.1, -0.1, x), "Stone",
                   uv_for_face=common.shaded(rng, "Stone", (BASE, DARK)))
        tower(builder, rng, x, 0.0, TWIN_TOWER_WIDTH, TWIN_TOWER_WIDTH, podium_h, height, "SkyBlue", "Chinstrap")
    left_x, right_x = -offset, offset
    antenna(builder, left_x, 0.0, TWIN_HEIGHTS[0], TWIN_HEIGHTS[0] + 6.0)
    common.add(builder, common.centered_box(4.0, 4.0, 2.2, TWIN_HEIGHTS[1], right_x), "Slate", LIGHT)

    bottom, top, bridge_depth = TWIN_BRIDGE
    half_span = TWIN_GAP * 0.5 + 0.3
    common.add(builder, common.box(-half_span, half_span, -bridge_depth * 0.5 + GLASS_INSET,
                                   bridge_depth * 0.5 - GLASS_INSET, bottom, top), "SkyBlue",
               uv_for_face=common.shaded(rng, "SkyBlue", GLASS_SHADES))
    for z in (bottom, top - SLAB_THICKNESS * 1.2):
        common.add(builder, common.box(-half_span, half_span, -bridge_depth * 0.5, bridge_depth * 0.5, z,
                                       z + SLAB_THICKNESS * 1.2), "Chinstrap", DARK)


def _cluster(builder, rng):
    plaza = common.lathe(((CLUSTER_PLAZA_RADIUS, -0.1), (CLUSTER_PLAZA_RADIUS, CLUSTER_PLAZA_HEIGHT)), 6)
    common.add(builder, plaza, "Stone", DARK)
    ground = CLUSTER_PLAZA_HEIGHT
    half = CLUSTER_TOWER_WIDTH * 0.5
    for angle, height, glass, frame, setback in CLUSTER_TOWERS:
        x = CLUSTER_RING_RADIUS * math.cos(math.radians(angle))
        y = CLUSTER_RING_RADIUS * math.sin(math.radians(angle))
        if setback:
            tower(builder, rng, x, y, CLUSTER_TOWER_WIDTH, CLUSTER_TOWER_WIDTH, ground, setback, glass, frame)
            inner = CLUSTER_TOWER_WIDTH - 1.2
            tower(builder, rng, x, y, inner, inner, setback, height, glass, frame, piers=False)
        else:
            tower(builder, rng, x, y, CLUSTER_TOWER_WIDTH, CLUSTER_TOWER_WIDTH, ground, height, glass, frame)
            common.add(builder, common.pyramid(4, half * math.sqrt(2.0), 2.4, math.pi * 0.25), "Slate",
                       matrix=Matrix.Translation((x, y, height + PARAPET_HEIGHT)))
    front_x, front_y = 0.0, CLUSTER_RING_RADIUS
    antenna(builder, front_x, front_y, CLUSTER_TOWERS[0][1], CLUSTER_TOWERS[0][1] + 5.0)
    radius, height = FOUNTAIN
    common.add(builder, common.lathe(((radius, ground - 0.05), (radius, ground + height),
                                      (radius * 0.8, ground + height), (radius * 0.8, ground + height * 0.6)), 8),
               "Stone", LIGHT)
    common.add(builder, common.lathe(((radius * 0.78, ground + height * 0.6), (radius * 0.78, ground + height * 0.8),
                                      (0.0, ground + height * 0.8)), 8),
               "LakeTeal", material=materials.WATER_MATERIAL)
    common.add(builder, common.lathe(((0.2, ground), (0.12, ground + height + 0.9), (0.0, ground + height + 1.0)), 6),
               "Stone")


BUILDERS = {
    "SM_Skyscraper_Tall": _tall,
    "SM_Skyscraper_Deco": _deco,
    "SM_Skyscraper_Block": _block,
    "SM_Skyscraper_Twin": _twin,
    "SM_Skyscraper_Cluster": _cluster,
}


def build(spec, seed):
    """Builds one skyscraper obstacle (chosen by spec.mesh_name) and returns its mesh object."""
    rng = random.Random(seed)
    builder = common.new_builder()  # glow / water slots are added on first use
    BUILDERS[spec.mesh_name](builder, rng)
    return common.finish(builder, spec)


def validate(obj, spec):
    """Generic + obstacle checks (pivot, height band, winding)."""
    return checks.validate_asset(obj, spec, RULES[spec.mesh_name])


def export(obj, spec, filepath):
    """FBX export with the pipeline's Unity settings."""
    return checks.export_asset(obj, spec, RULES[spec.mesh_name], filepath)


def preview(spec, seed):
    """Auto-framed contact sheet with goose-size marker and altitude bands."""
    return preview_sheets.contact_sheet(spec, RULES[spec.mesh_name])
