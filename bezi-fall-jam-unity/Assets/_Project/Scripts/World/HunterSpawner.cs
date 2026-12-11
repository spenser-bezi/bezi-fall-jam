using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Places one hunter per route-card hunter pip (LegSettings.hunterLevel), spread evenly through the leg's
    /// spawn zone at random lateral positions near the flight path.
    /// </summary>
    public class HunterSpawner : DistanceSpawnerBase
    {
        private const float MinSegmentFraction = 0.25f;
        private const float MaxSegmentFraction = 0.75f;

        [SerializeField] private ObstacleDefinition hunterDefinition;
        [Tooltip("Hunters are placed within this fraction of the spawn half-width, so they sit near the flight path.")]
        [Range(0f, 1f)] [SerializeField] private float lateralSpread = 0.6f;

        private int remaining;
        private float segmentLength;

        /// <inheritdoc />
        protected override void OnBeginLeg()
        {
            bool canSpawn = hunterDefinition != null && hunterDefinition.prefab != null;
            remaining = canSpawn ? Leg.hunterLevel : 0;
            float zoneLength = Mathf.Max(0f, Leg.distanceMeters - settings.legStartClearDistance - settings.legEndClearDistance);
            segmentLength = remaining > 0 ? zoneLength / remaining : zoneLength;
        }

        /// <inheritdoc />
        protected override float SpawnAt(float z)
        {
            if (remaining <= 0)
            {
                return float.MaxValue;
            }
            remaining--;

            float halfWidth = settings.spawnHalfWidth * lateralSpread;
            float hunterZ = z + segmentLength * RandomRange(MinSegmentFraction, MaxSegmentFraction);
            Vector3 position = new Vector3(RandomRange(-halfWidth, halfWidth), 0f, hunterZ);
            GameObject instance = SpawnTracked(hunterDefinition.prefab, position);
            Obstacle obstacle = instance.GetComponent<Obstacle>();
            if (obstacle != null)
            {
                obstacle.Initialize(hunterDefinition, Target);
            }
            return segmentLength;
        }
    }
}
