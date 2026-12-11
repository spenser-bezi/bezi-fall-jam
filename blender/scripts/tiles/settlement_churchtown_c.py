"""SM_Tile_ChurchTown_C: market town. Chapel faces the square, four houses round it, and market crates and a
pumpkin cart sit at the square's edge between the house paths (its center stays clear for the steeple socket).
"""
import math

from props import buildings, farm_props
from tiles import settlement_churchtown_common as churchtown
from tiles import settlement_common as town

HOUSE_ANGLES_DEG = (72.0, 142.0, 218.0, 288.0)
HOUSE_STYLES = ("tall", "long", "small", "tall")
ROOFS = (buildings.RED_ROOF, buildings.NAVY_ROOF, buildings.RED_ROOF, buildings.RED_ROOF)
WALLS = ("WallCream", "Stone", "WallCream", "WallCream")
MARKET_ANGLES_DEG = (107.0, 180.0, 253.0)
MARKET_RINGS = tuple(churchtown.SQUARE_RADIUS - 0.5 + 0.2 * k for k in range(8))  # on the paving's edge, outward
MARKET_ANGLE_OFFSETS = (0.0, 0.15, -0.15, 0.3, -0.3)
MARKET_PATH_CLEARANCE = 0.7
CRATE_STACK_CHANCE = 0.5
MARKET_CLEARANCE = 0.3
TREE_COUNT = 2
BUSH_COUNT = 3


def _market_spot(settlement, square, angle):
    """First free point near angle, searching outward from the paving toward the houses."""
    for ring in MARKET_RINGS:
        for offset in MARKET_ANGLE_OFFSETS:
            spot = (square.x + ring * math.cos(angle + offset), square.y + ring * math.sin(angle + offset))
            # The square's own footprint always contains these points, so only test the other footprints.
            if any(math.hypot(spot[0] - fx, spot[1] - fy) < MARKET_CLEARANCE + radius
                   for fx, fy, radius in settlement.footprints if (fx, fy) != (square.x, square.y)):
                continue
            if any(town.distance_to_polyline(spot[0], spot[1], path) < MARKET_PATH_CLEARANCE
                   for path in settlement.paths):
                continue
            return spot, angle + offset
    return None, angle


def _market(builder, rng, settlement, square, chapel_dir, height):
    """Crates (some stacked) and one cart around the square's rim, between the house paths."""
    chapel_angle = math.atan2(chapel_dir.y, chapel_dir.x)
    cart_index = rng.randrange(len(MARKET_ANGLES_DEG))
    for index, angle_deg in enumerate(MARKET_ANGLES_DEG):
        spot, angle = _market_spot(settlement, square, chapel_angle + math.radians(angle_deg))
        if spot is None:
            continue
        base = height(*spot)
        if index == cart_index:
            farm_props.add_cart(builder, rng, spot[0], spot[1], base, angle + math.pi * 0.5)
            settlement.add_footprint(spot, 1.2)
            continue
        rotation = angle + rng.uniform(-0.4, 0.4)
        top = farm_props.add_crate(builder, rng, spot[0], spot[1], base, rotation)
        if rng.random() < CRATE_STACK_CHANCE:
            farm_props.add_crate(builder, rng, spot[0], spot[1], base, rotation + rng.uniform(-0.3, 0.3),
                                 stack_z=top - base)
        settlement.add_footprint(spot, MARKET_CLEARANCE + 0.3)


def build(spec, seed):
    """Builds Church Town C."""
    return churchtown.build_churchtown(spec, seed, churchtown.CHAPEL_FRONT, HOUSE_ANGLES_DEG, HOUSE_STYLES, ROOFS,
                                       WALLS, TREE_COUNT, BUSH_COUNT, extras=_market)
