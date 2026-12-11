"""Renders renders/landmarks_field.png: the large obstacles placed on a field of existing tiles, seen from the
gameplay camera, plus a top-down layout view. Needs the tiles and group:obstacles_large built first.

blender -b --factory-startup --python-exit-code 1 -P scripts/obstacles/tools_landmarks_scene.py
"""
import os
import random
import sys

SCRIPTS_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
if SCRIPTS_DIR not in sys.path:
    sys.path.insert(0, SCRIPTS_DIR)

from mathutils import Vector  # noqa: E402

import registry  # noqa: E402
from lib import hexgrid, paths  # noqa: E402
from lib import preview as preview_lib  # noqa: E402
from obstacles import preview_sheets  # noqa: E402

SEED = 4299
FIELD_Q = range(-5, 6)
FIELD_Y = (-95.0, 45.0)
FILLER_TILES = ("tile.base", "tile.forest_a", "tile.hills_a", "tile.farm_a", "tile.cornfield_a", "tile.pineforest_a",
                "tile.orchard_a", "tile.base", "tile.base")
# tile replacements: asset id, anchor (q, r), extra footprint hexes
TILE_LANDMARKS = (
    ("obstacle.mountain_ridge_arch", (0, 0), ((-1, 1), (1, 0))),
    ("obstacle.mountain_massif_7hex", (-4, 2), ((-4, 1), (-4, 3), (-3, 1), (-3, 2), (-5, 2), (-5, 3))),
    ("obstacle.mountain_massif_4hex", (3, 0), ((4, 0), (4, -1), (5, -1))),
    ("obstacle.mountain_range_6hex", (-1, -3), ((-2, -2), (-2, -3), (0, -3), (0, -4), (1, -4))),
)
# sit on a base tile: asset id, (q, r)
TOWERS = (
    ("obstacle.skyscraper_twin", (3, -5)),
    ("obstacle.skyscraper_cluster", (5, -6)),
    ("obstacle.skyscraper_tall", (-4, -2)),
    ("obstacle.skyscraper_deco", (-5, -2)),
    ("obstacle.skyscraper_block", (3, -3)),
)
GOOSE_SPOTS = ((0.0, 14.0, 9.0), (-1.2, 18.0, 9.5), (1.3, 18.5, 9.2), (-15.0, -26.0, 24.0))
FIELD_SIZE = (1920, 1080)
GAME_DISTANCE = 170.0
GAME_TARGET = Vector((0.0, -25.0, 10.0))
TOP_ORTHO = 150.0


def _source(asset_id):
    spec = registry.ASSETS[asset_id]
    obj = preview_sheets.append_root(spec.blend_path, spec.mesh_name)
    obj.hide_render = True
    return obj


def main():
    preview_lib.reset_scene()
    rng = random.Random(SEED)
    occupied = set()
    for asset_id, anchor, extra in TILE_LANDMARKS:
        preview_lib.add_instance(_source(asset_id), hexgrid.axial_center(*anchor), 0)
        occupied.add(anchor)
        occupied.update(extra)
    tower_tiles = {at for _, at in TOWERS}
    for asset_id, at in TOWERS:
        preview_lib.add_instance(_source(asset_id), hexgrid.axial_center(*at), 0)

    fillers = {asset_id: _source(asset_id) for asset_id in set(FILLER_TILES)}
    for q in FIELD_Q:
        for r in range(-20, 20):
            center = hexgrid.axial_center(q, r)
            if not FIELD_Y[0] <= center.y <= FIELD_Y[1] or (q, r) in occupied:
                continue
            asset_id = "tile.base" if (q, r) in tower_tiles else rng.choice(FILLER_TILES)
            preview_lib.add_instance(fillers[asset_id], center, rng.randrange(hexgrid.SIDE_COUNT))
    for location in GOOSE_SPOTS:
        preview_sheets.add_goose_marker(location)

    out_dir = paths.ensure_dir(paths.RENDERS_DIR)
    game = preview_lib.game_camera("CamField", GAME_TARGET, GAME_DISTANCE)
    preview_lib.render(game, os.path.join(out_dir, "landmarks_field.png"), size=FIELD_SIZE)
    top = preview_lib.top_camera("CamFieldTop", Vector((0.0, -25.0, 0.0)), TOP_ORTHO)
    preview_lib.render(top, os.path.join(out_dir, "landmarks_field_top.png"), size=FIELD_SIZE)
    print("[bezi-art] landmarks field written")


main()
