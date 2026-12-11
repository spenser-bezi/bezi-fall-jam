"""SM_Tile_Village_C: crossroads hamlet. Two short lanes cross at a paved well-stone; a house closes each lane end.

Quadrants between the lanes hold a garden, a pumpkin cart and a red maple. Every lane ends at a house door, so
nothing reaches the rim.
"""
import math
import random

from lib import hexgrid
from props import buildings, farm_props, kit
from tiles import settlement_common as town
from tiles import water_common

LANE_HALF_LENGTH = 3.1
LANE_CROSS_ANGLE = math.radians(78.0)
END_HOUSE_GAP = 1.6
END_HOUSE_RADIUS = 2.2
END_HOUSE_MIN_DISTANCE = 3.6
END_HOUSES = (("small", buildings.RED_ROOF, "WallCream"), ("tall", buildings.NAVY_ROOF, "Stone"),
              ("long", buildings.NAVY_ROOF, "WallCream"), ("small", buildings.RED_ROOF, "WallCream"))
HUB_RADIUS = 0.9
HUB_LIFT = 0.05
HUB_SIDES = 8
QUADRANT_DISTANCE = 3.3
MAPLE_RADIUS = 1.0
GARDEN_WIDTH = 2.2
GARDEN_DEPTH = 1.6
CART_CLEARANCE = 1.3
TREE_COUNT = 3
BUSH_COUNT = 6


def build(spec, seed):
    """Builds the crossroads village tile."""
    rng = random.Random(seed)
    grass = hexgrid.GrassPainter(seed)
    height = town.settlement_height(seed)
    hub = (0.0, 0.0)
    base_angle = rng.uniform(0.0, math.pi)
    lane_angles = (base_angle, base_angle + LANE_CROSS_ANGLE, base_angle + math.pi,
                   base_angle + math.pi + LANE_CROSS_ANGLE)

    def decorate(builder):
        settlement = town.Settlement(height)
        buildings.add_paving(builder, rng, hub[0], hub[1], HUB_RADIUS, height, HUB_LIFT, HUB_SIDES)
        settlement.add_footprint(hub, HUB_RADIUS)

        for index, angle in enumerate(lane_angles):
            style, roof, wall = END_HOUSES[index]
            position = town.pull_onto_tile(hub, angle, LANE_HALF_LENGTH + END_HOUSE_GAP, END_HOUSE_RADIUS,
                                           END_HOUSE_MIN_DISTANCE)
            rotation = town.facing_rotation(position, hub) + rng.uniform(-0.12, 0.12)
            settlement.add_house(builder, rng, position, rotation, roof, style, wall)
            door = town.house_door_point(position, rotation, style)
            settlement.add_path(builder, town.curved_path(door, (HUB_RADIUS * math.cos(angle),
                                                                 HUB_RADIUS * math.sin(angle)),
                                                          0.25 * rng.choice((-1, 1))),
                                half_width=town.PATH_HALF_WIDTH * 1.1)

        # Quadrant bisectors, alternating narrow / wide wedges between the lanes.
        wrapped = list(lane_angles) + [lane_angles[0] + 2.0 * math.pi]
        quadrants = [(wrapped[k] + wrapped[k + 1]) * 0.5 for k in range(4)]
        rng.shuffle(quadrants)
        uses = ["maple", "garden", "cart"]
        for angle in quadrants:
            if not uses:
                break
            spot = town.pull_onto_tile(hub, angle, QUADRANT_DISTANCE, 1.6, 2.4)
            if settlement.overlaps(spot, 1.0):
                continue
            use = uses.pop(0)
            if use == "maple":
                kit.add_deciduous_tree(builder, rng, spot[0], spot[1], height(*spot), MAPLE_RADIUS, "MapleRed")
                settlement.add_footprint(spot, MAPLE_RADIUS + 0.3)
            elif use == "garden":
                settlement.add_garden_fence(builder, spot, town.facing_rotation(spot, hub), GARDEN_WIDTH,
                                            GARDEN_DEPTH)
                kit.add_round_hay_bale(builder, rng, spot[0], spot[1], height(*spot))
            else:
                farm_props.add_cart(builder, rng, spot[0], spot[1], height(*spot), angle + math.pi * 0.5)
                settlement.add_footprint(spot, CART_CLEARANCE)
        settlement.add_trees(builder, rng, TREE_COUNT)
        settlement.add_bushes(builder, rng, BUSH_COUNT)

    return water_common.assemble_tile(spec, rng, grass.style, height, decorate)
