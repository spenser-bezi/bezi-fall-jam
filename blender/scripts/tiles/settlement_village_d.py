"""SM_Tile_Village_D: farm hamlet. A curved lane arcs around a fenced hay paddock; cottages line its outer side.

The lane is an open arc that ends inside the tile, every door joins it, and the paddock opening faces the lane.
"""
import math
import random

from mathutils import Vector

from lib import hexgrid
from props import buildings, farm_props, kit
from tiles import settlement_common as town
from tiles import water_common

ARC_RADIUS = 2.9
ARC_SPAN = math.radians(215.0)
ARC_SAMPLES = 11
HOUSE_FRACTIONS = (0.08, 0.36, 0.64, 0.92)
HOUSE_LATERAL = 2.7
HOUSE_RADIUS = 2.2
HOUSE_MIN_DISTANCE = 4.0
HOUSES = (("long", buildings.RED_ROOF, "WallCream"), ("small", buildings.NAVY_ROOF, "WallCream"),
          ("tall", buildings.RED_ROOF, "Stone"), ("small", buildings.NAVY_ROOF, "WallCream"))
PADDOCK_WIDTH = 2.6
PADDOCK_DEPTH = 2.0
BALE_OFFSETS = ((-0.55, 0.2), (0.5, 0.35))
CART_DISTANCE = 4.6
CART_CLEARANCE = 1.3
TREE_COUNT = 5
BUSH_COUNT = 4


def build(spec, seed):
    """Builds the farm-hamlet village tile."""
    rng = random.Random(seed)
    grass = hexgrid.GrassPainter(seed)
    height = town.settlement_height(seed)
    center = Vector((0.0, 0.0, 0.0))
    open_angle = rng.uniform(0.0, 2.0 * math.pi)  # direction of the arc's gap
    start = open_angle + (2.0 * math.pi - ARC_SPAN) * 0.5
    arc = []
    for k in range(ARC_SAMPLES):
        angle = start + ARC_SPAN * k / (ARC_SAMPLES - 1)
        arc.append(center + Vector((math.cos(angle), math.sin(angle), 0.0)) * ARC_RADIUS)

    def decorate(builder):
        settlement = town.Settlement(height)
        settlement.add_path(builder, [tuple(p.xy) for p in arc], half_width=town.PATH_HALF_WIDTH * 1.1)

        # Paddock in the middle; its open side faces the arc's gap so the hay looks reachable.
        paddock_rotation = open_angle - math.pi * 0.5
        settlement.add_garden_fence(builder, tuple(center.xy), paddock_rotation + math.pi, PADDOCK_WIDTH,
                                    PADDOCK_DEPTH)
        for along, across in BALE_OFFSETS:
            local = town.local_to_world(tuple(center.xy), paddock_rotation, (along, across))
            if rng.random() < 0.5:
                kit.add_round_hay_bale(builder, rng, local.x, local.y, height(local.x, local.y))
            else:
                farm_props.add_square_hay_bale(builder, rng, local.x, local.y, height(local.x, local.y),
                                               paddock_rotation + rng.uniform(-0.3, 0.3))

        for index, fraction in enumerate(HOUSE_FRACTIONS):
            style, roof, wall = HOUSES[index]
            angle = start + ARC_SPAN * fraction
            lane_point = center + Vector((math.cos(angle), math.sin(angle), 0.0)) * ARC_RADIUS
            position = town.pull_onto_tile(tuple(center.xy), angle, ARC_RADIUS + HOUSE_LATERAL, HOUSE_RADIUS,
                                           HOUSE_MIN_DISTANCE)
            if settlement.overlaps(position, HOUSE_RADIUS * 0.6):
                continue
            rotation = town.facing_rotation(position, lane_point) + rng.uniform(-0.15, 0.15)
            settlement.add_house(builder, rng, position, rotation, roof, style, wall)
            door = town.house_door_point(position, rotation, style)
            settlement.add_path(builder, [tuple(door.xy), tuple(lane_point.xy)], half_width=town.PATH_HALF_WIDTH * 0.8)

        cart = town.pull_onto_tile(tuple(center.xy), open_angle, CART_DISTANCE, 1.6, 3.4)
        if not settlement.overlaps(cart, CART_CLEARANCE):
            farm_props.add_cart(builder, rng, cart[0], cart[1], height(*cart), open_angle + math.pi * 0.5)
            settlement.add_footprint(cart, CART_CLEARANCE)
        settlement.add_trees(builder, rng, TREE_COUNT)
        settlement.add_bushes(builder, rng, BUSH_COUNT)

    return water_common.assemble_tile(spec, rng, grass.style, height, decorate)
