"""Lake kit: neighbour-adaptive lake tiles and river junctions, built from a 6-letter edge code.

Each tile has one letter per side index (side 0 = Blender -Y = Unity -Z, then clockwise seen from above):
    L  land   plain grass rim, standard flat edge band (matches every land tile)
    W  lake   open water edge: the lake carries on into the neighbouring lake tile
    R  river  canonical river socket (lib/edge_sockets cross-section), matches every river tile

The runtime picks the variant from the neighbours: a side is W when both tiles are lake tiles, R when the
neighbour is a river tile with a socket on that edge, otherwise L. See lake_kit_tools.py for the manifest.

Why any two kit tiles line up:
  * An open (W) edge is a 5 m wide strait centred on the side: its bank tops sit 2.5 m from each corner and meet
    the rim at right angles. A corner whose two sides are both W also gets a 4.5 m pool around the corner point.
    Both shapes are symmetric about the shared edge, so the neighbour computes the same rim heights, band
    heights and foam ends. Interior wobble noise fades out well before the edge band.
  * A corner is water only if both of its sides on this tile are W. The three tiles at a corner agree on that
    as long as the runtime rule above holds (if A-B and A-C are W, then B and C are lake tiles, so B-C is W too).
  * Closed sides (L and R) keep a 2 m grass shore. R sides then cut the canonical river channel.
  * The water surface is one flat M_Water polygon over the tile at WATER_LEVEL (the land sits above it), so open
    water joins across tiles without seams. Foam ribbons follow the analytic bank between two height levels
    picked so a river socket gets exactly the canonical foam band (|t| 1.0 to 1.4).
"""
import math
import random

import bpy
from mathutils import Matrix, Vector

from lib import edge_sockets, hexgrid, materials, palette, shapes
from lib.builder import MeshBuilder
from lib.scatter import Noise2D
from props import kit, water_props
from props import trees as trees_kit
from registry import TILE_TRIANGLE_BUDGET
from tiles import common, water_common
from tiles import water_river_common as river

LAND, LAKE, RIVER = "L", "W", "R"
LAKE_PREFIX = "SM_Tile_Lake_"
RIVER_PREFIX = "SM_Tile_River_"
FLAVORS = ("Island", "Isles", "Dock", "Point", "Marsh")
CODE_PROPERTY = "edge_code"
LAKE_MASK_PROPERTY = "edge_lake_mask"
LAKE_EDGE_KIND = "Lake"

WATER_LEVEL = edge_sockets.WATER_LEVEL
FOAM_LEVEL = edge_sockets.FOAM_LEVEL
FOAM_OUTER_LEVEL = edge_sockets.profile_depth(edge_sockets.FOAM_OUTER_HALF_WIDTH)
FOAM_INNER_LEVEL = edge_sockets.profile_depth(edge_sockets.FOAM_INNER_HALF_WIDTH)

# Open lake edge geometry (keep in sync with the seam reasoning in the module docstring).
STRAIT_HALF_WIDTH = hexgrid.TILE_RADIUS * 0.5  # an open edge is water corner to corner, minus the capes
STRAIT_FLARE = 1.5  # strait widens into a bay once it is past the edge band
FLARE_START = 1.3
FLARE_END = 4.5
CAPE_RADIUS = 1.5  # round land cape centred on every land corner of an open edge (symmetric about the edge)
CAPE_BLEND = 1.0
CORNER_POOL_RADIUS = 5.0
CORNER_CHANNEL_HALF_WIDTH = 3.0
EDGE_BLEND = 1.2  # smooth-union radius of the edge shapes (all mirror-symmetric, so neighbours agree)
INTERIOR_BLEND = 1.8  # smooth-union radius between the edge shapes and the per-tile pond / river mouths
INTERIOR_FADE_START = 1.2  # per-tile shapes are switched off inside this inset so the edge band stays exact
INTERIOR_FADE_END = 2.2
INTERIOR_FADE_DROP = 30.0
CLOSED_SHORE_INSET = 1.25  # minimum grass shore along L / R sides (band ring is at 1.083)
RIVER_SHORE_INSET = 3.4  # R sides keep the lake further back so the river gets a proper, filleted mouth
CLOSED_WOBBLE = 1.4  # extra, noisy shore width along closed sides so coasts don't run parallel to the rim
CLOSED_WOBBLE_FREQUENCY = 0.3
CLOSED_CORNER_CLEAR_START = 2.5  # ...but none near a land corner that an open edge shares (keeps seams exact)
CLOSED_CORNER_CLEAR_END = 4.5
CLOSED_BLEND = 1.0
FEATURE_BLEND = 0.6
CHANNEL_MOUTH_BLEND = 1.8
LAKE_PROFILE = ((0.0, 0.0), (0.9, -0.5), (2.0, -0.8))
LAKE_ZONE_HALF_WIDTH = 4.6

# Interior shape.
POND_RADIUS_ISOLATED = 5.0
POND_RADIUS_OPEN = 4.8
POND_SHIFT = 1.8  # pond centre moves toward the open edges so the lake mass leans into its neighbours
POND_RADIUS_JUNCTION = 2.5
POND_WOBBLE = 0.2
POND_WOBBLE_FREQUENCY = 1.3
POND_MIN_INSET = 2.0
POND_CENTER_JITTER = 0.6
SHORE_WOBBLE = 0.5
SHORE_WOBBLE_FREQUENCY = 0.24
SHORE_DETAIL = 0.35  # second octave, relative to SHORE_WOBBLE
SHORE_DETAIL_FREQUENCY = 0.7
WOBBLE_FADE_START = 1.3  # past the band ring (1.083): rim + band stay exact, the coast bends right after
WOBBLE_FADE_END = 3.0
FLAVOR_SHORE_WOBBLE = 0.65
ISLAND_RADIUS = 1.5
ISLAND_WOBBLE = 0.15
ISLAND_TOP = 0.22
ISLAND_TOP_WIDTH = 0.7
ISLET_TOP = 0.12
ISLET_MIN_RADIUS = 0.45
ISLET_MAX_RADIUS = 0.7
MARSH_ISLETS = 3
ISLES_COUNT = 3
ISLE_MIN_RADIUS = 0.8
ISLE_MAX_RADIUS = 1.15
ISLE_SPACING = 3.4
SPIT_RADIUS = 0.9
SPIT_TAPER = 0.4
SPIT_BACK = 0.8
SPIT_LENGTH = 3.0
DOCK_LENGTH = 2.6
DOCK_WIDTH = 1.0
SHORE_FEATURE_RIM_INSET = 3.2
# Open-edge coasts sit 1.25-2.5 m in from the rim. A dock is only a prop, and a spit's base merges
# into land through the interior fade, so both may start nearer the rim than other features.
DOCK_RIM_INSET = 1.6
SPIT_RIM_INSET = 2.0
FEATURE_TIP_RIM_INSET = 2.6
FEATURE_ATTEMPTS = 3000
LAND_HEIGHT_AMPLITUDE = 0.05
LAND_FADE_WIDTH = 1.0

# Rivers into the lake / junctions.
RIVER_LEAD_CONTROL = 2.4
RIVER_APPROACH = 2.2
SHARP_BEND_CONTROL = 1.8
SHARP_BEND_MEANDER = 0.6
JUNCTION_CONTROL = 1.6
INLET_SWING = 1.6  # sideways offset of an inlet's approach to the pond
INLET_MEANDER = 1.1  # S-wiggle amplitude along an inlet / junction arm
JUNCTION_MEANDER = 0.7

# Foam contour extraction.
CONTOUR_SPACING = 0.2
CONTOUR_EXTENT_X = hexgrid.TILE_RADIUS + 0.6
CONTOUR_EXTENT_Y = hexgrid.APOTHEM + 0.6
FOAM_RESAMPLE = 0.55
FOAM_SEARCH_MAX = 1.8
FOAM_SEARCH_STEP = 0.05
FOAM_FALLBACK_WIDTH = 0.35
RIM_REFINE_SPAN = 0.4
GRADIENT_EPSILON = 0.01
SNAP_THRESHOLD = 0.42
WATER_INSET_LAND_SIDES = 0.3
INLET_RIBBON_LENGTH = river.LEAD_LENGTH  # flowing water strip in each R notch (the lead is straight here)
INLET_FLOW = 1.0

# Decoration.
REED_SPACING = 3.2
REED_RIM_INSET = 1.8
REED_CHANCE = 0.75
CATTAIL_CHANCE = 0.35
REED_BANK_OFFSET = 0.3
LILY_MIN_DEPTH = 0.45
LILY_RIM_INSET = 2.4
LILY_PADS = 4
ROCK_RIM_INSET = 1.6
TREE_SHORE_CLEARANCE = 1.2
TREE_SPACING = 2.4
TREE_MIN_RADIUS = 0.85
TREE_MAX_RADIUS = 1.1
TREE_COLORS = ("MapleRed", "Mustard", "Pumpkin", "MapleRed")
TREES_PER_LAND_SIDE = 1.0
DECOR_TRIANGLE_LIMIT = TILE_TRIANGLE_BUDGET - 120
BUSHES_PER_LAND_SIDE = 0.9
ROCKS_BASE = 2
SCATTER_ATTEMPTS = 4000
SNACK_CANDIDATE_STEP = 1.0
SNACK_RIM_INSET = 2.5
SNACK_SPACING = 4.0


# ------------------------------------------------------------------------------------------------ codes

def canonical(code):
    """The rotation of a code used for its mesh (lexicographically largest, so W/R sides come first)."""
    return max(code[k:] + code[:k] for k in range(hexgrid.SIDE_COUNT))


def code_rotations(code, target):
    """Unity yaw steps (+60 deg each, local side k -> world side k + steps) that turn code into target."""
    return [steps for steps in range(hexgrid.SIDE_COUNT)
            if all(target[(k + steps) % hexgrid.SIDE_COUNT] == code[k] for k in range(hexgrid.SIDE_COUNT))]


def mesh_name_for(code, flavor=""):
    """Mesh name of a canonical code (lake tiles carry a W or pond; R-only codes are river junctions).

    flavor (one of FLAVORS) names an alternate with the same edges but a different interior."""
    prefix = LAKE_PREFIX if (LAKE in code or code.count(RIVER) < 2) else RIVER_PREFIX
    return prefix + code + (f"_{flavor}" if flavor else "")


def parse_mesh_name(mesh_name):
    """Returns (code, flavor) from a kit mesh name (flavor is "" for the base variant)."""
    for prefix in (LAKE_PREFIX, RIVER_PREFIX):
        if mesh_name.startswith(prefix):
            rest = mesh_name[len(prefix):]
            flavor = rest[hexgrid.SIDE_COUNT + 1:]
            if flavor and flavor not in FLAVORS:
                raise ValueError(f"unknown lake kit flavor {flavor!r} in {mesh_name}")
            return rest[:hexgrid.SIDE_COUNT], flavor
    raise ValueError(f"not a lake kit mesh: {mesh_name}")


def sides_of(code, letter):
    return [k for k, value in enumerate(code) if value == letter]


def corner_water(code, side, end):
    """True if the corner at the +t end (end=+1, shared with side-1) or -t end (end=-1, side+1) is water."""
    other = (side - 1) % hexgrid.SIDE_COUNT if end > 0 else (side + 1) % hexgrid.SIDE_COUNT
    return code[side] == LAKE and code[other] == LAKE


def corner_point(side, end):
    """Blender-space corner at the +t (end=+1) or -t (end=-1) end of a side."""
    return edge_sockets.side_point(side, end * hexgrid.TILE_RADIUS * 0.5, 0.0)


def lake_profile_depth(s):
    """Lake bed height for a shore distance s > 0 (gentle shelf, then the deep bed)."""
    for (s0, z0), (s1, z1) in zip(LAKE_PROFILE, LAKE_PROFILE[1:]):
        if s <= s1:
            return z0 + (z1 - z0) * (s - s0) / (s1 - s0)
    return LAKE_PROFILE[-1][1]


def _smoothstep(edge0, edge1, value):
    t = max(0.0, min(1.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


# ------------------------------------------------------------------------------------------------ field

class LakeField:
    """Analytic shore distance and ground height of one kit tile."""

    def __init__(self, code, seed, flavor=""):
        self.code = code
        self.flavor = flavor
        self.shore_wobble = FLAVOR_SHORE_WOBBLE if flavor else SHORE_WOBBLE
        self.rng = random.Random(seed)
        self.lake_sides = sides_of(code, LAKE)
        self.river_sides = sides_of(code, RIVER)
        self.closed_sides = [k for k in range(hexgrid.SIDE_COUNT) if code[k] != LAKE]
        self.wobble_noise = Noise2D(seed + 21)
        self.land_noise = Noise2D(seed + 1)
        self.water_corners = []
        for side in range(hexgrid.SIDE_COUNT):
            if corner_water(code, side, -1):
                self.water_corners.append(corner_point(side, -1))
        self.cape_corners = []  # land corners of open edges
        for side in self.lake_sides:
            for end in (1, -1):
                if not corner_water(code, side, end):
                    self.cape_corners.append(corner_point(side, end))
        self.closed_noise = Noise2D(seed + 41)
        self.detail_noise = Noise2D(seed + 43)

        self.river_only = not self.lake_sides and len(self.river_sides) >= 2
        self.pond = None
        if not (self.river_only and len(self.river_sides) == 2):
            jitter_angle = self.rng.uniform(0.0, 2.0 * math.pi)
            jitter = self.rng.uniform(0.0, POND_CENTER_JITTER)
            center = Vector((jitter * math.cos(jitter_angle), jitter * math.sin(jitter_angle), 0.0))
            lean = sum((edge_sockets.side_frame(side)[0] for side in self.lake_sides), Vector((0.0, 0.0, 0.0)))
            if lean.length > 0.3:
                center += lean.normalized() * POND_SHIFT
            if self.river_only:
                radius, center = POND_RADIUS_JUNCTION, Vector((0.0, 0.0, 0.0))
            elif self.lake_sides:
                radius = POND_RADIUS_OPEN
            else:
                radius = POND_RADIUS_ISOLATED
            self.pond = (center, radius, Noise2D(seed + 11))

        self.features = []  # land shapes inside the water: dicts with kind island / islet / spit
        self.dock = None  # (shore point, angle into the water)
        self.channels = self._make_channels()
        self._place_features(seed)

    # -- primitives

    def pond_radius(self, angle):
        center, radius, noise = self.pond
        value = radius * (1.0 + POND_WOBBLE * noise.sample(math.cos(angle) * POND_WOBBLE_FREQUENCY,
                                                           math.sin(angle) * POND_WOBBLE_FREQUENCY))
        return value

    @staticmethod
    def _feature_inset(feature, x, y):
        point = Vector((x, y, 0.0))
        noise = feature["noise"]
        if feature["kind"] == "spit":
            a, b = feature["a"], feature["b"]
            segment = b - a
            u = max(0.0, min(1.0, (point - a).dot(segment) / segment.length_squared))
            radius = feature["radius"] * (1.0 - SPIT_TAPER * u) * (1.0 + ISLAND_WOBBLE * noise.sample(x, y, 1.2))
            return radius - (point - (a + segment * u)).length
        center = feature["center"]
        dx, dy = x - center.x, y - center.y
        angle = math.atan2(dy, dx)
        radius = feature["radius"] * (1.0 + ISLAND_WOBBLE * noise.sample(math.cos(angle) * 1.5, math.sin(angle) * 1.5))
        return radius - math.hypot(dx, dy)

    def feature_at(self, x, y):
        """(feature, inset) of the land feature with the largest inset at (x, y), or (None, None)."""
        best = (None, None)
        for feature in self.features:
            inset = self._feature_inset(feature, x, y)
            if best[1] is None or inset > best[1]:
                best = (feature, inset)
        return best

    def island_inset(self, x, y):
        """Distance inside the nearest land feature (positive on it), or None without features."""
        return self.feature_at(x, y)[1]

    # -- flavour features (placed on the base field, all well inside the wobble zone so edges stay exact)

    def _random_point(self, rng):
        return rng.uniform(-hexgrid.TILE_RADIUS, hexgrid.TILE_RADIUS), rng.uniform(-hexgrid.APOTHEM, hexgrid.APOTHEM)

    def _shore_spot(self, rng, reach, need_depth, rim_inset=SHORE_FEATURE_RIM_INSET):
        """A bank-top point away from the rim whose water side stays open for `reach` metres."""
        best = None
        for _ in range(FEATURE_ATTEMPTS):
            x, y = self._random_point(rng)
            for _step in range(6):  # Newton-project the sample onto the shoreline
                s = self.lake_shore(x, y)
                if abs(s) < 0.05:
                    break
                g = self.gradient(self.lake_shore, x, y)
                if g.length_squared < 1e-6:
                    break
                step = max(-2.0, min(2.0, s / g.length_squared))
                x, y = x - g.x * step, y - g.y * step
            if hexgrid.inset_distance(x, y) < rim_inset or abs(self.lake_shore(x, y)) > 0.2:
                continue
            if any(-channel.bank_offset(x, y) > -1.5 for channel in self.channels):
                continue
            grad = self.gradient(self.lake_shore, x, y)
            if grad.length_squared < 1e-6:
                continue
            direction = grad.normalized()
            tip = Vector((x, y, 0.0)) + direction * reach
            if hexgrid.inset_distance(tip.x, tip.y) < FEATURE_TIP_RIM_INSET:
                continue
            depth = self.lake_shore(tip.x, tip.y)
            if depth < need_depth:
                continue
            score = depth - 0.1 * math.hypot(x, y) + rng.uniform(0.0, 0.5)
            if best is None or score > best[0]:
                best = (score, Vector((x, y, 0.0)), direction)
        return None if best is None else (best[1], best[2])

    def _water_spot(self, rng, clearance, rim_inset, taken=(), spacing=0.0, max_depth=1e9):
        best = None
        for _ in range(FEATURE_ATTEMPTS):
            x, y = self._random_point(rng)
            if hexgrid.inset_distance(x, y) < rim_inset:
                continue
            s = self.lake_shore(x, y)
            if not (clearance <= s <= max_depth):
                continue
            if any(-channel.bank_offset(x, y) > -2.0 for channel in self.channels):
                continue
            if any(math.hypot(x - t.x, y - t.y) < spacing for t in taken):
                continue
            score = rng.uniform(0.0, 1.0) - 0.05 * math.hypot(x, y)
            if best is None or score > best[0]:
                best = (score, Vector((x, y, 0.0)))
        return None if best is None else best[1]

    def _place_features(self, seed):
        rng = random.Random(seed + 77)
        if self.flavor == "Island":
            center = self._water_spot(rng, ISLAND_RADIUS + 1.3, ISLAND_RADIUS + 2.6)
            if center is not None:
                self.features.append({"kind": "island", "center": center, "radius": ISLAND_RADIUS,
                                      "noise": Noise2D(seed + 13)})
        elif self.flavor == "Isles":
            centers = []
            for index in range(ISLES_COUNT):
                radius = rng.uniform(ISLE_MIN_RADIUS, ISLE_MAX_RADIUS)
                center = self._water_spot(rng, radius + 1.0, radius + 2.8, centers, ISLE_SPACING)
                if center is None:
                    break
                centers.append(center)
                self.features.append({"kind": "isle", "center": center, "radius": radius,
                                      "noise": Noise2D(seed + 50 + index)})
        elif self.flavor == "Marsh":
            centers = []
            for index in range(MARSH_ISLETS):
                center = self._water_spot(rng, 1.0, 3.0, centers, 3.0, max_depth=3.2)
                if center is None:
                    break
                centers.append(center)
                self.features.append({"kind": "islet", "center": center,
                                      "radius": rng.uniform(ISLET_MIN_RADIUS, ISLET_MAX_RADIUS),
                                      "noise": Noise2D(seed + 30 + index)})
        elif self.flavor == "Point":
            spot = self._shore_spot(rng, SPIT_LENGTH + 0.6, 1.4, SPIT_RIM_INSET)
            if spot is not None:
                point, direction = spot
                self.features.append({"kind": "spit", "a": point - direction * SPIT_BACK,
                                      "b": point + direction * SPIT_LENGTH, "radius": SPIT_RADIUS,
                                      "noise": Noise2D(seed + 17)})
        elif self.flavor == "Dock":
            spot = self._shore_spot(rng, DOCK_LENGTH + 0.8, 0.9, DOCK_RIM_INSET)
            if spot is not None:
                point, direction = spot
                self.dock = (point, math.atan2(direction.y, direction.x))

    def _make_channels(self):
        channels = []
        if self.river_only and len(self.river_sides) == 2:
            a, b = self.river_sides
            adjacent = (b - a) % hexgrid.SIDE_COUNT in (1, hexgrid.SIDE_COUNT - 1)
            control = SHARP_BEND_CONTROL if adjacent else river.LEAD_LENGTH + 1.6
            meander = SHARP_BEND_MEANDER if adjacent else river.DEFAULT_MEANDER
            line = river.Centerline(river.socket_to_socket_points(a, b, control,
                                                                  meander * self.rng.choice((-1.0, 1.0))))
            channels.append(river.RiverChannel(line))
            return channels
        target = self.pond[0] if self.pond is not None else Vector((0.0, 0.0, 0.0))
        for side in self.river_sides:
            mid, lead = river.socket_lead(side)
            inward = (lead - mid).normalized()
            side_vector = Vector((-inward.y, inward.x, 0.0))
            swing = 0.6 if self.river_only else INLET_SWING
            lateral = side_vector * (swing * self.rng.choice((-1.0, 1.0)) * self.rng.uniform(0.6, 1.0))
            control = JUNCTION_CONTROL if self.river_only else RIVER_LEAD_CONTROL
            approach = JUNCTION_CONTROL if self.river_only else RIVER_APPROACH
            curve = river.cubic_bezier(lead, lead + inward * control, target - inward * approach + lateral, target,
                                       river.BEZIER_SAMPLES)
            chord = (curve[-1] - curve[0])
            if chord.length > 1e-6:
                normal = Vector((-chord.y, chord.x, 0.0)).normalized()
                amplitude = (JUNCTION_MEANDER if self.river_only else INLET_MEANDER) * self.rng.choice((-1.0, 1.0))
                for k, point in enumerate(curve):
                    u = k / (len(curve) - 1)
                    point += normal * (amplitude * math.sin(2.0 * math.pi * u) * math.sin(math.pi * u))
            channels.append(river.RiverChannel(river.Centerline([mid] + curve), socket_at_end=False))
        return channels

    # -- fields

    def edge_shore(self, point):
        """Open-edge shapes only. Every term is symmetric about the edge it serves, so a neighbour sharing the
        edge (with the same corner states, which the runtime rule guarantees) gets identical values there."""
        s = -1e9
        for side in self.lake_sides:
            t, inset = edge_sockets.side_local(point, side)
            if inset <= hexgrid.APOTHEM:
                half = STRAIT_HALF_WIDTH + STRAIT_FLARE * _smoothstep(FLARE_START, FLARE_END, inset)
                value = half - abs(t)
            else:
                value = STRAIT_HALF_WIDTH + STRAIT_FLARE - math.hypot(t, inset - hexgrid.APOTHEM)
            s = _smax(s, value, EDGE_BLEND)
        for corner in self.water_corners:
            s = _smax(s, CORNER_POOL_RADIUS - (point - corner).length, EDGE_BLEND)
        for corner in self.cape_corners:
            s = _smin(s, (point - corner).length - CAPE_RADIUS, CAPE_BLEND)
        return s

    def interior_shore(self, point):
        """Per-tile shapes (pond, corner channels, river mouths); faded out before the edge band."""
        s = -1e9
        if self.pond is not None:
            center = self.pond[0]
            dx, dy = point.x - center.x, point.y - center.y
            s = self.pond_radius(math.atan2(dy, dx)) - math.hypot(dx, dy)
            for channel in self.channels:
                s = _smax(s, -channel.bank_offset(point.x, point.y), CHANNEL_MOUTH_BLEND)
        for corner in self.water_corners:
            s = _smax(s, CORNER_CHANNEL_HALF_WIDTH - _segment_distance(point, Vector((0.0, 0.0, 0.0)), corner),
                      EDGE_BLEND)
        return s

    def closed_margin(self, side, t):
        """Grass shore width along a closed side: noisy, but plain near land corners shared with open edges."""
        half = hexgrid.TILE_RADIUS * 0.5
        clear = 1.0
        for end, neighbour in ((1, (side - 1) % hexgrid.SIDE_COUNT), (-1, (side + 1) % hexgrid.SIDE_COUNT)):
            if self.code[neighbour] == LAKE:
                distance = half - end * t
                clear = min(clear, _smoothstep(CLOSED_CORNER_CLEAR_START, CLOSED_CORNER_CLEAR_END, distance))
        wobble = 0.5 + 0.5 * self.closed_noise.sample(t + 37.0 * side, 0.0, CLOSED_WOBBLE_FREQUENCY)
        base = RIVER_SHORE_INSET if self.code[side] == RIVER else CLOSED_SHORE_INSET
        if self.code[side] == RIVER:
            base = CLOSED_SHORE_INSET + (RIVER_SHORE_INSET - CLOSED_SHORE_INSET) * clear
        return base + CLOSED_WOBBLE * wobble * clear

    def lake_shore(self, x, y):
        """Signed distance inside the lake water (positive in water), without the river channels themselves."""
        point = Vector((x, y, 0.0))
        rim_inset = hexgrid.inset_distance(x, y)
        s = self.edge_shore(point)
        interior_fade = _smoothstep(INTERIOR_FADE_START, INTERIOR_FADE_END, rim_inset)
        if interior_fade > 0.0:
            s = _smax(s, self.interior_shore(point) - INTERIOR_FADE_DROP * (1.0 - interior_fade), INTERIOR_BLEND)
        fade = _smoothstep(WOBBLE_FADE_START, WOBBLE_FADE_END, rim_inset)
        if fade > 0.0 and s > -3.0:
            wobble = (self.wobble_noise.sample(x, y, SHORE_WOBBLE_FREQUENCY)
                      + SHORE_DETAIL * self.detail_noise.sample(x, y, SHORE_DETAIL_FREQUENCY))
            s += self.shore_wobble * fade * wobble
        island = self.island_inset(x, y)
        if island is not None:
            s = _smin(s, -island + INTERIOR_FADE_DROP * (1.0 - interior_fade), FEATURE_BLEND)
        for side in self.closed_sides:
            t, inset = edge_sockets.side_local(point, side)
            s = _smin(s, inset - self.closed_margin(side, t), CLOSED_BLEND)
        return s

    def shore(self, x, y):
        """Signed distance inside any water (lake or river channel)."""
        s = self.lake_shore(x, y)
        for channel in self.channels:
            s = max(s, -channel.bank_offset(x, y))
        return s

    def water_depth(self, x, y):
        """Ground height under water (< 0), or None on land."""
        depths = []
        s = self.lake_shore(x, y)
        if s > 0.0:
            depths.append(lake_profile_depth(s))
        for channel in self.channels:
            depth = channel.ground_depth(x, y)
            if depth is not None:
                depths.append(depth)
        return min(depths) if depths else None

    def contour_height(self, x, y):
        """Analytic ground height with flat land (used for the rim, band and foam contours)."""
        depth = self.water_depth(x, y)
        return 0.0 if depth is None else depth

    def mesh_height(self, x, y):
        """Interior ground height: water bed, island top or gently rolling land that is 0 at the bank."""
        depth = self.water_depth(x, y)
        if depth is not None:
            return depth
        feature, inset = self.feature_at(x, y)
        if feature is not None and inset > 0.0:
            top = ISLET_TOP if feature["kind"] == "islet" else ISLAND_TOP
            return top * min(1.0, inset / ISLAND_TOP_WIDTH)
        fade = min(1.0, max(0.0, -self.shore(x, y) / LAND_FADE_WIDTH))
        return LAND_HEIGHT_AMPLITUDE * (1.0 + self.land_noise.sample(x, y, common.DEFAULT_HEIGHT_FREQUENCY)) * fade

    def gradient(self, function, x, y):
        e = GRADIENT_EPSILON
        return Vector(((function(x + e, y) - function(x - e, y)) / (2 * e),
                       (function(x, y + e) - function(x, y - e)) / (2 * e), 0.0))

    def snap(self, position):
        """Moves interior lattice verts near the bank top onto it (one Newton step along the gradient)."""
        s = self.shore(position.x, position.y)
        if abs(s) >= SNAP_THRESHOLD:
            return position
        grad = self.gradient(self.shore, position.x, position.y)
        if grad.length_squared < 1e-6:
            return position
        step = grad * (s / grad.length_squared)
        if step.length < SNAP_THRESHOLD * 1.5:
            position.x -= step.x
            position.y -= step.y
        return position


def _smax(a, b, k):
    """Polynomial smooth maximum (union of two signed fields with a rounded joint of radius ~k)."""
    h = max(k - abs(a - b), 0.0) / k
    return max(a, b) + h * h * k * 0.25


def _smin(a, b, k):
    """Polynomial smooth minimum (intersection / subtraction with a rounded joint); never above min(a, b)."""
    h = max(k - abs(a - b), 0.0) / k
    return min(a, b) - h * h * k * 0.25


def _segment_distance(point, a, b):
    segment = b - a
    u = max(0.0, min(1.0, (point - a).dot(segment) / segment.length_squared))
    return (point - (a + segment * u)).length


# ------------------------------------------------------------------------------------------------ ground

def _remap_lake_band(t, ring):
    """Lake band verts keep their lattice positions (the cape-rounded bank crosses between them)."""
    return t


def build_ground(builder, rng, face_style, field, snap_function):
    """hexgrid.build_ground with kit edges: R sides get the river socket profile, every band vert takes the
    analytic contour height (0 on land, so L sides stay byte-for-byte standard)."""
    n = hexgrid.SUBDIVISIONS
    interior_max_ring = n - 1 - hexgrid.EDGE_BAND_RINGS
    index = {}
    for i in range(-n, n + 1):
        for j in range(-n, n + 1):
            ring = hexgrid.lattice_ring(i, j)
            if ring > n:
                continue
            position = hexgrid.lattice_position(i, j)
            if ring <= interior_max_ring:
                position.x += rng.uniform(-1.0, 1.0) * hexgrid.DEFAULT_JITTER_FRACTION * hexgrid.LATTICE_SPACING
                position.y += rng.uniform(-1.0, 1.0) * hexgrid.DEFAULT_JITTER_FRACTION * hexgrid.LATTICE_SPACING
                position = snap_function(position)
                position.z = field.mesh_height(position.x, position.y)
            else:
                zone = edge_sockets.socket_zone(position, field.river_sides)
                if zone is not None:
                    side, t, inset = zone
                    position = edge_sockets.side_point(side, edge_sockets.remap_band_lateral(t), inset)
                else:
                    zone = edge_sockets.socket_zone(position, field.lake_sides, LAKE_ZONE_HALF_WIDTH)
                    if zone is not None:
                        side, t, inset = zone
                        position = edge_sockets.side_point(side, _remap_lake_band(t, ring), inset)
                position.z = field.contour_height(position.x, position.y)
                if abs(position.z) < 1e-9:
                    position.z = 0.0
            index[(i, j)] = builder.add_vertex(position, ring=ring)

    for i in range(-n, n + 1):
        for j in range(-n, n + 1):
            for triangle in (((i, j), (i + 1, j), (i, j + 1)), ((i + 1, j), (i + 1, j + 1), (i, j + 1))):
                if not all(key in index for key in triangle):
                    continue
                ids = [index[key] for key in triangle]
                touches_rim = any(hexgrid.lattice_ring(*key) == n for key in triangle)
                centroid = sum((builder.vertices[k] for k in ids), Vector((0.0, 0.0, 0.0))) / 3.0
                if touches_rim:
                    zone = edge_sockets.socket_zone(centroid, field.river_sides, edge_sockets.SOCKET_HALF_WIDTH)
                    in_bed = zone is not None and abs(zone[1]) < edge_sockets.FOAM_INNER_HALF_WIDTH
                    material, uv = edge_sockets.bed_style() if in_bed else hexgrid.rim_style()
                else:
                    material, uv = face_style(centroid, rng)
                builder.add_face(ids, material, uv)

    rim = [vertex for key, vertex in index.items() if hexgrid.lattice_ring(*key) == n]
    rim.sort(key=lambda v: math.atan2(builder.vertices[v].y, builder.vertices[v].x))
    bottoms = {}
    for vertex in rim:
        top = builder.vertices[vertex]
        bottoms[vertex] = builder.add_vertex((top.x, top.y, -hexgrid.SKIRT_DEPTH), ring=n)
    skirt_top, skirt_bottom = palette.strip_uv("SoilSkirt", 0.0), palette.strip_uv("SoilSkirt", 1.0)
    for k, a in enumerate(rim):
        b = rim[(k + 1) % len(rim)]
        builder.add_face([a, bottoms[a], bottoms[b], b], materials.PALETTE_MATERIAL,
                         [skirt_top, skirt_bottom, skirt_bottom, skirt_top])


def _signed_area_xy(builder, face):
    a, b, c = (builder.vertices[i] for i in face[:3])
    return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)


def _unfold(builder, ground_faces, unsnapped, field):
    """Moves snapped verts of folded ground triangles back to their jittered positions."""
    for _ in range(water_common.MAX_UNFOLD_PASSES):
        folded = [face for face, _, _ in builder.faces[:ground_faces]
                  if len(face) == 3 and _signed_area_xy(builder, face) <= 0.0]
        reverted = {index for face in folded for index in face if index in unsnapped}
        if not reverted:
            break
        for index in reverted:
            original = unsnapped.pop(index)
            builder.vertices[index] = Vector((original.x, original.y, field.mesh_height(original.x, original.y)))


# ------------------------------------------------------------------------------------------------ contours

def _marching_squares(function, level):
    """Iso-line segments of function at level over the tile bounds. Points are keyed by grid edge."""
    nx = int(math.ceil(2.0 * CONTOUR_EXTENT_X / CONTOUR_SPACING))
    ny = int(math.ceil(2.0 * CONTOUR_EXTENT_Y / CONTOUR_SPACING))
    xs = [-CONTOUR_EXTENT_X + i * CONTOUR_SPACING for i in range(nx + 1)]
    ys = [-CONTOUR_EXTENT_Y + j * CONTOUR_SPACING for j in range(ny + 1)]
    values = [[function(x, y) - level for y in ys] for x in xs]
    for column in values:
        for j, value in enumerate(column):
            if value == 0.0:
                column[j] = 1e-9
    points = {}

    def edge_point(key):
        if key not in points:
            (i0, j0), (i1, j1) = key
            v0, v1 = values[i0][j0], values[i1][j1]
            u = v0 / (v0 - v1)
            points[key] = Vector((xs[i0] + (xs[i1] - xs[i0]) * u, ys[j0] + (ys[j1] - ys[j0]) * u, 0.0))
        return key

    segments = []
    for i in range(nx):
        for j in range(ny):
            corners = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            signs = [values[a][b] > 0.0 for a, b in corners]
            if all(signs) or not any(signs):
                continue
            crossings = []
            for k in range(4):
                a, b = corners[k], corners[(k + 1) % 4]
                if signs[k] != signs[(k + 1) % 4]:
                    crossings.append(edge_point((a, b) if a < b else (b, a)))
            if len(crossings) == 2:
                segments.append((crossings[0], crossings[1]))
            else:
                center = sum(values[a][b] for a, b in corners) / 4.0
                if (center > 0.0) == signs[0]:
                    segments += [(crossings[0], crossings[3]), (crossings[1], crossings[2])]
                else:
                    segments += [(crossings[0], crossings[1]), (crossings[2], crossings[3])]
    return segments, points


def _chain(segments):
    """Joins segments into polylines (lists of point keys); closed loops repeat their first key at the end."""
    neighbours = {}
    for a, b in segments:
        neighbours.setdefault(a, []).append(b)
        neighbours.setdefault(b, []).append(a)
    unused = {frozenset(s) for s in segments}
    lines = []

    def walk(start):
        line, current = [start], start
        while True:
            nxt = None
            for candidate in neighbours[current]:
                if frozenset((current, candidate)) in unused:
                    nxt = candidate
                    break
            if nxt is None:
                return line
            unused.discard(frozenset((current, nxt)))
            line.append(nxt)
            current = nxt

    for key, links in neighbours.items():
        if len(links) == 1 and any(frozenset((key, other)) in unused for other in links):
            lines.append(walk(key))
    for key in list(neighbours):
        if any(frozenset((key, other)) in unused for other in neighbours[key]):
            lines.append(walk(key))
    return lines


def _rim_crossing(a, b, function, level):
    """Exact point where the iso-line crosses the rim between an inside point a and an outside point b."""
    lo, hi = 0.0, 1.0
    for _ in range(40):
        mid = (lo + hi) * 0.5
        p = a.lerp(b, mid)
        if hexgrid.inset_distance(p.x, p.y) >= 0.0:
            lo = mid
        else:
            hi = mid
    approx = a.lerp(b, lo)
    side = min(range(hexgrid.SIDE_COUNT), key=lambda k: abs(edge_sockets.side_local(approx, k)[1]))
    t0, _ = edge_sockets.side_local(approx, side)

    def value(t):
        p = edge_sockets.side_point(side, t, 0.0)
        return function(p.x, p.y) - level

    lo_t, hi_t = t0 - RIM_REFINE_SPAN, t0 + RIM_REFINE_SPAN
    if value(lo_t) * value(hi_t) > 0.0:
        return approx, side
    for _ in range(60):
        mid = (lo_t + hi_t) * 0.5
        if value(lo_t) * value(mid) <= 0.0:
            hi_t = mid
        else:
            lo_t = mid
    return edge_sockets.side_point(side, (lo_t + hi_t) * 0.5, 0.0), side


def _clip_to_hex(line, function, level):
    """Splits a polyline into the pieces inside the hex; ends on the rim become (point, side) exact crossings."""
    pieces, current = [], []
    for k, point in enumerate(line):
        inside = hexgrid.inset_distance(point.x, point.y) >= 0.0
        if inside:
            if not current and k > 0:
                crossing, side = _rim_crossing(point, line[k - 1], function, level)
                current.append((crossing, side))
            current.append((point, None))
        elif current:
            crossing, side = _rim_crossing(line[k - 1], point, function, level)
            current.append((crossing, side))
            pieces.append(current)
            current = []
    if current:
        pieces.append(current)
    return pieces


def _resample(piece, closed):
    """Resamples a piece to roughly FOAM_RESAMPLE spacing, keeping rim ends exact."""
    points = [p for p, _ in piece]
    lengths = [0.0]
    for a, b in zip(points, points[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    total = lengths[-1]
    if total < 1e-6:
        return []
    count = max(2 if closed else 1, int(round(total / FOAM_RESAMPLE)))
    out = []
    index = 0
    for k in range(count + (0 if closed else 1)):
        target = total * k / count
        while index < len(points) - 2 and lengths[index + 1] < target:
            index += 1
        span = lengths[index + 1] - lengths[index]
        u = 0.0 if span == 0.0 else (target - lengths[index]) / span
        out.append([points[index].lerp(points[index + 1], u), None])
    if not closed:
        out[0][1], out[-1][1] = piece[0][1], piece[-1][1]
        out[0][0], out[-1][0] = piece[0][0], piece[-1][0]
    return out


def _inner_point(point, direction, function):
    """Walks from point along direction until the contour height reaches FOAM_INNER_LEVEL."""
    previous = 0.0
    distance = FOAM_SEARCH_STEP
    while distance <= FOAM_SEARCH_MAX:
        p = point + direction * distance
        if function(p.x, p.y) <= FOAM_INNER_LEVEL:
            lo, hi = previous, distance
            for _ in range(30):
                mid = (lo + hi) * 0.5
                q = point + direction * mid
                if function(q.x, q.y) <= FOAM_INNER_LEVEL:
                    hi = mid
                else:
                    lo = mid
            return point + direction * ((lo + hi) * 0.5)
        previous = distance
        distance += FOAM_SEARCH_STEP
    return point + direction * FOAM_FALLBACK_WIDTH


def foam_lines(field):
    """Shore lines as lists of [point, rim side or None] (outer foam edge), plus closed flags."""
    function = field.contour_height
    segments, points = _marching_squares(function, FOAM_OUTER_LEVEL)
    result = []
    for keys in _chain(segments):
        closed = len(keys) > 2 and keys[0] == keys[-1]
        line = [points[key] for key in keys]
        if closed and all(hexgrid.inset_distance(p.x, p.y) >= 0.0 for p in line):
            sampled = _resample([(p, None) for p in line], True)
            if len(sampled) >= 3:
                result.append((sampled, True))
            continue
        for piece in _clip_to_hex(line, function, FOAM_OUTER_LEVEL):
            sampled = _resample(piece, False)
            if len(sampled) >= 2:
                result.append((sampled, False))
    return result


def add_foam(builder, field, lines):
    """Flat ShoreFoam ribbons from the outer level inward to FOAM_INNER_LEVEL."""
    function = field.contour_height
    for line, closed in lines:
        count = len(line)
        outer, inner = [], []
        for k, (point, rim_side) in enumerate(line):
            if rim_side is not None:
                _, tangent = edge_sockets.side_frame(rim_side)
                probe = point + tangent * 0.05
                direction = tangent if function(probe.x, probe.y) < function(point.x, point.y) else -tangent
            else:
                before = line[(k - 1) % count][0] if (closed or k > 0) else point
                after = line[(k + 1) % count][0] if (closed or k < count - 1) else point
                forward = after - before
                if forward.length < 1e-9:
                    continue
                forward.normalize()
                direction = Vector((-forward.y, forward.x, 0.0))
                probe = point + direction * 0.1
                if function(probe.x, probe.y) > function(point.x, point.y):
                    direction = -direction
            outer.append(Vector((point.x, point.y, FOAM_LEVEL)))
            q = _inner_point(point, direction, function)
            inner.append(Vector((q.x, q.y, FOAM_LEVEL)))
        if len(outer) < 2:
            continue
        vertices = outer + inner
        m = len(outer)
        faces = []
        for k in range(m if closed else m - 1):
            n = (k + 1) % m
            face = (k, n, m + n, m + k)
            a, b, c = vertices[face[0]], vertices[face[1]], vertices[face[2]]
            if (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) < 0.0:
                face = tuple(reversed(face))
            faces.append(face)
        builder.add_part(shapes.Part(vertices, faces), Matrix.Identity(4), materials.PALETTE_MATERIAL,
                         lambda face, centroid: palette.flat_uv("ShoreFoam"))


def _flow_rows(channel, arc_start, arc_end, sign, fade_start=None):
    """Water ribbon rows [(right, left)] and per-row Blender flow vectors along a channel.

    sign +1 flows along the centerline, -1 against it. fade_start: arc after which the flow ramps to 0 at arc_end."""
    rows, flows = [], []
    for arc in channel.ribbon_arcs(arc_start, arc_end):
        center, left, scale = channel.cross_section(arc)
        half = edge_sockets.WATER_HALF_WIDTH * scale
        level = Vector((0.0, 0.0, WATER_LEVEL))
        rows.append((center - left * half + level, center + left * half + level))
        strength = sign / scale
        if fade_start is not None:
            strength *= max(0.0, min(1.0, (arc_end - arc) / max(1e-6, arc_end - fade_start)))
        forward = channel.centerline.direction(arc) * strength
        flows.append((forward.x, forward.y))
    return rows, flows


def _add_ribbon(builder, rows, flows):
    vertices = [v for row in rows for v in row]
    faces = [(2 * k, 2 * k + 2, 2 * k + 3, 2 * k + 1) for k in range(len(rows) - 1)]
    builder.add_part(shapes.Part(vertices, faces), Matrix.Identity(4), materials.WATER_MATERIAL,
                     lambda face, centroid: palette.flat_uv("LakeTeal"),
                     flows=[flow for flow in flows for _ in range(2)])


def _cross_xy(o, a, b):
    return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x)


def _inside_triangle(p, a, b, c):
    d1, d2, d3 = _cross_xy(a, b, p), _cross_xy(b, c, p), _cross_xy(c, a, p)
    return d1 >= -1e-9 and d2 >= -1e-9 and d3 >= -1e-9


def _ear_clip(polygon):
    """Triangulates a simple CCW polygon (collinear points allowed and kept); returns index triples."""
    remaining = list(range(len(polygon)))
    triangles = []
    guard = 0
    while len(remaining) > 3 and guard < 10000:
        guard += 1
        clipped = False
        for k in range(len(remaining)):
            i0, i1, i2 = remaining[k - 1], remaining[k], remaining[(k + 1) % len(remaining)]
            a, b, c = polygon[i0], polygon[i1], polygon[i2]
            if _cross_xy(a, b, c) <= 1e-7:
                continue
            if any(_inside_triangle(polygon[j], a, b, c) for j in remaining if j not in (i0, i1, i2)
                   and (polygon[j] - a).length > 1e-6 and (polygon[j] - b).length > 1e-6
                   and (polygon[j] - c).length > 1e-6):
                continue
            triangles.append((i0, i1, i2))
            remaining.pop(k)
            clipped = True
            break
        if not clipped:
            raise RuntimeError("lake kit water polygon could not be triangulated")
    if len(remaining) == 3 and _cross_xy(*(polygon[i] for i in remaining)) > 1e-7:
        triangles.append(tuple(remaining))
    return triangles


def add_water_surface(builder, field):
    """M_Water for a kit tile, with flow in the FlowUV layer.

    * Two-river junctions: one flowing ribbon along the channel (river_sides[0] -> river_sides[1]).
    * Everything else: one flat still-water polygon over the tile (pulled in WATER_INSET_LAND_SIDES on L sides,
      hidden under grass) with a notch at every R socket, filled by a short ribbon whose flow matches the
      river tile at the seam and fades to still water where the river meets the lake. Lake inlets flow in;
      in a 3-way junction the first R side is the outlet.
    """
    if field.river_only and len(field.river_sides) == 2:
        rows, flows = _flow_rows(field.channels[0], 0.0, None, 1.0)
        _add_ribbon(builder, rows, flows)
        return

    notches = {}
    for index, (side, channel) in enumerate(zip(field.river_sides, field.channels)):
        sign = -1.0 if (field.river_only and index == 0) else INLET_FLOW
        rows, flows = _flow_rows(channel, 0.0, INLET_RIBBON_LENGTH, sign, fade_start=0.0)
        _add_ribbon(builder, rows, flows)
        notches[side] = rows

    polygon = [hexgrid.corner(k) for k in range(hexgrid.SIDE_COUNT)]
    for side in range(hexgrid.SIDE_COUNT):
        if field.code[side] != LAND:
            continue
        clipped = []
        for k, a in enumerate(polygon):
            b = polygon[(k + 1) % len(polygon)]
            ia = edge_sockets.side_local(a, side)[1] - WATER_INSET_LAND_SIDES
            ib = edge_sockets.side_local(b, side)[1] - WATER_INSET_LAND_SIDES
            if ia >= 0.0:
                clipped.append(a)
            if (ia >= 0.0) != (ib >= 0.0):
                clipped.append(a.lerp(b, ia / (ia - ib)))
        polygon = clipped

    outline = []
    for k, a in enumerate(polygon):
        outline.append(Vector((a.x, a.y, WATER_LEVEL)))
        b = polygon[(k + 1) % len(polygon)]
        mid = (a + b) * 0.5
        side = min(range(hexgrid.SIDE_COUNT), key=lambda n: abs(edge_sockets.side_local(mid, n)[1]))
        if side in notches and abs(edge_sockets.side_local(mid, side)[1]) < 1e-4:
            rows = notches[side]
            # Walking CCW along the side means increasing t; a row's "left" point sits at -t, "right" at +t.
            outline += [left.copy() for _, left in rows]
            outline += [right.copy() for right, _ in reversed(rows)]
    triangles = _ear_clip(outline)
    builder.add_part(shapes.Part(outline, triangles), Matrix.Identity(4), materials.WATER_MATERIAL,
                     lambda face, centroid: palette.flat_uv("LakeTeal"))


# ------------------------------------------------------------------------------------------------ decor

def _decorate(builder, rng, field, lines):
    occupied = []
    height = field.mesh_height

    # Reeds and cattails along the shore, kept clear of the edge band so seams stay clean.
    spacing = REED_SPACING * (0.6 if field.flavor == "Marsh" else 1.0)
    chance = 1.0 if field.flavor == "Marsh" else REED_CHANCE
    for line, _ in lines:
        walked, next_at = 0.0, rng.uniform(0.5, spacing)
        for (a, _), (b, _) in zip(line, line[1:]):
            walked += (b - a).length
            if walked < next_at:
                continue
            next_at = walked + spacing * rng.uniform(0.8, 1.3)
            if rng.random() > chance:
                continue
            grad = field.gradient(field.shore, b.x, b.y)
            if grad.length_squared < 1e-9:
                continue
            p = b - grad.normalized() * REED_BANK_OFFSET
            if hexgrid.inset_distance(p.x, p.y) < REED_RIM_INSET:
                continue
            if any(math.hypot(p.x - ox, p.y - oy) < 1.0 for ox, oy in occupied):
                continue
            if rng.random() < CATTAIL_CHANCE:
                water_props.add_cattail_clump(builder, rng, p.x, p.y, height(p.x, p.y))
            else:
                kit.add_reed_clump(builder, rng, p.x, p.y, height(p.x, p.y))
            occupied.append((p.x, p.y))

    occupied += _dress_features(builder, rng, field)

    # Lily pads in calm, moderately deep water (the marsh flavour gets extra pads and a floating bog patch).
    lily_clusters = 1 + (1 if len(field.lake_sides) >= 2 or field.pond is not None else 0)
    if field.flavor == "Marsh":
        lily_clusters += 2
        bog = field._water_spot(rng, 0.6, 2.8, [Vector((x, y, 0.0)) for x, y in occupied], 1.8, max_depth=1.6)
        if bog is not None:
            water_props.add_bog_patch(builder, rng, bog.x, bog.y, WATER_LEVEL + 0.03, 0.8)
            occupied.append((bog.x, bog.y))
    placed = 0
    for _ in range(SCATTER_ATTEMPTS):
        if placed >= lily_clusters:
            break
        x, y = rng.uniform(-hexgrid.TILE_RADIUS, hexgrid.TILE_RADIUS), rng.uniform(-hexgrid.APOTHEM, hexgrid.APOTHEM)
        if hexgrid.inset_distance(x, y) < LILY_RIM_INSET:
            continue
        s = field.lake_shore(x, y)
        if not (LILY_MIN_DEPTH < s < 2.2):
            continue
        if any(math.hypot(x - ox, y - oy) < 2.0 for ox, oy in occupied):
            continue
        water_props.add_lily_pads(builder, rng, x, y, WATER_LEVEL, LILY_PADS)
        occupied.append((x, y))
        placed += 1

    # Trees, bushes and shore rocks on land.
    land_sides = len(field.closed_sides)
    tree_count = int(round(TREES_PER_LAND_SIDE * land_sides))
    bush_count = int(round(BUSHES_PER_LAND_SIDE * land_sides))
    trees = []
    for _ in range(SCATTER_ATTEMPTS):
        if len(trees) >= tree_count:
            break
        if builder.triangle_count() + trees_kit.DECIDUOUS_TRIANGLES * (len(trees) + 1) > DECOR_TRIANGLE_LIMIT:
            break
        radius = rng.uniform(TREE_MIN_RADIUS, TREE_MAX_RADIUS)
        x, y = rng.uniform(-hexgrid.TILE_RADIUS, hexgrid.TILE_RADIUS), rng.uniform(-hexgrid.APOTHEM, hexgrid.APOTHEM)
        if not water_common.tree_clear_of_rim(x, y, kit.tree_max_canopy_radius(radius)):
            continue
        if field.shore(x, y) > -TREE_SHORE_CLEARANCE - radius * 0.5:
            continue
        if any(math.hypot(x - ox, y - oy) < TREE_SPACING for ox, oy in occupied + [(t[0], t[1]) for t in trees]):
            continue
        trees.append((x, y, radius))
    for index, (x, y, radius) in enumerate(trees):
        kit.add_deciduous_tree(builder, rng, x, y, height(x, y), radius, TREE_COLORS[index % len(TREE_COLORS)])
    occupied += [(x, y) for x, y, _ in trees]
    for _ in range(SCATTER_ATTEMPTS):
        if bush_count <= 0 or builder.triangle_count() > DECOR_TRIANGLE_LIMIT:
            break
        x, y = rng.uniform(-hexgrid.TILE_RADIUS, hexgrid.TILE_RADIUS), rng.uniform(-hexgrid.APOTHEM, hexgrid.APOTHEM)
        if hexgrid.inset_distance(x, y) < river.BUSH_MIN_INSET or field.shore(x, y) > -0.7:
            continue
        if any(math.hypot(x - ox, y - oy) < 1.5 for ox, oy in occupied):
            continue
        kit.add_bush(builder, rng, x, y, height(x, y), rng.uniform(river.BUSH_MIN_RADIUS, river.BUSH_MAX_RADIUS))
        occupied.append((x, y))
        bush_count -= 1
    rocks = ROCKS_BASE + (1 if land_sides >= 3 else 0)
    for _ in range(SCATTER_ATTEMPTS):
        if rocks <= 0 or builder.triangle_count() > DECOR_TRIANGLE_LIMIT:
            break
        x, y = rng.uniform(-hexgrid.TILE_RADIUS, hexgrid.TILE_RADIUS), rng.uniform(-hexgrid.APOTHEM, hexgrid.APOTHEM)
        if hexgrid.inset_distance(x, y) < ROCK_RIM_INSET or not (-0.6 < field.shore(x, y) < 0.1):
            continue
        if any(math.hypot(x - ox, y - oy) < 1.2 for ox, oy in occupied):
            continue
        kit.add_rock(builder, rng, x, y, height(x, y), rng.uniform(river.ROCK_MIN_RADIUS, river.ROCK_MAX_RADIUS))
        occupied.append((x, y))
        rocks -= 1
    return occupied


def _dress_features(builder, rng, field):
    """Props on the flavour features: island tree, islet cattails, rocky point with a pine, dock + rowboat."""
    occupied = []
    height = field.mesh_height
    for feature in field.features:
        if feature["kind"] == "island":
            center = feature["center"]
            kit.add_deciduous_tree(builder, rng, center.x, center.y, height(center.x, center.y), 0.8,
                                   rng.choice(TREE_COLORS))
            angle = rng.uniform(0.0, 2.0 * math.pi)
            rx = center.x + ISLAND_RADIUS * 0.75 * math.cos(angle)
            ry = center.y + ISLAND_RADIUS * 0.75 * math.sin(angle)
            kit.add_rock(builder, rng, rx, ry, height(rx, ry), 0.35)
            occupied += [(center.x, center.y), (rx, ry)]
        elif feature["kind"] == "isle":
            center = feature["center"]
            z = height(center.x, center.y)
            roll = rng.random()
            if roll < 0.45:
                water_props.add_shore_pine(builder, rng, center.x, center.y, z, rng.uniform(1.8, 2.6))
            elif roll < 0.75:
                kit.add_deciduous_tree(builder, rng, center.x, center.y, z, 0.65, rng.choice(TREE_COLORS))
            else:
                kit.add_bush(builder, rng, center.x, center.y, z, 0.5)
            angle = rng.uniform(0.0, 2.0 * math.pi)
            rx = center.x + feature["radius"] * 0.6 * math.cos(angle)
            ry = center.y + feature["radius"] * 0.6 * math.sin(angle)
            kit.add_rock(builder, rng, rx, ry, height(rx, ry), rng.uniform(0.25, 0.4))
            occupied += [(center.x, center.y), (rx, ry)]
        elif feature["kind"] == "islet":
            center = feature["center"]
            if rng.random() < 0.6:
                water_props.add_cattail_clump(builder, rng, center.x, center.y, height(center.x, center.y))
            else:
                kit.add_reed_clump(builder, rng, center.x, center.y, height(center.x, center.y))
            occupied.append((center.x, center.y))
        elif feature["kind"] == "spit":
            a, b = feature["a"], feature["b"]
            for u, radius in ((0.45, 0.42), (0.7, 0.32), (0.95, 0.5)):
                p = a.lerp(b, u) + Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0.0))
                kit.add_rock(builder, rng, p.x, p.y, height(p.x, p.y), radius)
                occupied.append((p.x, p.y))
            pine = a.lerp(b, 0.25)
            water_props.add_shore_pine(builder, rng, pine.x, pine.y, height(pine.x, pine.y), rng.uniform(2.2, 2.8))
            occupied.append((pine.x, pine.y))
    if field.dock is not None:
        shore, angle = field.dock
        water_props.add_dock(builder, rng, shore.x, shore.y, angle, DOCK_LENGTH, DOCK_WIDTH, WATER_LEVEL)
        side = rng.choice((-1.0, 1.0))
        along, lateral = DOCK_LENGTH * 0.7, 1.05 * side
        bx = shore.x + along * math.cos(angle) + lateral * math.cos(angle + math.pi / 2)
        by = shore.y + along * math.sin(angle) + lateral * math.sin(angle + math.pi / 2)
        water_props.add_rowboat(builder, rng, bx, by, WATER_LEVEL, angle + rng.uniform(-0.3, 0.3))
        for k in range(4):
            p = shore + Vector((math.cos(angle), math.sin(angle), 0.0)) * (DOCK_LENGTH * k / 3.0)
            occupied.append((p.x, p.y))
        occupied.append((bx, by))
    return occupied


def _snack_points(field, occupied):
    candidates = []
    steps = int(hexgrid.TILE_RADIUS / SNACK_CANDIDATE_STEP)
    for i in range(-steps, steps + 1):
        for j in range(-steps, steps + 1):
            x, y = i * SNACK_CANDIDATE_STEP, j * SNACK_CANDIDATE_STEP
            if hexgrid.inset_distance(x, y) < SNACK_RIM_INSET:
                continue
            depth = field.water_depth(x, y)
            if depth is None or depth > WATER_LEVEL - 0.2:
                continue
            clearance = min([math.hypot(x - ox, y - oy) for ox, oy in occupied] + [5.0])
            candidates.append((-depth + 0.1 * clearance - 0.02 * math.hypot(x, y), x, y))
    candidates.sort(reverse=True)
    chosen = []
    for _, x, y in candidates:
        if all(math.hypot(x - cx, y - cy) >= SNACK_SPACING for cx, cy in chosen):
            chosen.append((x, y))
        if len(chosen) >= 2:
            break
    return chosen


# ------------------------------------------------------------------------------------------------ recipe

def _paint_submerged(builder, ground_faces):
    material, uv = edge_sockets.bed_style()
    material_index = builder.material_index(material)
    for face_index in range(ground_faces):
        indices, _, _ = builder.faces[face_index]
        if len(indices) == 3 and max(builder.vertices[i].z for i in indices) < WATER_LEVEL - water_common.SUBMERGED_MARGIN:
            builder.faces[face_index] = (indices, material_index, [tuple(uv)] * 3)


def build(spec, seed):
    """Builds the kit tile named by spec.mesh_name (edge code + optional _<Flavor>)."""
    code, flavor = parse_mesh_name(spec.mesh_name)
    rng = random.Random(seed)
    grass = hexgrid.GrassPainter(seed)
    field = LakeField(code, seed, flavor)

    builder = MeshBuilder()
    unsnapped = {}

    def recording_snap(position):
        original = position.copy()
        snapped = field.snap(position)
        if (snapped.xy - original.xy).length > 0.0:
            unsnapped[len(builder.vertices)] = original
        return snapped

    build_ground(builder, rng, grass.style, field, recording_snap)
    ground_faces = len(builder.faces)
    _unfold(builder, ground_faces, unsnapped, field)
    _paint_submerged(builder, ground_faces)

    lines = foam_lines(field)
    add_water_surface(builder, field)
    add_foam(builder, field, lines)
    occupied = _decorate(builder, rng, field, lines)

    collection = bpy.data.collections.new(spec.mesh_name)
    bpy.context.scene.collection.children.link(collection)
    obj = builder.build_object(spec.mesh_name, collection)

    obj[CODE_PROPERTY] = code
    obj[LAKE_MASK_PROPERTY] = edge_sockets.mask_from_sides(field.lake_sides)
    edge_sockets.add_river_edge_markers(obj, field.river_sides)
    for side in field.lake_sides:
        location = hexgrid.side_midpoint(side)
        edge_sockets.add_socket_empty(obj, f"{edge_sockets.EDGE_EMPTY_PREFIX}{LAKE_EDGE_KIND}_{side}",
                                      (location.x, location.y, WATER_LEVEL),
                                      {"edge_kind": LAKE_EDGE_KIND.lower(), "edge_side": side})
    water_common.add_water_snack_sockets(obj, _snack_points(field, occupied))
    return obj


def validate(obj, spec):
    """Standard checks with a kit-aware edge band check (L sides flat, R sides canonical, W sides analytic)."""
    import contextlib
    import io
    import json
    import os

    from lib import builder as mesh_builder
    from lib import paths, validate as base_validate

    code, flavor = parse_mesh_name(spec.mesh_name)
    field = LakeField(code, spec.seed, flavor)
    with contextlib.redirect_stdout(io.StringIO()):
        report = base_validate.validate_object(obj, spec)
    mesh = obj.data
    rings = [0] * len(mesh.vertices)
    mesh.attributes[mesh_builder.RING_ATTRIBUTE].data.foreach_get("value", rings)
    band_ring = hexgrid.SUBDIVISIONS - hexgrid.EDGE_BAND_RINGS
    off = 0
    for vertex, ring in zip(mesh.vertices, rings):
        co = vertex.co
        if ring < band_ring or co.z <= edge_sockets.SKIRT_TOP_THRESHOLD:
            continue
        if abs(co.z - field.contour_height(co.x, co.y)) > edge_sockets.POSITION_EPSILON:
            off += 1
    checks = [c for c in report["checks"] if c["check"] != "edge_band_flat"]
    checks.append({"check": "edge_band_kit", "ok": off == 0,
                   "detail": f"{off} edge-band verts off the kit edge profile (code {code})"})
    expected_names = sorted([f"EDGE_River_{s}" for s in field.river_sides]
                            + [f"EDGE_Lake_{s}" for s in field.lake_sides])
    names = sorted(c.name for c in obj.children if c.name.startswith(edge_sockets.EDGE_EMPTY_PREFIX))
    checks.append({"check": "edge_markers", "ok": names == expected_names and obj.get(CODE_PROPERTY) == code,
                   "detail": f"{names} code={obj.get(CODE_PROPERTY)}"})
    snacks = [c for c in obj.children if c.name.startswith(water_common.SNACK_SOCKET_PREFIX)]
    checks.append({"check": "snack_sockets", "ok": len(snacks) >= 1, "detail": f"{len(snacks)} water snack sockets"})
    report["checks"] = checks
    report["passed"] = all(c["ok"] for c in checks)
    report[CODE_PROPERTY] = code
    with open(os.path.join(paths.asset_render_dir(spec.asset_id), "validation.json"), "w") as handle:
        json.dump(report, handle, indent=2)
    status = "PASS" if report["passed"] else "FAIL"
    print(f"[bezi-art] validate {spec.asset_id}: {status} ({report['triangles']} tris, code {code})")
    for check in checks:
        if not check["ok"]:
            print(f"[bezi-art]   FAIL {check['check']}: {check['detail']}")
    return report


def export(obj, spec, filepath):
    """FBX export keeping edge_code / edge masks as user properties and the EDGE_/SOCKET_ empties."""
    return river.export_with_custom_props(obj, filepath)


def preview(spec, seed):
    """Standard contact sheet only; kit-wide sheets come from lake_kit_tools.py."""
    from lib import preview as base_preview
    return [base_preview.contact_sheet(spec, spec.blend_path)]
