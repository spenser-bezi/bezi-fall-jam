using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Builds a leg from its metadata and a seed:
    /// 1. fixed patterns and placements from the rest stop (known positions),
    /// 2. a chain of encounter patterns paced by the leg's reaction interval and intensity curve,
    /// 3. validation of the hazards (safe path, narrowing, idle lanes), then filler hazards that break straight
    ///    lanes and fill gaps, each re-validated so the safe path survives,
    /// 4. collectables: reward slots that stay reachable, then food scattered on reachable spots until the
    ///    leg's food budget is met, plus thermals and lost geese.
    /// Pure C# (no scene access), so the game, the editor preview, tests and review sheets share it.
    /// </summary>
    public static class LegLayoutGenerator
    {
        private const int MaxShiftAttempts = 3;
        private const float MinSlotFillRatio = 0.5f;
        private const float PatternDifficultySpread = 0.18f;
        private const float MinPatternWeightFactor = 0.02f;
        private const float SpacingJitter = 0.15f;
        private const float LowIntensitySpacingFactor = 1.3f;
        private const float SkipDistance = 8f;
        private const float FixedPlacementReserve = 6f;
        private const float CollectableSpacing = 8f;
        private const int ScatterAttemptsPerItem = 30;
        private const float LostGooseSearchStep = 10f;
        private const int LostGooseSearchSteps = 4;
        private const float HazardGapTolerance = 2f;
        private const float FoodBudgetTolerance = 0.8f;
        private const float HighIdleWarningFactor = 2f;
        private const int RunSeedSalt = 7919;
        private const int MaxRuntimeSearch = 8;
        private const int SeedScrambleSalt = 0x5EED;
        private const int MaxFillerFailures = 8;
        private const float FillerLateralJitter = 6f;
        private const float FillerAlongJitter = 0.25f;
        private const float HunterLateralSpread = 0.6f;
        private const float HunterSegmentMin = 0.25f;
        private const float HunterSegmentMax = 0.75f;
        private const float HunterClearance = 10f;
        private const int HunterPlacementAttempts = 6;

        /// <summary>Generates and validates one leg for a seed.</summary>
        public static LegLayout Generate(LegGenerationContext context, int seed)
        {
            return new Builder(context, seed, new LegValidator(context)).Build();
        }

        /// <summary>Generates <paramref name="attempts"/> consecutive seeds and returns them best first (valid ones before invalid).</summary>
        public static List<LegLayout> SearchSeeds(LegGenerationContext context, int firstSeed, int attempts)
        {
            var validator = new LegValidator(context);
            var results = new List<LegLayout>(attempts);
            for (int i = 0; i < attempts; i++)
            {
                results.Add(new Builder(context, firstSeed + i, validator).Build());
            }
            results.Sort((a, b) =>
            {
                if (a.IsValid != b.IsValid)
                {
                    return a.IsValid ? -1 : 1;
                }
                return a.Metrics.Score.CompareTo(b.Metrics.Score);
            });
            return results;
        }

        /// <summary>
        /// The layout used in a run: one of the stop's pinned seeds (picked by the run seed), or, when none are
        /// pinned, the best of a short seed search.
        /// </summary>
        public static LegLayout GenerateForRun(LegGenerationContext context, int runSeed)
        {
            List<LayoutSeed> pinned = context.Destination.layoutSeeds;
            uint pick = StableHash.Hash(runSeed, context.Row, (int)StableHash.Hash(context.Destination.name));
            if (pinned != null && pinned.Count > 0)
            {
                return Generate(context, pinned[(int)(pick % (uint)pinned.Count)].seed);
            }
            int firstSeed = (int)(pick % 1000000u) + RunSeedSalt;
            int attempts = Mathf.Clamp(context.Settings.seedSearchAttempts, 1, MaxRuntimeSearch);
            List<LegLayout> candidates = SearchSeeds(context, firstSeed, attempts);
            return candidates[0];
        }

        private sealed class Builder
        {
            private readonly LegGenerationContext context;
            private readonly LegLayout layout;
            private readonly LegValidator validator;
            private readonly System.Random random;
            private readonly Dictionary<SpawnableDefinition, int> counts = new Dictionary<SpawnableDefinition, int>();
            private readonly List<Vector2> reserved = new List<Vector2>();
            private readonly List<Placement> pending = new List<Placement>();
            private readonly List<SpawnableDefinition> candidates = new List<SpawnableDefinition>();
            private readonly List<EncounterPattern> patternCandidates = new List<EncounterPattern>();
            private readonly List<float> patternWeights = new List<float>();
            private int unfilledSlots;
            private string unbreakableLaneBiome;

            public Builder(LegGenerationContext context, int seed, LegValidator validator)
            {
                this.context = context;
                this.validator = validator;
                layout = new LegLayout(context, seed);
                // System.Random gives correlated sequences for neighbouring seeds; scramble first.
                random = new System.Random((int)StableHash.Hash(seed, SeedScrambleSalt, 0));
            }

            public LegLayout Build()
            {
                PlaceTerrainFeatures();
                PlaceFixedContent();
                PlacePatternChain();

                validator.Analyze(layout.Placements, layout.Metrics, layout.SafePath);
                AddFillerHazards();
                RemoveUnreachableRewards();
                PlaceHunters();
                ScatterLostGeese();
                ScatterThermals();
                ScatterFood();
                Evaluate();
                return layout;
            }

            // ------------------------------------------------------------ terrain

            /// <summary>
            /// Corridor mountains planned with the ground become hazards the validator routes around. Their stretch
            /// of the leg is reserved so patterns don't pile up against them. Backdrop features sit outside the
            /// flight bounds and stay ground-only.
            /// </summary>
            private void PlaceTerrainFeatures()
            {
                foreach (string warning in layout.Ground.Warnings)
                {
                    layout.AddIssue(IssueSeverity.Info, warning);
                }
                foreach (TerrainFeature feature in layout.Ground.Features)
                {
                    if (!feature.InCorridor || feature.Role == TerrainFeatureRole.Backdrop)
                    {
                        continue;
                    }
                    AddPlacement(feature.Definition, feature.Position, PlacementSource.Terrain, -1);
                    float minZ = float.MaxValue;
                    float maxZ = float.MinValue;
                    foreach (Bounds volume in feature.Definition.volumes)
                    {
                        minZ = Mathf.Min(minZ, feature.Position.z + volume.min.z);
                        maxZ = Mathf.Max(maxZ, feature.Position.z + volume.max.z);
                    }
                    if (minZ <= maxZ)
                    {
                        reserved.Add(new Vector2(minZ - context.Settings.minPatternGap, maxZ + context.Settings.minPatternGap));
                    }
                }
            }

            // ------------------------------------------------------------ fixed content

            private void PlaceFixedContent()
            {
                RestStopData stop = context.Destination;
                foreach (FixedPattern fixedPattern in stop.fixedPatterns)
                {
                    if (fixedPattern?.pattern == null)
                    {
                        continue;
                    }
                    int encounterIndex = AddEncounter(fixedPattern.pattern, fixedPattern.distance, fixedPattern.mirror, fixedPattern.lateralOffset, true);
                    ResolveSlots(fixedPattern.pattern, fixedPattern.distance, fixedPattern.mirror, fixedPattern.lateralOffset, encounterIndex, PlacementSource.Fixed);
                    CommitPending();
                    reserved.Add(new Vector2(fixedPattern.distance, fixedPattern.distance + fixedPattern.pattern.length));
                }
                foreach (FixedPlacement fixedPlacement in stop.fixedPlacements)
                {
                    if (fixedPlacement?.definition == null)
                    {
                        continue;
                    }
                    SpawnableDefinition definition = fixedPlacement.definition;
                    float altitude = fixedPlacement.altitude >= 0f && !definition.groundAnchored ? fixedPlacement.altitude : PickAltitude(definition);
                    AddPlacement(definition, new Vector3(fixedPlacement.lateral, altitude, fixedPlacement.distance), PlacementSource.Fixed, -1);
                    if (definition is HazardDefinition)
                    {
                        reserved.Add(new Vector2(fixedPlacement.distance - FixedPlacementReserve, fixedPlacement.distance + FixedPlacementReserve));
                    }
                }
            }

            // ------------------------------------------------------------ pattern chain

            private void PlacePatternChain()
            {
                LegTargets targets = context.Targets;
                FlockBalance flock = context.FlockBalance;
                float narrowingSpacing = (flock.maxTightenDuration + flock.tightenCooldown) * context.ForwardSpeed;
                int narrowingLeft = Mathf.RoundToInt(targets.narrowingBudget);
                float lastNarrowingEnd = float.NegativeInfinity;
                bool wantBreather = false;

                float z = context.ActiveStart;
                float end = context.ActiveEnd;
                while (z < end)
                {
                    if (TryGetReservedEnd(z, out float reservedEnd))
                    {
                        z = reservedEnd + context.Settings.minPatternGap;
                        continue;
                    }

                    float intensity = Mathf.Clamp01(context.Settings.intensityOverLeg.Evaluate(context.LegLength > 0f ? z / context.LegLength : 0f));
                    float targetDifficulty = targets.patternDifficulty * intensity;
                    bool allowNarrowing = narrowingLeft > 0 && z - lastNarrowingEnd >= narrowingSpacing;
                    EncounterPattern pattern = PickPattern(z, end, targetDifficulty, allowNarrowing, wantBreather);
                    wantBreather = false;
                    if (pattern == null)
                    {
                        z += SkipDistance;
                        continue;
                    }

                    if (!TryPlacePattern(pattern, z))
                    {
                        z += SkipDistance;
                        continue;
                    }

                    if (pattern.requiresNarrowing)
                    {
                        narrowingLeft--;
                        lastNarrowingEnd = z + pattern.length;
                        wantBreather = true;
                    }

                    float interval = targets.reactionInterval * context.ForwardSpeed * Mathf.Lerp(LowIntensitySpacingFactor, 1f, intensity);
                    interval *= 1f + RandomRange(-SpacingJitter, SpacingJitter);
                    z = Mathf.Max(z + interval, z + pattern.length + context.Settings.minPatternGap);
                }
            }

            private EncounterPattern PickPattern(float z, float end, float targetDifficulty, bool allowNarrowing, bool wantBreather)
            {
                patternCandidates.Clear();
                patternWeights.Clear();
                foreach (EncounterPattern pattern in context.Catalog.patterns)
                {
                    if (pattern == null || pattern.slots.Count == 0 || !pattern.FitsDifficulty(context.Difficulty))
                    {
                        continue;
                    }
                    if (pattern.isBreather != wantBreather || (pattern.requiresNarrowing && !allowNarrowing))
                    {
                        continue;
                    }
                    if (z + pattern.length > end || OverlapsReserved(z, z + pattern.length))
                    {
                        continue;
                    }
                    float closeness = (pattern.difficulty - targetDifficulty) / PatternDifficultySpread;
                    float weight = pattern.weight * context.Leg.GetTagMultiplier(pattern.tags) *
                                   Mathf.Max(MinPatternWeightFactor, Mathf.Exp(-closeness * closeness));
                    if (weight > 0f)
                    {
                        patternCandidates.Add(pattern);
                        patternWeights.Add(weight);
                    }
                }
                if (patternCandidates.Count == 0)
                {
                    return wantBreather ? PickPattern(z, end, targetDifficulty, allowNarrowing, false) : null;
                }
                int index = WeightedRandom.PickIndex(patternWeights, weight => weight, RandomValue());
                return index >= 0 ? patternCandidates[index] : null;
            }

            private bool TryPlacePattern(EncounterPattern pattern, float z)
            {
                int hazardSlots = 0;
                foreach (PatternSlot slot in pattern.slots)
                {
                    if (slot.role == SlotRole.Hazard)
                    {
                        hazardSlots++;
                    }
                }

                for (int attempt = 0; attempt < MaxShiftAttempts; attempt++)
                {
                    bool mirror = pattern.mirrorable && RandomValue() < 0.5f;
                    float shift = RandomRange(-pattern.lateralShift, pattern.lateralShift);
                    int filledHazards = ResolveSlots(pattern, z, mirror, shift, layout.Encounters.Count, PlacementSource.Pattern);
                    bool lastAttempt = attempt == MaxShiftAttempts - 1;
                    bool goodEnough = hazardSlots == 0 || filledHazards >= Mathf.CeilToInt(hazardSlots * MinSlotFillRatio);
                    if (goodEnough || (lastAttempt && filledHazards > 0))
                    {
                        AddEncounter(pattern, z, mirror, shift, false);
                        CommitPending();
                        return true;
                    }
                    DiscardPending();
                }
                return false;
            }

            /// <summary>Fills a pattern's slots into the pending list. Returns how many hazard slots were filled.</summary>
            private int ResolveSlots(EncounterPattern pattern, float startZ, bool mirror, float lateralOffset, int encounterIndex, PlacementSource source)
            {
                int filledHazards = 0;
                float halfWidth = context.Settings.corridorHalfWidth;
                foreach (PatternSlot slot in pattern.slots)
                {
                    if (slot.chance < 1f && RandomValue() >= slot.chance)
                    {
                        continue;
                    }
                    float x = Mathf.Clamp((mirror ? -slot.position.x : slot.position.x) + lateralOffset, -halfWidth, halfWidth);
                    float z = startZ + slot.position.y;
                    BiomeData biome = layout.Ground.GetBiomeAt(x, z);
                    SpawnableDefinition definition = PickDefinition(slot, biome);
                    if (definition == null)
                    {
                        unfilledSlots++;
                        continue;
                    }
                    float altitude = slot.altitudeMode == SlotAltitude.Fixed && !definition.groundAnchored ? slot.altitude : PickAltitude(definition);
                    pending.Add(new Placement { Definition = definition, Position = new Vector3(x, altitude, z), Source = source, EncounterIndex = encounterIndex });
                    if (slot.role == SlotRole.Hazard)
                    {
                        filledHazards++;
                    }
                }
                return filledHazards;
            }

            private SpawnableDefinition PickDefinition(PatternSlot slot, BiomeData biome)
            {
                candidates.Clear();
                if (slot.role == SlotRole.Hazard)
                {
                    foreach (HazardDefinition hazard in context.Catalog.hazards)
                    {
                        candidates.Add(hazard);
                    }
                }
                else
                {
                    foreach (CollectableDefinition collectable in context.Catalog.collectables)
                    {
                        candidates.Add(collectable);
                    }
                }
                int index = WeightedRandom.PickIndex(candidates, definition => GetWeight(definition, slot.tags, biome), RandomValue());
                return index >= 0 ? candidates[index] : null;
            }

            private float GetWeight(SpawnableDefinition definition, IReadOnlyList<SpawnTag> wantedTags, BiomeData biome)
            {
                if (definition == null || definition.prefab == null || !definition.HasAnyTag(wantedTags) || !definition.AllowsGround(biome))
                {
                    return 0f;
                }
                float traitMultiplier = context.Leg.GetTagMultiplier(definition.tags);
                if (definition.minDifficulty > context.Difficulty && traitMultiplier <= 1f)
                {
                    return 0f;
                }
                if (definition.maxPerLeg > 0 && GetCount(definition) + CountPending(definition) >= definition.maxPerLeg)
                {
                    return 0f;
                }
                return definition.weight * traitMultiplier;
            }

            // ------------------------------------------------------------ filler hazards

            /// <summary>
            /// Breaks the longest straight lane (or fills the longest hazard gap) with one landscape-appropriate
            /// hazard at a time, re-validating after each. A hazard that removes the safe path or adds tightening
            /// beyond the budget is taken back out.
            /// </summary>
            private void AddFillerHazards()
            {
                LegMetrics metrics = layout.Metrics;
                int narrowingLimit = Mathf.Max(Mathf.RoundToInt(context.Targets.narrowingBudget), metrics.Narrowing.Count);
                bool narrowingWasOk = NarrowingTimingOk(metrics);
                int added = 0;
                int failures = 0;
                while (added < context.Settings.maxFillerHazards && failures < MaxFillerFailures)
                {
                    if (!TryGetFillerTarget(failures, out Vector3 spot, out bool isLowLane))
                    {
                        break;
                    }
                    HazardDefinition hazard = PickFillerHazard(spot);
                    if (hazard == null)
                    {
                        if (isLowLane && string.IsNullOrEmpty(unbreakableLaneBiome))
                        {
                            BiomeData biome = layout.Ground.GetBiomeAt(spot.x, spot.z);
                            unbreakableLaneBiome = biome != null ? biome.id : "?";
                        }
                        failures++;
                        continue;
                    }
                    float altitude = hazard.groundAnchored ? 0f : ClampToBand(hazard, spot.y);
                    AddPlacement(hazard, new Vector3(spot.x, altitude, spot.z), PlacementSource.Filler, -1);
                    Placement trial = layout.Placements[layout.Placements.Count - 1];
                    validator.AddHazardTrial(trial, metrics, layout.SafePath);
                    bool narrowingOk = metrics.Narrowing.Count <= narrowingLimit && (!narrowingWasOk || NarrowingTimingOk(metrics));
                    if (metrics.HasSafePath && narrowingOk)
                    {
                        added++;
                        failures = 0;
                        continue;
                    }
                    layout.Placements.RemoveAt(layout.Placements.Count - 1);
                    counts[trial.Definition] = GetCount(trial.Definition) - 1;
                    validator.RevertTrial(metrics, layout.SafePath);
                    failures++;
                }
                metrics.FillerHazards = added;
            }

            /// <summary>Where the next filler goes: the longest low lane, else the longest hazard gap, else (hard legs) any long lane.</summary>
            private bool TryGetFillerTarget(int failures, out Vector3 spot, out bool isLowLane)
            {
                isLowLane = false;
                LegMetrics metrics = layout.Metrics;
                LegTargets targets = context.Targets;
                float along = 0.5f + (failures == 0 ? 0f : RandomRange(-FillerAlongJitter, FillerAlongJitter));
                float jitter = failures == 0 ? 0f : RandomRange(-FillerLateralJitter, FillerLateralJitter);

                if (metrics.MaxIdleLowSeconds > targets.maxIdleSeconds && validator.LongestLowLane.Exists)
                {
                    isLowLane = true;
                    spot = LaneSpot(validator.LongestLowLane, along, jitter);
                    return true;
                }

                if (TryGetLargestHazardGap(out float gapStart, out float gapEnd) &&
                    context.MetersToSeconds(gapEnd - gapStart) > targets.reactionInterval * HazardGapTolerance)
                {
                    float z = Mathf.Lerp(gapStart, gapEnd, along);
                    Vector3 onPath = GetSafePathPoint(z);
                    spot = new Vector3(Mathf.Clamp(onPath.x + jitter, -context.Settings.corridorHalfWidth, context.Settings.corridorHalfWidth), onPath.y, z);
                    return true;
                }

                if (context.Difficulty >= context.Settings.breakHighLanesFromDifficulty &&
                    metrics.MaxIdleAnySeconds > targets.maxIdleSeconds * HighIdleWarningFactor && validator.LongestAnyLane.Exists)
                {
                    spot = LaneSpot(validator.LongestAnyLane, along, jitter);
                    return true;
                }
                spot = Vector3.zero;
                return false;
            }

            /// <summary>Every tightened stretch fits in the max tighten time and they are spaced by the cooldown.</summary>
            private bool NarrowingTimingOk(LegMetrics metrics)
            {
                FlockBalance flock = context.FlockBalance;
                bool durationOk = metrics.LongestNarrowingSeconds <= flock.maxTightenDuration - 2f * flock.spacingSmoothTime;
                bool spacingOk = metrics.Narrowing.Count <= 1 || metrics.ShortestNarrowingGapSeconds >= flock.tightenCooldown + flock.spacingSmoothTime;
                return durationOk && spacingOk;
            }

            private Vector3 LaneSpot(LegValidator.IdleLane lane, float along, float jitter)
            {
                float halfWidth = context.Settings.corridorHalfWidth;
                return new Vector3(Mathf.Clamp(lane.X + jitter, -halfWidth, halfWidth), lane.Y, Mathf.Lerp(lane.StartZ, lane.EndZ, along));
            }

            private HazardDefinition PickFillerHazard(Vector3 spot)
            {
                BiomeData biome = layout.Ground.GetBiomeAt(spot.x, spot.z);
                candidates.Clear();
                foreach (HazardDefinition hazard in context.Catalog.hazards)
                {
                    candidates.Add(hazard);
                }
                int index = WeightedRandom.PickIndex(candidates, definition =>
                {
                    var hazard = (HazardDefinition)definition;
                    return Covers(hazard, spot.y) ? GetWeight(hazard, null, biome) : 0f;
                }, RandomValue());
                return index >= 0 ? (HazardDefinition)candidates[index] : null;
            }

            /// <summary>True when the hazard, placed for a lane at this altitude, blocks that altitude.</summary>
            private bool Covers(HazardDefinition hazard, float altitude)
            {
                if (hazard.volumes.Count == 0)
                {
                    return false;
                }
                float placedAt = hazard.groundAnchored ? 0f : ClampToBand(hazard, altitude);
                float pad = hazard.driftExtents.y + context.Settings.gooseRadius;
                foreach (Bounds volume in hazard.volumes)
                {
                    if (altitude >= placedAt + volume.min.y - pad && altitude <= placedAt + volume.max.y + pad)
                    {
                        return true;
                    }
                }
                return false;
            }

            private float ClampToBand(SpawnableDefinition definition, float altitude)
            {
                Vector2 range = context.Flight.GetBandRange(definition.band);
                return Mathf.Clamp(altitude, range.x, range.y);
            }

            private bool TryGetLargestHazardGap(out float start, out float end)
            {
                var hazardZ = new List<float>();
                foreach (Placement placement in layout.Placements)
                {
                    if (placement.IsHazard && placement.Position.z >= context.ActiveStart && placement.Position.z <= context.ActiveEnd)
                    {
                        hazardZ.Add(placement.Position.z);
                    }
                }
                hazardZ.Sort();
                start = context.ActiveStart;
                end = context.ActiveStart;
                float previous = context.ActiveStart;
                hazardZ.Add(context.ActiveEnd);
                foreach (float z in hazardZ)
                {
                    if (z - previous > end - start)
                    {
                        start = previous;
                        end = z;
                    }
                    previous = z;
                }
                return end > start;
            }

            private Vector3 GetSafePathPoint(float z)
            {
                Vector3 best = new Vector3(0f, context.Flight.startAltitude, z);
                float bestDistance = float.MaxValue;
                foreach (Vector3 point in layout.SafePath)
                {
                    float distance = Mathf.Abs(point.z - z);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = point;
                    }
                }
                return new Vector3(best.x, best.y, z);
            }

            // ------------------------------------------------------------ collectables

            private void RemoveUnreachableRewards()
            {
                for (int i = layout.Placements.Count - 1; i >= 0; i--)
                {
                    Placement placement = layout.Placements[i];
                    if (placement.IsHazard)
                    {
                        continue;
                    }
                    GetPickupReach(placement.Definition, out float top, out float radius);
                    Vector3 position = placement.Position;
                    float reachTop = placement.Definition.groundAnchored ? top : position.y + radius;
                    bool reachable = validator.IsReachableNear(position.z, position.x, reachTop, radius, false) &&
                                     !validator.OverlapsHazard(position + Vector3.up * Mathf.Min(top * 0.5f, radius), radius * 0.5f);
                    if (!reachable)
                    {
                        layout.Placements.RemoveAt(i);
                        counts[placement.Definition] = GetCount(placement.Definition) - 1;
                        layout.Metrics.RemovedUnreachable++;
                    }
                }
            }

            // ------------------------------------------------------------ hunters

            /// <summary>
            /// One hunter per hunterLevel pip, spread evenly through the active zone. Hunters only threaten the Low
            /// band, so they are not given volumes and the validator flies over them: they push the flock up, away
            /// from low food, rather than blocking a lane.
            /// </summary>
            private void PlaceHunters()
            {
                HazardDefinition hunter = context.Catalog.hunter;
                int count = context.Leg.hunterLevel;
                if (hunter == null || hunter.prefab == null || count <= 0)
                {
                    return;
                }
                float start = context.ActiveStart;
                float segment = (context.ActiveEnd - start) / count;
                float halfWidth = context.Settings.corridorHalfWidth * HunterLateralSpread;
                for (int i = 0; i < count; i++)
                {
                    Vector3 best = Vector3.zero;
                    float bestClearance = -1f;
                    // Duck blinds belong by the water: try lake shores in this hunter's stretch first.
                    List<Vector3> shores = FindShores(start + segment * i, start + segment * (i + 1), halfWidth);
                    for (int attempt = 0; attempt < HunterPlacementAttempts; attempt++)
                    {
                        float z = start + segment * (i + RandomRange(HunterSegmentMin, HunterSegmentMax));
                        Vector3 candidate = shores.Count > 0
                            ? shores[random.Next(shores.Count)]
                            : new Vector3(RandomRange(-halfWidth, halfWidth), 0f, z);
                        if (layout.Ground.GetCellAt(candidate.x, candidate.z).Kind != GroundCellKind.Land)
                        {
                            continue;
                        }
                        float clearance = GroundClearance(candidate);
                        if (clearance > bestClearance)
                        {
                            best = candidate;
                            bestClearance = clearance;
                        }
                        if (clearance >= HunterClearance)
                        {
                            break;
                        }
                    }
                    AddPlacement(hunter, best, PlacementSource.Fixed, -1);
                }
            }

            private List<Vector3> FindShores(float minZ, float maxZ, float halfWidth)
            {
                var shores = new List<Vector3>();
                LegGroundMap ground = layout.Ground;
                for (int column = ground.MinColumn; column <= ground.MaxColumn; column++)
                {
                    for (int row = ground.Grid.WorldZToRow(minZ) - 1; row <= ground.Grid.WorldZToRow(maxZ) + 1; row++)
                    {
                        Vector3 center = ground.Grid.OffsetToWorld(column, row);
                        if (ground.GetCell(column, row).Shore && Mathf.Abs(center.x) <= halfWidth && center.z >= minZ && center.z <= maxZ)
                        {
                            shores.Add(center);
                        }
                    }
                }
                return shores;
            }

            private float GroundClearance(Vector3 position)
            {
                float nearest = float.MaxValue;
                foreach (Placement placement in layout.Placements)
                {
                    if (placement.IsHazard && placement.Definition.groundAnchored)
                    {
                        Vector2 delta = new Vector2(placement.Position.x - position.x, placement.Position.z - position.z);
                        nearest = Mathf.Min(nearest, delta.magnitude);
                    }
                }
                return nearest;
            }

            private void ScatterLostGeese()
            {
                int geese = context.Leg.lostGeeseCount;
                CollectableDefinition definition = FindCollectable(PickupType.LostGoose);
                if (geese <= 0 || definition == null)
                {
                    return;
                }
                Vector2 band = context.Flight.GetBandRange(definition.band);
                float start = context.ActiveStart;
                float length = context.ActiveEnd - start;
                for (int i = 0; i < geese; i++)
                {
                    float z = start + length * (i + 1f) / (geese + 1f);
                    for (int step = 0; step <= LostGooseSearchSteps; step++)
                    {
                        float tryZ = z + (step % 2 == 0 ? 1f : -1f) * LostGooseSearchStep * ((step + 1) / 2);
                        if (TryScatter(definition, tryZ, band.x, band.y))
                        {
                            break;
                        }
                    }
                }
            }

            private void ScatterThermals()
            {
                CollectableDefinition definition = FindCollectable(PickupType.Thermal);
                if (definition == null)
                {
                    return;
                }
                for (int i = 0; i < context.ThermalCount; i++)
                {
                    for (int attempt = 0; attempt < ScatterAttemptsPerItem; attempt++)
                    {
                        GetPickupReach(definition, out float top, out _);
                        if (TryScatter(definition, RandomRange(context.ActiveStart, context.ActiveEnd), context.Flight.minAltitude, top))
                        {
                            break;
                        }
                    }
                }
            }

            private void ScatterFood()
            {
                float placed = SumFood();
                float budget = context.FoodBudget;
                candidates.Clear();
                foreach (CollectableDefinition collectable in context.Catalog.collectables)
                {
                    if (collectable != null && collectable.scatter && collectable.type == PickupType.Food)
                    {
                        candidates.Add(collectable);
                    }
                }
                if (candidates.Count == 0)
                {
                    return;
                }

                float start = context.ActiveStart * 0.5f;
                float end = context.LegLength - context.Settings.legEndClearDistance * 0.5f;
                int attempts = 0;
                int maxAttempts = ScatterAttemptsPerItem * Mathf.Max(4, Mathf.CeilToInt(budget));
                while (placed < budget && attempts++ < maxAttempts)
                {
                    int index = WeightedRandom.PickIndex(candidates, definition => GetWeight(definition, null, null), RandomValue());
                    if (index < 0)
                    {
                        break;
                    }
                    var food = (CollectableDefinition)candidates[index];
                    GetPickupReach(food, out float top, out _);
                    if (TryScatter(food, RandomRange(start, end), context.Flight.minAltitude, top))
                    {
                        placed += food.budgetCost;
                    }
                }
            }

            private bool TryScatter(CollectableDefinition definition, float z, float minAltitude, float maxAltitude)
            {
                if (z < 0f || z > context.LegLength)
                {
                    return false;
                }
                if (!validator.TryPickReachable(z, minAltitude, maxAltitude, context.Settings.corridorHalfWidth, random, out Vector2 spot))
                {
                    return false;
                }
                float altitude = definition.groundAnchored ? 0f : spot.y;
                var position = new Vector3(spot.x, altitude, z);
                GetPickupReach(definition, out float top, out float radius);
                if (!definition.AllowsGround(layout.Ground.GetBiomeAt(position.x, position.z)) ||
                    validator.OverlapsHazard(position + Vector3.up * Mathf.Min(top * 0.5f, radius), radius) ||
                    IsCrowded(position))
                {
                    return false;
                }
                AddPlacement(definition, position, PlacementSource.Scatter, -1);
                return true;
            }

            private bool IsCrowded(Vector3 position)
            {
                foreach (Placement placement in layout.Placements)
                {
                    if (placement.IsHazard)
                    {
                        continue;
                    }
                    float dx = placement.Position.x - position.x;
                    float dz = placement.Position.z - position.z;
                    if (dx * dx + dz * dz < CollectableSpacing * CollectableSpacing)
                    {
                        return true;
                    }
                }
                return false;
            }

            /// <summary>Top of the pickup volume (ground items) and its horizontal radius.</summary>
            private void GetPickupReach(SpawnableDefinition definition, out float top, out float radius)
            {
                top = context.Flight.lowBandMaxAltitude;
                radius = 2f;
                if (definition.volumes.Count == 0)
                {
                    return;
                }
                Bounds bounds = definition.volumes[0];
                for (int i = 1; i < definition.volumes.Count; i++)
                {
                    bounds.Encapsulate(definition.volumes[i]);
                }
                top = bounds.max.y;
                radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            }

            private CollectableDefinition FindCollectable(PickupType type)
            {
                foreach (CollectableDefinition collectable in context.Catalog.collectables)
                {
                    if (collectable != null && collectable.prefab != null && collectable.type == type)
                    {
                        return collectable;
                    }
                }
                return null;
            }

            private float SumFood()
            {
                float total = 0f;
                foreach (Placement placement in layout.Placements)
                {
                    CollectableDefinition collectable = placement.Collectable;
                    if (collectable != null && collectable.type == PickupType.Food)
                    {
                        total += collectable.budgetCost;
                    }
                }
                return total;
            }

            // ------------------------------------------------------------ evaluation

            private void Evaluate()
            {
                LegMetrics metrics = layout.Metrics;
                LegTargets targets = context.Targets;
                FlockBalance flock = context.FlockBalance;
                metrics.FoodBudget = context.FoodBudget;
                metrics.FoodPlaced = SumFood();
                metrics.EncounterCount = layout.Encounters.Count;

                var hazardZ = new List<float>();
                foreach (Placement placement in layout.Placements)
                {
                    if (placement.IsHazard)
                    {
                        hazardZ.Add(placement.Position.z);
                    }
                    else if (placement.Source == PlacementSource.Scatter)
                    {
                        metrics.ScatterCollectables++;
                    }
                    else
                    {
                        metrics.RewardCollectables++;
                    }
                }
                metrics.HazardCount = hazardZ.Count;
                hazardZ.Sort();
                float previous = context.ActiveStart;
                float maxGap = 0f;
                foreach (float z in hazardZ)
                {
                    maxGap = Mathf.Max(maxGap, z - previous);
                    previous = Mathf.Max(previous, z);
                }
                maxGap = Mathf.Max(maxGap, context.ActiveEnd - previous);
                metrics.MaxHazardGapSeconds = context.MetersToSeconds(maxGap);
                float activeSeconds = Mathf.Max(0.01f, context.MetersToSeconds(context.ActiveEnd - context.ActiveStart));
                metrics.HazardsPerTenSeconds = hazardZ.Count / activeSeconds * 10f;

                float score = 0f;
                if (!metrics.HasSafePath)
                {
                    layout.AddIssue(IssueSeverity.Error, $"No safe path: blocked at {metrics.BlockedAtZ:0} m even with a tightened V.");
                    score += 100f;
                }

                int narrowingBudget = Mathf.RoundToInt(targets.narrowingBudget);
                if (metrics.Narrowing.Count > narrowingBudget)
                {
                    layout.AddIssue(IssueSeverity.Error, $"Needs tightening {metrics.Narrowing.Count} times; budget is {narrowingBudget}.");
                    score += 10f * (metrics.Narrowing.Count - narrowingBudget);
                }
                float maxNarrowing = flock.maxTightenDuration - 2f * flock.spacingSmoothTime;
                if (metrics.LongestNarrowingSeconds > maxNarrowing)
                {
                    layout.AddIssue(IssueSeverity.Error, $"A tightened stretch lasts {metrics.LongestNarrowingSeconds:0.0} s; the V can only hold {maxNarrowing:0.0} s.");
                    score += 10f;
                }
                float minNarrowingGap = flock.tightenCooldown + flock.spacingSmoothTime;
                if (metrics.Narrowing.Count > 1 && metrics.ShortestNarrowingGapSeconds < minNarrowingGap)
                {
                    layout.AddIssue(IssueSeverity.Error, $"Tightened stretches only {metrics.ShortestNarrowingGapSeconds:0.0} s apart; cooldown needs {minNarrowingGap:0.0} s.");
                    score += 10f;
                }

                if (metrics.MaxIdleLowSeconds > targets.maxIdleSeconds)
                {
                    string cause = string.IsNullOrEmpty(unbreakableLaneBiome) ? string.Empty :
                        $" Lane over '{unbreakableLaneBiome}' tiles: no hazard in the catalog can stand there at this difficulty.";
                    layout.AddIssue(IssueSeverity.Error, $"Can fly straight for {metrics.MaxIdleLowSeconds:0.0} s at low altitude (max {targets.maxIdleSeconds:0.0} s).{cause}");
                }
                score += 5f * Mathf.Max(0f, metrics.MaxIdleLowSeconds - targets.maxIdleSeconds) / Mathf.Max(0.1f, targets.maxIdleSeconds);
                if (metrics.MaxIdleAnySeconds > targets.maxIdleSeconds * HighIdleWarningFactor)
                {
                    bool hardLeg = context.Difficulty >= context.Settings.breakHighLanesFromDifficulty;
                    layout.AddIssue(hardLeg ? IssueSeverity.Warning : IssueSeverity.Info,
                        $"Can fly straight for {metrics.MaxIdleAnySeconds:0.0} s at some altitude (high-altitude lane, away from the food).");
                    score += hardLeg ? 1f : 0f;
                }

                float maxHazardGap = targets.reactionInterval * HazardGapTolerance;
                if (metrics.MaxHazardGapSeconds > maxHazardGap)
                {
                    layout.AddIssue(IssueSeverity.Error, $"{metrics.MaxHazardGapSeconds:0.0} s without a hazard (max {maxHazardGap:0.0} s).");
                }
                score += 3f * Mathf.Max(0f, metrics.MaxHazardGapSeconds - maxHazardGap) / Mathf.Max(0.1f, maxHazardGap);

                if (metrics.FoodPlaced < metrics.FoodBudget * FoodBudgetTolerance)
                {
                    layout.AddIssue(IssueSeverity.Error, $"Only {metrics.FoodPlaced:0} food placed of a {metrics.FoodBudget:0} budget.");
                }
                score += 2f * Mathf.Abs(metrics.FoodPlaced - metrics.FoodBudget) / Mathf.Max(1f, metrics.FoodBudget);

                if (metrics.RemovedUnreachable > 0)
                {
                    layout.AddIssue(IssueSeverity.Info, $"{metrics.RemovedUnreachable} reward collectable(s) removed: unreachable or inside a hazard.");
                }
                if (metrics.FillerHazards > 0)
                {
                    layout.AddIssue(IssueSeverity.Info, $"{metrics.FillerHazards} filler hazard(s) added to break straight lanes or fill gaps.");
                }
                if (unfilledSlots > 0)
                {
                    layout.AddIssue(IssueSeverity.Info, $"{unfilledSlots} pattern slot(s) left empty: no definition fits the tags, difficulty or landscape.");
                }
                metrics.Score = score;
            }

            // ------------------------------------------------------------ helpers

            private int AddEncounter(EncounterPattern pattern, float z, bool mirror, float offset, bool isFixed)
            {
                layout.Encounters.Add(new Encounter
                {
                    Pattern = pattern,
                    StartZ = z,
                    EndZ = z + pattern.length,
                    Mirrored = mirror,
                    LateralOffset = offset,
                    IsFixed = isFixed
                });
                return layout.Encounters.Count - 1;
            }

            private void AddPlacement(SpawnableDefinition definition, Vector3 position, PlacementSource source, int encounterIndex)
            {
                layout.Placements.Add(new Placement { Definition = definition, Position = position, Source = source, EncounterIndex = encounterIndex });
                counts[definition] = GetCount(definition) + 1;
            }

            private void CommitPending()
            {
                foreach (Placement placement in pending)
                {
                    layout.Placements.Add(placement);
                    counts[placement.Definition] = GetCount(placement.Definition) + 1;
                }
                pending.Clear();
            }

            private void DiscardPending() => pending.Clear();

            private int GetCount(SpawnableDefinition definition) => counts.TryGetValue(definition, out int count) ? count : 0;

            private int CountPending(SpawnableDefinition definition)
            {
                int count = 0;
                foreach (Placement placement in pending)
                {
                    if (placement.Definition == definition)
                    {
                        count++;
                    }
                }
                return count;
            }

            private float PickAltitude(SpawnableDefinition definition)
            {
                if (definition.groundAnchored)
                {
                    return 0f;
                }
                Vector2 range = context.Flight.GetBandRange(definition.band);
                return RandomRange(range.x, range.y);
            }

            private bool TryGetReservedEnd(float z, out float end)
            {
                foreach (Vector2 interval in reserved)
                {
                    if (z >= interval.x && z < interval.y)
                    {
                        end = interval.y;
                        return true;
                    }
                }
                end = z;
                return false;
            }

            private bool OverlapsReserved(float start, float end)
            {
                foreach (Vector2 interval in reserved)
                {
                    if (start < interval.y && end > interval.x)
                    {
                        return true;
                    }
                }
                return false;
            }

            private float RandomValue() => (float)random.NextDouble();

            private float RandomRange(float min, float max) => min + (float)random.NextDouble() * (max - min);
        }
    }
}
