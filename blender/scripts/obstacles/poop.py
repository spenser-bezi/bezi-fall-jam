"""Goose droppings (cosmetic flight FX): SM_Poop_Drop, the falling teardrop, and SM_Poop_Splat, the ground splat.

Cartoon bird dropping: off-white with a dark core. Oversized (~0.5 m drop, ~1.5 m splat) so they read from the
gameplay camera like the snack pickups. Falling, landing and fading are gameplay code (GoosePoop.cs).
"""
import math
import random

from mathutils import Matrix

from lib import shapes
from obstacles import checks, common, preview_sheets
from obstacles.common import BASE, DARK, LIGHT

WHITE = "Chinstrap"
CORE = "Soil"
FX_NOTE = "cosmetic FX, falls from the flock to the ground"

DROP_SIDES = 8
DROP_PROFILE = ((0.0, -0.2), (0.14, -0.16), (0.19, -0.04), (0.16, 0.08), (0.08, 0.2), (0.0, 0.3))  # round bottom, tip up
DROP_CORE = (0.09, (0.15, -0.07, -0.05))  # radius, center (pokes out of the front)

SPLAT_SIDES = 11
SPLAT_RADIUS = 0.68
SPLAT_THICKNESS = 0.05
SPLAT_LOBE_JITTER = (0.65, 1.15)
SPLAT_CORE = (0.2, 0.4)                    # radius, squash
SPLAT_DROPLETS = 4
SPLAT_DROPLET_RADIUS = (0.06, 0.11)
SPLAT_DROPLET_DISTANCE = (0.85, 1.05)      # times SPLAT_RADIUS

RULES = {
    "SM_Poop_Drop": common.AssetRules(common.PIVOT_CENTER, (0.3, 0.8), band_note=FX_NOTE),
    "SM_Poop_Splat": common.AssetRules(common.PIVOT_BASE, (0.02, 0.3), band_note=FX_NOTE),
}


def _drop(builder, rng):
    body = common.lathe(DROP_PROFILE, DROP_SIDES)
    common.add(builder, body, WHITE, uv_for_face=common.shaded(rng, WHITE, (BASE, BASE, LIGHT, DARK)))
    radius, center = DROP_CORE
    common.add(builder, shapes.blob(6, 3, radius), CORE, matrix=Matrix.Translation(center),
               uv_for_face=common.shaded(rng, CORE, (BASE, DARK)))


def _splat(builder, rng):
    lobes = [rng.uniform(*SPLAT_LOBE_JITTER) for _ in range(SPLAT_SIDES)]
    disc = common.lathe(((SPLAT_RADIUS, 0.0), (SPLAT_RADIUS * 0.92, SPLAT_THICKNESS)), SPLAT_SIDES,
                        radius_scale=lambda k, ring: lobes[k])
    common.add(builder, disc, WHITE, uv_for_face=common.shaded(rng, WHITE, (BASE, BASE, LIGHT)))
    core_radius, squash = SPLAT_CORE
    common.add(builder, shapes.blob(6, 3, core_radius, squash=squash), CORE,
               matrix=Matrix.Translation((0.05, -0.03, SPLAT_THICKNESS)),
               uv_for_face=common.shaded(rng, CORE, (BASE, DARK)))
    for index in range(SPLAT_DROPLETS):
        angle = 2.0 * math.pi * (index + rng.uniform(0.0, 0.5)) / SPLAT_DROPLETS
        distance = SPLAT_RADIUS * rng.uniform(*SPLAT_DROPLET_DISTANCE)
        radius = rng.uniform(*SPLAT_DROPLET_RADIUS)
        droplet = shapes.blob(5, 3, radius, squash=0.5)
        common.add(builder, droplet, WHITE,
                   matrix=Matrix.Translation((math.cos(angle) * distance, math.sin(angle) * distance, radius * 0.5)))


BUILDERS = {"SM_Poop_Drop": _drop, "SM_Poop_Splat": _splat}


def build(spec, seed):
    """Builds one dropping mesh (chosen by spec.mesh_name) and returns its object."""
    rng = random.Random(seed)
    builder = common.new_builder()
    BUILDERS[spec.mesh_name](builder, rng)
    common.recenter(builder, keep_z=spec.mesh_name == "SM_Poop_Splat")
    return common.finish(builder, spec)


def validate(obj, spec):
    """Generic + obstacle checks (pivot, height, winding)."""
    return checks.validate_asset(obj, spec, RULES[spec.mesh_name])


def export(obj, spec, filepath):
    """Plain FBX export."""
    return checks.export_asset(obj, spec, RULES[spec.mesh_name], filepath)


def preview(spec, seed):
    """Auto-framed contact sheet."""
    return preview_sheets.contact_sheet(spec, RULES[spec.mesh_name])
