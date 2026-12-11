"""SM_Tile_ChurchTown_D: quiet parish. Chapel alongside the square, three stone-and-cream houses, a fenced
churchyard of headstones and an extra ring of autumn trees.
"""
import math

from mathutils import Matrix

from lib import palette
from props import buildings
from tiles import settlement_churchtown_common as churchtown
from tiles import settlement_common as town

HOUSE_ANGLES_DEG = (125.0, 195.0, 265.0)
HOUSE_STYLES = ("long", "tall", "small")
ROOFS = (buildings.RED_ROOF, buildings.NAVY_ROOF, buildings.RED_ROOF)
WALLS = ("Stone", "WallCream", "WallCream")
YARD_WIDTH = 2.8
YARD_DEPTH = 2.2
YARD_RADIUS = 1.9
YARD_RING_RANGE = (4.4, 5.6)
YARD_ANGLE_STEPS = 24
YARD_RING_STEPS = 4
STONE_ROWS = ((-0.4,), (0.45,))
STONE_COLUMNS = (-0.85, 0.0, 0.85)
STONE_SIZE = (0.42, 0.14, 0.55)
STONE_SINK = 0.06
STONE_SKIP_CHANCE = 0.2
TREE_COUNT = 5
BUSH_COUNT = 4


def _headstone(builder, rng, x, y, base_z, rotation):
    size_x, size_y, size_z = STONE_SIZE
    scale = rng.uniform(0.85, 1.1)
    matrix = (Matrix.Translation((x, y, base_z - STONE_SINK)) @ Matrix.Rotation(rotation + rng.uniform(-0.12, 0.12),
                                                                                4, "Z")
              @ Matrix.Rotation(rng.uniform(-0.08, 0.08), 4, "Y") @ Matrix.Scale(scale, 4))
    shade = rng.choice((palette.SHADE_BASE, palette.SHADE_LIGHT, palette.SHADE_DARK))
    uv = palette.flat_uv("Stone", shade)
    builder.add_part(buildings.box(size_x, size_y, size_z + STONE_SINK), matrix, buildings.MATERIAL,
                     lambda face, centroid: uv)


def _churchyard(builder, rng, settlement, square, chapel_dir, height):
    """Finds the first free spot around the square for a fenced yard of headstones facing the square."""
    chapel_angle = math.atan2(chapel_dir.y, chapel_dir.x)
    offsets = [chapel_angle + 2.0 * math.pi * k / YARD_ANGLE_STEPS for k in range(YARD_ANGLE_STEPS)]
    rng.shuffle(offsets)
    for angle in offsets:
        for step in range(YARD_RING_STEPS):
            ring = YARD_RING_RANGE[0] + (YARD_RING_RANGE[1] - YARD_RING_RANGE[0]) * step / (YARD_RING_STEPS - 1)
            center = (square.x + ring * math.cos(angle), square.y + ring * math.sin(angle))
            if not town.fits_on_tile(center, YARD_RADIUS) or not settlement.is_free(center[0], center[1], 0.2):
                continue
            if settlement.overlaps(center, YARD_RADIUS):
                continue
            rotation = town.facing_rotation(center, square)
            settlement.add_garden_fence(builder, center, rotation, YARD_WIDTH, YARD_DEPTH)
            for (row,) in STONE_ROWS:
                for column in STONE_COLUMNS:
                    if rng.random() < STONE_SKIP_CHANCE:
                        continue
                    point = town.local_to_world(center, rotation, (column, row))
                    _headstone(builder, rng, point.x, point.y, height(point.x, point.y), rotation)
            settlement.add_footprint(center, YARD_RADIUS)
            return


def build(spec, seed):
    """Builds Church Town D."""
    return churchtown.build_churchtown(spec, seed, churchtown.CHAPEL_SIDE, HOUSE_ANGLES_DEG, HOUSE_STYLES, ROOFS,
                                       WALLS, TREE_COUNT, BUSH_COUNT, extras=_churchyard)
