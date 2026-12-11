"""MeshBuilder: accumulates low-poly geometry with per-face material and UV, then writes one Blender mesh."""
import bpy
from mathutils import Vector

from . import materials

SWAY_ATTRIBUTE = "Col"
FLOW_UV_LAYER = "FlowUV"  # 2nd UV set (Unity UV1): water flow in Unity object space (x, z); 0 = still water
RING_ATTRIBUTE = "bz_ring"
NOT_GROUND_RING = -1


class MeshBuilder:
    """Collects vertices and faces from many parts so a whole tile bakes into a single mesh."""

    def __init__(self, material_names=(materials.PALETTE_MATERIAL,)):
        self.material_names = list(material_names)
        self.vertices = []
        self.vertex_sway = []
        self.vertex_ring = []
        self.vertex_flow = []
        self.vertex_normals = []  # smooth normal per vertex, or None for flat-shaded geometry
        self.faces = []

    def material_index(self, name):
        """Returns the slot index of a material, adding the slot if needed."""
        if name not in self.material_names:
            self.material_names.append(name)
        return self.material_names.index(name)

    def add_vertex(self, position, sway=0.0, ring=NOT_GROUND_RING, flow=(0.0, 0.0), normal=None):
        """Adds a vertex and returns its index. ring marks hex ground lattice verts for validation.

        flow is a Blender-space (x, y) water flow vector (length = relative speed); it is written to the
        FlowUV layer in Unity object space. The FBX export (forward -Z, up Y, baked) maps Blender (x, y, z) to
        Unity (x, z, y), so the ground-plane vector keeps its components.
        normal makes the vertex smooth-shaded; a face is smooth only when all its vertices have normals."""
        self.vertices.append(Vector(position))
        self.vertex_sway.append(sway)
        self.vertex_ring.append(ring)
        self.vertex_flow.append((float(flow[0]), float(flow[1])))
        self.vertex_normals.append(None if normal is None else Vector(normal).normalized())
        return len(self.vertices) - 1

    def add_face(self, indices, material, uvs):
        """Adds a face. uvs is one (u, v) applied to every corner, or one (u, v) per corner."""
        if not isinstance(uvs[0], (tuple, list)):
            uvs = [uvs] * len(indices)
        self.faces.append((tuple(indices), self.material_index(material), [tuple(uv) for uv in uvs]))

    def add_part(self, part, matrix, material, uv_for_face, sway_for_vertex=None, flows=None):
        """Adds a shapes.Part transformed by matrix. uv_for_face(face_index, local_centroid) -> uv.

        flows optionally gives one Blender-space (x, y) flow vector per part vertex (see add_vertex)."""
        base = len(self.vertices)
        normals = getattr(part, "normals", None)
        normal_matrix = matrix.to_3x3().inverted_safe().transposed() if normals is not None else None
        for index, local in enumerate(part.vertices):
            sway = sway_for_vertex(local) if sway_for_vertex else 0.0
            flow = flows[index] if flows is not None else (0.0, 0.0)
            normal = normal_matrix @ normals[index] if normals is not None else None
            self.add_vertex(matrix @ local, sway=max(0.0, min(1.0, sway)), flow=flow, normal=normal)
        for face_index, face in enumerate(part.faces):
            centroid = Vector((0.0, 0.0, 0.0))
            for index in face:
                centroid += part.vertices[index]
            centroid /= len(face)
            self.add_face([base + index for index in face], material, uv_for_face(face_index, centroid))

    def triangle_count(self):
        """Returns the triangle count after triangulation."""
        return sum(len(face[0]) - 2 for face in self.faces)

    def build_object(self, name, collection):
        """Writes the accumulated data into a new flat-shaded mesh object linked to collection."""
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([tuple(v) for v in self.vertices], [], [list(face[0]) for face in self.faces])

        uv_layer = mesh.uv_layers.new(name="UVMap")
        flat_uvs = [component for face in self.faces for uv in face[2] for component in uv]
        uv_layer.data.foreach_set("uv", flat_uvs)
        if materials.WATER_MATERIAL in self.material_names:
            flow_layer = mesh.uv_layers.new(name=FLOW_UV_LAYER)
            flow_uvs = []
            for face in self.faces:
                for index in face[0]:
                    fx, fy = self.vertex_flow[index]
                    flow_uvs.extend((fx, fy))
            flow_layer.data.foreach_set("uv", flow_uvs)
            mesh.uv_layers.active = uv_layer
            uv_layer.active_render = True
        mesh.polygons.foreach_set("material_index", [face[1] for face in self.faces])
        smooth = [all(self.vertex_normals[i] is not None for i in face[0]) for face in self.faces]
        mesh.polygons.foreach_set("use_smooth", smooth)

        sway = mesh.color_attributes.new(name=SWAY_ATTRIBUTE, type="BYTE_COLOR", domain="POINT")
        colors = []
        for value in self.vertex_sway:
            colors.extend((value, 0.0, 0.0, 1.0))
        sway.data.foreach_set("color", colors)

        rings = mesh.attributes.new(name=RING_ATTRIBUTE, type="INT", domain="POINT")
        rings.data.foreach_set("value", self.vertex_ring)

        for material_name in self.material_names:
            mesh.materials.append(materials.get_material(material_name))
        mesh.update()
        if any(smooth):
            self._apply_custom_normals(mesh, smooth)

        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        return obj

    def _apply_custom_normals(self, mesh, smooth):
        """Smooth faces take their vertices' normals; flat faces keep their face normal (per-corner custom normals)."""
        loop_normals = []
        for polygon, is_smooth in zip(mesh.polygons, smooth):
            for vertex_index in polygon.vertices:
                loop_normals.append(tuple(self.vertex_normals[vertex_index]) if is_smooth else tuple(polygon.normal))
        mesh.normals_split_custom_set(loop_normals)
