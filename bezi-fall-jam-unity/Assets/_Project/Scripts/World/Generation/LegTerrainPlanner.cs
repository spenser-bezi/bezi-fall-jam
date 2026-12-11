using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Plans a leg's ground once, in this order: the destination lake, mid-leg lakes, rivers that feed them, terrain
    /// features (corridor landmarks, town cores, backdrop mountains), then land patches and finally the lake and
    /// river tile shapes, which depend on their neighbours. Everything is driven by the leg's biome weights and
    /// difficulty and by the TerrainKit; with no kit it falls back to plain per-patch land.
    /// </summary>
    internal sealed class LegTerrainPlanner
    {
        private const int SideCount = LegGroundMap.SideCount;
        private const int ScrambleSalt = 0x7E22A;
        private const int RegionSalt = 401;
        private const int RegionJitterSaltX = 402;
        private const int RegionJitterSaltZ = 403;
        private const int TileSalt = 404;
        private const int TileRetrySalt = 405;
        private const int YawSalt = 406;
        private const int WaterVariantSalt = 407;
        private const int WaterYawSalt = 408;
        private const float NoiseOffsetRange = 10000f;
        private const float WarpFrequency = 0.025f;
        private const float ShoreNoiseFrequency = 0.035f;
        private const float ShoreNoiseAmount = 0.45f;
        private const float RegionJitter = 0.8f;
        private const float EdgeSeedBias = 0.65f;
        private const float DefaultRegionSize = 60f;
        private const float HamletCoreBoost = 1.7f;
        private const float HamletFalloff = 1.9f;
        private const int HamletSalt = 409;
        private const int HamletFillSalt = 410;
        private const float DefaultRegionWarp = 18f;
        private const int LakeAttempts = 60;
        private const int RiverAttempts = 40;
        private const int RiverMaxSteps = 90;
        private const float RiverJitter = 14f;
        private const float RiverStraightBonus = 6f;
        private const float RiverFromBehindChance = 0.4f;
        private const float CorridorFeatureMargin = 30f;
        private const float CorridorFeatureLateral = 35f;
        private const float CorridorFeatureSpacing = 110f;
        private const int FeatureAttempts = 24;
        private const float BackdropJitter = 0.3f;
        private const float TownLateralSpread = 25f;
        private const float OpenLaneHalfWidth = 30f;

        private readonly LegGenerationContext context;
        private readonly LegGroundMap map;
        private readonly TerrainKit kit;
        private readonly LegSettings leg;
        private readonly int seed;
        private readonly System.Random random;
        private readonly HexGrid grid;
        private readonly Vector2 noiseOffset;

        private readonly byte[,] riverSockets;
        private readonly sbyte[,] riverUpstream;
        private readonly bool[,] townRing;
        private readonly bool[,] foothill;
        private readonly bool[,] featureBlocked;
        private readonly HashSet<Vector2Int> lakeInlets = new HashSet<Vector2Int>();
        private Vector2Int mouth;

        private readonly List<BiomeEntry> landBiomes = new List<BiomeEntry>();
        private readonly List<BiomeEntry> settlementBiomes = new List<BiomeEntry>();
        private float lakeShare;
        private float riverShare;
        private float settlementShare;
        private float hillsShare;

        private struct BiomeEntry
        {
            public BiomeData Biome;
            public float Weight;
        }

        public LegTerrainPlanner(LegGenerationContext context, int seed, LegGroundMap map)
        {
            this.context = context;
            this.map = map;
            this.seed = seed;
            kit = context.Catalog != null ? context.Catalog.terrain : null;
            leg = context.Leg;
            grid = map.Grid;
            random = new System.Random((int)StableHash.Hash(seed, ScrambleSalt, 0));
            noiseOffset = new Vector2((float)random.NextDouble() * NoiseOffsetRange, (float)random.NextDouble() * NoiseOffsetRange);
            int width = map.MaxColumn - map.MinColumn + 1;
            int height = map.MaxRow - map.MinRow + 1;
            riverSockets = new byte[width, height];
            riverUpstream = new sbyte[width, height];
            townRing = new bool[width, height];
            foothill = new bool[width, height];
            featureBlocked = new bool[width, height];
        }

        public void Plan()
        {
            ComputeShares();
            if (kit != null)
            {
                PlaceEndLakes();
                PlaceCorridorFeatures();
                PlaceLakes();
                PlaceRivers();
                PlaceTown();
                PlaceBackdrop();
            }
            AssignLand();
            if (kit != null)
            {
                ResolveWater();
            }
        }

        // ------------------------------------------------------------ shares

        private void ComputeShares()
        {
            float total = 0f;
            foreach (BiomeWeight entry in leg.biomes)
            {
                if (entry.biome != null)
                {
                    total += Mathf.Max(0f, entry.weight);
                }
            }
            foreach (BiomeWeight entry in leg.biomes)
            {
                if (entry.biome == null || entry.weight <= 0f)
                {
                    continue;
                }
                float share = total > 0f ? entry.weight / total : 0f;
                bool isWater = kit != null && (entry.biome == kit.lakeBiome || entry.biome == kit.riverBiome);
                if (kit != null && entry.biome == kit.lakeBiome)
                {
                    lakeShare += share;
                }
                else if (kit != null && entry.biome == kit.riverBiome)
                {
                    riverShare += share;
                }
                if (kit != null && entry.biome.HasTag(kit.settlementTag))
                {
                    settlementShare += share;
                    settlementBiomes.Add(new BiomeEntry { Biome = entry.biome, Weight = entry.weight });
                }
                if (kit != null && entry.biome.HasTag(kit.hillsTag))
                {
                    hillsShare += share;
                }
                if (!isWater)
                {
                    landBiomes.Add(new BiomeEntry { Biome = entry.biome, Weight = entry.weight });
                }
            }
            if (landBiomes.Count == 0)
            {
                BiomeData fallback = kit != null && kit.fallbackLandBiome != null ? kit.fallbackLandBiome : context.Settings.destinationBiome;
                if (fallback != null)
                {
                    landBiomes.Add(new BiomeEntry { Biome = fallback, Weight = 1f });
                }
            }
        }

        // ------------------------------------------------------------ water

        /// <summary>The lake the flock takes off from (behind the start) and the one it lands on (past the end).</summary>
        private void PlaceEndLakes()
        {
            PlaceEllipseLake(context.LegLength + kit.destinationLakeOffsetRows * grid.RowSpacing, kit.destinationLakeRadius);
            PlaceEllipseLake(-kit.startLakeOffsetRows * grid.RowSpacing, kit.startLakeRadius);
        }

        private void PlaceEllipseLake(float centerZ, Vector2 radiusHexes)
        {
            float radiusX = radiusHexes.x * grid.ColumnSpacing;
            float radiusZ = radiusHexes.y * grid.RowSpacing;
            if (radiusX <= 0f || radiusZ <= 0f)
            {
                return;
            }
            for (int column = map.MinColumn; column <= map.MaxColumn; column++)
            {
                for (int row = map.MinRow; row <= map.MaxRow; row++)
                {
                    Vector3 center = grid.OffsetToWorld(column, row);
                    float dx = center.x / radiusX;
                    float dz = (center.z - centerZ) / radiusZ;
                    float shore = (Mathf.PerlinNoise(center.x * ShoreNoiseFrequency + noiseOffset.x, center.z * ShoreNoiseFrequency + noiseOffset.y) - 0.5f) * ShoreNoiseAmount;
                    if (Mathf.Sqrt(dx * dx + dz * dz) + shore < 1f)
                    {
                        map.CellRef(column, row).Kind = GroundCellKind.Lake;
                    }
                }
            }
        }

        private void PlaceLakes()
        {
            int lastRow = grid.WorldZToRow(context.LegLength) - Mathf.CeilToInt(kit.destinationLakeRadius.y) - 1;
            int firstRow = grid.WorldZToRow(context.Settings.legStartClearDistance);
            int candidateCells = (map.MaxColumn - map.MinColumn + 1) * Mathf.Max(0, lastRow - firstRow);
            int target = Mathf.RoundToInt(lakeShare * kit.lakeShare * candidateCells);
            int placed = 0;
            var blob = new List<Vector2Int>();
            var frontier = new List<Vector2Int>();
            for (int attempt = 0; attempt < LakeAttempts && placed < target; attempt++)
            {
                int column = RandomInt(map.MinColumn, map.MaxColumn + 1);
                int row = RandomInt(firstRow, lastRow);
                float edge = Mathf.Abs(column) / (float)Mathf.Max(1, map.MaxColumn);
                if (Random01() > 1f - EdgeSeedBias + EdgeSeedBias * edge || !IsFreeLand(column, row) ||
                    TouchesKind(column, row, GroundCellKind.Lake) || InOpenLanes(new Vector2Int(column, row)))
                {
                    continue;
                }
                int size = Mathf.Min(RandomInt(kit.lakeSize.x, kit.lakeSize.y + 1), target - placed + kit.lakeSize.x);
                blob.Clear();
                frontier.Clear();
                frontier.Add(new Vector2Int(column, row));
                var inBlob = new HashSet<Vector2Int>();
                while (frontier.Count > 0 && blob.Count < size)
                {
                    int pick = RandomInt(0, frontier.Count);
                    Vector2Int cell = frontier[pick];
                    frontier.RemoveAt(pick);
                    if (inBlob.Contains(cell) || !map.Contains(cell.x, cell.y) || cell.y < firstRow || cell.y > lastRow ||
                        !IsFreeLand(cell.x, cell.y) || TouchesKind(cell.x, cell.y, GroundCellKind.Lake) || InOpenLanes(cell))
                    {
                        continue;
                    }
                    inBlob.Add(cell);
                    blob.Add(cell);
                    for (int side = 0; side < SideCount; side++)
                    {
                        frontier.Add(LegGroundMap.Neighbor(cell.x, cell.y, side));
                    }
                }
                foreach (Vector2Int cell in blob)
                {
                    map.CellRef(cell.x, cell.y).Kind = GroundCellKind.Lake;
                }
                placed += blob.Count;
            }
        }

        private void PlaceRivers()
        {
            int count = riverShare >= kit.riverShareForOne * 3f ? 2 : riverShare >= kit.riverShareForOne ? 1 : 0;
            var path = new List<RiverStep>();
            for (int river = 0; river < count; river++)
            {
                for (int attempt = 0; attempt < RiverAttempts; attempt++)
                {
                    if (TryWalkRiver(path))
                    {
                        CommitRiver(path);
                        break;
                    }
                }
            }
        }

        private struct RiverStep
        {
            public Vector2Int Cell;
            public int Entry;
            public int Exit;
        }

        private bool TryWalkRiver(List<RiverStep> path)
        {
            path.Clear();
            Vector2Int cell;
            int entry;
            int endRow = grid.WorldZToRow(context.LegLength);
            if (Random01() < RiverFromBehindChance)
            {
                cell = new Vector2Int(RandomInt(map.MinColumn / 2, map.MaxColumn / 2 + 1), map.MinRow);
                entry = 0;
            }
            else
            {
                bool left = Random01() < 0.5f;
                cell = new Vector2Int(left ? map.MinColumn : map.MaxColumn, RandomInt(map.MinRow + 2, Mathf.Max(map.MinRow + 3, endRow - 4)));
                entry = left ? (Random01() < 0.5f ? 1 : 2) : (Random01() < 0.5f ? 4 : 5);
            }
            Vector3 target = PickRiverTarget(cell);
            var used = new HashSet<Vector2Int>();
            mouth = new Vector2Int(int.MinValue, int.MinValue);
            for (int step = 0; step < RiverMaxSteps; step++)
            {
                if (!map.Contains(cell.x, cell.y) || !IsFreeLand(cell.x, cell.y) || TouchesRiver(cell, used))
                {
                    return false;
                }
                bool besideLake = TouchesKind(cell.x, cell.y, GroundCellKind.Lake);
                used.Add(cell);
                int bestSide = -1;
                float bestScore = float.MinValue;
                bool reachesLake = false;
                for (int side = 0; side < SideCount; side++)
                {
                    int turn = (side - entry + SideCount) % SideCount;
                    if (turn < 2 || turn > 4)
                    {
                        continue;
                    }
                    Vector2Int next = LegGroundMap.Neighbor(cell.x, cell.y, side);
                    if (map.Contains(next.x, next.y) && map.GetCell(next.x, next.y).Kind == GroundCellKind.Lake)
                    {
                        // One inlet per lake hex: the kit has exact meshes only for a single river socket.
                        if (lakeInlets.Contains(next))
                        {
                            continue;
                        }
                        if (!reachesLake || Random01() < 0.5f)
                        {
                            bestSide = side;
                        }
                        reachesLake = true;
                        continue;
                    }
                    if (reachesLake || !map.Contains(next.x, next.y) || used.Contains(next))
                    {
                        continue;
                    }
                    Vector3 position = grid.OffsetToWorld(next.x, next.y);
                    float score = -Vector3.Distance(position, target) + RandomRange(-RiverJitter, RiverJitter) +
                                  (turn == 3 ? RiverStraightBonus : 0f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSide = side;
                    }
                }
                // A river only meets a lake at its mouth (otherwise its banks cut into the shore).
                if (bestSide < 0 || (besideLake && !reachesLake))
                {
                    return false;
                }
                path.Add(new RiverStep { Cell = cell, Entry = entry, Exit = bestSide });
                if (reachesLake)
                {
                    mouth = LegGroundMap.Neighbor(cell.x, cell.y, bestSide);
                    return path.Count >= 3;
                }
                cell = LegGroundMap.Neighbor(cell.x, cell.y, bestSide);
                entry = (bestSide + SideCount / 2) % SideCount;
            }
            return false;
        }

        private Vector3 PickRiverTarget(Vector2Int start)
        {
            var lakeCells = new List<Vector3>();
            for (int column = map.MinColumn; column <= map.MaxColumn; column++)
            {
                for (int row = start.y; row <= map.MaxRow; row++)
                {
                    if (map.GetCell(column, row).Kind == GroundCellKind.Lake)
                    {
                        lakeCells.Add(grid.OffsetToWorld(column, row));
                    }
                }
            }
            if (lakeCells.Count == 0)
            {
                return grid.OffsetToWorld(-start.x, map.MaxRow);
            }
            return lakeCells[RandomInt(0, lakeCells.Count)];
        }

        private void CommitRiver(List<RiverStep> path)
        {
            lakeInlets.Add(mouth);
            foreach (RiverStep step in path)
            {
                int x = step.Cell.x - map.MinColumn;
                int y = step.Cell.y - map.MinRow;
                map.CellRef(step.Cell.x, step.Cell.y).Kind = GroundCellKind.River;
                riverSockets[x, y] = (byte)((1 << step.Entry) | (1 << step.Exit));
                riverUpstream[x, y] = (sbyte)step.Entry;
            }
        }

        private bool TouchesRiver(Vector2Int cell, HashSet<Vector2Int> own)
        {
            for (int side = 0; side < SideCount; side++)
            {
                Vector2Int next = LegGroundMap.Neighbor(cell.x, cell.y, side);
                if (map.Contains(next.x, next.y) && map.GetCell(next.x, next.y).Kind == GroundCellKind.River && !own.Contains(next))
                {
                    return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------ features

        private void PlaceCorridorFeatures()
        {
            List<TerrainFeatureDefinition> options = GetFeatures(TerrainFeatureRole.Corridor, true);
            if (options.Count == 0 || hillsShare <= 0f)
            {
                return;
            }
            float wanted = Mathf.Lerp(kit.corridorFeatures.x, kit.corridorFeatures.y, context.Difficulty);
            int count = Mathf.FloorToInt(wanted + (float)random.NextDouble());
            float start = context.ActiveStart + CorridorFeatureMargin;
            float end = context.ActiveEnd - CorridorFeatureMargin;
            var placedZ = new List<float>();
            for (int i = 0; i < count; i++)
            {
                for (int attempt = 0; attempt < FeatureAttempts; attempt++)
                {
                    float z = RandomRange(start, end);
                    if (placedZ.Exists(other => Mathf.Abs(other - z) < CorridorFeatureSpacing))
                    {
                        continue;
                    }
                    TerrainFeatureDefinition definition = PickFeature(options);
                    Vector2Int anchor = map.WorldToHex(RandomRange(-CorridorFeatureLateral, CorridorFeatureLateral), z);
                    if (TryPlaceFeature(definition, anchor, TerrainFeatureRole.Corridor))
                    {
                        placedZ.Add(z);
                        break;
                    }
                }
            }
        }

        private void PlaceTown()
        {
            List<TerrainFeatureDefinition> options = GetFeatures(TerrainFeatureRole.Town, true);
            if (options.Count == 0 || settlementShare < kit.townSettlementShare)
            {
                return;
            }
            for (int attempt = 0; attempt < FeatureAttempts; attempt++)
            {
                float lateralSign = Random01() < 0.5f ? -1f : 1f;
                float inner = context.Settings.corridorHalfWidth + kit.backdropInset + grid.Radius;
                Vector2Int center = map.WorldToHex(lateralSign * RandomRange(inner, inner + TownLateralSpread),
                    RandomRange(context.ActiveStart, context.ActiveEnd));
                if (!IsFreeLand(center.x, center.y))
                {
                    continue;
                }
                int size = RandomInt(kit.townSize.x, kit.townSize.y + 1);
                var cluster = new List<Vector2Int> { center };
                for (int i = 0; i < SideCount * 2 && cluster.Count < size; i++)
                {
                    Vector2Int from = cluster[RandomInt(0, cluster.Count)];
                    Vector2Int next = LegGroundMap.Neighbor(from.x, from.y, RandomInt(0, SideCount));
                    if (!cluster.Contains(next) && map.Contains(next.x, next.y) && IsFreeLand(next.x, next.y) &&
                        Mathf.Abs(grid.OffsetToWorld(next.x, next.y).x) - grid.Radius >= context.Settings.corridorHalfWidth + kit.backdropInset)
                    {
                        cluster.Add(next);
                    }
                }
                int placed = 0;
                foreach (Vector2Int cell in cluster)
                {
                    if (TryPlaceFeature(PickFeature(options), cell, TerrainFeatureRole.Town, RandomInt(0, SideCount)))
                    {
                        placed++;
                    }
                }
                if (placed == 0)
                {
                    continue;
                }
                foreach (Vector2Int cell in cluster)
                {
                    for (int side = 0; side < SideCount; side++)
                    {
                        Vector2Int ring = LegGroundMap.Neighbor(cell.x, cell.y, side);
                        if (map.Contains(ring.x, ring.y))
                        {
                            townRing[ring.x - map.MinColumn, ring.y - map.MinRow] = true;
                        }
                    }
                }
                return;
            }
        }

        private void PlaceBackdrop()
        {
            List<TerrainFeatureDefinition> options = GetFeatures(TerrainFeatureRole.Backdrop, false);
            if (options.Count == 0)
            {
                return;
            }
            float chance = hillsShare > 0f ? kit.backdropChanceHills : kit.backdropChanceFlat;
            float inner = context.Settings.corridorHalfWidth + kit.backdropInset;
            float firstZ = map.MinRow * grid.RowSpacing;
            float lastZ = map.MaxRow * grid.RowSpacing;
            for (int sideIndex = 0; sideIndex < 2; sideIndex++)
            {
                int sign = sideIndex == 0 ? -1 : 1;
                float z = firstZ + RandomRange(0f, kit.backdropSpacing);
                while (z < lastZ)
                {
                    if (Random01() < chance)
                    {
                        TryPlaceBackdrop(PickFeature(options), RandomInt(0, SideCount), sign, inner, z);
                    }
                    z += kit.backdropSpacing * RandomRange(1f - BackdropJitter, 1f + BackdropJitter);
                }
            }
        }

        private void TryPlaceBackdrop(TerrainFeatureDefinition definition, int yaw, int sign, float inner, float z)
        {
            if (definition == null)
            {
                return;
            }
            int row = grid.WorldZToRow(z);
            for (int step = 0; step <= map.MaxColumn + 2; step++)
            {
                int column = sign * step;
                if (InnerEdge(definition, yaw, column, row, sign) < inner)
                {
                    continue;
                }
                TryPlaceFeature(definition, new Vector2Int(column, row), TerrainFeatureRole.Backdrop, yaw, true);
                return;
            }
        }

        /// <summary>Closest any footprint hex edge comes to the leg's center line, on the given side.</summary>
        private float InnerEdge(TerrainFeatureDefinition definition, int yaw, int column, int row, int sign)
        {
            float inner = float.MaxValue;
            foreach (Vector2Int offset in definition.footprint)
            {
                Vector2Int cell = LegGroundMap.OffsetFromAnchor(column, row, LegGroundMap.RotateAxial(offset, yaw));
                float x = grid.OffsetToWorld(cell.x, cell.y).x * sign - grid.Radius;
                inner = Mathf.Min(inner, x);
            }
            return inner;
        }

        private bool TryPlaceFeature(TerrainFeatureDefinition definition, Vector2Int anchor, TerrainFeatureRole role,
            int yaw = 0, bool allowOffGrid = false)
        {
            if (definition == null)
            {
                return false;
            }
            int firstRow = int.MaxValue;
            int lastRow = int.MinValue;
            bool anyInside = false;
            foreach (Vector2Int offset in definition.footprint)
            {
                Vector2Int cell = LegGroundMap.OffsetFromAnchor(anchor.x, anchor.y, LegGroundMap.RotateAxial(offset, yaw));
                bool inside = map.Contains(cell.x, cell.y);
                if (!inside)
                {
                    if (!allowOffGrid || cell.y < map.MinRow || cell.y > map.MaxRow)
                    {
                        return false;
                    }
                    continue;
                }
                if (!IsFreeLand(cell.x, cell.y) || featureBlocked[cell.x - map.MinColumn, cell.y - map.MinRow])
                {
                    return false;
                }
                anyInside = true;
                firstRow = Mathf.Min(firstRow, cell.y);
                lastRow = Mathf.Max(lastRow, cell.y);
            }
            if (!anyInside)
            {
                return false;
            }

            float halfWidth = context.Settings.corridorHalfWidth;
            bool inCorridor = false;
            foreach (Vector2Int offset in definition.footprint)
            {
                Vector2Int cell = LegGroundMap.OffsetFromAnchor(anchor.x, anchor.y, LegGroundMap.RotateAxial(offset, yaw));
                Vector3 center = grid.OffsetToWorld(cell.x, cell.y);
                if (Mathf.Abs(center.x) - grid.Radius < halfWidth)
                {
                    inCorridor = true;
                }
                if (!map.Contains(cell.x, cell.y))
                {
                    continue;
                }
                ref GroundCell ground = ref map.CellRef(cell.x, cell.y);
                ground.Kind = GroundCellKind.Feature;
                ground.Prefab = definition.footprintTile;
                MarkAround(cell, definition.clearance, featureBlocked);
                MarkAround(cell, 1, foothill);
            }
            map.Features.Add(new TerrainFeature
            {
                Definition = definition,
                Column = anchor.x,
                Row = anchor.y,
                Position = grid.OffsetToWorld(anchor.x, anchor.y),
                InCorridor = inCorridor,
                Role = role,
                Yaw = (byte)yaw,
                FirstRow = firstRow,
                LastRow = lastRow
            });
            return true;
        }

        private void MarkAround(Vector2Int cell, int radius, bool[,] mask)
        {
            Vector2Int axial = HexGrid.OffsetToAxial(cell.x, cell.y);
            for (int dq = -radius; dq <= radius; dq++)
            {
                for (int dr = Mathf.Max(-radius, -dq - radius); dr <= Mathf.Min(radius, -dq + radius); dr++)
                {
                    Vector2Int offset = HexGrid.AxialToOffset(axial.x + dq, axial.y + dr);
                    if (map.Contains(offset.x, offset.y))
                    {
                        mask[offset.x - map.MinColumn, offset.y - map.MinRow] = true;
                    }
                }
            }
        }

        private List<TerrainFeatureDefinition> GetFeatures(TerrainFeatureRole role, bool useDifficulty)
        {
            var result = new List<TerrainFeatureDefinition>();
            foreach (TerrainFeatureDefinition feature in kit.features)
            {
                if (feature != null && feature.prefab != null && (feature.roles & role) != 0 && feature.weight > 0f &&
                    (!useDifficulty || feature.minDifficulty <= context.Difficulty))
                {
                    result.Add(feature);
                }
            }
            return result;
        }

        private TerrainFeatureDefinition PickFeature(List<TerrainFeatureDefinition> options)
        {
            int index = WeightedRandom.PickIndex(options, feature => feature.weight, Random01());
            return index >= 0 ? options[index] : null;
        }

        // ------------------------------------------------------------ land

        private void AssignLand()
        {
            float regionSize = kit != null ? kit.regionSize : DefaultRegionSize;
            float warp = kit != null ? kit.regionWarp : DefaultRegionWarp;
            BiomeData foothillBiome = kit != null ? kit.foothillBiome : null;

            // Every hex joins its nearest (warped) region; regions are then dealt biomes like cards from a deck,
            // so each biome's weight is its share of the regions.
            int width = map.MaxColumn - map.MinColumn + 1;
            int height = map.MaxRow - map.MinRow + 1;
            var regionOf = new long[width, height];
            var regionDistance = new float[width, height];
            var regions = new List<long>();
            var seen = new HashSet<long>();
            for (int column = map.MinColumn; column <= map.MaxColumn; column++)
            {
                for (int row = map.MinRow; row <= map.MaxRow; row++)
                {
                    long region = FindRegion(column, row, regionSize, warp, out float distance);
                    regionOf[column - map.MinColumn, row - map.MinRow] = region;
                    regionDistance[column - map.MinColumn, row - map.MinRow] = distance / regionSize;
                    if (seen.Add(region))
                    {
                        regions.Add(region);
                    }
                }
            }
            for (int i = regions.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (regions[i], regions[j]) = (regions[j], regions[i]);
            }
            var dealt = new Dictionary<long, BiomeData>(regions.Count);
            for (int i = 0; i < regions.Count; i++)
            {
                dealt[regions[i]] = PickBiome(landBiomes, (i + 0.5f) / regions.Count);
            }

            for (int column = map.MinColumn; column <= map.MaxColumn; column++)
            {
                for (int row = map.MinRow; row <= map.MaxRow; row++)
                {
                    ref GroundCell cell = ref map.CellRef(column, row);
                    if (cell.Kind == GroundCellKind.Lake || cell.Kind == GroundCellKind.River)
                    {
                        continue;
                    }
                    int x = column - map.MinColumn;
                    int y = row - map.MinRow;
                    BiomeData biome;
                    if (foothill[x, y] && foothillBiome != null && cell.Kind != GroundCellKind.Feature)
                    {
                        biome = foothillBiome;
                    }
                    else if (townRing[x, y] && settlementBiomes.Count > 0)
                    {
                        biome = settlementBiomes[0].Biome;
                    }
                    else
                    {
                        biome = dealt[regionOf[x, y]];
                    }
                    GameObject plains = null;
                    if (kit != null && biome != null && biome.HasTag(kit.settlementTag))
                    {
                        biome = PickHamletHex(biome, column, row, townRing[x, y] ? 1f : regionDistance[x, y], out plains);
                    }
                    cell.Biome = biome;
                    if (cell.Kind == GroundCellKind.Feature || biome == null)
                    {
                        continue;
                    }
                    cell.Prefab = plains != null ? plains : PickLandTile(biome, column, row);
                    cell.Yaw = (byte)(StableHash.Hash(seed + YawSalt, column, row) % SideCount);
                }
            }
        }

        /// <summary>
        /// Settlement patches are hamlets, not solid towns: houses cluster near the patch center and thin out into
        /// plain fields, farms, orchards and woods toward its edge.
        /// </summary>
        private BiomeData PickHamletHex(BiomeData settlement, int column, int row, float distanceFromCenter, out GameObject plains)
        {
            plains = null;
            float houseChance = Mathf.Clamp01(kit.settlementDensity * (HamletCoreBoost - HamletFalloff * distanceFromCenter));
            if (StableHash.Hash01(seed + HamletSalt, column, row) < houseChance)
            {
                return settlement;
            }
            float roll = StableHash.Hash01(seed + HamletFillSalt, column, row);
            if (roll < kit.plainsShare && kit.plainsTile != null)
            {
                plains = kit.plainsTile;
                return kit.fallbackLandBiome != null ? kit.fallbackLandBiome : settlement;
            }
            if (kit.townFill.Count == 0)
            {
                return settlement;
            }
            float fillRoll = (roll - kit.plainsShare) / Mathf.Max(0.0001f, 1f - kit.plainsShare);
            BiomeData fill = kit.townFill[Mathf.Min(kit.townFill.Count - 1, (int)(fillRoll * kit.townFill.Count))];
            return fill != null ? fill : settlement;
        }

        private long FindRegion(int column, int row, float regionSize, float warp, out float distanceToCenter)
        {
            Vector3 center = grid.OffsetToWorld(column, row);
            float wx = center.x + (Mathf.PerlinNoise(center.x * WarpFrequency + noiseOffset.x, center.z * WarpFrequency) - 0.5f) * 2f * warp;
            float wz = center.z + (Mathf.PerlinNoise(center.x * WarpFrequency, center.z * WarpFrequency + noiseOffset.y) - 0.5f) * 2f * warp;
            int gx = Mathf.FloorToInt(wx / regionSize);
            int gz = Mathf.FloorToInt(wz / regionSize);
            float best = float.MaxValue;
            long bestRegion = 0;
            for (int i = -1; i <= 1; i++)
            {
                for (int j = -1; j <= 1; j++)
                {
                    int rx = gx + i;
                    int rz = gz + j;
                    float px = (rx + 0.5f + (StableHash.Hash01(seed + RegionJitterSaltX, rx, rz) - 0.5f) * RegionJitter) * regionSize;
                    float pz = (rz + 0.5f + (StableHash.Hash01(seed + RegionJitterSaltZ, rx, rz) - 0.5f) * RegionJitter) * regionSize;
                    float distance = (px - wx) * (px - wx) + (pz - wz) * (pz - wz);
                    if (distance < best)
                    {
                        best = distance;
                        bestRegion = ((long)rx << 32) ^ (uint)rz;
                    }
                }
            }
            distanceToCenter = Mathf.Sqrt(best);
            return bestRegion;
        }

        private static BiomeData PickBiome(List<BiomeEntry> biomes, float roll)
        {
            int index = WeightedRandom.PickIndex(biomes, entry => entry.Weight, roll);
            return index >= 0 ? biomes[index].Biome : null;
        }

        private GameObject PickLandTile(BiomeData biome, int column, int row)
        {
            float roll = StableHash.Hash01(seed + TileSalt, column, row);
            GameObject prefab = biome.PickTile(roll);
            int count = biome.tiles.Count;
            for (int attempt = 1; attempt < count * 2 && prefab != null && RepeatsNeighbour(prefab, column, row); attempt++)
            {
                prefab = biome.PickTile((roll + attempt / (float)(count * 2)) % 1f);
            }
            return prefab;
        }

        /// <summary>True when an already-assigned neighbour (lower column or row) uses the same tile.</summary>
        private bool RepeatsNeighbour(GameObject prefab, int column, int row)
        {
            for (int side = 0; side < SideCount; side++)
            {
                Vector2Int next = LegGroundMap.Neighbor(column, row, side);
                if (map.Contains(next.x, next.y) && map.GetCell(next.x, next.y).Prefab == prefab)
                {
                    return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------ water shapes

        private void ResolveWater()
        {
            var code = new char[SideCount];
            for (int column = map.MinColumn; column <= map.MaxColumn; column++)
            {
                for (int row = map.MinRow; row <= map.MaxRow; row++)
                {
                    ref GroundCell cell = ref map.CellRef(column, row);
                    if (cell.Kind == GroundCellKind.Lake)
                    {
                        ResolveLake(ref cell, column, row, code);
                    }
                    else if (cell.Kind == GroundCellKind.River)
                    {
                        ResolveRiver(ref cell, column, row, code);
                    }
                    else if (cell.Kind == GroundCellKind.Land)
                    {
                        cell.Shore = TouchesKind(column, row, GroundCellKind.Lake);
                    }
                }
            }
        }

        private void ResolveLake(ref GroundCell cell, int column, int row, char[] code)
        {
            for (int side = 0; side < SideCount; side++)
            {
                Vector2Int next = LegGroundMap.Neighbor(column, row, side);
                if (!map.Contains(next.x, next.y))
                {
                    code[side] = TerrainKit.Water;
                    continue;
                }
                GroundCell neighbour = map.GetCell(next.x, next.y);
                int opposite = (side + SideCount / 2) % SideCount;
                if (neighbour.Kind == GroundCellKind.Lake)
                {
                    code[side] = TerrainKit.Water;
                }
                else if (neighbour.Kind == GroundCellKind.River &&
                         (riverSockets[next.x - map.MinColumn, next.y - map.MinRow] & (1 << opposite)) != 0)
                {
                    code[side] = TerrainKit.River;
                }
                else
                {
                    code[side] = TerrainKit.Land;
                }
            }
            cell.Biome = kit.lakeBiome;
            if (kit.TryGetLakeTile(new string(code), StableHash.Hash01(seed + WaterVariantSalt, column, row),
                    out GameObject mesh, out int yaw, StableHash.Hash01(seed + WaterYawSalt, column, row)))
            {
                cell.Prefab = mesh;
                cell.Yaw = (byte)yaw;
            }
            else
            {
                map.Warnings.Add($"No lake tile for code {new string(code)} at ({column}, {row}); used a pond.");
                cell.Prefab = kit.lakeBiome != null ? kit.lakeBiome.PickTile(StableHash.Hash01(seed + TileSalt, column, row)) : null;
            }
        }

        private void ResolveRiver(ref GroundCell cell, int column, int row, char[] code)
        {
            byte sockets = riverSockets[column - map.MinColumn, row - map.MinRow];
            for (int side = 0; side < SideCount; side++)
            {
                code[side] = (sockets & (1 << side)) != 0 ? TerrainKit.River : TerrainKit.Land;
            }
            cell.Biome = kit.riverBiome != null ? kit.riverBiome : cell.Biome;
            if (kit.TryGetRiverTile(new string(code), riverUpstream[column - map.MinColumn, row - map.MinRow],
                    out GameObject mesh, out int yaw, out int flowSign))
            {
                cell.Prefab = mesh;
                cell.Yaw = (byte)yaw;
                cell.FlowSign = (sbyte)flowSign;
            }
            else
            {
                map.Warnings.Add($"No river tile for code {new string(code)} at ({column}, {row}).");
                cell.Kind = GroundCellKind.Land;
            }
        }

        // ------------------------------------------------------------ helpers

        /// <summary>Hexes overlapping the central lanes, kept free of mid-leg lakes so ground hazards have room.</summary>
        private bool InOpenLanes(Vector2Int cell) =>
            Mathf.Abs(grid.OffsetToWorld(cell.x, cell.y).x) - grid.Radius < OpenLaneHalfWidth;

        private bool IsFreeLand(int column, int row) =>
            map.Contains(column, row) && map.GetCell(column, row).Kind == GroundCellKind.Land;

        private bool TouchesKind(int column, int row, GroundCellKind kind)
        {
            for (int side = 0; side < SideCount; side++)
            {
                Vector2Int next = LegGroundMap.Neighbor(column, row, side);
                if (map.Contains(next.x, next.y) && map.GetCell(next.x, next.y).Kind == kind)
                {
                    return true;
                }
            }
            return false;
        }

        private float Random01() => (float)random.NextDouble();
        private float RandomRange(float min, float max) => min + (float)random.NextDouble() * (max - min);
        private int RandomInt(int min, int maxExclusive) => maxExclusive <= min ? min : random.Next(min, maxExclusive);
    }
}
