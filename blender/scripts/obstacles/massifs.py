"""Multi-hex mountain massifs: broad, heavy mountains (same ~56 m summits as the other mountains) that fill a whole
group of hexes, so the flock has to route around a big mass instead of dodging a spire.

Unlike obstacles/mountains.py (per-hex grounds with rock spires on top), a massif is ONE continuous terrain lattice
over the union of its hexes: only the outer outline carries the standard flat Moss rim, edge band and soil skirt, so
there are no seams inside the footprint. Heights come from broad peak/ridge features, capped by the distance to the
outline so the mass always follows the footprint shape. Rock outcrops and foothill trees sit on top.

    SM_Mountain_Massif_4Hex  compact rhombus, ~40 x 35 m, one broad 57 m summit.
    SM_Mountain_Range_6Hex   lateral range, ~65 x 35 m, two summits (57 / 51 m) joined by a ridge above the ceiling.
    SM_Mountain_Massif_7Hex  hex flower, ~50 x 52 m, 58 m summit with spur ridges.

Pivot: center of the anchor hex (SOCKET_Hex_0) at z = 0; SOCKET_Hex_<n> marks every footprint hex center.
"""
import math
import random

from mathutils import Matrix, Vector

from lib import hexgrid, palette
from lib.scatter import Noise2D
from obstacles import checks, common, mountains, preview_sheets
from obstacles.common import BASE, DARK, LIGHT
from props import trees

SUBDIVISIONS = 5                                   # lattice steps per hex radius (2 m facets, chunkier than tiles)
SPACING = hexgrid.TILE_RADIUS / SUBDIVISIONS
JITTER = 0.22 * SPACING
BAND_DISTANCE = 0.95 * SPACING                     # verts this close to the outline stay flat (edge band)
RIM_RING = hexgrid.SUBDIVISIONS                    # ring tags the PIVOT_TILE check understands
BAND_RING = hexgrid.SUBDIVISIONS - 1
INTERIOR_RING = 0

CAP_SCALE = 5.5                                    # height cap = CAP_SCALE * (distance past band) ** CAP_EXPONENT
CAP_EXPONENT = 1.25
NOISE_COARSE = (0.09, 5.0)                         # (frequency, amplitude) scaled by relative height
NOISE_FINE = (0.25, 0.8)
GRASS_PATCH_FREQUENCY = 0.16
GRASS_LIGHT, GRASS_DARK = 0.22, -0.26
GRASS_FADE = (1.5, 4.0)
FOOTHILL_Z = 1.2
LEDGE_Z = 9.0
LEDGE_MIN_NORMAL_Z = 0.6

OUTCROP_SINK = 1.5
TREE_DISTANCE = (1.9, 11.0)
TREE_MAX_Z = 8.0
TREE_MAX_DROP = 2.6
TREE_SPACING = 2.8
TREE_SCALE_RANGE = (1.3, 1.8)
TREE_RIM_SLACK = 0.3            # canopy may poke past the outline by this much (limit 0.6 m)
TREE_SINK = 0.4
TREE_ATTEMPTS = 4000
AUTUMN_COLORS = ("Pumpkin", "MapleRed", "Mustard")


def _n(side):
    center = hexgrid.neighbor_center(side)
    return round(center.x, 4), round(center.y, 4)


H = hexgrid.SQRT3 * hexgrid.TILE_RADIUS * 0.5      # half a row (8.66 m)
C = 1.5 * hexgrid.TILE_RADIUS                      # one column (15 m)

# features: ("peak", x, y, height, radius) | ("ridge", x0, y0, x1, y1, height0, height1, radius)
# outcrops: (x, y, radius, height above the terrain)
MASSIFS = {
    "SM_Mountain_Massif_4Hex": {
        "hexes": ((0.0, 0.0), (C, H), (C, -H), (2.0 * C, 0.0)),
        "features": (("peak", 14.0, 1.0, 57.0, 21.0), ("peak", 3.0, -2.0, 42.0, 10.0),
                     ("ridge", 14.0, 1.0, 27.0, -2.5, 50.0, 36.0, 9.0),
                     ("ridge", 14.0, 1.0, 15.0, 15.0, 48.0, 32.0, 8.0),
                     ("ridge", 14.0, 1.0, 15.0, -14.0, 48.0, 30.0, 8.0)),
        "outcrops": ((4.0, 3.0, 3.2, 7.0), (24.0, -6.0, 3.6, 8.0), (18.0, 12.0, 3.0, 6.0), (9.0, -11.0, 3.4, 7.0)),
        "pines": 9, "autumn": 5, "game_distance": 105.0,
    },
    "SM_Mountain_Range_6Hex": {
        "hexes": ((0.0, 0.0), (-C, H), (-C, -H), (C, H), (C, -H), (2.0 * C, 0.0)),
        "features": (("peak", -11.0, 1.5, 57.0, 16.0), ("peak", 21.0, -1.0, 51.0, 15.0),
                     ("ridge", -11.0, 1.5, 21.0, -1.0, 47.0, 45.0, 10.0),
                     ("ridge", -11.0, 1.5, -17.0, 14.0, 44.0, 24.0, 7.0),
                     ("ridge", 21.0, -1.0, 16.0, -15.0, 42.0, 24.0, 7.0)),
        "outcrops": ((-20.0, -6.0, 3.4, 7.0), (2.0, -5.0, 3.0, 8.0), (30.0, 3.0, 3.2, 7.0), (10.0, 10.0, 3.0, 6.0),
                     (-4.0, 6.5, 2.8, 6.0)),
        "pines": 12, "autumn": 6, "game_distance": 125.0,
    },
    "SM_Mountain_Massif_7Hex": {
        "hexes": ((0.0, 0.0),) + tuple(_n(side) for side in range(hexgrid.SIDE_COUNT)),
        "features": (("peak", 1.0, -1.0, 58.0, 26.0), ("peak", -13.0, 9.0, 47.0, 12.0),
                     ("peak", 12.0, -12.0, 46.0, 11.0), ("peak", 14.0, 9.0, 44.0, 10.0),
                     ("peak", -13.0, -9.0, 43.0, 10.0),
                     ("ridge", 1.0, -1.0, -12.0, -14.0, 52.0, 30.0, 9.0),
                     ("ridge", 1.0, -1.0, 14.0, 10.0, 50.0, 32.0, 9.0)),
        "outcrops": ((-18.0, -4.0, 3.4, 8.0), (18.0, 2.0, 3.6, 8.0), (-4.0, 18.0, 3.2, 7.0), (6.0, -19.0, 3.4, 7.0),
                     (-10.0, -12.0, 3.0, 9.0)),
        "pines": 14, "autumn": 7, "game_distance": 125.0,
    },
}

RULES = {
    name: common.AssetRules(
        common.PIVOT_TILE, (52.0, 64.0), sockets=tuple(f"SOCKET_Hex_{i}" for i in range(len(m["hexes"]))),
        sway=True, band_note=f"{len(m['hexes'])} hex massif; " + mountains.CEILING_NOTE,
        extra={"hexes": m["hexes"], "game_distance": m["game_distance"]})
    for name, m in MASSIFS.items()
}


# ------------------------------------------------------------------------------------------------ terrain


def _lattice_index(x, y):
    j = y / (SPACING * hexgrid.SQRT3 * 0.5)
    i = x / SPACING - j * 0.5
    assert abs(i - round(i)) < 1e-3 and abs(j - round(j)) < 1e-3, "hex center off the massif lattice"
    return round(i), round(j)


def _union_triangles(hexes):
    """CCW lattice triangles covering the footprint (each hex triangulated, shared triangles kept once)."""
    n = SUBDIVISIONS
    triangles = {}
    for hx, hy in hexes:
        ci, cj = _lattice_index(hx, hy)

        def inside(key):
            di, dj = key[0] - ci, key[1] - cj
            return max(abs(di), abs(dj), abs(di + dj)) <= n

        for i in range(ci - n - 1, ci + n + 1):
            for j in range(cj - n - 1, cj + n + 1):
                for tri in (((i, j), (i + 1, j), (i, j + 1)), ((i + 1, j), (i + 1, j + 1), (i, j + 1))):
                    if all(inside(key) for key in tri):
                        triangles[frozenset(tri)] = tri
    return list(triangles.values())


def _boundary_edges(triangles):
    """Directed outline edges (interior on the left), i.e. edges used by exactly one triangle."""
    counts = {}
    for tri in triangles:
        for a, b in zip(tri, tri[1:] + tri[:1]):
            counts[frozenset((a, b))] = counts.get(frozenset((a, b)), 0) + 1
    return [(a, b) for tri in triangles for a, b in zip(tri, tri[1:] + tri[:1]) if counts[frozenset((a, b))] == 1]


def _segment_distance(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (p - (a + ab * t)).length


def _shape(t):
    """Broad mountain profile (1 at the summit, 0 at the feature radius): high shoulders, sharpened top."""
    if t >= 1.0:
        return 0.0
    return 0.8 * (1.0 - t * t) ** 0.9 + 0.2 * (1.0 - t) ** 3


class Terrain:
    """Height field for one massif: max of peak/ridge features + noise, capped by distance to the outline."""

    def __init__(self, massif, seed):
        self.features = massif["features"]
        self.top = max(f[3] if f[0] == "peak" else max(f[5], f[6]) for f in self.features)
        self.coarse = Noise2D(seed + 21)
        self.fine = Noise2D(seed + 22)
        self.segments = []

    def raw(self, x, y):
        p = Vector((x, y))
        height = 0.0
        for feature in self.features:
            if feature[0] == "peak":
                _, fx, fy, peak, radius = feature
                height = max(height, peak * _shape((p - Vector((fx, fy))).length / radius))
            else:
                _, x0, y0, x1, y1, h0, h1, radius = feature
                a, b = Vector((x0, y0)), Vector((x1, y1))
                ab = b - a
                t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
                along = h0 + (h1 - h0) * t
                height = max(height, along * _shape((p - (a + ab * t)).length / radius))
        relative = height / self.top
        height += relative ** 0.6 * (self.coarse.sample(x, y, NOISE_COARSE[0]) * NOISE_COARSE[1]
                                     + self.fine.sample(x, y, NOISE_FINE[0]) * NOISE_FINE[1])
        return height

    def outline_distance(self, x, y):
        p = Vector((x, y))
        return min(_segment_distance(p, a, b) for a, b in self.segments)

    def height(self, x, y):
        distance = self.outline_distance(x, y)
        if distance < BAND_DISTANCE:
            return 0.0
        cap = CAP_SCALE * (distance - BAND_DISTANCE) ** CAP_EXPONENT
        return max(0.0, min(self.raw(x, y), cap))


def _ground_uv(rng, band_noise, grass_noise, terrain, centroid, normal_z):
    if centroid.z < FOOTHILL_Z:
        distance = terrain.outline_distance(centroid.x, centroid.y)
        fade = min(1.0, max(0.0, (distance - GRASS_FADE[0]) / (GRASS_FADE[1] - GRASS_FADE[0])))
        value = grass_noise.sample(centroid.x, centroid.y, GRASS_PATCH_FREQUENCY) * fade
        if value > GRASS_LIGHT:
            return palette.flat_uv("LightMoss", BASE)
        if value < GRASS_DARK:
            return palette.flat_uv("Moss", DARK)
        return palette.flat_uv("Moss", BASE)
    if centroid.z < LEDGE_Z and normal_z > LEDGE_MIN_NORMAL_Z:
        return palette.flat_uv(rng.choice(("Moss", "DryGrass", "LightMoss", "Moss")), rng.choice((BASE, DARK)))
    return mountains.rock_uv(rng, band_noise, centroid, normal_z)


def build_terrain(builder, rng, massif, terrain, band_noise, grass_noise):
    """Adds the footprint-wide terrain: flat rim + edge band on the outline, jittered height field inside, skirt."""
    triangles = _union_triangles(massif["hexes"])
    boundary = _boundary_edges(triangles)
    rim = {key for edge in boundary for key in edge}

    def planar(key):
        return hexgrid.lattice_position(key[0], key[1], SPACING)

    terrain.segments = [(planar(a).to_2d(), planar(b).to_2d()) for a, b in boundary]
    index = {}
    for key in sorted({key for tri in triangles for key in tri}):
        position = planar(key)
        if key in rim:
            index[key] = builder.add_vertex(position, ring=RIM_RING)
            continue
        if terrain.outline_distance(position.x, position.y) < BAND_DISTANCE:
            index[key] = builder.add_vertex(position, ring=BAND_RING)
            continue
        position.x += rng.uniform(-JITTER, JITTER)
        position.y += rng.uniform(-JITTER, JITTER)
        position.z = terrain.height(position.x, position.y)
        index[key] = builder.add_vertex(position, ring=INTERIOR_RING)

    for tri in triangles:
        ids = [index[key] for key in tri]
        points = [builder.vertices[i] for i in ids]
        centroid = sum(points, Vector((0.0, 0.0, 0.0))) / 3.0
        uv = _ground_uv(rng, band_noise, grass_noise, terrain, centroid, mountains.face_normal(points).z)
        builder.add_face(ids, common.MATERIAL, uv)

    bottoms = {}
    for key in rim:
        top = builder.vertices[index[key]]
        bottoms[key] = builder.add_vertex((top.x, top.y, -hexgrid.SKIRT_DEPTH), ring=RIM_RING)
    skirt_top, skirt_bottom = palette.strip_uv("SoilSkirt", 0.0), palette.strip_uv("SoilSkirt", 1.0)
    for a, b in boundary:
        builder.add_face([index[a], bottoms[a], bottoms[b], index[b]], common.MATERIAL,
                         [skirt_top, skirt_bottom, skirt_bottom, skirt_top])


def add_outcrops(builder, rng, massif, terrain, band_noise):
    """Chunky rock shoulders sunk into the slopes to break up the silhouette."""
    for x, y, radius, height in massif["outcrops"]:
        base_z = terrain.height(x, y) - OUTCROP_SINK
        rock = mountains.crag(rng, x, y, radius, height + OUTCROP_SINK, mountains.PROFILE_SHOULDER, 7, 0.0, 0.0)
        for vertex in rock.vertices:
            vertex.z = max(vertex.z + base_z, -OUTCROP_SINK)  # never below the soil skirt
        rock = mountains.clamp_to_footprint(rock, massif["hexes"], x, y)
        mountains.add_rock(builder, rock, rng, band_noise)


def add_trees(builder, rng, massif, terrain):
    """Pines and autumn trees on gentle foothill ground near the outline (never on the band)."""
    hexes = massif["hexes"]
    xs, ys = [h[0] for h in hexes], [h[1] for h in hexes]
    placed = []
    wanted = [("pine", None)] * massif["pines"] + [("autumn", c) for c in (AUTUMN_COLORS * 4)[:massif["autumn"]]]
    for kind, color in wanted:
        size = rng.choice((trees.PINE_LARGE, trees.PINE_SMALL))
        canopy = rng.uniform(0.8, 1.05)
        scale = rng.uniform(*TREE_SCALE_RANGE)
        reach = (trees.PINE_SHAPES[size]["radius"] if kind == "pine" else canopy * 1.15) * scale
        for _ in range(TREE_ATTEMPTS):
            x = rng.uniform(min(xs) - hexgrid.TILE_RADIUS, max(xs) + hexgrid.TILE_RADIUS)
            y = rng.uniform(min(ys) - hexgrid.APOTHEM, max(ys) + hexgrid.APOTHEM)
            if not mountains.inside_footprint(x, y, hexes, 0.0):
                continue
            distance = terrain.outline_distance(x, y)
            if not max(TREE_DISTANCE[0], reach - TREE_RIM_SLACK) <= distance <= TREE_DISTANCE[1]:
                continue
            z = terrain.height(x, y)
            if z > TREE_MAX_Z or any(math.hypot(x - px, y - py) < TREE_SPACING for px, py in placed):
                continue
            around = [terrain.height(x + dx, y + dy) for dx, dy in ((1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0))]
            if max(abs(h - z) for h in around) > TREE_MAX_DROP:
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
        common.merge_scaled(builder, tree, Matrix.Translation((x, y, z - TREE_SINK)) @ Matrix.Scale(scale, 4))


# ------------------------------------------------------------------------------------------------ pipeline hooks


def build(spec, seed):
    """Builds one massif (chosen by spec.mesh_name) and returns its mesh object."""
    massif = MASSIFS[spec.mesh_name]
    rng = random.Random(seed)
    band_noise = Noise2D(seed + 11)
    grass_noise = Noise2D(seed + 7)
    terrain = Terrain(massif, seed)
    builder = common.new_builder()
    build_terrain(builder, rng, massif, terrain, band_noise, grass_noise)
    add_outcrops(builder, rng, massif, terrain, band_noise)
    add_trees(builder, rng, massif, terrain)
    obj = common.finish(builder, spec)
    for i, (hx, hy) in enumerate(massif["hexes"]):
        common.add_socket(obj, f"SOCKET_Hex_{i}", (hx, hy, 0.0))
    return obj


def validate(obj, spec):
    """Generic + obstacle checks; the tile pivot rule checks rim, footprint and skirt against the hex layout."""
    return checks.validate_asset(obj, spec, RULES[spec.mesh_name])


def export(obj, spec, filepath):
    """FBX export with SOCKET_Hex_<n> empties for the footprint."""
    return checks.export_asset(obj, spec, RULES[spec.mesh_name], filepath)


def preview(spec, seed):
    """Auto-framed contact sheet with goose-size marker and altitude bands."""
    return preview_sheets.contact_sheet(spec, RULES[spec.mesh_name])
