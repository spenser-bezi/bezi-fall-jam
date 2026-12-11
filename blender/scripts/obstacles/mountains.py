"""Mountain landmarks: tile-replacing rock massifs that rise past the 40 m flight ceiling.

Each asset is a complete hex ground (standard Moss rim, flat edge band, soil skirt) with faceted rock crags on top, so
it drops into the grid in place of one tile (or three, for the ridges). Pivot: center of the anchor hex at z = 0.
The flock cannot climb over anything taller than 40 m, so these force lateral routing or a squeeze through a gap:

    SM_Mountain_Peak         1 hex  56 m summit plus shoulders; go around.
    SM_Mountain_Spires       1 hex  three 36-50 m rock needles with ~4-5 m slots between them; slalom or thread.
    SM_Mountain_RidgePass    3 hex  funnel-shaped wall of two massifs; the only way through is a ~6 m wide notch.
    SM_Mountain_RidgeArch    3 hex  same ridge with a natural rock bridge over the notch: fly under (4-14 m) or over
                                    the bridge (20-40 m) between the walls.

Ridge footprint (Blender space, anchor = notch hex): SOCKET_Hex_C (0, 0), SOCKET_Hex_L (-15, 8.66), SOCKET_Hex_R
(15, 8.66). In Unity (x, z) that is (0, 0), (15, -8.66), (-15, -8.66): the side hexes sit one half-row toward the
approaching flock, so the walls funnel geese into the notch.
"""
import math
import random

from mathutils import Matrix, Vector

from lib import hexgrid, palette, shapes
from lib.scatter import Noise2D
from obstacles import checks, common, preview_sheets
from obstacles.common import BASE, DARK, EXTRA_DARK, LIGHT
from props import trees

CEILING_NOTE = "rises past the 40 m ceiling: impassable vertically"

# ---------------------------------------------------------------- crag shapes
# (radius fraction, height fraction) from base to tip; radius 0 = pointed tip
PROFILE_PEAK = ((1.0, 0.0), (0.93, 0.12), (0.8, 0.27), (0.65, 0.42), (0.5, 0.57), (0.34, 0.72), (0.17, 0.87),
                (0.0, 1.0))
PROFILE_SHOULDER = ((1.0, 0.0), (0.92, 0.22), (0.77, 0.45), (0.56, 0.67), (0.3, 0.88), (0.0, 1.0))
PROFILE_SPIRE = ((1.0, 0.0), (0.86, 0.16), (0.77, 0.38), (0.68, 0.6), (0.54, 0.79), (0.3, 0.93), (0.0, 1.0))
PROFILE_WALL = ((1.0, 0.0), (0.93, 0.18), (0.85, 0.4), (0.74, 0.62), (0.56, 0.8), (0.28, 0.94), (0.0, 1.0))
PROFILE_BOULDER = ((1.0, 0.0), (0.95, 0.4), (0.6, 0.85), (0.0, 1.0))
CRAG_SINK = 0.6
RADIUS_JITTER = 0.16
FOOTPRINT_MARGIN = 0.4          # rock stays this far inside the footprint outline (rim band stays readable)
CLAMP_STEP = 0.9
CLAMP_ITERATIONS = 24
TWIST_JITTER = 0.3

SNOW_LINE = 38.0
SNOW_MIN_NORMAL_Z = 0.12
GRASS_LINE = 6.0
GRASS_MIN_NORMAL_Z = 0.5
ROCK_BAND_FREQUENCY = 0.18
ROCK_BAND_DARK = 0.25

# ---------------------------------------------------------------- ground
MOUND_HEIGHT = 2.6
MOUND_FADE_START = 1.3
MOUND_FADE_END = 3.2
GROUND_ROCK_Z = 1.7
GROUND_DRY_Z = 0.8

# ---------------------------------------------------------------- vegetation
TREE_SCALE_RANGE = (1.5, 2.1)
TREE_MIN_INSET = 1.4
TREE_RIM_SLACK = 0.1            # canopy may poke this far past the rim (overhang limit is 0.6 m)
TREE_CLEARANCE = 0.8
TREE_SINK = 0.25
TREE_ATTEMPTS = 3000
AUTUMN_COLORS = ("Pumpkin", "MapleRed", "Mustard")

# ---------------------------------------------------------------- ridge footprint
RIDGE_HEXES = ((0.0, 0.0), (-1.5 * hexgrid.TILE_RADIUS, 0.5 * hexgrid.SQRT3 * hexgrid.TILE_RADIUS),
               (1.5 * hexgrid.TILE_RADIUS, 0.5 * hexgrid.SQRT3 * hexgrid.TILE_RADIUS))
RIDGE_SOCKETS = ("SOCKET_Hex_C", "SOCKET_Hex_L", "SOCKET_Hex_R")
SINGLE_HEX = ((0.0, 0.0),)

# Crag layouts: (x, y, base radius, height, profile, sides, lean x, lean y)
LAYOUTS = {
    "SM_Mountain_Peak": {
        "hexes": SINGLE_HEX,
        "crags": (
            (0.3, -0.4, 7.4, 56.0, PROFILE_PEAK, 9, -0.6, 0.4),
            (-3.9, 3.1, 3.6, 31.0, PROFILE_SHOULDER, 7, -0.8, 0.6),
            (3.8, -3.5, 3.4, 36.0, PROFILE_SHOULDER, 7, 0.9, -0.5),
            (4.1, 3.2, 3.0, 21.0, PROFILE_SHOULDER, 7, 0.6, 0.6),
            (-4.0, -3.4, 2.9, 15.0, PROFILE_SHOULDER, 6, -0.4, -0.5),
            (0.0, 5.7, 1.6, 4.0, PROFILE_BOULDER, 6, 0.0, 0.0),
        ),
        "mounds": ((0.0, 0.0, 7.2),),
        "pines": 6,
        "autumn": 3,
    },
    "SM_Mountain_Spires": {
        "hexes": SINGLE_HEX,
        "crags": (
            (0.0, 5.0, 2.55, 50.0, PROFILE_SPIRE, 7, 0.3, -0.4),
            (-4.4, -2.6, 2.55, 36.0, PROFILE_SPIRE, 7, -0.5, 0.2),
            (4.4, -2.5, 2.45, 43.0, PROFILE_SPIRE, 7, 0.5, 0.3),
            (-1.2, -6.0, 1.4, 5.0, PROFILE_BOULDER, 6, 0.0, 0.0),
            (5.8, 2.6, 1.2, 3.5, PROFILE_BOULDER, 6, 0.0, 0.0),
        ),
        "mounds": ((0.0, 5.0, 3.4), (-4.4, -2.6, 3.4), (4.4, -2.5, 3.4)),
        "pines": 5,
        "autumn": 3,
    },
    "SM_Mountain_RidgePass": {
        "hexes": RIDGE_HEXES,
        "crags": (
            # left massif
            (-15.4, 9.4, 6.4, 58.0, PROFILE_PEAK, 9, -0.8, 0.6),
            (-9.8, 4.6, 4.4, 44.0, PROFILE_SHOULDER, 7, 0.4, -0.2),
            (-19.6, 4.6, 3.6, 29.0, PROFILE_SHOULDER, 7, -0.6, -0.3),
            (-12.4, 14.4, 3.3, 25.0, PROFILE_SHOULDER, 7, 0.0, 0.6),
            # right massif
            (15.2, 9.2, 6.4, 52.0, PROFILE_PEAK, 9, 0.8, 0.5),
            (9.9, 4.3, 4.4, 47.0, PROFILE_SHOULDER, 7, -0.4, -0.2),
            (19.8, 4.8, 3.5, 27.0, PROFILE_SHOULDER, 7, 0.6, -0.3),
            (12.8, 14.2, 3.2, 33.0, PROFILE_SHOULDER, 7, 0.0, 0.5),
            # notch walls (center hex), leaning in so the slot narrows near the top
            (-7.6, -1.6, 3.8, 41.0, PROFILE_WALL, 7, 0.35, -0.2),
            (7.6, -1.2, 3.8, 38.0, PROFILE_WALL, 7, -0.35, -0.2),
            (-5.2, -6.0, 2.0, 12.0, PROFILE_SHOULDER, 6, 0.0, -0.3),
            (5.4, -5.8, 1.9, 9.0, PROFILE_SHOULDER, 6, 0.0, -0.3),
        ),
        "mounds": ((-15.0, 8.66, 7.0), (15.0, 8.66, 7.0), (-7.6, -1.6, 4.0), (7.6, -1.2, 4.0)),
        "pines": 12,
        "autumn": 6,
        "tree_free": (-5.0, 5.0, -9.0, 9.0),   # keep the notch floor open down to the 4 m floor
    },
}
LAYOUTS["SM_Mountain_RidgeArch"] = dict(LAYOUTS["SM_Mountain_RidgePass"], arch=True)

# Rock bridge over the notch: spans x in [-ARCH_HALF_SPAN, ARCH_HALF_SPAN] at y = ARCH_Y (ends buried in the walls)
ARCH_HALF_SPAN = 8.2
ARCH_Y = -1.4
ARCH_SEGMENTS = 8
ARCH_SIDES = 7
ARCH_CENTER_Z = 15.5
ARCH_RISE = 1.6
ARCH_HALF_HEIGHT = (4.4, 3.0)    # at the walls, at mid-span
ARCH_HALF_DEPTH = (3.0, 2.2)
ARCH_JITTER = 0.12

RIDGE_RULES_EXTRA = {"hexes": RIDGE_HEXES, "game_distance": 105.0}
RULES = {
    "SM_Mountain_Peak": common.AssetRules(
        common.PIVOT_TILE, (50.0, 62.0), sway=True, band_note="1 hex; " + CEILING_NOTE,
        extra={"hexes": SINGLE_HEX, "game_distance": 80.0}),
    "SM_Mountain_Spires": common.AssetRules(
        common.PIVOT_TILE, (44.0, 56.0), sway=True, band_note="1 hex; needles past the ceiling, ~4-5 m slots",
        extra={"hexes": SINGLE_HEX, "game_distance": 80.0}),
    "SM_Mountain_RidgePass": common.AssetRules(
        common.PIVOT_TILE, (50.0, 64.0), sockets=RIDGE_SOCKETS, sway=True,
        band_note="3 hex wall; only gap is the ~6 m notch", extra=RIDGE_RULES_EXTRA),
    "SM_Mountain_RidgeArch": common.AssetRules(
        common.PIVOT_TILE, (50.0, 64.0), sockets=RIDGE_SOCKETS, sway=True,
        band_note="3 hex wall; under the bridge 4-14 m or over it 20-40 m", extra=RIDGE_RULES_EXTRA),
}


# ------------------------------------------------------------------------------------------------ geometry


def loft(rings, cap_start=True, cap_end=True):
    """Closed solid through equal-sized vertex rings (or single-vertex poles). Rings run CCW seen from the end the
    loft grows toward, so side faces point outward (same winding as common.lathe)."""
    vertices, indexed = [], []
    for ring in rings:
        indexed.append(list(range(len(vertices), len(vertices) + len(ring))))
        vertices.extend(ring)
    faces = []
    for lower, upper in zip(indexed, indexed[1:]):
        count = max(len(lower), len(upper))
        for k in range(count):
            n = (k + 1) % count
            if len(lower) == 1:
                faces.append((lower[0], upper[n], upper[k]))
            elif len(upper) == 1:
                faces.append((lower[k], lower[n], upper[0]))
            else:
                faces.append((lower[k], lower[n], upper[n], upper[k]))
    if cap_start and len(indexed[0]) > 1:
        faces.append(tuple(reversed(indexed[0])))
    if cap_end and len(indexed[-1]) > 1:
        faces.append(tuple(indexed[-1]))
    return shapes.Part(vertices, faces)


def crag(rng, x, y, radius, height, profile, sides, lean_x, lean_y):
    """Irregular rock mass: jittered, twisted rings that lean as they rise and taper to a point."""
    rings = []
    angle = rng.uniform(0.0, 2.0 * math.pi)
    for radius_fraction, t in profile:
        z = -CRAG_SINK + (height + CRAG_SINK) * t
        drift = t ** 1.4
        cx, cy = x + lean_x * drift * height * 0.1, y + lean_y * drift * height * 0.1
        if radius_fraction <= 0.0:
            rings.append([Vector((cx, cy, z))])
            continue
        angle += rng.uniform(-TWIST_JITTER, TWIST_JITTER)
        ring = []
        for k in range(sides):
            a = angle + 2.0 * math.pi * k / sides
            r = radius * radius_fraction * (1.0 + rng.uniform(-RADIUS_JITTER, RADIUS_JITTER))
            ring.append(Vector((cx + r * math.cos(a), cy + r * math.sin(a), z + rng.uniform(-0.25, 0.25) * t)))
        rings.append(ring)
    return loft(rings)


def clamp_to_footprint(part, hexes, axis_x, axis_y):
    """Pulls vertices that stick out of the footprint hexes back toward the crag axis (keeps neighbors clean)."""
    for vertex in part.vertices:
        for _ in range(CLAMP_ITERATIONS):
            if inside_footprint(vertex.x, vertex.y, hexes, FOOTPRINT_MARGIN):
                break
            vertex.x = axis_x + (vertex.x - axis_x) * CLAMP_STEP
            vertex.y = axis_y + (vertex.y - axis_y) * CLAMP_STEP
    return part


def arch_bridge(rng):
    """Rock bridge along +X: elliptical cross-sections (YZ) on a gentle upward arc, thinnest at mid-span."""
    rings = []
    for i in range(ARCH_SEGMENTS + 1):
        t = i / ARCH_SEGMENTS
        bulge = math.sin(math.pi * t)
        x = -ARCH_HALF_SPAN + 2.0 * ARCH_HALF_SPAN * t
        cz = ARCH_CENTER_Z + ARCH_RISE * bulge
        half_h = ARCH_HALF_HEIGHT[0] + (ARCH_HALF_HEIGHT[1] - ARCH_HALF_HEIGHT[0]) * bulge
        half_d = ARCH_HALF_DEPTH[0] + (ARCH_HALF_DEPTH[1] - ARCH_HALF_DEPTH[0]) * bulge
        ring = []
        for k in range(ARCH_SIDES):
            a = 2.0 * math.pi * (k + 0.5) / ARCH_SIDES
            jitter = 1.0 + rng.uniform(-ARCH_JITTER, ARCH_JITTER)
            ring.append(Vector((x + rng.uniform(-0.3, 0.3), ARCH_Y + half_d * math.cos(a) * jitter,
                                cz + half_h * math.sin(a) * jitter)))
        rings.append(ring)
    return loft(rings)


# ------------------------------------------------------------------------------------------------ painting


def face_normal(points):
    normal = Vector((0.0, 0.0, 0.0))
    for a, b in zip(points, points[1:] + points[:1]):
        normal += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
    return normal.normalized() if normal.length > 1e-9 else Vector((0.0, 0.0, 1.0))


def rock_uv(rng, band_noise, centroid, normal_z):
    """Rock face swatch by altitude and slope: grassy ledges low, banded stone, snow above the snow line."""
    if centroid.z > SNOW_LINE and normal_z > SNOW_MIN_NORMAL_Z:
        return palette.flat_uv("Chinstrap", rng.choice((BASE, BASE, LIGHT)))
    if centroid.z > SNOW_LINE - 3.0 and normal_z > 0.45:
        return palette.flat_uv("Cloud", rng.choice((BASE, LIGHT)))
    if centroid.z < GRASS_LINE and normal_z > GRASS_MIN_NORMAL_Z:
        return palette.flat_uv(rng.choice(("Moss", "DryGrass", "LightMoss")), rng.choice((BASE, DARK)))
    if band_noise.sample(centroid.x * 0.3, centroid.z, ROCK_BAND_FREQUENCY) > ROCK_BAND_DARK:
        return palette.flat_uv("Slate", rng.choice((BASE, LIGHT)))
    return palette.flat_uv("Stone", rng.choice((BASE, BASE, LIGHT, DARK, EXTRA_DARK)))


def add_rock(builder, part, rng, band_noise):
    """Adds a rock part, painting each face with rock_uv."""
    base = len(builder.vertices)
    for vertex in part.vertices:
        builder.add_vertex(vertex)
    for face in part.faces:
        points = [part.vertices[i] for i in face]
        centroid = sum(points, Vector((0.0, 0.0, 0.0))) / len(points)
        uv = rock_uv(rng, band_noise, centroid, face_normal(points).z)
        builder.add_face([base + i for i in face], common.MATERIAL, uv)


# ------------------------------------------------------------------------------------------------ ground


def _mound_height(mounds):
    def height(x, y):
        total = 0.0
        for mx, my, radius in mounds:
            d = math.hypot(x - mx, y - my) / radius
            if d < 1.0:
                total = max(total, MOUND_HEIGHT * (1.0 - d * d) ** 0.8)
        return total
    return height


def _add_ground(builder, rng, layout, seed):
    """One standard hex ground per footprint hex; interior mounds (world space) fade out before each rim."""
    height = _mound_height(layout["mounds"])
    grass = hexgrid.GrassPainter(seed)
    for hx, hy in layout["hexes"]:
        offset = Vector((hx, hy, 0.0))

        def local_height(x, y, offset=offset):
            fade = (hexgrid.inset_distance(x, y) - MOUND_FADE_START) / (MOUND_FADE_END - MOUND_FADE_START)
            return height(x + offset.x, y + offset.y) * min(1.0, max(0.0, fade))

        def style(centroid, face_rng, offset=offset):
            if centroid.z > GROUND_ROCK_Z:
                return common.MATERIAL, palette.flat_uv("Stone", face_rng.choice((BASE, DARK)))
            if centroid.z > GROUND_DRY_Z:
                return common.MATERIAL, palette.flat_uv(face_rng.choice(("DryGrass", "Moss")), BASE)
            return grass.style(centroid)

        ground = common.new_builder()
        hexgrid.build_ground(ground, rng, style, local_height)
        common.merge_scaled(builder, ground, Matrix.Translation(offset))

    def world_height(x, y):
        inset = max(hexgrid.inset_distance(x - hx, y - hy) for hx, hy in layout["hexes"])
        fade = (inset - MOUND_FADE_START) / (MOUND_FADE_END - MOUND_FADE_START)
        return height(x, y) * min(1.0, max(0.0, fade))
    return world_height


def inside_footprint(x, y, hexes, margin):
    return max(hexgrid.inset_distance(x - hx, y - hy) for hx, hy in hexes) >= margin


def _add_trees(builder, rng, layout, ground_height):
    """Pines and a few autumn trees on the foothills, kept off the rim band and out of the rock bases."""
    hexes = layout["hexes"]
    blockers = [(x, y, r + TREE_CLEARANCE) for x, y, r, *_ in layout["crags"]]
    xs = [hx for hx, _ in hexes]
    ys = [hy for _, hy in hexes]
    placed = []
    wanted = [("pine", None)] * layout["pines"] + [("autumn", c) for c in
                                                     (AUTUMN_COLORS * 4)[:layout["autumn"]]]
    for kind, color in wanted:
        size = rng.choice((trees.PINE_LARGE, trees.PINE_SMALL))
        canopy = rng.uniform(0.8, 1.05)
        scale = rng.uniform(*TREE_SCALE_RANGE)
        reach = (trees.PINE_SHAPES[size]["radius"] if kind == "pine" else canopy * 1.15) * scale
        min_inset = max(TREE_MIN_INSET, reach - TREE_RIM_SLACK)
        for _ in range(TREE_ATTEMPTS):
            x = rng.uniform(min(xs) - hexgrid.TILE_RADIUS, max(xs) + hexgrid.TILE_RADIUS)
            y = rng.uniform(min(ys) - hexgrid.APOTHEM, max(ys) + hexgrid.APOTHEM)
            if not inside_footprint(x, y, hexes, min_inset):
                continue
            if any(math.hypot(x - bx, y - by) < br for bx, by, br in blockers):
                continue
            if any(math.hypot(x - px, y - py) < 2.6 for px, py in placed):
                continue
            if "tree_free" in layout:
                fx0, fx1, fy0, fy1 = layout["tree_free"]
                if fx0 <= x <= fx1 and fy0 <= y <= fy1:
                    continue
            break
        else:
            continue
        placed.append((x, y))
        tree = common.new_builder()
        if kind == "pine":
            trees.add_pine(tree, rng, 0.0, 0.0, 0.0, size=size)
        else:
            trees.add_deciduous(tree, rng, 0.0, 0.0, 0.0, canopy, color,
                                rng.choice((trees.KIND_TALL, trees.KIND_ROUND)))
        z = ground_height(x, y) - TREE_SINK
        common.merge_scaled(builder, tree, Matrix.Translation((x, y, z)) @ Matrix.Scale(scale, 4))


# ------------------------------------------------------------------------------------------------ pipeline hooks


def build(spec, seed):
    """Builds one mountain landmark (chosen by spec.mesh_name) and returns its mesh object."""
    layout = LAYOUTS[spec.mesh_name]
    rng = random.Random(seed)
    band_noise = Noise2D(seed + 11)
    builder = common.new_builder()
    ground_height = _add_ground(builder, rng, layout, seed)
    for x, y, radius, height, profile, sides, lean_x, lean_y in layout["crags"]:
        rock = crag(rng, x, y, radius, height, profile, sides, lean_x, lean_y)
        add_rock(builder, clamp_to_footprint(rock, layout["hexes"], x, y), rng, band_noise)
    if layout.get("arch"):
        add_rock(builder, clamp_to_footprint(arch_bridge(rng), layout["hexes"], 0.0, ARCH_Y), rng, band_noise)
    _add_trees(builder, rng, layout, ground_height)
    obj = common.finish(builder, spec)
    if len(layout["hexes"]) > 1:
        for name, (hx, hy) in zip(RIDGE_SOCKETS, layout["hexes"]):
            common.add_socket(obj, name, (hx, hy, 0.0))
    return obj


def validate(obj, spec):
    """Generic + obstacle checks; the tile pivot rule checks rim, footprint and skirt against the hex layout."""
    return checks.validate_asset(obj, spec, RULES[spec.mesh_name])


def export(obj, spec, filepath):
    """FBX export (ridges carry SOCKET_Hex_* empties for their footprint)."""
    return checks.export_asset(obj, spec, RULES[spec.mesh_name], filepath)


def preview(spec, seed):
    """Auto-framed contact sheet with goose-size marker and altitude bands."""
    return preview_sheets.contact_sheet(spec, RULES[spec.mesh_name])
