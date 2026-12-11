using System;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Targets for one end of the difficulty range. The generator blends the easiest and hardest values.</summary>
    [Serializable]
    public struct LegTargets
    {
        [Tooltip("Seconds between the starts of hazard encounters: something to react to every this many seconds.")]
        public float reactionInterval;
        [Tooltip("Pattern difficulty (0-1) the generator aims for at full intensity.")]
        [Range(0f, 1f)] public float patternDifficulty;
        [Tooltip("Longest the flock may fly straight at low altitude without having to move. Shorter = paths need more movement.")]
        public float maxIdleSeconds;
        [Tooltip("Most stretches per leg where the flock must tighten to pass.")]
        public float narrowingBudget;
    }

    /// <summary>Hex world streaming, leg layout, difficulty targets, and validation settings.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Balance/World Gen Settings", fileName = "WorldGenSettings")]
    public class WorldGenSettings : ScriptableObject
    {
        [Header("Hex grid (Foundation plan 3.5 / section 7)")]
        public float hexRadius = 10f;
        public int columns = 11;
        public int rowsAhead = 30;
        public int rowsBehind = 4;
        public float biomeNoiseScale = 0.12f;

        [Header("Destination")]
        [Tooltip("Biome forced for the last rows of the leg so the destination lake appears on the horizon.")]
        public BiomeData destinationBiome;
        public int destinationRows = 5;

        [Header("Streaming")]
        public float spawnAheadDistance = 320f;
        public float despawnBehindDistance = 40f;

        [Header("Leg layout")]
        [Tooltip("Half-width of the corridor where pattern slots and collectables are placed.")]
        public float corridorHalfWidth = 60f;
        [Tooltip("Meters at the start of a leg with no hazards (takeoff).")]
        public float legStartClearDistance = 30f;
        [Tooltip("Meters at the end of a leg with no hazards (landing at the lake).")]
        public float legEndClearDistance = 60f;
        [Tooltip("Minimum meters between the end of one pattern and the start of the next.")]
        public float minPatternGap = 4f;
        [Tooltip("Most single hazards the generator may add to break straight lanes and fill gaps between patterns.")]
        public int maxFillerHazards = 40;
        [Tooltip("From this difficulty, straight lanes at any altitude (not just low) are broken up too.")]
        [Range(0f, 1f)] public float breakHighLanesFromDifficulty = 0.5f;

        [Header("Difficulty")]
        [Tooltip("How much one hazard pip moves the difficulty, in rows. 0.5 = a 3-pip leg is half a row harder than a 2-pip leg.")]
        public float hazardPipStep = 0.5f;
        public LegTargets easiest = new LegTargets { reactionInterval = 2.6f, patternDifficulty = 0.25f, maxIdleSeconds = 4f, narrowingBudget = 0f };
        public LegTargets hardest = new LegTargets { reactionInterval = 1.3f, patternDifficulty = 0.8f, maxIdleSeconds = 2f, narrowingBudget = 2f };
        [Tooltip("Intensity along the leg (0 = takeoff, 1 = lake). Scales pattern difficulty and spacing: intro, build, peak, breather.")]
        public AnimationCurve intensityOverLeg = new AnimationCurve(
            new Keyframe(0f, 0.55f), new Keyframe(0.3f, 0.8f), new Keyframe(0.75f, 1f), new Keyframe(0.9f, 0.75f), new Keyframe(1f, 0.6f));

        [Header("Collectables")]
        [Tooltip("Collectable budget (food points per second of flight) for snack density 1, 2, 3. Multiplied by trait snack multipliers.")]
        public float[] foodPerSecondBySnackDensity = { 0.6f, 0.9f, 1.25f };
        [Tooltip("Thermals scattered per leg for snack density 1, 2, 3.")]
        public float[] thermalsBySnackDensity = { 0f, 1f, 1f };

        [Header("Validation")]
        [Tooltip("Flock size the validator assumes when checking for a safe path.")]
        public int validationFlockSize = 12;
        public float gooseRadius = 0.6f;
        [Tooltip("Extra clearance added around every hazard volume.")]
        public float volumePadding = 0.5f;
        [Tooltip("Lateral and vertical grid cell size in meters.")]
        public float gridCellSize = 1f;
        [Tooltip("Forward step of the validator in meters.")]
        public float sliceLength = 1.5f;
        [Tooltip("Seeds tried when a leg has no pinned seed (runtime) or when searching for new seeds (editor).")]
        public int seedSearchAttempts = 24;

        [Header("Fog")]
        public float fogDensityMultiplier = 2.5f;

        /// <summary>Blends the easiest and hardest targets for a 0-1 difficulty.</summary>
        public LegTargets GetTargets(float difficulty)
        {
            float t = Mathf.Clamp01(difficulty);
            return new LegTargets
            {
                reactionInterval = Mathf.Lerp(easiest.reactionInterval, hardest.reactionInterval, t),
                patternDifficulty = Mathf.Lerp(easiest.patternDifficulty, hardest.patternDifficulty, t),
                maxIdleSeconds = Mathf.Lerp(easiest.maxIdleSeconds, hardest.maxIdleSeconds, t),
                narrowingBudget = Mathf.Lerp(easiest.narrowingBudget, hardest.narrowingBudget, t)
            };
        }

        /// <summary>Food points per second of flight for a 1-3 snack density.</summary>
        public float GetFoodPerSecond(int snackDensity) => GetByRating(foodPerSecondBySnackDensity, snackDensity);

        /// <summary>Thermals per leg for a 1-3 snack density.</summary>
        public float GetThermals(int snackDensity) => GetByRating(thermalsBySnackDensity, snackDensity);

        private static float GetByRating(float[] values, int rating)
        {
            if (values == null || values.Length == 0)
            {
                return 0f;
            }
            int index = Mathf.Clamp(rating - LegSettings.MinRating, 0, values.Length - 1);
            return values[index];
        }
    }
}
