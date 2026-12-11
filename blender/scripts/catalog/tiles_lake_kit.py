"""Lake kit: neighbour-adaptive lake tiles (open lake edges W, river inlets R, land L) and river junctions.

One mesh per rotation-unique edge code (see tiles/lake_kit.py). Codes covered:
  * every L/W combination (14)
  * flavoured alternates (same edges, different coast + feature) of the shore pieces that make up ~85% of a
    lake's tiles, so lake corners and shores don't repeat
  * every lake combination with exactly one river inlet (lake codes with 2+ inlets fall back to one inlet)
  * river junctions without a lake: sharp bend, fork, Y
"""
from itertools import product

from registry import TILE_TRIANGLE_BUDGET, AssetSpec

CATEGORY = "Environment/Tiles/LakeKit"
MODULE = "tiles.lake_kit"
SEED_BASE = 3600
SIDES = 6
RIVER_JUNCTIONS = ("RRLLLL", "RRLRLL", "RLRLRL")
# Share of lake tiles in random lake blobs: WWWLLL 21%, WWWWLL 20%, WWLLLL 17%, WWWWWL 13%, WLLLLL 7%, WWWWWW 7%.
FLAVOR_VARIANTS = {
    "WWWLLL": ("Dock", "Point", "Marsh", "Island"),
    "WWWWLL": ("Dock", "Island", "Marsh", "Isles"),
    "WWLLLL": ("Dock", "Point", "Marsh"),
    "WWWWWL": ("Island", "Point", "Marsh", "Isles"),
    "WLLLLL": ("Dock", "Marsh"),
    "WWWWWW": ("Island", "Marsh", "Isles"),
    "WWWLWL": ("Island",),
    "WWLWWL": ("Island", "Isles"),
}


def _canonical(code):
    return max(code[k:] + code[:k] for k in range(SIDES))


def _codes():
    codes = set()
    for letters in product("LWR", repeat=SIDES):
        code = "".join(letters)
        rivers = code.count("R")
        if rivers == 0 or (rivers == 1 and "W" in code):
            codes.add(_canonical(code))
    codes.discard("RLLLLL")  # a pond with a single river is SM_Tile_River_Source
    return sorted(codes, key=lambda c: (c.count("R"), -c.count("W"), c), reverse=False)


def _mesh_name(code, flavor=""):
    prefix = "SM_Tile_Lake_" if ("W" in code or code.count("R") < 2) else "SM_Tile_River_"
    return prefix + code + (f"_{flavor}" if flavor else "")


def _spec(code, index, flavor=""):
    name = _mesh_name(code, flavor)
    asset_id = "tile.kit_" + code.lower() + (f"_{flavor.lower()}" if flavor else "")
    return AssetSpec(asset_id, name, MODULE, CATEGORY, "tile", TILE_TRIANGLE_BUDGET, SEED_BASE + index)


LAKE_CODES = _codes()
ASSETS = [_spec(code, index) for index, code in enumerate(LAKE_CODES)]
ASSETS += [_spec(code, 100 + 10 * index + k, flavor)
           for index, (code, flavors) in enumerate(FLAVOR_VARIANTS.items()) for k, flavor in enumerate(flavors)]
ASSETS += [_spec(code, 200 + index) for index, code in enumerate(RIVER_JUNCTIONS)]

GROUPS = {
    "lake_kit": [spec.asset_id for spec in ASSETS],
    "lake_kit_open": [spec.asset_id for spec in ASSETS if "R" not in spec.mesh_name.split("_")[3]],
    "lake_kit_flavors": [spec.asset_id for spec in ASSETS if len(spec.mesh_name.split("_")) > 4],
    "lake_kit_inlets": [spec.asset_id for spec in ASSETS
                        if "R" in spec.mesh_name.split("_")[3] and "W" in spec.mesh_name.split("_")[3]],
    "lake_kit_rivers": [spec.asset_id for spec in ASSETS if spec.mesh_name.startswith("SM_Tile_River_")],
    "lake_kit_smoke": ["tile.kit_llllll", "tile.kit_wlllll", "tile.kit_wwllll", "tile.kit_wwwwww",
                       "tile.kit_wwwlrl", "tile.kit_rrllll", "tile.kit_rlrlrl"],
}
