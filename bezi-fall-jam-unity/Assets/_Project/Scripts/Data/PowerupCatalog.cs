using System.Collections.Generic;
using FallIsLife.Core;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Everything sold at the night store, plus how many feathers (store currency) a leg pays out.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Powerups/Powerup Catalog", fileName = "PowerupCatalog")]
    public class PowerupCatalog : ScriptableObject
    {
        public BoostPowerupDefinition boost;
        public GatherPowerupDefinition gather;

        [Header("Feathers (store currency)")]
        public int startingFeathers;
        [Tooltip("Feathers per goose that lands at the lake.")]
        public int feathersPerGooseArrived = 2;
        [Tooltip("Feathers per snack eaten on the leg.")]
        public int feathersPerSnack = 1;

        /// <summary>Every powerup in store order (null slots skipped).</summary>
        public IEnumerable<PowerupDefinition> All
        {
            get
            {
                if (boost != null)
                {
                    yield return boost;
                }
                if (gather != null)
                {
                    yield return gather;
                }
            }
        }

        /// <summary>Returns the definition for a powerup type, or null when it is not in the catalog.</summary>
        public PowerupDefinition Get(PowerupType type)
        {
            switch (type)
            {
                case PowerupType.Boost: return boost;
                case PowerupType.Gather: return gather;
                default: return null;
            }
        }

        /// <summary>Feathers paid out for a completed leg (nothing if the flock was lost).</summary>
        public int CalculateLegReward(LegResult result)
        {
            if (!result.Arrived)
            {
                return 0;
            }
            return result.geeseAtEnd * feathersPerGooseArrived + result.snacksEaten * feathersPerSnack;
        }
    }
}
