using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Named leg condition in the Pacific Drive style (GDD §7).</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Route Trait", fileName = "Trait_")]
    public class RouteTraitData : ScriptableObject
    {
        public string displayName;
        [TextArea] public string description;
        public Sprite icon;
        [Tooltip("Boosts hazards, collectables and patterns carrying these tags. Boosted hazards can appear below their min difficulty.")]
        public List<TagMultiplier> tagMultipliers = new List<TagMultiplier>();
        [Min(0f)] public float snackMultiplier = 1f;
        [Tooltip("Extra tailwind (m/s) while in the High band.")]
        [Min(0f)] public float jetStreamBonus;
        public bool enableFog;
        [Tooltip("Added to the leg's hazard pips (e.g. -1 for Calm Skies).")]
        public int hazardDelta;
        [Tooltip("Geese that join overnight at this lake.")]
        [Min(0)] public int recruitsBonus;

        /// <summary>Returns the product of this trait's multipliers for every listed tag (1 when none match).</summary>
        public float GetTagMultiplier(IReadOnlyList<SpawnTag> tags)
        {
            float multiplier = 1f;
            if (tags == null)
            {
                return multiplier;
            }
            foreach (TagMultiplier entry in tagMultipliers)
            {
                if (entry.tag == null)
                {
                    continue;
                }
                foreach (SpawnTag tag in tags)
                {
                    if (tag == entry.tag)
                    {
                        multiplier *= entry.multiplier;
                        break;
                    }
                }
            }
            return multiplier;
        }
    }
}
