"""Lake kit tools: seam cross-check, runtime manifest, overview sheet and assembled lake maps.

blender -b --factory-startup --python-exit-code 1 -P scripts/lake_kit_tools.py -- <command> [--unity] [--seed N]
  check     compare every pair of kit edges that can meet (rim + band heights, foam ends); exit 1 on mismatch
  manifest  write LakeKitManifest.json (renders/lake_kit, and the Unity LakeKit folder with --unity)
  sheet     top-down overview of every kit tile, labelled with its edge code
  map       assemble random lakes + rivers with the manifest resolver and render them
Run `run.py all group:lake_kit` first so the .blend files exist.
"""
import argparse
import json
import math
import os
import random
import sys

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPTS_DIR not in sys.path:
    sys.path.insert(0, SCRIPTS_DIR)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import registry  # noqa: E402
from lib import builder as mesh_builder  # noqa: E402
from lib import edge_sockets, hexgrid, paths, preview  # noqa: E402
from tiles import lake_kit  # noqa: E402

KIT_GROUP = "lake_kit"
OUT_DIR = os.path.join(paths.RENDERS_DIR, "lake_kit")
MANIFEST_NAME = "LakeKitManifest.json"
RIVER_TILES = {"tile.river_straight": "RLLRLL", "tile.river_bend": "RLRLLL", "tile.river_source": "RLLLLL"}
TOLERANCE = 1e-3
SHEET_COLUMNS = 8
FLAVOR_SHEET_COLUMNS = 4
SHEET_SPACING = 23.0
LABEL_SIZE = 1.6


def parse_arguments():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(prog="lake_kit_tools.py")
    parser.add_argument("command", choices=("check", "manifest", "sheet", "map", "closeup", "layout"))
    parser.add_argument("--unity", action="store_true")
    parser.add_argument("--seed", type=int, default=7)
    parser.add_argument("--flavors", action="store_true", help="sheet: only flavoured shore tiles + their base")
    return parser.parse_args(argv)


def kit_specs():
    return registry.resolve("group:" + KIT_GROUP)


def tile_codes():
    """asset_id -> (code, mesh_name, blend_path) for kit tiles and the existing river tiles."""
    tiles = {}
    for spec in kit_specs():
        code, _ = lake_kit.parse_mesh_name(spec.mesh_name)
        tiles[spec.asset_id] = (code, spec.mesh_name, spec.blend_path)
    for asset_id, code in RIVER_TILES.items():
        spec = registry.ASSETS[asset_id]
        tiles[asset_id] = (code, spec.mesh_name, spec.blend_path)
    return tiles


# ------------------------------------------------------------------------------------------------ check

def _edge_signature(obj, side):
    """Rim / band ground heights and foam/water rim points of one side, in side-local t."""
    mesh = obj.data
    rings = [0] * len(mesh.vertices)
    mesh.attributes[mesh_builder.RING_ATTRIBUTE].data.foreach_get("value", rings)
    half = hexgrid.TILE_RADIUS * 0.5
    rim, band, decor = [], [], []
    for vertex, ring in zip(mesh.vertices, rings):
        co = vertex.co
        if co.z <= edge_sockets.SKIRT_TOP_THRESHOLD:
            continue
        t, inset = edge_sockets.side_local(co, side)
        if abs(t) > half + 1e-4:
            continue
        if ring == hexgrid.SUBDIVISIONS and abs(inset) < 1e-4:
            rim.append((round(t, 3), round(co.z, 3)))
        elif ring == hexgrid.SUBDIVISIONS - 1 and abs(t) < half - 0.5 and inset < 1.5:
            band.append((round(t, 3), round(inset, 3), round(co.z, 3)))
        elif ring == mesh_builder.NOT_GROUND_RING and abs(inset) < 1e-4 and abs(co.z - edge_sockets.FOAM_LEVEL) < 1e-4:
            decor.append(round(t, 3))
    return sorted(rim), sorted(band), sorted(decor)


def _mirror(signature):
    rim, band, decor = signature
    return (sorted((-t, z) for t, z in rim), sorted((-t, i, z) for t, i, z in band), sorted(-t for t in decor))


def _close(a, b):
    if len(a) != len(b):
        return False
    for x, y in zip(a, b):
        x = x if isinstance(x, tuple) else (x,)
        y = y if isinstance(y, tuple) else (y,)
        if any(abs(p - q) > TOLERANCE for p, q in zip(x, y)):
            return False
    return True


def _sig_equal(a, b):
    return all(_close(x, y) for x, y in zip(a, b))


def edge_key(code, side):
    """(kind, water corner at +t, water corner at -t) of a side."""
    kind = code[side]
    if kind != lake_kit.LAKE:
        return (kind, False, False)
    return (kind, lake_kit.corner_water(code, side, 1), lake_kit.corner_water(code, side, -1))


def command_check():
    tiles = tile_codes()
    signatures = {}
    for asset_id, (code, mesh_name, blend_path) in tiles.items():
        bpy.ops.wm.open_mainfile(filepath=blend_path)
        obj = bpy.data.objects[mesh_name]
        for side in range(hexgrid.SIDE_COUNT):
            signatures[(asset_id, side)] = (edge_key(code, side), _edge_signature(obj, side))
    failures = []
    pairs = 0
    items = list(signatures.items())
    for (id_a, side_a), (key_a, sig_a) in items:
        for (id_b, side_b), (key_b, sig_b) in items:
            kind_a, plus_a, minus_a = key_a
            kind_b, plus_b, minus_b = key_b
            if kind_a != kind_b or kind_a == lake_kit.LAND and (id_a, side_a) > (id_b, side_b):
                continue
            if kind_a == lake_kit.LAKE and not (plus_a == minus_b and minus_a == plus_b):
                continue
            if kind_a == lake_kit.LAND:
                # land edges only need flat ground; compare rim + band, ignore decor
                ok = _close(sig_a[0], _mirror(sig_b)[0]) and _close(sig_a[1], _mirror(sig_b)[1])
            else:
                ok = _sig_equal(sig_a, _mirror(sig_b))
            pairs += 1
            if not ok:
                failures.append((id_a, side_a, id_b, side_b, kind_a))
    print(f"[lake-kit] checked {pairs} edge pairs across {len(tiles)} tiles: {len(failures)} mismatches")
    print(f"[lake-kit] tiles involved: {sorted({f[0] for f in failures} | {f[2] for f in failures})}")
    for failure in failures[:3]:
        id_a, side_a, id_b, side_b, kind = failure
        print(f"[lake-kit]   MISMATCH {kind}: {id_a} side {side_a} <-> {id_b} side {side_b}")
        print(f"[lake-kit]      a={signatures[(id_a, side_a)][1]}")
        print(f"[lake-kit]      b={_mirror(signatures[(id_b, side_b)][1])}")
    return not failures


# ------------------------------------------------------------------------------------------------ manifest

def build_manifest():
    """Every reachable edge code -> canonical mesh + Unity yaw steps (+ every valid alternative)."""
    from itertools import product

    variants = {}
    for spec in kit_specs():
        code, _ = lake_kit.parse_mesh_name(spec.mesh_name)
        variants.setdefault(code, []).append(spec.mesh_name)
    variants.setdefault("LLLLLL", []).extend(["SM_Tile_Lake_A", "SM_Tile_Lake_B"])
    variants["RLLLLL"] = ["SM_Tile_River_Source"]
    extra = {"RLLRLL": ["SM_Tile_River_Straight"], "RLRLLL": ["SM_Tile_River_Bend"]}

    def resolve(code):
        canonical = lake_kit.canonical(code)
        if canonical in variants or canonical in extra:
            return canonical, code
        # Fallback: keep the first river inlet, turn the others into land.
        if lake_kit.LAKE in code or code.count(lake_kit.RIVER) <= 1:
            first = code.index(lake_kit.RIVER)
            reduced = "".join(c if (c != lake_kit.RIVER or k == first) else lake_kit.LAND for k, c in enumerate(code))
            return resolve(reduced)
        return None, code

    lake_entries = {}
    for letters in product("LWR", repeat=hexgrid.SIDE_COUNT):
        code = "".join(letters)
        if lake_kit.LAKE not in code and code.count(lake_kit.RIVER) >= 2:
            continue  # river tiles are fixed tiles, not lake tiles
        canonical, used = resolve(code)
        if canonical is None:
            continue
        reduced = used if lake_kit.canonical(used) == canonical else code
        meshes = variants.get(canonical, []) + extra.get(canonical, [])
        lake_entries[code] = {
            "meshes": meshes,
            "weights": [variant_weight(name) for name in meshes],
            "canonical": canonical,
            "yawSteps": lake_lookup_yaws(canonical, reduced),
            "exact": canonical == lake_kit.canonical(code),
        }
    river_entries = {}
    for code, names in list(extra.items()) + [(c, variants[c]) for c in variants if c.count("R") >= 2 and "W" not in c]:
        river_entries[code] = {"meshes": names, "canonical": code}
    return {
        "description": ("Lake kit lookup. Key = edge code of a lake tile in world space: one letter per side, side 0 = "
                        "Unity -Z, then clockwise seen from above (the FBX maps Blender (x, y, z) to Unity (x, z, y)). L = land, W = neighbour is also a lake tile, "
                        "R = neighbour is a river tile with a socket on this edge. Spawn one of 'meshes' with "
                        "localEulerAngles.y = 60 * yawSteps[i] (any listed step works; pick randomly for variety). Pick the mesh "
                        "with the matching 'weights' (plain tile 4, islands 2, other alternates 1). "
                        "'exact' is false when extra river inlets were dropped to the nearest available mesh."),
        "sideOrder": "0=-Z (S), 1=SW, 2=NW, 3=+Z (N), 4=NE, 5=SE (tile-local; Unity yaw 0)",
        "rotationRule": "local side k ends up on world side (k + yawSteps) % 6 for a +60*yawSteps degree yaw",
        "lakeTiles": lake_entries,
        "riverTiles": river_entries,
    }


BASE_WEIGHT = 4
FLAVOR_WEIGHT = 1
LEGACY_WEIGHT = 1
ISLAND_WEIGHT = 2  # islands break up big open lakes, so they come up more often than the other accents
ISLAND_FLAVORS = ("Island", "Isles")


def variant_weight(mesh_name):
    """Spawn weight: the plain kit tile dominates, flavoured alternates and the older Lake_A/B are accents."""
    if mesh_name in ("SM_Tile_Lake_A", "SM_Tile_Lake_B"):
        return LEGACY_WEIGHT
    try:
        flavor = lake_kit.parse_mesh_name(mesh_name)[1]
        if flavor in ISLAND_FLAVORS:
            return ISLAND_WEIGHT
        return FLAVOR_WEIGHT if flavor else BASE_WEIGHT
    except ValueError:
        return BASE_WEIGHT


def lake_lookup_yaws(canonical, world_code):
    return lake_kit.code_rotations(canonical, world_code)


def command_manifest(unity):
    manifest = build_manifest()
    targets = [os.path.join(paths.ensure_dir(OUT_DIR), MANIFEST_NAME)]
    if unity:
        targets.append(os.path.join(paths.UNITY_ART_DIR, "Environment", "Tiles", "LakeKit", MANIFEST_NAME))
    for target in targets:
        paths.ensure_dir(os.path.dirname(target))
        with open(target, "w") as handle:
            json.dump(manifest, handle, indent=1, sort_keys=True)
        print(f"[lake-kit] manifest written: {target} ({len(manifest['lakeTiles'])} lake codes)")
    return True


# ------------------------------------------------------------------------------------------------ renders

def _load(asset_ids):
    tiles = tile_codes()
    extra = {"tile.base": None}
    sources = {}
    for asset_id in asset_ids:
        if asset_id in tiles:
            _, mesh_name, blend_path = tiles[asset_id]
        else:
            spec = registry.ASSETS[asset_id]
            mesh_name, blend_path = spec.mesh_name, spec.blend_path
        obj = preview.append_asset(blend_path, mesh_name)
        obj.hide_render = True
        obj.location = (0.0, 0.0, -500.0)
        sources[asset_id] = obj
    del extra
    return sources


def _label(text, location):
    curve = bpy.data.curves.new(f"Label_{text}", type="FONT")
    curve.body = text
    curve.size = LABEL_SIZE
    curve.align_x = "CENTER"
    label = bpy.data.objects.new(f"Label_{text}", curve)
    bpy.context.scene.collection.objects.link(label)
    label.location = location
    label.rotation_euler = (0.0, 0.0, math.pi)
    material = bpy.data.materials.new("LabelInk")
    material.use_nodes = True
    material.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.05, 0.05, 0.06, 1.0)
    curve.materials.append(material)
    return label


def command_sheet(flavors_only=False):
    preview.reset_scene()
    specs = kit_specs()
    if flavors_only:
        flavored = {lake_kit.parse_mesh_name(s.mesh_name)[0] for s in specs if lake_kit.parse_mesh_name(s.mesh_name)[1]}
        specs = sorted([s for s in specs if lake_kit.parse_mesh_name(s.mesh_name)[0] in flavored
                        and lake_kit.parse_mesh_name(s.mesh_name)[0] in flavored],
                       key=lambda s: (-s.mesh_name.count("W"), s.mesh_name.split("_")[3], s.mesh_name))
    sources = _load([spec.asset_id for spec in specs])
    columns = FLAVOR_SHEET_COLUMNS if flavors_only else SHEET_COLUMNS
    slots = []
    for spec in specs:
        if flavors_only and slots and lake_kit.parse_mesh_name(spec.mesh_name)[0] != \
                lake_kit.parse_mesh_name(slots[-1].mesh_name)[0]:
            slots += [None] * (-len(slots) % columns)
        slots.append(spec)
    rows = math.ceil(len(slots) / columns)
    for index, spec in enumerate(slots):
        if spec is None:
            continue
        row, column = divmod(index, columns)
        location = Vector((-(column - (columns - 1) / 2) * SHEET_SPACING,
                           (row - (rows - 1) / 2) * SHEET_SPACING, 0.0))
        preview.add_instance(sources[spec.asset_id], location, 0)
        code, flavor = lake_kit.parse_mesh_name(spec.mesh_name)
        _label(code + (f" {flavor}" if flavor else ""), location + Vector((0.0, -hexgrid.APOTHEM - 1.9, 0.0)))
    width = columns * SHEET_SPACING
    height = rows * SHEET_SPACING
    # Blender's ortho scale spans the longer render side: landscape -> width, portrait -> height.
    scale = max(height, width * 1.5) if flavors_only else max(width, height * 1.6)
    camera = preview.top_camera("CamSheet", (0.0, 0.0, 0.0), scale * 1.02)
    out = os.path.join(paths.ensure_dir(OUT_DIR), "flavor_sheet.png" if flavors_only else "kit_sheet.png")
    preview.render(camera, out, size=(1600, 2400) if flavors_only else (2400, 1500))
    print(f"[lake-kit] sheet written: {out}")
    return True


def _axial_neighbor(cell, side):
    """Axial neighbour across a side (side 0 = Blender -Y)."""
    center = hexgrid.axial_center(*cell) + hexgrid.neighbor_center(side)
    q = round(center.x / (1.5 * hexgrid.TILE_RADIUS))
    r = round(center.y / (hexgrid.SQRT3 * hexgrid.TILE_RADIUS) - q * 0.5)
    return (q, r)


def _random_map(rng, radius):
    cells = [(q, r) for q in range(-radius, radius + 1) for r in range(-radius, radius + 1)
             if max(abs(q), abs(r), abs(q + r)) <= radius]
    cell_set = set(cells)
    lake = set()
    seeds = rng.sample(cells, 2)
    for start in seeds:
        frontier = [start]
        target = rng.randint(5, 10)
        grown = 0
        while frontier and grown < target:
            cell = frontier.pop(rng.randrange(len(frontier)))
            if cell in lake or cell not in cell_set:
                continue
            lake.add(cell)
            grown += 1
            for side in range(hexgrid.SIDE_COUNT):
                frontier.append(_axial_neighbor(cell, side))
    # One river: a random walk from a lake shore cell outward, never touching the lake again.
    river_cells = []  # (cell, entry side toward previous, exit side toward next)
    shore = [(c, s) for c in sorted(lake) for s in range(6)
             if _axial_neighbor(c, s) in cell_set and _axial_neighbor(c, s) not in lake]
    rng.shuffle(shore)
    for lake_cell, side in shore:
        path, previous_side = [], (side + 3) % 6
        cell = _axial_neighbor(lake_cell, side)
        used = set(lake)
        ok = True
        for step in range(rng.randint(3, 5)):
            if cell not in cell_set or cell in used:
                ok = False
                break
            near_lake = sum(1 for s in range(6) if _axial_neighbor(cell, s) in lake)
            if step > 0 and near_lake:
                ok = False
                break
            used.add(cell)
            options = [d for d in range(6) if d != previous_side
                       and (d - previous_side) % 6 in (2, 3, 4)
                       and _axial_neighbor(cell, d) not in used and _axial_neighbor(cell, d) in cell_set]
            if not options:
                path.append((cell, previous_side, None))
                break
            nxt = rng.choice(options)
            path.append((cell, previous_side, nxt))
            previous_side = (nxt + 3) % 6
            cell = _axial_neighbor(cell, nxt)
        if ok and len(path) >= 3:
            last_cell, entry, _ = path[-1]
            path[-1] = (last_cell, entry, None)
            river_cells = path
            break
    return cells, lake, river_cells


def _code_for_lake(cell, lake, river_sockets):
    letters = []
    for side in range(hexgrid.SIDE_COUNT):
        neighbor = _axial_neighbor(cell, side)
        if neighbor in lake:
            letters.append(lake_kit.LAKE)
        elif river_sockets.get(neighbor) is not None and (side + 3) % 6 in river_sockets[neighbor]:
            letters.append(lake_kit.RIVER)
        else:
            letters.append(lake_kit.LAND)
    return "".join(letters)


def _blender_rotation(yaw_steps):
    """Blender CCW rotation steps equivalent to a Unity yaw (local k -> world k + yaw)."""
    return (-yaw_steps) % hexgrid.SIDE_COUNT


def command_map(seed):
    manifest = build_manifest()
    mesh_to_asset = {}
    for asset_id, (_, mesh_name, _) in tile_codes().items():
        mesh_to_asset[mesh_name] = asset_id
    mesh_to_asset["SM_Tile_Lake_A"] = "tile.lake_a"
    mesh_to_asset["SM_Tile_Lake_B"] = "tile.lake_b"
    fill_pool = ["tile.base"] * 6 + ["tile.forest_a", "tile.orchard_a", "tile.farm_a", "tile.cornfield_a",
                                     "tile.hills_a", "tile.village_a", "tile.pineforest_a"]
    fill_pool = [a for a in fill_pool if a in registry.ASSETS]
    outputs = []
    for variant in range(3):
        rng = random.Random(seed * 101 + variant)
        cells, lake, river_cells = _random_map(rng, 4)
        river_sockets = {}
        placements = []  # (asset_id, cell, blender rotation)
        for cell, entry, exit_side in river_cells:
            sockets = [entry] + ([exit_side] if exit_side is not None else [])
            river_sockets[cell] = sockets
            world = ["L"] * 6
            for s in sockets:
                world[s] = "R"
            world = "".join(world)
            entry_info = manifest["riverTiles"] if len(sockets) == 2 else None
            if len(sockets) == 1:
                names, canonical = ["SM_Tile_River_Source"], "RLLLLL"
            else:
                canonical = lake_kit.canonical(world)
                names = entry_info[canonical]["meshes"]
            yaw = lake_kit.code_rotations(canonical, world)[0]
            placements.append((mesh_to_asset[names[0]], cell, _blender_rotation(yaw)))
        for cell in sorted(lake):
            code = _code_for_lake(cell, lake, river_sockets)
            entry = manifest["lakeTiles"][code]
            names = entry["meshes"]
            name = rng.choices(names, weights=entry["weights"])[0]
            yaw = rng.choice(entry["yawSteps"])
            placements.append((mesh_to_asset[name], cell, _blender_rotation(yaw)))
        taken = {cell for _, cell, _ in placements}
        for cell in cells:
            if cell not in taken:
                placements.append((rng.choice(fill_pool), cell, rng.randrange(6)))

        preview.reset_scene()
        sources = _load(sorted({asset_id for asset_id, _, _ in placements}))
        for asset_id, cell, rotation in placements:
            preview.add_instance(sources[asset_id], hexgrid.axial_center(*cell), rotation)
        lake_center = sum((hexgrid.axial_center(*c) for c in lake), Vector((0.0, 0.0, 0.0))) / max(1, len(lake))
        out_dir = paths.ensure_dir(OUT_DIR)
        panels = [
            preview.render(preview.top_camera("CamTop", (0.0, 0.0, 0.0), 150.0), os.path.join(out_dir, f"_m{variant}a.png")),
            preview.render(preview.game_camera("CamGame", lake_center, 95.0), os.path.join(out_dir, f"_m{variant}b.png")),
        ]
        outputs.append(preview.stitch(panels, os.path.join(out_dir, f"lake_map_{variant}.png"), columns=2))
        codes = sorted(_code_for_lake(c, lake, river_sockets) for c in lake)
        print(f"[lake-kit] map {variant}: {len(lake)} lake cells, river {len(river_cells)} cells, codes {codes}")
    return True


UNITY_TILE_DIR = "Assets/_Project/Art/Environment/Tiles"
LAYOUT_FILL = ["SM_Tile_Forest_A", "SM_Tile_Forest_B", "SM_Tile_PineForest_A", "SM_Tile_PineForest_B",
               "SM_Tile_Orchard_A", "SM_Tile_Farm_A", "SM_Tile_Cornfield_A", "SM_Tile_Hills_A", "SM_Tile_Hills_B",
               "SM_Tile_PumpkinPatch_A", "SM_Tile_Village_A"]
# Local socket order of the fixed river meshes: their water flows socket[0] -> socket[1].
RIVER_FLOW_SOCKETS = {"SM_Tile_River_Straight": (0, 3), "SM_Tile_River_Bend": (0, 2)}


def _unity_fbx(mesh_name):
    sub = "LakeKit/" if mesh_name.startswith("SM_Tile_Lake_") and mesh_name not in ("SM_Tile_Lake_A", "SM_Tile_Lake_B") \
        or mesh_name in ("SM_Tile_River_RRLLLL", "SM_Tile_River_RRLRLL", "SM_Tile_River_RLRLRL") else ""
    return f"{UNITY_TILE_DIR}/{sub}{mesh_name}.fbx"


def command_layout(seed, radius=3, min_lake=12):
    """Example map for Unity: JSON placements (FBX, Unity position, yaw, river flow sign) on stdout + file.

    Rivers flow from their source tile toward the lake; `flowSign` is the per-renderer _FlowSign that makes a
    fixed river mesh agree with that direction.
    """
    manifest = build_manifest()
    for attempt in range(500):
        rng = random.Random(seed * 1009 + attempt)
        cells, lake, river_cells = _random_map(rng, radius)
        if len(lake) >= min_lake and len(river_cells) >= 3:
            break
    river_sockets = {cell: [entry] + ([exit_side] if exit_side is not None else [])
                     for cell, entry, exit_side in river_cells}
    tiles = []

    def add(mesh, cell, yaw, flow_sign=1.0):
        center = hexgrid.axial_center(*cell)
        tiles.append({"mesh": mesh, "fbx": _unity_fbx(mesh), "position": [center.x, 0.0, center.y],
                      "yaw": 60.0 * yaw, "flowSign": flow_sign})

    for cell, entry, exit_side in river_cells:
        sockets = river_sockets[cell]
        world = ["L"] * 6
        for s in sockets:
            world[s] = "R"
        world = "".join(world)
        if len(sockets) == 1:
            mesh, canonical = "SM_Tile_River_Source", "RLLLLL"
        else:
            canonical = lake_kit.canonical(world)
            mesh = manifest["riverTiles"][canonical]["meshes"][0]
        yaw = rng.choice(lake_kit.code_rotations(canonical, world))
        sign = 1.0
        if mesh in RIVER_FLOW_SOCKETS:
            # entry faces the lake (downstream), exit faces the source (upstream).
            upstream_local = RIVER_FLOW_SOCKETS[mesh][0]
            sign = 1.0 if (upstream_local + yaw) % 6 == exit_side else -1.0
        add(mesh, cell, yaw, sign)
    for cell in sorted(lake):
        entry = manifest["lakeTiles"][_code_for_lake(cell, lake, river_sockets)]
        name = rng.choices(entry["meshes"], weights=entry["weights"])[0]
        add(name, cell, rng.choice(entry["yawSteps"]))
    taken = set(lake) | set(river_sockets)
    for cell in cells:
        if cell not in taken:
            add(rng.choice(LAYOUT_FILL), cell, rng.randrange(6))
    lake_center = sum((hexgrid.axial_center(*c) for c in lake), Vector((0.0, 0.0, 0.0))) / max(1, len(lake))
    layout = {"seed": seed, "lakeCenter": [lake_center.x, 0.0, lake_center.y], "tiles": tiles}
    out = os.path.join(paths.ensure_dir(OUT_DIR), "example_layout.json")
    with open(out, "w") as handle:
        json.dump(layout, handle, indent=1)
    print(f"[lake-kit] layout written: {out} ({len(lake)} lake, {len(river_cells)} river, {len(tiles)} tiles)")
    return True


def command_closeup():
    """Three mutually adjacent lake tiles + a river inlet, with seam close-ups at the water and land corners."""
    manifest = build_manifest()
    mesh_to_asset = {mesh_name: asset_id for asset_id, (_, mesh_name, _) in tile_codes().items()}
    center = (0, 0)
    lake = {center, _axial_neighbor(center, 0), _axial_neighbor(center, 1)}
    river_cell = _axial_neighbor(center, 3)
    river_sockets = {river_cell: [0, 3]}
    placements = []
    for cell in sorted(lake):
        code = _code_for_lake(cell, lake, river_sockets)
        entry = manifest["lakeTiles"][code]
        placements.append((mesh_to_asset[entry["meshes"][0]], cell, _blender_rotation(entry["yawSteps"][0])))
        print(f"[lake-kit] closeup {cell}: {code} -> {entry['meshes'][0]} yaw {entry['yawSteps'][0]}")
    placements.append(("tile.river_straight", river_cell, 0))
    for side in range(6):
        for cell in list({c for c, in [(center,)]} | lake):
            neighbor = _axial_neighbor(cell, side)
            if neighbor not in lake and neighbor != river_cell and all(p[1] != neighbor for p in placements):
                placements.append(("tile.base", neighbor, 0))
    preview.reset_scene()
    sources = _load(sorted({a for a, _, _ in placements}))
    for asset_id, cell, rotation in placements:
        preview.add_instance(sources[asset_id], hexgrid.axial_center(*cell), rotation)
    water_corner = hexgrid.corner(5) if False else (hexgrid.side_midpoint(0) + hexgrid.side_midpoint(1)).normalized() * hexgrid.TILE_RADIUS
    land_corner = (hexgrid.side_midpoint(1) + hexgrid.side_midpoint(2)).normalized() * hexgrid.TILE_RADIUS
    out_dir = paths.ensure_dir(OUT_DIR)
    cams = [
        preview.game_camera("CamGame", water_corner * 0.5, 55.0),
        preview.make_camera("CamWater", water_corner + Vector((9.0, 9.0, 6.0)), water_corner, fov_deg=50.0),
        preview.make_camera("CamLand", land_corner + Vector((-8.0, 7.0, 4.0)), land_corner, fov_deg=50.0),
        preview.make_camera("CamRiver", hexgrid.side_midpoint(3) + Vector((7.0, -6.0, 4.0)), hexgrid.side_midpoint(3), fov_deg=50.0),
    ]
    panels = [preview.render(c, os.path.join(out_dir, f"_cu{i}.png")) for i, c in enumerate(cams)]
    preview.stitch(panels, os.path.join(out_dir, "closeup_seams.png"), columns=2)
    return True


def main():
    args = parse_arguments()
    if args.command == "check":
        ok = command_check()
    elif args.command == "manifest":
        ok = command_manifest(args.unity)
    elif args.command == "sheet":
        ok = command_sheet(args.flavors)
    elif args.command == "closeup":
        ok = command_closeup()
    elif args.command == "layout":
        ok = command_layout(args.seed)
    else:
        ok = command_map(args.seed)
    if not ok:
        sys.exit(1)


main()
