"""Asset inventory: publishes a group's contact sheets and a JSON manifest into docs/assets/ for artists and agents.

blender -b --factory-startup --python-exit-code 1 -P scripts/tools_inventory.py -- group:<name> [--image renders/x.png]

Run build/validate and preview for the group first. For every asset it writes:
    docs/assets/images/<group>/<mesh>.jpg       the contact sheet (JPEG so the repo stays small)
    docs/assets/inventory/<group>.json          one entry per asset: files, size, tris, pivot, sockets, footprint
                                                (incl. Unity axial hexes), altitude note and measured flight metrics
Flight metrics are ray cast along the flight direction (Blender -Y = Unity +Z) against the saved mesh:
    blocked_width_m[alt]  lateral width where a straight flight at that altitude hits geometry (detour width)
    slots_m[alt]          widest straight-through gap bounded by geometry on both sides (0 = no straight slot)
    solid_top_m           highest point a 0.25 m ray grid finds (thin antennas/spires can be missed; see top_z_m)
--image copies extra renders (e.g. renders/landmarks_field.png) next to the contact sheets.
"""
import argparse
import datetime
import importlib
import json
import os
import sys

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPTS_DIR not in sys.path:
    sys.path.insert(0, SCRIPTS_DIR)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

import registry  # noqa: E402
from lib import hexgrid, paths  # noqa: E402

DOCS_ASSETS_DIR = os.path.normpath(os.path.join(paths.ART_ROOT, "..", "docs", "assets"))
REPO_ROOT = os.path.dirname(os.path.dirname(DOCS_ASSETS_DIR))
JPEG_QUALITY = 88
SAMPLE_STEP = 0.25
BLOCK_ALTITUDES = (8, 20, 30, 40)
SLOT_ALTITUDES = (5, 8, 12, 16, 20, 26, 30, 35, 39)
RAY_START = 500.0


def parse_arguments():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(prog="tools_inventory.py")
    parser.add_argument("target", help="asset id or group:<name>")
    parser.add_argument("--image", action="append", default=[], help="extra render to publish (repeatable)")
    return parser.parse_args(argv)


def _relative(path):
    return os.path.relpath(path, REPO_ROOT)


def save_jpeg(source, destination):
    """Re-encodes a PNG render as JPEG."""
    image = bpy.data.images.load(source, check_existing=False)
    scene = bpy.context.scene
    settings = scene.render.image_settings
    settings.file_format = "JPEG"
    settings.color_mode = "RGB"
    settings.quality = JPEG_QUALITY
    image.save_render(destination, scene=scene)
    bpy.data.images.remove(image)
    return destination


def unity_axial(x, y):
    """Blender hex center -> Unity axial (q, r) relative to the anchor, using the pipeline's documented mapping
    Blender (x, y) -> Unity (x, z) = (-x, -y) (see lib/hexgrid.py; still to be confirmed in-engine)."""
    ux, uz = -x, -y
    q = round(ux / (1.5 * hexgrid.TILE_RADIUS))
    r = round(uz / (hexgrid.SQRT3 * hexgrid.TILE_RADIUS) - q * 0.5)
    return [q, r]


def flight_metrics(obj):
    """Ray casts the saved mesh along the flight direction and straight down (see module docstring)."""
    bvh = BVHTree.FromObject(obj, bpy.context.evaluated_depsgraph_get())
    xs = [v.co.x for v in obj.data.vertices]
    ys = [v.co.y for v in obj.data.vertices]
    columns = [min(xs) + i * SAMPLE_STEP for i in range(int((max(xs) - min(xs)) / SAMPLE_STEP) + 1)]

    summit = 0.0
    for x in columns:
        y = min(ys)
        while y <= max(ys):
            hit = bvh.ray_cast(Vector((x, y, RAY_START)), Vector((0.0, 0.0, -1.0)), 2.0 * RAY_START)[0]
            if hit is not None:
                summit = max(summit, hit.z)
            y += SAMPLE_STEP

    def through_hits(z):
        return [bvh.ray_cast(Vector((x, max(ys) + 10.0, z)), Vector((0.0, -1.0, 0.0)), 2.0 * RAY_START)[0]
                is not None for x in columns]

    blocked = {str(z): round(SAMPLE_STEP * sum(through_hits(z)), 1) for z in BLOCK_ALTITUDES}
    slots = {}
    for z in SLOT_ALTITUDES:
        best, run, bounded_left = 0.0, 0.0, False
        for blocked_here in through_hits(z):
            if blocked_here:
                if bounded_left:
                    best = max(best, run)
                bounded_left, run = True, 0.0
            else:
                run += SAMPLE_STEP
        slots[str(z)] = round(best, 1)
    return {"blocked_width_m": blocked, "slots_m": slots, "solid_top_m": round(summit, 1)}


def asset_entry(spec, image_path):
    module = importlib.import_module(spec.module)
    rules = getattr(module, "RULES", {}).get(spec.mesh_name)
    report_path = os.path.join(paths.asset_render_dir(spec.asset_id), "validation.json")
    with open(report_path) as handle:
        report = json.load(handle)
    bpy.ops.wm.open_mainfile(filepath=spec.blend_path)
    obj = bpy.data.objects[spec.mesh_name]
    hexes = list(rules.extra.get("hexes", ())) if rules else []
    entry = {
        "asset_id": spec.asset_id,
        "mesh": spec.mesh_name,
        "kind": spec.kind,
        "category": spec.category,
        "recipe": _relative(os.path.join(SCRIPTS_DIR, *spec.module.split(".")) + ".py"),
        "seed": spec.seed,
        "files": {
            "blend": _relative(spec.blend_path),
            "unity_fbx": _relative(spec.unity_fbx_path) if os.path.exists(spec.unity_fbx_path) else None,
            "contact_sheet": _relative(image_path) if image_path else None,
        },
        "validation_passed": report["passed"],
        "triangles": report["triangles"],
        "triangle_budget": spec.triangle_budget,
        "materials": report["materials"],
        "size_m_blender_xyz": report.get("size"),
        "top_z_m": report["bounds"]["max"][2] if "bounds" in report else None,
        "pivot": report.get("pivot"),
        "altitude_note": report.get("band"),
        "sockets_blender": report.get("sockets", {}),
        "animated": spec.animated,
    }
    if hexes:
        entry["footprint"] = {
            "hex_count": len(hexes),
            "hex_centers_blender": [list(h) for h in hexes],
            "hex_axial_unity": [unity_axial(*h) for h in hexes],
            "unity_axis_mapping_verified": False,
        }
    entry["flight"] = flight_metrics(obj)
    return entry


def main():
    args = parse_arguments()
    group = args.target.split(":", 1)[1] if args.target.startswith("group:") else args.target.replace(".", "_")
    specs = registry.resolve(args.target)
    image_dir = paths.ensure_dir(os.path.join(DOCS_ASSETS_DIR, "images", group))
    inventory_dir = paths.ensure_dir(os.path.join(DOCS_ASSETS_DIR, "inventory"))
    bpy.ops.wm.read_factory_settings(use_empty=True)

    entries = []
    for spec in specs:
        sheet = os.path.join(paths.asset_render_dir(spec.asset_id), "contact_sheet.png")
        image_path = None
        if os.path.exists(sheet):
            image_path = save_jpeg(sheet, os.path.join(image_dir, spec.mesh_name + ".jpg"))
        entries.append(asset_entry(spec, image_path))
        bpy.ops.wm.read_factory_settings(use_empty=True)
        print(f"[bezi-inventory] {spec.asset_id}: {entries[-1]['flight']}")

    extras = []
    for render in args.image:
        source = render if os.path.isabs(render) else os.path.join(paths.ART_ROOT, render)
        name = os.path.splitext(os.path.basename(source))[0] + ".jpg"
        extras.append(_relative(save_jpeg(source, os.path.join(image_dir, name))))

    manifest = {
        "group": group,
        "generated": datetime.date.today().isoformat(),
        "generator": _relative(os.path.abspath(__file__)),
        "conventions": {
            "units": "meters",
            "blender_axes": "Z up; flight direction is Blender -Y (exports as Unity +Z); flock approaches from +Y",
            "hex": {"layout": "flat-top", "radius_m": hexgrid.TILE_RADIUS, "column_spacing_m": 15.0,
                    "row_spacing_m": round(hexgrid.SQRT3 * hexgrid.TILE_RADIUS, 3)},
            "flight_altitude_m": {"min": 4.0, "low_band_top": 12.0, "mid_band_top": 26.0, "ceiling": 40.0},
            "goose_wingspan_m": 2.5,
            "pivots": {"base": "base center on z = 0 (sits on a tile)",
                       "tile": "replaces hex tile(s): anchor hex center at origin, rim at z = 0, 2 m soil skirt"},
        },
        "extra_images": extras,
        "assets": entries,
    }
    out_path = os.path.join(inventory_dir, group + ".json")
    with open(out_path, "w") as handle:
        json.dump(manifest, handle, indent=2)
    print(f"[bezi-inventory] wrote {out_path} ({len(entries)} assets, {len(extras)} extra images)")


main()
