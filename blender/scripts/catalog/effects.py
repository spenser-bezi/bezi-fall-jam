"""Cosmetic flight effects. Seeds 6000-6099."""
from registry import PROP_TRIANGLE_BUDGET, AssetSpec

FX_CATEGORY = "Environment/Props"
FX_KIND = "prop"
POOP_MODULE = "obstacles.poop"

ASSETS = [
    AssetSpec("fx.poop_drop", "SM_Poop_Drop", POOP_MODULE, FX_CATEGORY, FX_KIND, PROP_TRIANGLE_BUDGET, 6001),
    AssetSpec("fx.poop_splat", "SM_Poop_Splat", POOP_MODULE, FX_CATEGORY, FX_KIND, PROP_TRIANGLE_BUDGET, 6002),
]

GROUPS = {
    "poop": [spec.asset_id for spec in ASSETS],
}
