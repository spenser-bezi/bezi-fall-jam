using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Checks a leg the way the flock flies it. The corridor is a grid of leader positions (lateral x altitude)
    /// sampled every slice along the leg. A position is blocked when any goose of the V would touch a hazard
    /// volume, once for the wide V and once for the tightened V. Reachability is propagated slice by slice using
    /// the leader's real lateral and climb speeds, so "a safe path exists" means a player can actually fly it.
    /// Movement per slice is a cross (lateral OR vertical), which slightly underestimates diagonal moves: the
    /// check errs on the safe side.
    /// </summary>
    public sealed class LegValidator
    {
        /// <summary>A straight line the flock could hold without moving (leg-local meters).</summary>
        public struct IdleLane
        {
            public bool Exists;
            public float X;
            public float Y;
            public float StartZ;
            public float EndZ;
        }

        private const int StraightBias = 0;
        private const int MergeGapSlices = 2;
        private const int PathSampleStride = 2;

        private readonly LegGenerationContext context;
        private readonly float cellSize;
        private readonly float sliceLength;
        private readonly float minX;
        private readonly float minY;
        private readonly int columns;
        private readonly int levels;
        private readonly int slices;
        private readonly int sliceCells;
        private readonly bool[] blockedWide;
        private readonly bool[] blockedTight;
        private readonly bool[] reachable;
        private readonly bool[] narrowSlice;
        private readonly int[] radiusX;
        private readonly int[] radiusY;
        private readonly bool[] scratch;
        private readonly bool[] backupWide;
        private readonly bool[] backupTight;
        private readonly bool[] backupReachable;
        private readonly bool[] backupNarrow;
        private int backupFailSlice;
        private int backupBoxCount;
        private readonly List<Bounds> rawHazardBoxes = new List<Bounds>();
        private int failSlice = -1;

        /// <summary>Longest straight lane below the low band top (from the last Analyze).</summary>
        public IdleLane LongestLowLane { get; private set; }

        /// <summary>Longest straight lane at any altitude (from the last Analyze).</summary>
        public IdleLane LongestAnyLane { get; private set; }

        public LegValidator(LegGenerationContext context)
        {
            this.context = context;
            FlightBalance flight = context.Flight;
            cellSize = Mathf.Max(0.25f, context.Settings.gridCellSize);
            sliceLength = Mathf.Max(0.25f, context.Settings.sliceLength);
            minX = -flight.lateralBound;
            minY = flight.minAltitude;
            columns = Mathf.FloorToInt(2f * flight.lateralBound / cellSize) + 1;
            levels = Mathf.FloorToInt((flight.maxAltitude - flight.minAltitude) / cellSize) + 1;
            slices = Mathf.CeilToInt(context.LegLength / sliceLength) + 1;
            sliceCells = columns * levels;
            int total = slices * sliceCells;
            blockedWide = new bool[total];
            blockedTight = new bool[total];
            reachable = new bool[total];
            narrowSlice = new bool[slices];
            radiusX = new int[slices];
            radiusY = new int[slices];
            scratch = new bool[sliceCells];
            backupWide = new bool[total];
            backupTight = new bool[total];
            backupReachable = new bool[total];
            backupNarrow = new bool[slices];
            ComputeStepRadii();
        }

        /// <summary>Rasterizes the hazards, propagates reachability, and fills metrics and the example safe path.</summary>
        public void Analyze(IReadOnlyList<Placement> placements, LegMetrics metrics, List<Vector3> safePath)
        {
            System.Array.Clear(blockedWide, 0, blockedWide.Length);
            System.Array.Clear(blockedTight, 0, blockedTight.Length);
            System.Array.Clear(reachable, 0, reachable.Length);
            System.Array.Clear(narrowSlice, 0, narrowSlice.Length);
            rawHazardBoxes.Clear();
            failSlice = -1;

            foreach (Placement placement in placements)
            {
                if (placement.IsHazard)
                {
                    RasterizeHazard(placement);
                }
            }
            SeedStart();
            Propagate(1);
            FillMetrics(metrics);
            ExtractSafePath(safePath);
        }

        /// <summary>
        /// Adds one hazard on top of the last analysis without redoing everything: only slices from the hazard's
        /// first blocked slice onward are re-propagated. Call <see cref="RevertTrial"/> to take it back.
        /// </summary>
        public void AddHazardTrial(Placement hazard, LegMetrics metrics, List<Vector3> safePath)
        {
            System.Array.Copy(blockedWide, backupWide, blockedWide.Length);
            System.Array.Copy(blockedTight, backupTight, blockedTight.Length);
            System.Array.Copy(reachable, backupReachable, reachable.Length);
            System.Array.Copy(narrowSlice, backupNarrow, narrowSlice.Length);
            backupFailSlice = failSlice;
            backupBoxCount = rawHazardBoxes.Count;

            float firstZ = RasterizeHazard(hazard);
            int firstSlice = Mathf.Max(1, Mathf.FloorToInt(firstZ / sliceLength));
            if (failSlice >= firstSlice)
            {
                failSlice = -1;
            }
            Propagate(firstSlice);
            FillMetrics(metrics);
            ExtractSafePath(safePath);
        }

        /// <summary>Restores the state from before the last <see cref="AddHazardTrial"/>.</summary>
        public void RevertTrial(LegMetrics metrics, List<Vector3> safePath)
        {
            System.Array.Copy(backupWide, blockedWide, blockedWide.Length);
            System.Array.Copy(backupTight, blockedTight, blockedTight.Length);
            System.Array.Copy(backupReachable, reachable, reachable.Length);
            System.Array.Copy(backupNarrow, narrowSlice, narrowSlice.Length);
            failSlice = backupFailSlice;
            rawHazardBoxes.RemoveRange(backupBoxCount, rawHazardBoxes.Count - backupBoxCount);
            FillMetrics(metrics);
            ExtractSafePath(safePath);
        }

        /// <summary>
        /// True when the flock can pass within <paramref name="radius"/> of (x, z) at or below <paramref name="maxAltitude"/>.
        /// With <paramref name="wideOnly"/>, slices that need tightening do not count.
        /// </summary>
        public bool IsReachableNear(float z, float x, float maxAltitude, float radius, bool wideOnly)
        {
            int slice = ZToSlice(z);
            if (wideOnly && narrowSlice[slice])
            {
                return false;
            }
            int firstColumn = Mathf.Max(0, Mathf.CeilToInt((x - radius - minX) / cellSize));
            int lastColumn = Mathf.Min(columns - 1, Mathf.FloorToInt((x + radius - minX) / cellSize));
            int lastLevel = Mathf.Min(levels - 1, Mathf.FloorToInt((maxAltitude - minY) / cellSize));
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                for (int level = 0; level <= lastLevel; level++)
                {
                    if (reachable[Index(slice, column, level)])
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Picks a random reachable leader position at slice z within an altitude range (wide V only).
        /// Returns false when none exists.
        /// </summary>
        public bool TryPickReachable(float z, float minAltitude, float maxAltitude, float maxAbsX, System.Random random, out Vector2 lateralAndAltitude)
        {
            lateralAndAltitude = Vector2.zero;
            int slice = ZToSlice(z);
            if (narrowSlice[slice])
            {
                return false;
            }
            int firstLevel = Mathf.Max(0, Mathf.CeilToInt((minAltitude - minY) / cellSize));
            int lastLevel = Mathf.Min(levels - 1, Mathf.FloorToInt((maxAltitude - minY) / cellSize));
            int count = 0;
            for (int column = 0; column < columns; column++)
            {
                if (Mathf.Abs(CellX(column)) > maxAbsX)
                {
                    continue;
                }
                for (int level = firstLevel; level <= lastLevel; level++)
                {
                    if (reachable[Index(slice, column, level)])
                    {
                        count++;
                    }
                }
            }
            if (count == 0)
            {
                return false;
            }
            int pick = random.Next(count);
            for (int column = 0; column < columns; column++)
            {
                if (Mathf.Abs(CellX(column)) > maxAbsX)
                {
                    continue;
                }
                for (int level = firstLevel; level <= lastLevel; level++)
                {
                    if (reachable[Index(slice, column, level)] && pick-- == 0)
                    {
                        lateralAndAltitude = new Vector2(CellX(column), CellY(level));
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True when a sphere at a leg-local position touches any hazard volume (no flock inflation).</summary>
        public bool OverlapsHazard(Vector3 position, float radius)
        {
            foreach (Bounds box in rawHazardBoxes)
            {
                if (box.SqrDistance(position) <= radius * radius)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Marks a hazard's blocked leader positions. Returns the lowest Z it affects.</summary>
        private float RasterizeHazard(Placement placement)
        {
            float firstZ = float.PositiveInfinity;
            HazardDefinition hazard = placement.Hazard;
            float padding = context.Settings.volumePadding;
            float gooseRadius = context.Settings.gooseRadius;
            Vector3 drift = new Vector3(hazard.driftExtents.x, hazard.driftExtents.y, 0f);
            FlockFootprint footprint = context.Footprint;

            List<Bounds> volumes = hazard.volumes;
            int volumeCount = Mathf.Max(1, volumes.Count);
            for (int v = 0; v < volumeCount; v++)
            {
                Bounds local = volumes.Count > 0 ? volumes[v] : new Bounds(Vector3.up, Vector3.one * 2f);
                Vector3 min = placement.Position + local.min - drift - Vector3.one * padding;
                Vector3 max = placement.Position + local.max + drift + Vector3.one * padding;
                if (hazard.crossesCorridor)
                {
                    min.x = float.NegativeInfinity;
                    max.x = float.PositiveInfinity;
                }
                firstZ = Mathf.Min(firstZ, min.z - gooseRadius);
                var raw = new Bounds();
                raw.SetMinMax(new Vector3(Mathf.Max(min.x, minX - 1f), min.y, min.z), new Vector3(Mathf.Min(max.x, -minX + 1f), max.y, max.z));
                rawHazardBoxes.Add(raw);

                for (int mode = 0; mode < 2; mode++)
                {
                    bool tight = mode == 1;
                    bool[] grid = tight ? blockedTight : blockedWide;
                    for (int rank = 0; rank <= footprint.Ranks; rank++)
                    {
                        float back = footprint.GetBack(rank, tight);
                        float lateral = footprint.GetLateral(rank, tight);
                        // A goose at (leader + offset) touches the box when the leader is inside the box shifted by -offset.
                        MarkBox(grid, min.x - lateral - gooseRadius, max.x - lateral + gooseRadius,
                            min.y - gooseRadius, max.y + gooseRadius, min.z + back - gooseRadius, max.z + back + gooseRadius);
                        if (rank > 0)
                        {
                            MarkBox(grid, min.x + lateral - gooseRadius, max.x + lateral + gooseRadius,
                                min.y - gooseRadius, max.y + gooseRadius, min.z + back - gooseRadius, max.z + back + gooseRadius);
                        }
                    }
                }
            }
            return firstZ;
        }

        private void MarkBox(bool[] grid, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            int firstColumn = Mathf.Max(0, Mathf.CeilToInt((Mathf.Max(x0, minX - cellSize) - minX) / cellSize));
            int lastColumn = Mathf.Min(columns - 1, Mathf.FloorToInt((Mathf.Min(x1, -minX + cellSize) - minX) / cellSize));
            int firstLevel = Mathf.Max(0, Mathf.CeilToInt((y0 - minY) / cellSize));
            int lastLevel = Mathf.Min(levels - 1, Mathf.FloorToInt((y1 - minY) / cellSize));
            int firstSlice = Mathf.Max(0, Mathf.CeilToInt(z0 / sliceLength));
            int lastSlice = Mathf.Min(slices - 1, Mathf.FloorToInt(z1 / sliceLength));
            for (int slice = firstSlice; slice <= lastSlice; slice++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    int baseIndex = Index(slice, column, 0);
                    for (int level = firstLevel; level <= lastLevel; level++)
                    {
                        grid[baseIndex + level] = true;
                    }
                }
            }
        }

        private void ComputeStepRadii()
        {
            FlightBalance flight = context.Flight;
            float secondsPerSlice = sliceLength / context.ForwardSpeed;
            float lateralPerSlice = flight.lateralSteerSpeed * secondsPerSlice / cellSize;
            float verticalPerSlice = flight.climbSpeed * secondsPerSlice / cellSize;
            float accumulatedX = 0f;
            float accumulatedY = 0f;
            for (int slice = 1; slice < slices; slice++)
            {
                accumulatedX += lateralPerSlice;
                accumulatedY += verticalPerSlice;
                radiusX[slice] = Mathf.FloorToInt(accumulatedX);
                radiusY[slice] = Mathf.FloorToInt(accumulatedY);
                accumulatedX -= radiusX[slice];
                accumulatedY -= radiusY[slice];
            }
        }

        private void SeedStart()
        {
            FlightBalance flight = context.Flight;
            int startColumn = Mathf.Clamp(Mathf.RoundToInt(-minX / cellSize), 0, columns - 1);
            int startLevel = Mathf.Clamp(Mathf.RoundToInt((flight.startAltitude - minY) / cellSize), 0, levels - 1);
            reachable[Index(0, startColumn, startLevel)] = true;
        }

        private void Propagate(int firstSlice)
        {
            for (int slice = Mathf.Max(1, firstSlice); slice < slices; slice++)
            {
                narrowSlice[slice] = false;
                DilateInto(slice - 1, radiusX[slice], radiusY[slice]);
                if (CopyFree(slice, blockedWide))
                {
                    continue;
                }
                if (CopyFree(slice, blockedTight))
                {
                    narrowSlice[slice] = true;
                    continue;
                }
                if (failSlice < 0)
                {
                    failSlice = slice;
                }
                // Keep analysing past the blockage so the rest of the leg still gets metrics.
                for (int cell = 0; cell < sliceCells; cell++)
                {
                    reachable[slice * sliceCells + cell] = !blockedTight[slice * sliceCells + cell];
                }
            }
        }

        private void DilateInto(int fromSlice, int stepX, int stepY)
        {
            int offset = fromSlice * sliceCells;
            System.Array.Clear(scratch, 0, sliceCells);
            for (int column = 0; column < columns; column++)
            {
                for (int level = 0; level < levels; level++)
                {
                    if (!reachable[offset + column * levels + level])
                    {
                        continue;
                    }
                    int firstColumn = Mathf.Max(0, column - stepX);
                    int lastColumn = Mathf.Min(columns - 1, column + stepX);
                    for (int c = firstColumn; c <= lastColumn; c++)
                    {
                        scratch[c * levels + level] = true;
                    }
                    int firstLevel = Mathf.Max(0, level - stepY);
                    int lastLevel = Mathf.Min(levels - 1, level + stepY);
                    for (int l = firstLevel; l <= lastLevel; l++)
                    {
                        scratch[column * levels + l] = true;
                    }
                }
            }
        }

        private bool CopyFree(int slice, bool[] blocked)
        {
            int offset = slice * sliceCells;
            bool any = false;
            for (int cell = 0; cell < sliceCells; cell++)
            {
                bool free = scratch[cell] && !blocked[offset + cell];
                reachable[offset + cell] = free;
                any |= free;
            }
            return any;
        }

        private void FillMetrics(LegMetrics metrics)
        {
            metrics.HasSafePath = failSlice < 0;
            metrics.BlockedAtZ = failSlice >= 0 ? failSlice * sliceLength : -1f;

            metrics.Narrowing.Clear();
            metrics.LongestNarrowingSeconds = 0f;
            metrics.ShortestNarrowingGapSeconds = float.PositiveInfinity;
            int segmentStart = -1;
            int lastNarrow = -1;
            for (int slice = 0; slice <= slices; slice++)
            {
                bool isNarrow = slice < slices && narrowSlice[slice];
                if (isNarrow)
                {
                    if (segmentStart < 0)
                    {
                        segmentStart = slice;
                    }
                    else if (slice - lastNarrow > MergeGapSlices + 1)
                    {
                        AddSegment(metrics, segmentStart, lastNarrow);
                        segmentStart = slice;
                    }
                    lastNarrow = slice;
                }
            }
            if (segmentStart >= 0)
            {
                AddSegment(metrics, segmentStart, lastNarrow);
            }
            for (int i = 1; i < metrics.Narrowing.Count; i++)
            {
                float gap = context.MetersToSeconds(metrics.Narrowing[i].StartZ - metrics.Narrowing[i - 1].EndZ);
                metrics.ShortestNarrowingGapSeconds = Mathf.Min(metrics.ShortestNarrowingGapSeconds, gap);
            }

            int activeStart = ZToSlice(context.ActiveStart);
            int activeEnd = ZToSlice(context.ActiveEnd);
            float lowBandTop = context.Flight.lowBandMaxAltitude;
            var run = new int[sliceCells];
            int maxLow = 0;
            int maxAny = 0;
            int lowEndSlice = -1, lowCell = -1, anyEndSlice = -1, anyCell = -1;
            for (int slice = activeStart; slice <= activeEnd; slice++)
            {
                int offset = slice * sliceCells;
                for (int column = 0; column < columns; column++)
                {
                    for (int level = 0; level < levels; level++)
                    {
                        int cell = column * levels + level;
                        run[cell] = reachable[offset + cell] ? run[cell] + 1 : 0;
                        if (run[cell] > maxAny)
                        {
                            maxAny = run[cell];
                            anyEndSlice = slice;
                            anyCell = cell;
                        }
                        if (CellY(level) < lowBandTop && run[cell] > maxLow)
                        {
                            maxLow = run[cell];
                            lowEndSlice = slice;
                            lowCell = cell;
                        }
                    }
                }
            }
            metrics.MaxIdleLowSeconds = context.MetersToSeconds(maxLow * sliceLength);
            metrics.MaxIdleAnySeconds = context.MetersToSeconds(maxAny * sliceLength);
            LongestLowLane = MakeLane(lowEndSlice, lowCell, maxLow);
            LongestAnyLane = MakeLane(anyEndSlice, anyCell, maxAny);
        }

        private IdleLane MakeLane(int endSlice, int cell, int length)
        {
            if (endSlice < 0 || cell < 0 || length <= 0)
            {
                return default;
            }
            return new IdleLane
            {
                Exists = true,
                X = CellX(cell / levels),
                Y = CellY(cell % levels),
                StartZ = (endSlice - length + 1) * sliceLength,
                EndZ = endSlice * sliceLength
            };
        }

        private void AddSegment(LegMetrics metrics, int firstSlice, int lastSlice)
        {
            var segment = new NarrowingSegment { StartZ = firstSlice * sliceLength, EndZ = (lastSlice + 1) * sliceLength };
            metrics.Narrowing.Add(segment);
            metrics.LongestNarrowingSeconds = Mathf.Max(metrics.LongestNarrowingSeconds, context.MetersToSeconds(segment.EndZ - segment.StartZ));
        }

        private void ExtractSafePath(List<Vector3> path)
        {
            path.Clear();
            int last = slices - 1;
            float preferredY = context.Flight.startAltitude;
            if (!TryNearestReachable(last, 0f, preferredY, out int column, out int level))
            {
                return;
            }
            var reversed = new List<Vector3>(slices / PathSampleStride + 2);
            for (int slice = last; slice >= 0; slice--)
            {
                if (slice % PathSampleStride == 0 || slice == last)
                {
                    reversed.Add(new Vector3(CellX(column), CellY(level), slice * sliceLength));
                }
                if (slice == 0)
                {
                    break;
                }
                if (!TryStepBack(slice, ref column, ref level))
                {
                    TryNearestReachable(slice - 1, CellX(column), CellY(level), out column, out level);
                }
            }
            for (int i = reversed.Count - 1; i >= 0; i--)
            {
                path.Add(reversed[i]);
            }
        }

        private bool TryStepBack(int slice, ref int column, ref int level)
        {
            int previous = slice - 1;
            int stepX = radiusX[slice];
            int stepY = radiusY[slice];
            int bestColumn = -1;
            int bestLevel = -1;
            int bestCost = int.MaxValue;
            for (int dx = -stepX; dx <= stepX; dx++)
            {
                TryCandidate(previous, column + dx, level, Mathf.Abs(dx) + StraightBias, ref bestColumn, ref bestLevel, ref bestCost);
            }
            for (int dy = -stepY; dy <= stepY; dy++)
            {
                // Prefer staying low (where the food is) when climbing or diving is equally good.
                TryCandidate(previous, column, level + dy, Mathf.Abs(dy) + (dy > 0 ? 1 : 0), ref bestColumn, ref bestLevel, ref bestCost);
            }
            if (bestColumn < 0)
            {
                return false;
            }
            column = bestColumn;
            level = bestLevel;
            return true;
        }

        private void TryCandidate(int slice, int column, int level, int cost, ref int bestColumn, ref int bestLevel, ref int bestCost)
        {
            if (column < 0 || column >= columns || level < 0 || level >= levels)
            {
                return;
            }
            if (reachable[Index(slice, column, level)] && cost < bestCost)
            {
                bestCost = cost;
                bestColumn = column;
                bestLevel = level;
            }
        }

        private bool TryNearestReachable(int slice, float x, float y, out int bestColumn, out int bestLevel)
        {
            bestColumn = -1;
            bestLevel = -1;
            float bestDistance = float.MaxValue;
            for (int column = 0; column < columns; column++)
            {
                for (int level = 0; level < levels; level++)
                {
                    if (!reachable[Index(slice, column, level)])
                    {
                        continue;
                    }
                    float dx = CellX(column) - x;
                    float dy = CellY(level) - y;
                    float distance = dx * dx + dy * dy;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestColumn = column;
                        bestLevel = level;
                    }
                }
            }
            return bestColumn >= 0;
        }

        private int Index(int slice, int column, int level) => slice * sliceCells + column * levels + level;

        private int ZToSlice(float z) => Mathf.Clamp(Mathf.RoundToInt(z / sliceLength), 0, slices - 1);

        private float CellX(int column) => minX + column * cellSize;

        private float CellY(int level) => minY + level * cellSize;
    }
}
