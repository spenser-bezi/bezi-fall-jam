using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// The V formation as the validator sees it: geese at (±rank × lateral, -rank × back) behind the leader.
    /// Mirrors FlockController.CalculateSlotOffset.
    /// </summary>
    public readonly struct FlockFootprint
    {
        private const int GeesePerRank = 2;

        public int Ranks { get; }
        public float LateralSpacing { get; }
        public float BackSpacing { get; }
        public float TightMultiplier { get; }

        /// <summary>Builds the footprint for a flock size (leader included).</summary>
        public FlockFootprint(FlockBalance balance, int flockSize)
        {
            int followers = Mathf.Max(0, flockSize - 1);
            Ranks = (followers + GeesePerRank - 1) / GeesePerRank;
            LateralSpacing = balance.wideLateralSpacing;
            BackSpacing = balance.wideBackSpacing;
            TightMultiplier = balance.tightenSpacingMultiplier;
        }

        /// <summary>Lateral offset of a rank's geese (0 = leader).</summary>
        public float GetLateral(int rank, bool tight) => rank * LateralSpacing * (tight ? TightMultiplier : 1f);

        /// <summary>How far behind the leader a rank flies (0 = leader).</summary>
        public float GetBack(int rank, bool tight) => rank * BackSpacing * (tight ? TightMultiplier : 1f);

        /// <summary>Half-width of the whole V.</summary>
        public float GetHalfWidth(bool tight) => GetLateral(Ranks, tight);
    }
}
