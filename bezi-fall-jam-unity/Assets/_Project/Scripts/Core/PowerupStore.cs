using FallIsLife.Data;

namespace FallIsLife.Core
{
    /// <summary>Why a powerup cannot be bought right now.</summary>
    public enum PurchaseBlock
    {
        None,
        MaxLevel,
        NotEnoughFeathers
    }

    /// <summary>Night store rules: the next level of a powerup costs feathers and stacks on the levels already owned.</summary>
    public static class PowerupStore
    {
        /// <summary>The level the next purchase would reach.</summary>
        public static int NextLevel(RunState run, PowerupDefinition definition) => run.Powerups.GetLevel(definition.Type) + 1;

        /// <summary>Feathers for the next level, or 0 when already maxed.</summary>
        public static int NextCost(RunState run, PowerupDefinition definition)
        {
            int next = NextLevel(run, definition);
            return next > definition.MaxLevel ? 0 : definition.GetCost(next);
        }

        /// <summary>Returns whether the next level can be bought and, if not, why.</summary>
        public static PurchaseBlock CheckPurchase(RunState run, PowerupDefinition definition)
        {
            if (NextLevel(run, definition) > definition.MaxLevel)
            {
                return PurchaseBlock.MaxLevel;
            }
            return run.Feathers >= NextCost(run, definition) ? PurchaseBlock.None : PurchaseBlock.NotEnoughFeathers;
        }

        /// <summary>Buys the next level if allowed: spends the feathers, adds the level, raises PowerupPurchased.</summary>
        public static bool TryPurchase(RunState run, PowerupDefinition definition)
        {
            if (run == null || definition == null || CheckPurchase(run, definition) != PurchaseBlock.None)
            {
                return false;
            }
            run.Feathers -= NextCost(run, definition);
            int level = run.Powerups.AddLevel(definition.Type);
            GameEvents.RaisePowerupPurchased(definition.Type, level);
            return true;
        }
    }
}
