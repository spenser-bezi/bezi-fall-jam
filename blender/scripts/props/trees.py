"""Woodland tree kit: autumn deciduous trees (round / tall / lumpy), pines (small / large), apple trees.

Look: one flat albedo per tree. All tonal variation comes from lighting: canopy lumps and trunks are smooth-shaded
(custom normals) so they read as soft blobs, and ambient occlusion is baked per vertex by ray casting against the
tree itself and the ground. The occlusion is stored as the vertex's position along the color's AO ramp in the
palette atlas (lib.palette.ao_uv), so it renders through the stock lit shader with no extra vertex streams.

Deciduous canopies are clusters of geodesic lumps on a flared trunk that forks into branches; faces buried inside
a neighboring lump are culled. Pines stack droopy, star-edged tiers and stay flat-shaded for crisp folds.

Every tree is built in tree-local space first, then scaled down when needed so its top stays under the decor
height limit, and writes the sway weight into vertex color R (0 at trunks, rising toward canopy tips).
Footprint helpers return the planar canopy radius (jitter included) so tiles can respect the rim overhang limit;
every layout below is sized to stay inside the radius its footprint helper reports.
"""
import math
import random

from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

from lib import hexgrid, materials, palette, shapes

MATERIAL = materials.PALETTE_MATERIAL
DECOR_HEIGHT_MARGIN = 0.12
DECIDUOUS_TRIANGLES = 480  # upper estimate per deciduous / apple tree, for budget checks before placing one
PINE_TRIANGLES = 130  # upper estimate per pine

WOOD_COLOR = "Wood"
TRUNK_SIDES = 6
TRUNK_SINK = 0.15
TRUNK_RADIUS_FACTOR = 0.1
TRUNK_MIN_RADIUS = 0.1
TRUNK_TOP_FACTOR = 0.6
ROOT_FLARE = (1.75, 1.2)  # alternating base ring radii (x trunk radius): root buttresses
ROOT_FLARE_HEIGHT = 0.28  # fraction of the trunk where the flare blends into the bole
BRANCH_SIDES = 5
BRANCH_START_FACTOR = 0.75  # x trunk top radius
BRANCH_END_FACTOR = 0.35
BRANCH_REACH = 0.6  # branch ends this far from the fork toward its lump center (hidden inside the lump)

KIND_ROUND = "round"
KIND_TALL = "tall"
KIND_LUMPY = "lumpy"
DECIDUOUS_KINDS = (KIND_ROUND, KIND_TALL, KIND_LUMPY)

LUMP_SUBDIVISIONS = 1  # 80-triangle geodesic lumps before culling
CANOPY_JITTER = 0.08  # radial vertex jitter (silhouette wobble); footprints include it
LUMP_HIDDEN_MARGIN = 0.8  # cull a face only when every corner is this deep inside another lump (flat facets dip in)
LUMP_NORMAL_CANOPY_BLEND = 0.3  # lump normals lean toward the whole canopy's normal, for a softer cloud read
CANOPY_SWAY_BASE = 0.45
CANOPY_SWAY_RANGE = 0.55

# Layouts in units of the canopy radius R.
ROUND_TRUNK_HEIGHT = 1.0
ROUND_SIDE_LUMPS = (3, 3, 4)
ROUND_SIDE = {"offset": 0.56, "radius": 0.5, "squash": 0.8, "z": 0.42}
ROUND_CROWN = {"radius": 0.62, "squash": 0.82, "z": 0.72}
TALL_TRUNK_HEIGHT = 0.8
TALL_STACK = ((0.12, 0.66, 0.95, 0.55), (0.08, 0.8, 1.0, 1.3), (0.1, 0.52, 1.05, 2.0))  # offset, r, squash, z
LUMPY_TRUNK_HEIGHT = 0.95
LUMPY_CROWN = {"radius": 0.66, "squash": 1.05, "z": 1.0}
LUMPY_SIDE = {"offset": 0.74, "radius": 0.4, "squash": 0.88, "z": 0.32, "count": 2, "spread": 2.3}
LUMPY_EXTRA_SIDE_CHANCE = 0.35
LUMPY_THREE_SIDE_SPREAD = 1.5

# Baked ambient occlusion (tree-local ray casts against the tree and a ground plane).
AO_RAYS = 32
AO_DISTANCE = 1.6
AO_BIAS = 0.03
AO_GROUND_EXTENT = 6.0
AO_STRENGTH = 1.5
AO_SMOOTHING_PASSES = 2
CANOPY_GRADIENT = 0.4  # extra darkening toward the bottom of the canopy (self-shadowed underside)
PINE_GRADIENT = 0.25
WOOD_GRADIENT = 0.2

PINE_SMALL = "small"
PINE_LARGE = "large"
PINE_POINTS = 7  # star points on each tier's lower edge
PINE_TRUNK_SIDES = 5
PINE_TRUNK_RADIUS = 0.15
PINE_TRUNK_MIN_RADIUS = 0.09
PINE_TRUNK_HIDDEN = 0.25  # trunk continues this far (x height) up inside the tiers
PINE_TRUNK_FRACTION = 0.14  # bare trunk below the lowest tier
PINE_TIER_OVERLAP = 0.5
PINE_TOP_RADIUS_FACTOR = 0.38  # top tier radius relative to the lowest tier
PINE_TOP_TIER_STRETCH = 1.35  # the crown tier is taller and pointier
PINE_NOTCH_RADIUS = 0.68  # inner zig-zag corners (x tier radius)
PINE_NOTCH_LIFT = 0.2  # inner corners sit this high (x tier height), folding the skirt into drooping points
PINE_TIP_DROOP = 0.06  # tips hang this far below the tier base (x tier height)
PINE_UNDERSIDE_LIFT = 0.3  # underside apex height (x tier height): a shallow lip under each tier
PINE_TIER_TILT = math.radians(4.0)
PINE_SHAPES = {
    PINE_SMALL: {"height": 2.2, "radius": 0.85, "tiers": 3},
    PINE_LARGE: {"height": 3.35, "radius": 1.3, "tiers": 4},
}
PINE_COLOR = "Pine"

APPLE_TRUNK_HEIGHT = 0.95
APPLE_CANOPY_COLOR = "LightMoss"
FRUIT_SIZE = 0.3
FRUIT_COLOR = "MapleRed"
FRUIT_SWAY = 0.8
FRUIT_MIN_NORMAL_Z = -0.2  # fruit hangs on the sides and top of the canopy, not underneath


def deciduous_footprint(kind, canopy_radius):
    """Planar canopy radius (jitter included) of a deciduous tree kind."""
    if kind == KIND_LUMPY:
        return canopy_radius * max(LUMPY_SIDE["offset"] + LUMPY_SIDE["radius"] * (1.0 + CANOPY_JITTER),
                                   LUMPY_CROWN["radius"] * (1.0 + CANOPY_JITTER))
    return canopy_radius * (1.0 + CANOPY_JITTER)


def pine_footprint(size, scale=1.0):
    """Planar radius of a pine's lowest tier."""
    return PINE_SHAPES[size]["radius"] * scale


def apple_tree_footprint(canopy_radius):
    """Planar canopy radius of an apple tree, fruit included."""
    return canopy_radius * (1.0 + CANOPY_JITTER) + FRUIT_SIZE * 0.5


# ------------------------------------------------------------------------------------------------ tree assembly


def _own_rng(rng):
    """A per-tree generator drawn from the caller's: each tree consumes exactly one value from the tile's stream,
    so reshaping trees never reshuffles the rest of a tile's layout."""
    return random.Random(rng.getrandbits(32))


def _hemisphere_directions(count):
    """Cosine-weighted directions around +Z on a golden-angle spiral (deterministic, evenly spread)."""
    directions = []
    golden = math.pi * (3.0 - math.sqrt(5.0))
    for k in range(count):
        r = math.sqrt((k + 0.5) / count)
        angle = k * golden
        directions.append(Vector((r * math.cos(angle), r * math.sin(angle), math.sqrt(max(0.0, 1.0 - r * r)))))
    return directions


AO_DIRECTIONS = _hemisphere_directions(AO_RAYS)


class _Lump:
    """One canopy lump: a jittered, squashed geodesic sphere baked into tree-local space."""

    def __init__(self, rng, center, radius, squash):
        self.center = Vector(center)
        self.radius = radius
        self.squash = squash
        sphere = shapes.icosphere(LUMP_SUBDIVISIONS)
        spin = Matrix.Rotation(rng.uniform(0.0, 2.0 * math.pi), 3, "Z") @ Matrix.Rotation(
            rng.uniform(0.0, math.pi), 3, "X")
        vertices = []
        for vertex in sphere.vertices:
            v = (spin @ vertex) * radius * (1.0 + rng.uniform(-CANOPY_JITTER, CANOPY_JITTER))
            vertices.append(self.center + Vector((v.x, v.y, v.z * squash)))
        self.part = shapes.Part(vertices, sphere.faces)

    def contains(self, point, margin=LUMP_HIDDEN_MARGIN):
        """True if point lies inside this lump's guaranteed (minimum-jitter) volume, shrunk by margin."""
        inner = self.radius * (1.0 - CANOPY_JITTER) * margin
        d = point - self.center
        return (d.x * d.x + d.y * d.y + (d.z / self.squash) ** 2) < inner * inner

    def normal_at(self, point):
        """Smooth ellipsoid normal at point (ignores jitter, so the lump shades like a clean soft ball)."""
        d = point - self.center
        n = Vector((d.x, d.y, d.z / (self.squash * self.squash)))
        return n.normalized() if n.length > 1e-9 else Vector((0.0, 0.0, 1.0))


class _Surface:
    """A tree-local part plus how it is colored: an AO ramp color (per-vertex occlusion) or a fixed flat UV."""

    def __init__(self, part, color=None, flat_uv=None, sway=None, gradient=0.0):
        self.part = part
        self.color = color
        self.flat_uv = flat_uv
        self.sway = sway
        self.gradient = gradient
        self.occlusion = None


def _vertex_normals(part):
    """Area-weighted average of adjacent face normals (used for flat parts when casting AO rays)."""
    normals = [Vector((0.0, 0.0, 0.0)) for _ in part.vertices]
    for face in part.faces:
        a, b, c = (part.vertices[i] for i in face[:3])
        n = (b - a).cross(c - a)
        for i in face:
            normals[i] += n
    return [n.normalized() if n.length > 1e-9 else Vector((0.0, 0.0, 1.0)) for n in normals]


def _smooth_over_mesh(values, faces, passes):
    """Blurs per-vertex values with their mesh neighbors so one dark vertex never fans into a hard triangle."""
    neighbors = [set() for _ in values]
    for face in faces:
        for k, i in enumerate(face):
            neighbors[i].add(face[k - 1])
            neighbors[i].add(face[(k + 1) % len(face)])
    for _ in range(passes):
        values = [0.5 * v + 0.5 * (sum(values[j] for j in near) / len(near) if near else v)
                  for v, near in zip(values, neighbors)]
    return values


class _Tree:
    """Collects tree-local surfaces, culls hidden canopy faces, bakes AO, fits the height limit, writes a builder."""

    def __init__(self, rng):
        self.rng = rng
        self.surfaces = []
        self.lumps = []  # (lump, color)
        self.fork_z = 0.0
        self.trunk_top_radius = 0.0

    def add_trunk(self, radius, height):
        """Smooth flared trunk from below ground to height: star-shaped root ring, then a tapering bole."""
        angle0 = self.rng.uniform(0.0, 2.0 * math.pi)
        rings = ((-TRUNK_SINK, None), (height * ROOT_FLARE_HEIGHT, radius), (height, radius * TRUNK_TOP_FACTOR))
        vertices, normals = [], []
        for index, (z, ring_radius) in enumerate(rings):
            for k in range(TRUNK_SIDES):
                angle = angle0 + 2.0 * math.pi * k / TRUNK_SIDES
                r = radius * ROOT_FLARE[k % 2] if ring_radius is None else ring_radius
                if index == 1:
                    angle += math.pi / TRUNK_SIDES * 0.35  # slight twist so the flare reads as roots
                vertices.append((r * math.cos(angle), r * math.sin(angle), z))
                normals.append((math.cos(angle), math.sin(angle), 0.35 if ring_radius is None else 0.1))
        faces = []
        for ring in range(len(rings) - 1):
            a, b = ring * TRUNK_SIDES, (ring + 1) * TRUNK_SIDES
            for k in range(TRUNK_SIDES):
                n = (k + 1) % TRUNK_SIDES
                faces.append((a + k, a + n, b + n, b + k))
        self.add_wood(shapes.Part(vertices, faces, normals))
        self.fork_z = height
        self.trunk_top_radius = radius * TRUNK_TOP_FACTOR

    def add_branch(self, end, start_factor=BRANCH_START_FACTOR):
        """Branch from the fork toward end (normally a lump center; the tip stays hidden inside the lump)."""
        start = Vector((0.0, 0.0, self.fork_z - self.trunk_top_radius))
        tip = start.lerp(Vector(end), BRANCH_REACH)
        self.add_wood(shapes.tube(start, tip, self.trunk_top_radius * start_factor,
                                  self.trunk_top_radius * BRANCH_END_FACTOR, BRANCH_SIDES,
                                  self.rng.uniform(0.0, math.pi)))

    def add_wood(self, part):
        self.surfaces.append(_Surface(part, WOOD_COLOR, sway="wood", gradient=WOOD_GRADIENT))

    def add_lump(self, center, radius, squash, color):
        lump = _Lump(self.rng, center, radius, squash)
        self.lumps.append((lump, color))
        return lump

    def add_surface(self, surface):
        self.surfaces.append(surface)

    def _canopy_surfaces(self):
        """Lumps with buried faces removed, given smooth normals blended toward the whole canopy's normal."""
        if not self.lumps:
            return []
        total = sum(lump.radius ** 3 for lump, _ in self.lumps)
        center = sum((lump.center * lump.radius ** 3 for lump, _ in self.lumps), Vector()) / total
        surfaces = []
        for index, (lump, color) in enumerate(self.lumps):
            others = [other for j, (other, _) in enumerate(self.lumps) if j != index]

            def hidden(corners, others=others):
                return any(all(other.contains(c) for c in corners) for other in others)

            part = shapes.without_faces(lump.part, hidden)
            normals = []
            for vertex in part.vertices:
                canopy_normal = (vertex - center).normalized()
                normals.append(lump.normal_at(vertex).lerp(canopy_normal, LUMP_NORMAL_CANOPY_BLEND))
            surfaces.append(_Surface(shapes.Part(part.vertices, part.faces, normals), color, sway="leaf",
                                     gradient=CANOPY_GRADIENT))
        return surfaces

    def _bake_occlusion(self, surfaces):
        """Per-vertex occlusion in [0, 1]: AO rays against every surface + ground, plus a bottom-up gradient."""
        vertices, polygons = [], []
        for surface in surfaces:
            base = len(vertices)
            vertices.extend(surface.part.vertices)
            polygons.extend(tuple(base + i for i in face) for face in surface.part.faces)
        g = AO_GROUND_EXTENT
        base = len(vertices)
        vertices.extend(Vector(c) for c in ((-g, -g, 0.0), (g, -g, 0.0), (g, g, 0.0), (-g, g, 0.0)))
        polygons.append((base, base + 1, base + 2, base + 3))
        bvh = BVHTree.FromPolygons(vertices, polygons, all_triangles=False)

        for surface in surfaces:
            if surface.color is None:
                continue
            part = surface.part
            normals = part.normals if part.normals is not None else _vertex_normals(part)
            zs = [v.z for v in part.vertices]
            low, high = min(zs), max(zs)
            occlusion = []
            for vertex, normal in zip(part.vertices, normals):
                frame = normal.to_track_quat("Z", "Y").to_matrix()
                origin = vertex + normal * AO_BIAS
                blocked = 0.0
                for direction in AO_DIRECTIONS:
                    hit, _, _, distance = bvh.ray_cast(origin, frame @ direction, AO_DISTANCE)
                    if hit is not None:
                        blocked += 1.0 - 0.5 * distance / AO_DISTANCE
                height = (vertex.z - low) / (high - low) if high > low else 1.0
                occlusion.append(AO_STRENGTH * blocked / AO_RAYS + surface.gradient * (1.0 - height) ** 1.5)
            surface.occlusion = _smooth_over_mesh(occlusion, part.faces, AO_SMOOTHING_PASSES)

    def emit(self, builder, x, y, base_z, rotation=None):
        """Writes the tree into builder (scaled to the decor height limit) and returns its world top height."""
        surfaces = self.surfaces + self._canopy_surfaces()
        self._bake_occlusion(surfaces)
        local_top = max(v.z for surface in surfaces for v in surface.part.vertices)
        scale = min(1.0, (hexgrid.MAX_DECOR_HEIGHT - DECOR_HEIGHT_MARGIN - base_z) / local_top)
        rotation = self.rng.uniform(0.0, 2.0 * math.pi) if rotation is None else rotation
        placement = Matrix.Translation((x, y, base_z)) @ Matrix.Rotation(rotation, 4, "Z") @ Matrix.Scale(scale, 4)

        fork = self.fork_z
        sways = {
            "wood": lambda local: CANOPY_SWAY_BASE * max(0.0, local.z - fork) / max(1e-6, local_top - fork),
            "leaf": lambda local: CANOPY_SWAY_BASE + CANOPY_SWAY_RANGE * max(0.0, local.z) / local_top,
            "pine": lambda local: max(0.0, local.z) / local_top,
        }
        for surface in surfaces:
            sway = surface.sway if callable(surface.sway) else sways[surface.sway]
            if surface.color is None:
                uv_for_face = (lambda flat: lambda face, centroid: flat)(surface.flat_uv)
            else:
                uvs = [palette.ao_uv(surface.color, t) for t in surface.occlusion]
                faces = surface.part.faces
                uv_for_face = (lambda uvs, faces: lambda face, centroid: [uvs[i] for i in faces[face]])(uvs, faces)
            builder.add_part(surface.part, placement, MATERIAL, uv_for_face, sway)
        return base_z + local_top * scale


def _ring_lumps(tree, rng, count, radius_r, layout, color, spread=None):
    """Places count lumps around the fork at the layout's offset and height, each on its own branch."""
    angle0 = rng.uniform(0.0, 2.0 * math.pi)
    spread = 2.0 * math.pi if spread is None else spread
    step = spread / count if spread >= 2.0 * math.pi else spread / max(1, count - 1)
    for k in range(count):
        angle = angle0 + step * k + rng.uniform(-0.25, 0.25)
        scale = rng.uniform(0.9, 1.05)
        radius = layout["radius"] * radius_r * scale
        offset = (layout["offset"] + layout["radius"] * (1.0 - scale) * (1.0 + CANOPY_JITTER)) * radius_r
        center = (offset * math.cos(angle), offset * math.sin(angle),
                  tree.fork_z + (layout["z"] + rng.uniform(-0.06, 0.06)) * radius_r)
        tree.add_lump(center, radius, layout["squash"], color)
        tree.add_branch(center)


def _round_crown(tree, rng, canopy_radius, trunk_height, color):
    """Broad rounded crown: 3-4 lumps around a taller center lump, all on forked branches."""
    tree.add_trunk(max(TRUNK_MIN_RADIUS, canopy_radius * TRUNK_RADIUS_FACTOR), trunk_height)
    _ring_lumps(tree, rng, rng.choice(ROUND_SIDE_LUMPS), canopy_radius, ROUND_SIDE, color)
    crown = ROUND_CROWN
    shift = canopy_radius * 0.06
    center = (rng.uniform(-shift, shift), rng.uniform(-shift, shift), trunk_height + crown["z"] * canopy_radius)
    tree.add_lump(center, crown["radius"] * canopy_radius, crown["squash"], color)
    tree.add_branch(center, start_factor=1.0)


def add_deciduous(builder, rng, x, y, base_z, canopy_radius, color_name, kind=KIND_ROUND):
    """Adds a forked trunk + clustered lump canopy deciduous tree and returns its world top height."""
    rng = _own_rng(rng)
    tree = _Tree(rng)
    trunk_radius = max(TRUNK_MIN_RADIUS, canopy_radius * TRUNK_RADIUS_FACTOR)
    if kind == KIND_TALL:
        tree.add_trunk(trunk_radius, TALL_TRUNK_HEIGHT)
        angle = rng.uniform(0.0, 2.0 * math.pi)
        for offset, radius, squash, z in TALL_STACK:
            angle += math.pi * rng.uniform(0.6, 1.4)
            o = offset * canopy_radius
            center = (o * math.cos(angle), o * math.sin(angle), TALL_TRUNK_HEIGHT + z * canopy_radius)
            tree.add_lump(center, radius * canopy_radius, squash, color_name)
        tree.add_branch((0.0, 0.0, TALL_TRUNK_HEIGHT + TALL_STACK[1][3] * canopy_radius), start_factor=1.0)
    elif kind == KIND_LUMPY:
        tree.add_trunk(trunk_radius, LUMPY_TRUNK_HEIGHT)
        crown = LUMPY_CROWN
        center = (0.0, 0.0, LUMPY_TRUNK_HEIGHT + crown["z"] * canopy_radius)
        tree.add_lump(center, crown["radius"] * canopy_radius, crown["squash"], color_name)
        tree.add_branch(center, start_factor=1.0)
        side = LUMPY_SIDE
        count = side["count"] + (1 if rng.random() < LUMPY_EXTRA_SIDE_CHANCE else 0)
        _ring_lumps(tree, rng, count, canopy_radius, side, color_name,
                    spread=side["spread"] * (1.0 if count == 2 else LUMPY_THREE_SIDE_SPREAD))
    else:
        _round_crown(tree, rng, canopy_radius, ROUND_TRUNK_HEIGHT, color_name)
    return tree.emit(builder, x, y, base_z)


# ------------------------------------------------------------------------------------------------ pines


def _pine_tier(rng, radius, height):
    """One droopy tier standing on z = 0: star-edged skirt on top, shallow lip underneath (flat-shaded)."""
    points = PINE_POINTS
    angle0 = rng.uniform(0.0, 2.0 * math.pi)
    vertices = []
    for k in range(points * 2):
        angle = angle0 + math.pi * k / points
        if k % 2 == 0:
            r, z = radius * rng.uniform(0.95, 1.0), -height * PINE_TIP_DROOP * rng.uniform(0.6, 1.4)
        else:
            r, z = radius * PINE_NOTCH_RADIUS, height * PINE_NOTCH_LIFT
        vertices.append((r * math.cos(angle), r * math.sin(angle), z))
    apex = len(vertices)
    vertices.append((0.0, 0.0, height))
    under = len(vertices)
    vertices.append((0.0, 0.0, height * PINE_UNDERSIDE_LIFT))
    rim = points * 2
    top_faces = [(k, (k + 1) % rim, apex) for k in range(rim)]
    under_faces = [((k + 1) % rim, k, under) for k in range(rim)]
    return shapes.Part(vertices, top_faces + under_faces)


def _add_pine_tree(tree, rng, height, radius, tiers):
    """Stacks pine tiers on a short smooth trunk inside tree (call tree.emit afterwards)."""
    trunk_height = height * PINE_TRUNK_FRACTION
    trunk_radius = max(PINE_TRUNK_MIN_RADIUS, PINE_TRUNK_RADIUS * radius / PINE_SHAPES[PINE_LARGE]["radius"])
    trunk = shapes.prism(PINE_TRUNK_SIDES, trunk_radius, trunk_height + height * PINE_TRUNK_HIDDEN + TRUNK_SINK,
                         top_radius=trunk_radius * TRUNK_TOP_FACTOR, cap_top=False,
                         angle_offset=rng.uniform(0.0, math.pi))
    tree.add_wood(shapes.Part([v + Vector((0.0, 0.0, -TRUNK_SINK)) for v in trunk.vertices], trunk.faces,
                              [Vector((v.x, v.y, 0.0)) for v in trunk.vertices]))
    tree.fork_z = trunk_height

    crown_height = height - trunk_height
    weights = [1.0] * (tiers - 1) + [PINE_TOP_TIER_STRETCH]
    # tier i spans unit * weight; each tier overlaps the one below by PINE_TIER_OVERLAP of the lower tier
    unit = crown_height / (sum(weights) - PINE_TIER_OVERLAP * sum(weights[:-1]))
    base = trunk_height
    for tier in range(tiers):
        t = tier / max(1, tiers - 1)
        tier_radius = radius * (1.0 - (1.0 - PINE_TOP_RADIUS_FACTOR) * t)
        tier_height = unit * weights[tier]
        part = _pine_tier(rng, tier_radius, tier_height)
        tilt = Matrix.Rotation(rng.uniform(-PINE_TIER_TILT, PINE_TIER_TILT), 3, "X") @ Matrix.Rotation(
            rng.uniform(-PINE_TIER_TILT, PINE_TIER_TILT), 3, "Y")
        offset = Vector((0.0, 0.0, base))
        part = shapes.Part([offset + tilt @ v for v in part.vertices], part.faces)
        tree.add_surface(_Surface(part, PINE_COLOR, sway="pine", gradient=PINE_GRADIENT))
        base += tier_height * (1.0 - PINE_TIER_OVERLAP)


def add_pine(builder, rng, x, y, base_z, size=PINE_LARGE, scale=1.0):
    """Adds a droopy tiered pine (3 tiers small, 4 tiers large) and returns its world top height."""
    rng = _own_rng(rng)
    shape = PINE_SHAPES[size]
    tree = _Tree(rng)
    _add_pine_tree(tree, rng, shape["height"] * scale, shape["radius"] * scale, shape["tiers"])
    return tree.emit(builder, x, y, base_z)


def add_pine_of_height(builder, rng, x, y, base_z, height, radius):
    """Adds a droopy tiered pine of an explicit height and lowest-tier radius; returns its world top height."""
    rng = _own_rng(rng)
    tree = _Tree(rng)
    _add_pine_tree(tree, rng, height, radius, 3 if height < 2.6 else 4)
    return tree.emit(builder, x, y, base_z)


# ------------------------------------------------------------------------------------------------ apple trees


def _fruit_part(center):
    """A tiny smooth-shaded octahedron (8 tris) around center: reads as a round fruit at game distance."""
    half = FRUIT_SIZE * 0.5
    directions = [Vector(d) for d in ((1, 0, 0), (0, 1, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
    faces = [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)]
    return shapes.Part([center + d * half for d in directions], faces, directions)


def add_apple_tree(builder, rng, x, y, base_z, canopy_radius, fruit_count):
    """Adds a round green apple tree dotted with red fruit and returns its world top height."""
    rng = _own_rng(rng)
    tree = _Tree(rng)
    _round_crown(tree, rng, canopy_radius, APPLE_TRUNK_HEIGHT, APPLE_CANOPY_COLOR)
    candidates = []
    for lump, _ in tree.lumps:
        for vertex in lump.part.vertices:
            if lump.normal_at(vertex).z > FRUIT_MIN_NORMAL_Z and not any(
                    other.contains(vertex, 1.0) for other, _ in tree.lumps if other is not lump):
                candidates.append(vertex)
    fruit_uv = palette.flat_uv(FRUIT_COLOR, palette.SHADE_BASE)
    for vertex in rng.sample(candidates, min(fruit_count, len(candidates))):
        tree.add_surface(_Surface(_fruit_part(vertex), flat_uv=fruit_uv, sway=lambda local: FRUIT_SWAY))
    return tree.emit(builder, x, y, base_z)
