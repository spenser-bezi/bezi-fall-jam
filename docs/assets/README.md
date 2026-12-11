# Asset inventory

Start here to find art assets and the context you need to use them: what each asset is, how it's set up (scale, pivot, footprint, sockets), how it plays, and a contact sheet to look at. This is written for artists and for agents.

Each asset family has three parts:

| Part | Path | What's in it |
|---|---|---|
| Guide | `docs/assets/<family>.md` | Intent, setup rules, gameplay notes and how to place the asset. Hand-written. |
| Manifest | `docs/assets/inventory/<group>.json` | One entry per asset: file paths, size, triangle count, pivot, sockets, hex footprint (Blender and Unity axial) and measured flight metrics. Generated. |
| Images | `docs/assets/images/<group>/` | One contact sheet per asset (`<mesh>.jpg`), plus any context renders. Generated. |

To learn about a family, read the guide first, then use the manifest for exact numbers. Don't copy numbers out of a guide by hand. Regenerate the manifest instead (see below).

## Families

| Family | Guide | Manifest | Assets |
|---|---|---|---|
| Large obstacles: mountains and skyscrapers | [obstacles-large.md](obstacles-large.md) | [inventory/obstacles_large.json](inventory/obstacles_large.json) | 12 |

Not documented here yet (see `blender/scripts/catalog/` and `docs/map-generation.md`): the hex tiles, the smaller obstacles (trees, steeple, windmill, power lines, balloons, plane, clouds), the snacks, and the goose rig.

## Shared conventions

These apply to every asset in the Blender pipeline (`blender/scripts/`).

- **Units:** meters. Blender is Z-up.
- **Axes:** the flock flies along Blender −Y, which exports as Unity +Z. Faces the flock sees first point toward Blender +Y. The documented mapping is Blender (x, y) → Unity (x, z) = (−x, −y). It hasn't been confirmed in-engine yet, so where an asset has sockets, trust the socket transforms.
- **Hex grid:** flat-top, radius 10 m (center to corner). Columns are 15 m apart and rows 17.32 m apart. Unity uses odd-q offset coordinates (`Scripts/World/HexGrid.cs`).
- **Flight envelope:** minimum altitude 4 m. The low band runs up to 12 m, the mid band up to 26 m, and the ceiling is 40 m. Goose wingspan is 2.5 m. The lateral bound is ±70 m.
- **Materials:** only `M_Palette_Fall` (the 256×256 palette atlas, one flat swatch per face), `M_Water` and `M_Glow`. Unity remaps them by name (`Art/Editor/ArtImportPostprocessor.cs`).
- **Trees (`props/trees.py`):** one flat albedo per tree. Canopy lumps and trunks are smooth-shaded (custom normals, imported by Unity). Ambient occlusion is baked per vertex as the UV position along that color's AO ramp in the atlas (`palette.ao_uv`, columns 10–14 of the strip rows), so it renders through stock URP Lit. After changing `AO_COLORS`, regenerate the atlas (`run.py -- palette`) and copy `blender/textures/T_Palette_Fall.png` into `Art/Materials/Palette/`.
- **Pivots:** `base` means the base center sits on z = 0 and the asset goes on top of a tile. `tile` means the asset replaces one or more hex tiles; see the large-obstacle guide.
- **Sockets:** empties named `SOCKET_*`, parented to the mesh, export with the FBX.
- **Colliders:** none. The Unity importer sets `addCollider = false`, so gameplay prefabs add their own.

## Regenerating

Run these from `blender/`. Blender 4.1 is on the PATH.

```sh
# 1. build + validate + export (FBX to the Unity art folder)
blender -b --factory-startup --python-exit-code 1 -P scripts/run.py -- all group:<group>
blender -b --factory-startup --python-exit-code 1 -P scripts/run.py -- export group:<group> --unity
# 2. contact sheets (written to blender/renders/, which is gitignored)
blender -b --factory-startup --python-exit-code 1 -P scripts/run.py -- preview group:<group>
# 3. publish the sheets + manifest into docs/assets/
blender -b --factory-startup --python-exit-code 1 -P scripts/tools_inventory.py -- group:<group> [--image renders/<extra>.png]
```

`tools_inventory.py` works for any registry group or asset id. To add a family, catalog its assets in `blender/scripts/catalog/`, run the steps above, write `docs/assets/<family>.md`, and add a row to the table above.

## Reading a contact sheet

Each sheet has six panels:

| Top row | | |
|---|---|---|
| Gameplay camera (50° pitch, trailing the flock) | Front ortho, as the approaching flock sees it | Side ortho |

| Bottom row | | |
|---|---|---|
| Top ortho (Unity +Z points up the image) | Hero 3/4 view | Clay wireframe |

The cyan marker is a goose at true scale (2.5 m wingspan). On ground assets, the colored lines are the altitude bands: green 4 m (floor), yellow 12 m, orange 26 m and red 40 m (ceiling).
