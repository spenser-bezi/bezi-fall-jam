using System.Collections.Generic;
using System.Linq;
using System.Text;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>
    /// Fall Is Life > Level Gen > Pass Rate Report: generates many seeds per leg and logs how many pass validation,
    /// average metrics, and the most common issues. Run it after adding content or changing tuning.
    /// Batch: -executeMethod FallIsLife.EditorTools.LevelGenReport.RunBatch
    /// </summary>
    public static class LevelGenReport
    {
        private const int SeedsPerLeg = 60;
        private const int TopIssues = 4;

        [MenuItem("Fall Is Life/Level Gen/Pass Rate Report", false, 61)]
        public static void Run()
        {
            Debug.Log(Build(SeedsPerLeg));
        }

        public static void RunBatch()
        {
            Debug.Log(Build(SeedsPerLeg));
        }

        /// <summary>Builds the report text.</summary>
        public static string Build(int seedsPerLeg)
        {
            var routeMap = LevelGenEditorUtility.FindAsset<RouteMapData>();
            var report = new StringBuilder("[LevelGenReport]\n");
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
                if (context == null)
                {
                    return error;
                }
                var issues = new Dictionary<string, int>();
                int valid = 0;
                float hazards = 0f, idle = 0f, gap = 0f, food = 0f, narrowing = 0f, fillers = 0f, idleAny = 0f;
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                for (int seed = 1; seed <= seedsPerLeg; seed++)
                {
                    LegLayout layout = LegLayoutGenerator.Generate(context, seed);
                    valid += layout.IsValid ? 1 : 0;
                    hazards += layout.Metrics.HazardsPerTenSeconds;
                    idle += layout.Metrics.MaxIdleLowSeconds;
                    gap += layout.Metrics.MaxHazardGapSeconds;
                    food += layout.Metrics.FoodPlaced;
                    narrowing += layout.Metrics.Narrowing.Count;
                    fillers += layout.Metrics.FillerHazards;
                    idleAny += layout.Metrics.MaxIdleAnySeconds;
                    foreach (LayoutIssue issue in layout.Issues)
                    {
                        if (issue.Severity == IssueSeverity.Info)
                        {
                            continue;
                        }
                        string key = issue.Severity + ": " + System.Text.RegularExpressions.Regex.Replace(issue.Message, @"[\d\.]+", "#");
                        issues[key] = issues.TryGetValue(key, out int count) ? count + 1 : 1;
                    }
                }
                stopwatch.Stop();
                float n = seedsPerLeg;
                report.AppendLine($"Row {stop.row} {stop.displayName,-22} d={context.Difficulty:0.00} valid {valid}/{seedsPerLeg} | hazards/10s {hazards / n:0.0} | idle {idle / n:0.0}s (max {context.Targets.maxIdleSeconds:0.0}) | gap {gap / n:0.0}s (max {context.Targets.reactionInterval * 2f:0.0}) | food {food / n:0}/{context.FoodBudget:0} | tighten {narrowing / n:0.0} | fillers {fillers / n:0.0} | idle any {idleAny / n:0.0}s | {stopwatch.ElapsedMilliseconds / n:0} ms/seed");
                foreach (KeyValuePair<string, int> pair in issues.OrderByDescending(pair => pair.Value).Take(TopIssues))
                {
                    report.AppendLine($"    {pair.Value,3}x {pair.Key}");
                }
            }
            return report.ToString();
        }
    }
}
