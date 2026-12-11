"""Large obstacle landmarks: tile-replacing mountains and skyscrapers that sit on tiles. Seeds 4200-4299.

Built to make flight harder: most rise past the 40 m ceiling (steer around) and several leave narrow slots to thread.
"""
from registry import LANDMARK_TRIANGLE_BUDGET, AssetSpec

OBSTACLE_CATEGORY = "Environment/Obstacles"
MOUNTAIN_MODULE = "obstacles.mountains"
SKYSCRAPER_MODULE = "obstacles.skyscrapers"
MASSIF_MODULE = "obstacles.massifs"
KIND = "obstacle"


def _landmark(asset_id, mesh_name, module, seed):
    return AssetSpec(asset_id, mesh_name, module, OBSTACLE_CATEGORY, KIND, LANDMARK_TRIANGLE_BUDGET, seed)


ASSETS = [
    _landmark("obstacle.mountain_peak", "SM_Mountain_Peak", MOUNTAIN_MODULE, 4201),
    _landmark("obstacle.mountain_spires", "SM_Mountain_Spires", MOUNTAIN_MODULE, 4202),
    _landmark("obstacle.mountain_ridge_pass", "SM_Mountain_RidgePass", MOUNTAIN_MODULE, 4203),
    _landmark("obstacle.mountain_ridge_arch", "SM_Mountain_RidgeArch", MOUNTAIN_MODULE, 4203),
    _landmark("obstacle.mountain_massif_4hex", "SM_Mountain_Massif_4Hex", MASSIF_MODULE, 4204),
    _landmark("obstacle.mountain_range_6hex", "SM_Mountain_Range_6Hex", MASSIF_MODULE, 4205),
    _landmark("obstacle.mountain_massif_7hex", "SM_Mountain_Massif_7Hex", MASSIF_MODULE, 4206),
    _landmark("obstacle.skyscraper_tall", "SM_Skyscraper_Tall", SKYSCRAPER_MODULE, 4251),
    _landmark("obstacle.skyscraper_deco", "SM_Skyscraper_Deco", SKYSCRAPER_MODULE, 4252),
    _landmark("obstacle.skyscraper_block", "SM_Skyscraper_Block", SKYSCRAPER_MODULE, 4253),
    _landmark("obstacle.skyscraper_twin", "SM_Skyscraper_Twin", SKYSCRAPER_MODULE, 4254),
    _landmark("obstacle.skyscraper_cluster", "SM_Skyscraper_Cluster", SKYSCRAPER_MODULE, 4255),
]

GROUPS = {
    "obstacles_large": [spec.asset_id for spec in ASSETS],
    "mountains": [spec.asset_id for spec in ASSETS if spec.module in (MOUNTAIN_MODULE, MASSIF_MODULE)],
    "massifs": [spec.asset_id for spec in ASSETS if spec.module == MASSIF_MODULE],
    "skyscrapers": [spec.asset_id for spec in ASSETS if spec.module == SKYSCRAPER_MODULE],
}
