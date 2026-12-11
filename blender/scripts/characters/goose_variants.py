"""Goose plumage variants: copies of the Unity palette atlas with only the goose swatches recolored.

blender -b --factory-startup --python-exit-code 1 -P scripts/characters/goose_variants.py

Reads the palette texture Unity uses (it may hold palette tweaks that are newer than lib/palette.py), recolors the
GooseTaupe (back; LIGHT = breast and belly), GooseCharcoal (neck and head) and Chinstrap (cheeks, undertail) cells,
and writes T_Palette_Fall_Goose_<Variant>.png next to it. The Unity art importer gives every T_Palette_Fall* texture
in that folder the palette import settings; GooseLook.cs picks a variant per goose.
"""
import os
import sys

import bpy
import numpy as np

SCRIPTS_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
if SCRIPTS_DIR not in sys.path:
    sys.path.insert(0, SCRIPTS_DIR)

from lib import palette, paths  # noqa: E402

UNITY_PALETTE_DIR = os.path.join(paths.UNITY_ART_DIR, "Materials", "Palette")
SOURCE_ATLAS = os.path.join(UNITY_PALETTE_DIR, palette.ATLAS_NAME + ".png")

# name: (back taupe, breast taupe, neck charcoal, chinstrap white) as sRGB hex
VARIANTS = {
    "Dusky": ("6E6052", "978A7B", "222226", "EDEAE2"),    # darker all over, low contrast
    "Pale": ("A08E76", "DDD2C1", "34343A", "FBF9F3"),     # light back, cream breast
    "Russet": ("8E6A50", "C2A487", "2F2825", "F3ECE0"),   # warm brown, brownish neck
    "Ashy": ("7C7872", "B6B1AA", "2B2C31", "F4F4F2"),     # grey-brown, cool
    "Barred": ("5E4F42", "D8CCBB", "1F1F22", "FFFFFF"),   # dark back over a bright breast: strong contrast
}


def _fill(pixels, name, shade, rgb):
    column, row = palette.cell_of(name, shade)
    size = palette.CELL_SIZE
    pixels[row * size:(row + 1) * size, column * size:(column + 1) * size, :3] = rgb


def _write_variant(source_pixels, variant, colors):
    back, breast, neck, chin = (palette.hex_to_srgb(code) for code in colors)
    pixels = source_pixels.copy()
    for shade in range(palette.SHADES_PER_COLOR):
        taupe = breast if shade == palette.SHADE_LIGHT else palette.shade_srgb(back, shade)
        _fill(pixels, "GooseTaupe", shade, taupe)
        _fill(pixels, "GooseCharcoal", shade, palette.shade_srgb(neck, shade))
        _fill(pixels, "Chinstrap", shade, palette.shade_srgb(chin, shade))

    size = pixels.shape[0]
    image = bpy.data.images.new(f"{palette.ATLAS_NAME}_Goose_{variant}", size, size, alpha=True)
    image.pixels.foreach_set(pixels[::-1].ravel())  # Blender stores the bottom row first
    output_path = os.path.join(UNITY_PALETTE_DIR, f"{palette.ATLAS_NAME}_Goose_{variant}.png")
    image.filepath_raw = output_path
    image.file_format = "PNG"
    image.save()
    bpy.data.images.remove(image)
    print(f"[bezi-art] goose variant written: {output_path}")


def main():
    source = bpy.data.images.load(SOURCE_ATLAS)
    width, height = source.size
    pixels = np.empty(width * height * 4, dtype=np.float32)
    source.pixels.foreach_get(pixels)
    pixels = pixels.reshape(height, width, 4)[::-1]  # top row first, like palette.generate_atlas
    for variant, colors in VARIANTS.items():
        _write_variant(pixels, variant, colors)


main()
