using FallIsLife.Core;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>
    /// Shared store data for one powerup: name, pitch, accent color, and per-level cost. Subclasses hold the
    /// per-level gameplay stats. Levels are 1-based (level 1 = first purchase).
    /// </summary>
    public abstract class PowerupDefinition : ScriptableObject
    {
        public string displayName = "Powerup";
        [TextArea] public string description;
        [Tooltip("Accent used for the HUD ring, the store card and the glyph.")]
        public Color accentColor = new Color(0.88f, 0.48f, 0.18f);

        public abstract PowerupType Type { get; }

        /// <summary>Highest level that can be bought.</summary>
        public abstract int MaxLevel { get; }

        /// <summary>Feathers needed to buy <paramref name="level"/> (1-based).</summary>
        public abstract int GetCost(int level);

        /// <summary>Short stat line for a level, e.g. "2 charges · +10 m/s · 1.5 s". Level 0 returns "Locked".</summary>
        public abstract string DescribeLevel(int level);

        /// <summary>Clamps a 1-based level into the defined range and returns its array index.</summary>
        protected static int ToIndex(int level, int count) => Mathf.Clamp(level - 1, 0, Mathf.Max(0, count - 1));
    }
}
