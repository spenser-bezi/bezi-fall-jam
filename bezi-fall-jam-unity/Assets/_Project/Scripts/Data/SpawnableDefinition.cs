using System.Collections.Generic;
using FallIsLife.Core;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>
    /// Shared data for anything the level generator places: hazards and collectables. The generator only reads
    /// these fields, so new content needs a new asset (and prefab), not new generator code.
    /// </summary>
    public abstract class SpawnableDefinition : ScriptableObject
    {
        public string displayName;
        public GameObject prefab;
        [Tooltip("What this is (tree, food-large, ...) and its shape (ground-tall, sky-mid, ...). Pattern slots and traits match on these.")]
        public List<SpawnTag> tags = new List<SpawnTag>();

        [Header("Placement")]
        public AltitudeBand band = AltitudeBand.Low;
        [Tooltip("Placed on the ground (Y = 0) instead of floating inside its band.")]
        public bool groundAnchored = true;
        [Min(0f)] public float weight = 1f;
        [Tooltip("Lowest leg difficulty (0-1) where this can appear. A route trait that boosts one of its tags ignores this.")]
        [Range(0f, 1f)] public float minDifficulty;
        [Tooltip("Most copies in one leg. 0 = no limit.")]
        [Min(0)] public int maxPerLeg;

        [Header("Landscape")]
        [Tooltip("Ground-anchored only: the tile under it must carry at least one of these tags. Empty = any tile.")]
        public List<SpawnTag> requiredGroundTags = new List<SpawnTag>();
        [Tooltip("Ground-anchored only: never placed on a tile carrying any of these tags.")]
        public List<SpawnTag> forbiddenGroundTags = new List<SpawnTag>();

        [Header("Volumes (local space, used by the validator)")]
        [Tooltip("Collision volumes for hazards, pickup volumes for collectables. Use the context menu to refresh them from the prefab colliders.")]
        public List<Bounds> volumes = new List<Bounds>();
        [Tooltip("How far the object moves away from its spawn point at runtime (X = lateral, Y = vertical).")]
        public Vector2 driftExtents;

        /// <summary>Name shown in UI and review sheets.</summary>
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        /// <summary>True when this definition carries the tag.</summary>
        public bool HasTag(SpawnTag tag) => tag != null && tags.Contains(tag);

        /// <summary>True when this definition carries at least one of the tags. An empty list matches everything.</summary>
        public bool HasAnyTag(IReadOnlyList<SpawnTag> wanted)
        {
            if (wanted == null || wanted.Count == 0)
            {
                return true;
            }
            foreach (SpawnTag tag in wanted)
            {
                if (HasTag(tag))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Returns true when this can stand on a tile of the given biome (always true when airborne).</summary>
        public bool AllowsGround(BiomeData biome)
        {
            if (!groundAnchored)
            {
                return true;
            }
            if (biome == null)
            {
                return requiredGroundTags.Count == 0;
            }
            foreach (SpawnTag forbidden in forbiddenGroundTags)
            {
                if (biome.HasTag(forbidden))
                {
                    return false;
                }
            }
            if (requiredGroundTags.Count == 0)
            {
                return true;
            }
            foreach (SpawnTag required in requiredGroundTags)
            {
                if (biome.HasTag(required))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
