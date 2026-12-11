"""Low-poly primitive builders. Every builder returns a Part with outward-facing faces."""
import math

from mathutils import Vector


class Part:
    """Local-space geometry: a vertex list and faces as vertex index tuples.

    normals optionally gives one smooth normal per vertex; such parts are written smooth-shaded with those
    normals (exported as custom normals). Parts without normals stay flat-shaded."""

    def __init__(self, vertices, faces, normals=None):
        self.vertices = [Vector(v) for v in vertices]
        self.faces = [tuple(face) for face in faces]
        self.normals = None if normals is None else [Vector(n).normalized() for n in normals]


def prism(sides, radius, height, top_radius=None, cap_top=True, cap_bottom=False, angle_offset=0.0):
    """Builds an n-sided prism/frustum standing on z = 0."""
    top_radius = radius if top_radius is None else top_radius
    vertices = []
    for ring_radius, z in ((radius, 0.0), (top_radius, height)):
        for k in range(sides):
            angle = angle_offset + 2.0 * math.pi * k / sides
            vertices.append((ring_radius * math.cos(angle), ring_radius * math.sin(angle), z))
    faces = []
    for k in range(sides):
        n = (k + 1) % sides
        faces.append((k, n, sides + n, sides + k))
    if cap_top:
        faces.append(tuple(sides + k for k in range(sides)))
    if cap_bottom:
        faces.append(tuple(reversed(range(sides))))
    return Part(vertices, faces)


def cone(sides, radius, height, angle_offset=0.0):
    """Builds an open-bottomed cone standing on z = 0."""
    vertices = [(radius * math.cos(angle_offset + 2.0 * math.pi * k / sides),
                 radius * math.sin(angle_offset + 2.0 * math.pi * k / sides), 0.0) for k in range(sides)]
    vertices.append((0.0, 0.0, height))
    apex = sides
    faces = [(k, (k + 1) % sides, apex) for k in range(sides)]
    return Part(vertices, faces)


def blob(u_segments, v_segments, radius, squash=1.0, jitter=0.0, rng=None):
    """Builds a faceted UV-sphere blob centered on the origin, with optional radial jitter."""
    vertices = [(0.0, 0.0, -radius * squash)]
    for ring in range(1, v_segments):
        phi = -math.pi * 0.5 + math.pi * ring / v_segments
        ring_radius = radius * math.cos(phi)
        z = radius * math.sin(phi) * squash
        for k in range(u_segments):
            angle = 2.0 * math.pi * k / u_segments
            vertices.append((ring_radius * math.cos(angle), ring_radius * math.sin(angle), z))
    vertices.append((0.0, 0.0, radius * squash))
    top = len(vertices) - 1

    def ring_vertex(ring, k):
        return 1 + (ring - 1) * u_segments + (k % u_segments)

    faces = []
    for k in range(u_segments):
        faces.append((0, ring_vertex(1, k + 1), ring_vertex(1, k)))
    for ring in range(1, v_segments - 1):
        for k in range(u_segments):
            faces.append((ring_vertex(ring, k), ring_vertex(ring, k + 1),
                          ring_vertex(ring + 1, k + 1), ring_vertex(ring + 1, k)))
    for k in range(u_segments):
        faces.append((ring_vertex(v_segments - 1, k), ring_vertex(v_segments - 1, k + 1), top))

    part = Part(vertices, faces)
    if jitter > 0.0 and rng is not None:
        for vertex in part.vertices:
            vertex *= 1.0 + rng.uniform(-jitter, jitter)
    return part


def disc(points):
    """Builds a flat fan polygon from CCW (x, y, z) outline points."""
    center = Vector((0.0, 0.0, 0.0))
    for point in points:
        center += Vector(point)
    center /= len(points)
    vertices = [center] + [Vector(p) for p in points]
    count = len(points)
    faces = [(0, 1 + k, 1 + (k + 1) % count) for k in range(count)]
    return Part(vertices, faces)


_ICOSAHEDRON_FACES = ((0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2),
                      (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5),
                      (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1))


def icosphere(subdivisions, radius=1.0):
    """Builds a geodesic sphere centered on the origin (20 * 4^subdivisions triangles, no poles or seams)."""
    t = (1.0 + math.sqrt(5.0)) * 0.5
    vertices = [Vector(v).normalized() for v in ((-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t),
                                                 (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1),
                                                 (-t, 0, -1), (-t, 0, 1))]
    faces = list(_ICOSAHEDRON_FACES)
    for _ in range(subdivisions):
        midpoints = {}

        def midpoint(a, b):
            key = (min(a, b), max(a, b))
            if key not in midpoints:
                vertices.append(((vertices[a] + vertices[b]) * 0.5).normalized())
                midpoints[key] = len(vertices) - 1
            return midpoints[key]

        next_faces = []
        for a, b, c in faces:
            ab, bc, ca = midpoint(a, b), midpoint(b, c), midpoint(c, a)
            next_faces += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        faces = next_faces
    return Part([v * radius for v in vertices], faces)


def tube(start, end, start_radius, end_radius, sides, angle_offset=0.0):
    """Builds an open-ended tapered tube from start to end (a frustum along an arbitrary direction), smooth normals."""
    start, end = Vector(start), Vector(end)
    axis = end - start
    rotation = Vector((0.0, 0.0, 1.0)).rotation_difference(axis.normalized()).to_matrix()
    frustum = prism(sides, start_radius, axis.length, top_radius=end_radius, cap_top=False,
                    angle_offset=angle_offset)
    normals = [rotation @ Vector((v.x, v.y, 0.0)) for v in frustum.vertices]
    return Part([start + rotation @ v for v in frustum.vertices], frustum.faces, normals)


def without_faces(part, drop):
    """Returns a copy of part without the faces for which drop(face_vertex_positions) is true (unused verts removed)."""
    kept = [face for face in part.faces if not drop([part.vertices[i] for i in face])]
    used = sorted({i for face in kept for i in face})
    remap = {old: new for new, old in enumerate(used)}
    normals = None if part.normals is None else [part.normals[i] for i in used]
    return Part([part.vertices[i] for i in used], [tuple(remap[i] for i in face) for face in kept], normals)
