using System.Collections.Generic;

namespace FallIsLife.Core
{
    /// <summary>The powerup levels owned this run. Level 0 means locked; every level bought stacks on the last.</summary>
    public class PowerupLoadout
    {
        private readonly Dictionary<PowerupType, int> levels = new Dictionary<PowerupType, int>();

        /// <summary>Returns the owned level of a powerup (0 = not owned).</summary>
        public int GetLevel(PowerupType type) => levels.TryGetValue(type, out int level) ? level : 0;

        /// <summary>True once at least one level of the powerup is owned.</summary>
        public bool Owns(PowerupType type) => GetLevel(type) > 0;

        /// <summary>Sets the owned level directly (debug and tests). Negative values clamp to 0.</summary>
        public void SetLevel(PowerupType type, int level)
        {
            levels[type] = level < 0 ? 0 : level;
        }

        /// <summary>Adds one level to a powerup and returns the new level.</summary>
        public int AddLevel(PowerupType type)
        {
            int next = GetLevel(type) + 1;
            levels[type] = next;
            return next;
        }
    }
}
