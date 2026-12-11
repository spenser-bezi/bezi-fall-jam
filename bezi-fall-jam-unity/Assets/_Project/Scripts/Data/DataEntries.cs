using System;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>A biome and its relative weight for a leg.</summary>
    [Serializable]
    public class BiomeWeight
    {
        public BiomeData biome;
        [Min(0f)] public float weight = 1f;
    }

    /// <summary>A prefab and its relative pick weight.</summary>
    [Serializable]
    public class WeightedPrefab
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
    }

    /// <summary>Spawn-weight multiplier for hazards, collectables and patterns carrying a tag.</summary>
    [Serializable]
    public class TagMultiplier
    {
        public SpawnTag tag;
        [Min(0f)] public float multiplier = 1f;
    }

    /// <summary>A pinned layout seed for one leg. The fingerprint records what the team approved.</summary>
    [Serializable]
    public class LayoutSeed
    {
        public int seed;
        [Tooltip("Layout fingerprint when this seed was approved. Empty = not reviewed yet.")]
        public string approvedFingerprint;
        public string note;
    }

    /// <summary>A hand-placed hazard or collectable at a known spot on one leg.</summary>
    [Serializable]
    public class FixedPlacement
    {
        public SpawnableDefinition definition;
        [Tooltip("Meters from the leg start.")]
        [Min(0f)] public float distance = 100f;
        [Tooltip("Lateral meters from the corridor center.")]
        public float lateral;
        [Tooltip("Meters above ground. Negative = use the definition (ground or a random height in its band).")]
        public float altitude = -1f;
    }

    /// <summary>A hand-placed encounter pattern at a known spot on one leg.</summary>
    [Serializable]
    public class FixedPattern
    {
        public EncounterPattern pattern;
        [Tooltip("Meters from the leg start to the pattern start.")]
        [Min(0f)] public float distance = 100f;
        public bool mirror;
        [Tooltip("Lateral meters added to every slot.")]
        public float lateralOffset;
    }
}
