"""Character assets (WS4 owner)."""
from registry import CHARACTER_TRIANGLE_BUDGET, AssetSpec

GOOSE_CATEGORY = "Characters/Goose"
GOOSE_SEED = 5001
ANGEL_CATEGORY = "Characters/Angel"
ANGEL_MODULE = "characters.angel"

ASSETS = [
    AssetSpec("character.goose", "SK_Goose", "characters.goose", GOOSE_CATEGORY, "character",
              CHARACTER_TRIANGLE_BUDGET, GOOSE_SEED, animated=True),
    AssetSpec("character.angel_body", "SM_Angel_Body", ANGEL_MODULE, ANGEL_CATEGORY, "prop",
              CHARACTER_TRIANGLE_BUDGET, 5101),
    AssetSpec("character.angel_wing", "SM_Angel_Wing", ANGEL_MODULE, ANGEL_CATEGORY, "prop",
              CHARACTER_TRIANGLE_BUDGET, 5102),
]

GROUPS = {
    "characters": ["character.goose"],
    "angel": ["character.angel_body", "character.angel_wing"],
}
