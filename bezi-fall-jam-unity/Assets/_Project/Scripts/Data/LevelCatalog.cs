using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Everything the level generator may place. Add a new asset to one of these lists to use it.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Level Catalog", fileName = "LevelCatalog")]
    public class LevelCatalog : ScriptableObject
    {
        public List<HazardDefinition> hazards = new List<HazardDefinition>();
        public List<CollectableDefinition> collectables = new List<CollectableDefinition>();
        public List<EncounterPattern> patterns = new List<EncounterPattern>();
        [Tooltip("Lake kit, rivers, mountains and towns the terrain planner builds the ground from. Empty = plain land patches.")]
        public TerrainKit terrain;

        [Tooltip("Placed once per LegSettings.hunterLevel pip, outside patterns and filler. Flying above the Low band is the dodge.")]
        public HazardDefinition hunter;
    }
}
