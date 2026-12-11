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

        [Tooltip("Placed once per LegSettings.hunterLevel pip, outside patterns and filler. Flying above the Low band is the dodge.")]
        public HazardDefinition hunter;
    }
}
