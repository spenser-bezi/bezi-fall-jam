using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>What occupies a hex.</summary>
    public enum GroundCellKind : byte
    {
        Land,
        Lake,
        River,
        /// <summary>Covered by a terrain feature (mountain, town core).</summary>
        Feature
    }

    /// <summary>One hex of a leg's ground: what to spawn there and how it's turned.</summary>
    public struct GroundCell
    {
        public BiomeData Biome;
        /// <summary>Tile to spawn (null = nothing, e.g. under a mountain).</summary>
        public GameObject Prefab;
        /// <summary>Yaw in 60 degree steps (local side k faces world side k + Yaw).</summary>
        public byte Yaw;
        /// <summary>River current direction for the water shader (_FlowSign); 0 = not a river.</summary>
        public sbyte FlowSign;
        public GroundCellKind Kind;
        /// <summary>Land hex next to a lake.</summary>
        public bool Shore;

        public Quaternion Rotation => Quaternion.Euler(0f, LegGroundMap.DegreesPerSide * Yaw, 0f);
    }

    /// <summary>A terrain feature placed on the hex grid. Spawned with the ground row of its anchor.</summary>
    public sealed class TerrainFeature
    {
        public TerrainFeatureDefinition Definition;
        public int Column;
        public int Row;
        /// <summary>Leg-local anchor position (Y = 0).</summary>
        public Vector3 Position;
        /// <summary>True when part of it is inside the flight corridor (a real obstacle).</summary>
        public bool InCorridor;
        public TerrainFeatureRole Role;
        /// <summary>Yaw in 60 degree steps (backdrop features turn for variety; corridor features stay at 0).</summary>
        public byte Yaw;
        public Quaternion Rotation => Quaternion.Euler(0f, LegGroundMap.DegreesPerSide * Yaw, 0f);
        /// <summary>First and last ground rows its footprint covers (it is spawned while any of them is streamed).</summary>
        public int FirstRow;
        public int LastRow;
    }

    /// <summary>
    /// The hex ground of a leg, planned once per (leg, seed) by LegTerrainPlanner: land patches, lake kit water,
    /// rivers, mountains and town cores. The same seed gives the same ground in the game, the editor preview and the
    /// review sheets, in any streaming order.
    /// </summary>
    public sealed class LegGroundMap
    {
        public const float DegreesPerSide = 60f;
        public const int SideCount = 6;
        private const int ColumnCenterDivisor = 2;
        private const int CdfSamplesPerAxis = 160;
        private const int CdfResolution = 256;
        private const float CdfSampleStepX = 1.37f;
        private const float CdfSampleStepY = 1.91f;
        private const int ExtraRows = 2;

        private static readonly Vector2Int[] AxialDirections =
        {
            new Vector2Int(0, -1), new Vector2Int(-1, 0), new Vector2Int(-1, 1),
            new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(1, -1)
        };

        private static float[] perlinQuantiles;

        private readonly GroundCell[,] cells;

        public HexGrid Grid { get; }
        public int MinColumn { get; }
        public int MaxColumn { get; }
        public int MinRow { get; }
        public int MaxRow { get; }
        public List<TerrainFeature> Features { get; } = new List<TerrainFeature>();
        /// <summary>Planner fallbacks worth a look in review (missing lake or river tile shapes).</summary>
        public List<string> Warnings { get; } = new List<string>();

        public LegGroundMap(LegGenerationContext context, int seed)
        {
            WorldGenSettings settings = context.Settings;
            Grid = new HexGrid(settings.hexRadius);
            int halfColumns = settings.columns / ColumnCenterDivisor;
            MinColumn = -halfColumns;
            MaxColumn = settings.columns - 1 - halfColumns;
            MinRow = -settings.rowsBehind - ExtraRows;
            MaxRow = Mathf.CeilToInt(context.LegLength / Grid.RowSpacing) + settings.rowsAhead + ExtraRows;
            cells = new GroundCell[MaxColumn - MinColumn + 1, MaxRow - MinRow + 1];
            new LegTerrainPlanner(context, seed, this).Plan();
        }

        /// <summary>True when (column, row) is inside the planned map.</summary>
        public bool Contains(int column, int row) =>
            column >= MinColumn && column <= MaxColumn && row >= MinRow && row <= MaxRow;

        /// <summary>The planned hex (default, with no prefab, outside the map).</summary>
        public GroundCell GetCell(int column, int row) =>
            Contains(column, row) ? cells[column - MinColumn, row - MinRow] : default;

        internal ref GroundCell CellRef(int column, int row) => ref cells[column - MinColumn, row - MinRow];

        /// <summary>Biome of a hex (clamped into the map).</summary>
        public BiomeData GetBiome(int column, int row)
        {
            int c = Mathf.Clamp(column, MinColumn, MaxColumn);
            int r = Mathf.Clamp(row, MinRow, MaxRow);
            return cells[c - MinColumn, r - MinRow].Biome;
        }

        /// <summary>Tile prefab of a hex (null when nothing is spawned there).</summary>
        public GameObject GetTilePrefab(int column, int row) => GetCell(column, row).Prefab;

        /// <summary>Biome under a leg-local position (nearest hex center; clamped to the streamed columns).</summary>
        public BiomeData GetBiomeAt(float x, float z)
        {
            Vector2Int hex = WorldToHex(x, z);
            return GetBiome(hex.x, hex.y);
        }

        /// <summary>The hex under a leg-local position.</summary>
        public GroundCell GetCellAt(float x, float z)
        {
            Vector2Int hex = WorldToHex(x, z);
            return GetCell(hex.x, hex.y);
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

        /// <summary>Offset (column, row) of the hex across a side (0 = -Z, then clockwise seen from above).</summary>
        public static Vector2Int Neighbor(int column, int row, int side)
        {
            Vector2Int axial = HexGrid.OffsetToAxial(column, row) + AxialDirections[side];
            return HexGrid.AxialToOffset(axial.x, axial.y);
        }

        /// <summary>Offset (column, row) of an axial offset from an anchor hex.</summary>
        public static Vector2Int OffsetFromAnchor(int column, int row, Vector2Int axialOffset)
        {
            Vector2Int axial = HexGrid.OffsetToAxial(column, row) + axialOffset;
            return HexGrid.AxialToOffset(axial.x, axial.y);
        }

        /// <summary>
        /// Turns an axial offset by yaw steps, the same way a Unity yaw of 60 * steps turns a mesh (side k to k + 1).
        /// </summary>
        public static Vector2Int RotateAxial(Vector2Int offset, int yawSteps)
        {
            int q = offset.x;
            int r = offset.y;
            for (int i = 0; i < ((yawSteps % SideCount) + SideCount) % SideCount; i++)
            {
                int turnedQ = q + r;
                r = -q;
                q = turnedQ;
            }
            return new Vector2Int(q, r);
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
    }
}
