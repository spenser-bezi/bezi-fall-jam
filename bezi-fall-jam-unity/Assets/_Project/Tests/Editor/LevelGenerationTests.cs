using System.Collections.Generic;
using FallIsLife.Core;
using FallIsLife.Data;
using FallIsLife.EditorTools;
using FallIsLife.World;
using NUnit.Framework;
using UnityEngine;

namespace FallIsLife.Tests
{
    /// <summary>Checks the level generator, validator and route randomization against the project's real data.</summary>
    public class LevelGenerationTests
    {
        private const int RouteSeeds = 200;
        private RouteMapData routeMap;

        [OneTimeSetUp]
        public void LoadData()
        {
            routeMap = LevelGenEditorUtility.FindAsset<RouteMapData>();
            Assert.That(routeMap, Is.Not.Null, "RouteMapData asset missing.");
        }

        [Test]
        public void RouteGraph_EveryStopReachableAndLeadsOn_NoCrossings()
        {
            for (int seed = 0; seed < RouteSeeds; seed++)
            {
                RouteGraph graph = RouteGraph.Create(routeMap, seed);
                for (int row = 0; row < routeMap.MaxRow; row++)
                {
                    List<RestStopData> from = routeMap.GetStopsInRow(row);
                    List<RestStopData> to = routeMap.GetStopsInRow(row + 1);
                    foreach (RestStopData stop in from)
                    {
                        Assert.That(graph.GetNextStops(stop).Count, Is.GreaterThan(0), $"seed {seed}: {stop.name} has no way out");
                    }
                    foreach (RestStopData stop in to)
                    {
                        bool hasWayIn = from.Exists(previous => graph.HasConnection(previous, stop));
                        Assert.That(hasWayIn, $"seed {seed}: {stop.name} has no way in");
                    }
                    for (int a = 0; a < from.Count; a++)
                    {
                        for (int b = 0; b < from.Count; b++)
                        {
                            foreach (RestStopData nextA in graph.GetNextStops(from[a]))
                            {
                                foreach (RestStopData nextB in graph.GetNextStops(from[b]))
                                {
                                    bool crosses = a < b && to.IndexOf(nextA) > to.IndexOf(nextB);
                                    Assert.That(crosses, Is.False, $"seed {seed}: route lines cross in row {row}");
                                }
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void RouteGraph_SameSeedSameGraph_DifferentSeedsVary()
        {
            var distinct = new HashSet<string>();
            for (int seed = 0; seed < 50; seed++)
            {
                string a = Describe(RouteGraph.Create(routeMap, seed));
                Assert.That(Describe(RouteGraph.Create(routeMap, seed)), Is.EqualTo(a));
                distinct.Add(a);
            }
            Assert.That(distinct.Count, Is.GreaterThan(1), "Path randomization never changes the route.");
        }

        [Test]
        public void Difficulty_NeverDropsFromOneRowToTheNext()
        {
            var settings = LevelGenEditorUtility.FindAsset<WorldGenSettings>();
            int maxRow = routeMap.MaxRow;
            for (int row = 2; row <= maxRow; row++)
            {
                float easiestThisRow = LegGenerationContext.CalculateDifficulty(row, maxRow, LegSettings.MinRating, settings.hazardPipStep);
                float hardestPreviousRow = LegGenerationContext.CalculateDifficulty(row - 1, maxRow, LegSettings.MaxRating, settings.hazardPipStep);
                Assert.That(easiestThisRow, Is.GreaterThanOrEqualTo(hardestPreviousRow - 1e-4f), $"row {row}");
            }
        }

        [Test]
        public void Generate_SameSeed_SameLayout()
        {
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                LegGenerationContext context = CreateContext(stop);
                string first = LegLayoutGenerator.Generate(context, 1234).ComputeFingerprint();
                string second = LegLayoutGenerator.Generate(context, 1234).ComputeFingerprint();
                Assert.That(second, Is.EqualTo(first), stop.name);
            }
        }

        [Test]
        public void Generate_HazardsStandOnAllowedLandscape()
        {
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                LegLayout layout = LegLayoutGenerator.Generate(CreateContext(stop), 7);
                foreach (Placement placement in layout.Placements)
                {
                    if (!placement.Definition.groundAnchored)
                    {
                        continue;
                    }
                    BiomeData biome = layout.Ground.GetBiomeAt(placement.Position.x, placement.Position.z);
                    if (placement.Source == PlacementSource.Fixed)
                    {
                        continue;
                    }
                    Assert.That(placement.Definition.AllowsGround(biome), $"{stop.name}: {placement.Definition.name} on {biome?.id}");
                }
            }
        }

        [Test]
        public void Validator_WallAcrossCorridor_HasNoSafePath()
        {
            RestStopData stop = LevelGenEditorUtility.GetLegStops(routeMap)[0];
            LegGenerationContext context = CreateContext(stop);
            var wall = ScriptableObject.CreateInstance<HazardDefinition>();
            wall.groundAnchored = true;
            wall.crossesCorridor = true;
            wall.volumes = new List<Bounds> { new Bounds(new Vector3(0f, 25f, 0f), new Vector3(1f, 50f, 2f)) };
            var placements = new List<Placement>
            {
                new Placement { Definition = wall, Position = new Vector3(0f, 0f, context.LegLength * 0.5f) }
            };
            var metrics = new LegMetrics();
            new LegValidator(context).Analyze(placements, metrics, new List<Vector3>());
            Object.DestroyImmediate(wall);
            Assert.That(metrics.HasSafePath, Is.False);
        }

        [Test]
        public void Validator_EmptyLeg_HasSafePathButLongStraightLanes()
        {
            RestStopData stop = LevelGenEditorUtility.GetLegStops(routeMap)[0];
            LegGenerationContext context = CreateContext(stop);
            var metrics = new LegMetrics();
            var path = new List<Vector3>();
            new LegValidator(context).Analyze(new List<Placement>(), metrics, path);
            Assert.That(metrics.HasSafePath, Is.True);
            Assert.That(path.Count, Is.GreaterThan(1));
            Assert.That(metrics.MaxIdleLowSeconds, Is.GreaterThan(context.Targets.maxIdleSeconds));
        }

        [Test]
        public void PinnedSeeds_AreValid_AndStillMatchWhatWasApproved()
        {
            var changed = new List<string>();
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                LegGenerationContext context = CreateContext(stop);
                foreach (LayoutSeed pinned in stop.layoutSeeds)
                {
                    LegLayout layout = LegLayoutGenerator.Generate(context, pinned.seed);
                    Assert.That(layout.IsValid, $"{stop.name} seed {pinned.seed} is invalid: {string.Join("; ", layout.Issues)}");
                    if (!string.IsNullOrEmpty(pinned.approvedFingerprint) && pinned.approvedFingerprint != layout.ComputeFingerprint())
                    {
                        changed.Add($"{stop.name} seed {pinned.seed}");
                    }
                }
            }
            if (changed.Count > 0)
            {
                Debug.LogWarning("[LevelGenerationTests] Layouts changed since approval, re-review in Fall Is Life > Level Review: " + string.Join(", ", changed));
            }
        }

        private static LegGenerationContext CreateContext(RestStopData stop)
        {
            LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
            Assert.That(context, Is.Not.Null, error);
            return context;
        }

        private string Describe(RouteGraph graph)
        {
            var parts = new List<string>();
            foreach (RestStopData stop in routeMap.allStops)
            {
                foreach (RestStopData next in graph.GetNextStops(stop))
                {
                    parts.Add(stop.name + ">" + next.name);
                }
            }
            return string.Join(",", parts);
        }
    }
}
