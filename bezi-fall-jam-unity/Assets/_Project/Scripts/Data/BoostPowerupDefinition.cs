using System;
using FallIsLife.Core;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Boost: fired with the quack button. Holds stacking charges that recharge one at a time.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Powerups/Boost", fileName = "Powerup_Boost")]
    public class BoostPowerupDefinition : PowerupDefinition
    {
        [Serializable]
        public struct Level
        {
            public int cost;
            [Tooltip("Boosts that can be stored at once.")]
            public int charges;
            [Tooltip("Forward speed added while boosting (m/s).")]
            public float speedBonus;
            [Tooltip("Seconds one boost lasts. Firing again while boosting adds this much more.")]
            public float duration;
            [Tooltip("Seconds to regain one charge.")]
            public float rechargeSeconds;
        }

        public Level[] levels =
        {
            new Level { cost = 12, charges = 2, speedBonus = 8f, duration = 1.5f, rechargeSeconds = 8f },
            new Level { cost = 24, charges = 2, speedBonus = 11f, duration = 2f, rechargeSeconds = 7f },
            new Level { cost = 40, charges = 3, speedBonus = 14f, duration = 2.5f, rechargeSeconds = 6f }
        };

        public override PowerupType Type => PowerupType.Boost;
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
            return $"{stats.charges} charges · +{stats.speedBonus:0} m/s · {stats.duration:0.0}s";
        }
    }
}
