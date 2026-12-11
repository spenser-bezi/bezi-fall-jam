using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// The hex ground of a leg as a pure function of (seed, column, row): the same seed gives the same tiles in
    /// the game, the editor preview and the review sheets, in any streaming order. Biomes come from Perlin noise
    /// over the leg's biome weights; the last rows use the destination biome. Perlin values bunch up around 0.5,
    /// so they are remapped to a uniform distribution first: a biome's weight is then its real share of the ground.
    /// </summary>
    public sealed class LegGroundMap
    {
        private const float NoiseOffsetRange = 10000f;
        private const int NoiseSaltX = 101;
        private const int NoiseSaltY = 202;
        private const int TileSalt = 303;
        private const int ColumnCenterDivisor = 2;
        private const int CdfSamplesPerAxis = 160;
        private const int CdfResolution = 256;
        private const float CdfSampleStepX = 1.37f;
        private const float CdfSampleStepY = 1.91f;

        private static float[] perlinQuantiles;

        private readonly LegSettings leg;
        private readonly WorldGenSettings settings;
        private readonly int seed;
        private readonly Vector2 noiseOffset;
        private readonly int destinationStartRow;

        public HexGrid Grid { get; }
        public int MinColumn { get; }
        public int MaxColumn { get; }

        public LegGroundMap(LegSettings leg, WorldGenSettings settings, int seed)
        {
            this.leg = leg;
            this.settings = settings;
            this.seed = seed;
            Grid = new HexGrid(settings.hexRadius);
            noiseOffset = new Vector2(
                StableHash.Hash01(seed, NoiseSaltX, 0) * NoiseOffsetRange,
                StableHash.Hash01(seed, NoiseSaltY, 0) * NoiseOffsetRange);
            int legRows = Mathf.CeilToInt(leg.distanceMeters / Grid.RowSpacing);
            destinationStartRow = legRows - settings.destinationRows;
            int halfColumns = settings.columns / ColumnCenterDivisor;
            MinColumn = -halfColumns;
            MaxColumn = settings.columns - 1 - halfColumns;
        }

        /// <summary>Biome of a hex.</summary>
        public BiomeData GetBiome(int column, int row)
        {
            if (row >= destinationStartRow && settings.destinationBiome != null)
            {
                return settings.destinationBiome;
            }
            if (leg.biomes.Count == 0)
            {
                return settings.destinationBiome;
            }
            float noise = Uniformize(Mathf.PerlinNoise(
                (column + noiseOffset.x) * settings.biomeNoiseScale,
                (row + noiseOffset.y) * settings.biomeNoiseScale));
            int index = WeightedRandom.PickIndex(leg.biomes, entry => entry.biome != null ? entry.weight : 0f, noise);
            return index >= 0 ? leg.biomes[index].biome : settings.destinationBiome;
        }

        /// <summary>Maps a Perlin value to [0, 1) so that every output is equally likely (empirical CDF).</summary>
        public static float Uniformize(float perlin)
        {
            float[] quantiles = GetPerlinQuantiles();
            int low = 0;
            int high = quantiles.Length - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (quantiles[middle] < perlin)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }
            return Mathf.Clamp(low / (float)(quantiles.Length - 1), 0f, 0.9999f);
        }

        private static float[] GetPerlinQuantiles()
        {
            if (perlinQuantiles != null)
            {
                return perlinQuantiles;
            }
            var samples = new float[CdfSamplesPerAxis * CdfSamplesPerAxis];
            for (int i = 0; i < CdfSamplesPerAxis; i++)
            {
                for (int j = 0; j < CdfSamplesPerAxis; j++)
                {
                    samples[i * CdfSamplesPerAxis + j] = Mathf.PerlinNoise(i * CdfSampleStepX + 0.5f, j * CdfSampleStepY + 0.5f);
                }
            }
            System.Array.Sort(samples);
            var quantiles = new float[CdfResolution + 1];
            for (int q = 0; q <= CdfResolution; q++)
            {
                quantiles[q] = samples[Mathf.Min(samples.Length - 1, q * (samples.Length - 1) / CdfResolution)];
            }
            perlinQuantiles = quantiles;
            return perlinQuantiles;
        }

        /// <summary>Tile prefab of a hex (null when its biome has no tiles).</summary>
        public GameObject GetTilePrefab(int column, int row)
        {
            BiomeData biome = GetBiome(column, row);
            return biome != null ? biome.PickTile(StableHash.Hash01(seed + TileSalt, column, row)) : null;
        }

        /// <summary>Biome under a leg-local position (nearest hex center; clamped to the streamed columns).</summary>
        public BiomeData GetBiomeAt(float x, float z)
        {
            Vector2Int hex = WorldToHex(x, z);
            return GetBiome(hex.x, hex.y);
        }

        /// <summary>Nearest hex (column, row) to a leg-local position.</summary>
        public Vector2Int WorldToHex(float x, float z)
        {
            int approximateColumn = Mathf.RoundToInt(x / Grid.ColumnSpacing);
            Vector2Int best = Vector2Int.zero;
            float bestDistance = float.MaxValue;
            for (int column = approximateColumn - 1; column <= approximateColumn + 1; column++)
            {
                int clampedColumn = Mathf.Clamp(column, MinColumn, MaxColumn);
                float rowOffset = HexGrid.IsOddColumn(clampedColumn) ? Grid.RowSpacing * 0.5f : 0f;
                int row = Mathf.RoundToInt((z - rowOffset) / Grid.RowSpacing);
                Vector3 center = Grid.OffsetToWorld(clampedColumn, row);
                float distance = (center.x - x) * (center.x - x) + (center.z - z) * (center.z - z);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = new Vector2Int(clampedColumn, row);
                }
            }
            return best;
        }
    }
}
