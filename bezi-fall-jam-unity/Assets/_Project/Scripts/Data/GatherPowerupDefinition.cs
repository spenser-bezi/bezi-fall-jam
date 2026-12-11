using System;
using FallIsLife.Core;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>
    /// Gather: calls every straggler in range back to the V and pulls the formation tighter than the
    /// base honk-hold tighten for a while, then cools down.
    /// </summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Powerups/Gather", fileName = "Powerup_Gather")]
    public class GatherPowerupDefinition : PowerupDefinition
    {
        [Serializable]
        public struct Level
        {
            public int cost;
            [Tooltip("V spacing while gathered (1 = normal wide V; lower = closer).")]
            [Range(0.1f, 1f)] public float spacingMultiplier;
            [Tooltip("Seconds the flock stays gathered.")]
            public float duration;
            [Tooltip("Seconds after gathering ends before it can be used again.")]
            public float cooldown;
            [Tooltip("Stragglers within this many meters of the leader rejoin instantly.")]
            public float recallRadius;
        }

        public Level[] levels =
        {
            new Level { cost = 10, spacingMultiplier = 0.4f, duration = 3f, cooldown = 12f, recallRadius = 40f },
            new Level { cost = 20, spacingMultiplier = 0.34f, duration = 4.5f, cooldown = 10f, recallRadius = 60f },
            new Level { cost = 35, spacingMultiplier = 0.28f, duration = 6f, cooldown = 8f, recallRadius = 90f }
        };

        public override PowerupType Type => PowerupType.Gather;
        public override int MaxLevel => levels.Length;
        public override int GetCost(int level) => levels.Length > 0 ? levels[ToIndex(level, levels.Length)].cost : 0;

        /// <summary>Stats for a 1-based level (clamped to the defined levels).</summary>
        public Level GetLevel(int level) => levels.Length > 0 ? levels[ToIndex(level, levels.Length)] : default;

        public override string DescribeLevel(int level)
        {
            if (level <= 0)
            {
                return "Locked";
            }
            Level stats = GetLevel(level);
            int closeness = Mathf.RoundToInt((1f - stats.spacingMultiplier) * 100f);
            return $"{closeness}% closer · {stats.duration:0.0}s · {stats.recallRadius:0} m recall";
        }
    }
}
