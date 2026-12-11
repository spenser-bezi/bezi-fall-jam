using System.Collections.Generic;
using FallIsLife.Core;
using FallIsLife.Data;

namespace FallIsLife.Flight
{
    /// <summary>The powerups the flock owns for this leg, built from the run's loadout. Locked powerups are null.</summary>
    public class FlightAbilities
    {
        private readonly List<FlightAbility> all = new List<FlightAbility>();

        public BoostAbility Boost { get; private set; }
        public GatherAbility Gather { get; private set; }

        /// <summary>Owned abilities in HUD order.</summary>
        public IReadOnlyList<FlightAbility> All => all;

        /// <summary>Creates the owned abilities. Either argument may be null (no powerups).</summary>
        public static FlightAbilities Create(PowerupCatalog catalog, PowerupLoadout loadout)
        {
            var abilities = new FlightAbilities();
            if (catalog == null || loadout == null)
            {
                return abilities;
            }

            int gatherLevel = loadout.GetLevel(PowerupType.Gather);
            if (catalog.gather != null && gatherLevel > 0)
            {
                abilities.Gather = new GatherAbility(catalog.gather, gatherLevel);
                abilities.all.Add(abilities.Gather);
            }
            int boostLevel = loadout.GetLevel(PowerupType.Boost);
            if (catalog.boost != null && boostLevel > 0)
            {
                abilities.Boost = new BoostAbility(catalog.boost, boostLevel);
                abilities.all.Add(abilities.Boost);
            }
            return abilities;
        }

        /// <summary>Advances every owned ability.</summary>
        public void Tick(float deltaTime)
        {
            foreach (FlightAbility ability in all)
            {
                ability.Tick(deltaTime);
            }
        }
    }
}
