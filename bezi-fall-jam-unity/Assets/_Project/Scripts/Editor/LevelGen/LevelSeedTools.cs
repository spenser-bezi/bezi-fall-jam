using System.Collections.Generic;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>Bulk seed-pool tools. New seeds are pinned as "unreviewed" until someone approves them in Level Review.</summary>
    public static class LevelSeedTools
    {
        private const int SeedsPerLeg = 3;
        private const int SearchMultiplier = 6;

        [MenuItem("Fall Is Life/Level Gen/Find Seeds For Legs Without Any", false, 62)]
        public static void FindSeedsForEmptyLegs()
        {
            int pinned = FindSeeds(SeedsPerLeg, onlyEmpty: true);
            Debug.Log($"[LevelSeedTools] Pinned {pinned} new unreviewed seed(s).");
        }

        /// <summary>Batch entry: fills every leg without pinned seeds.</summary>
        public static void FindSeedsBatch()
        {
            FindSeedsForEmptyLegs();
        }

        /// <summary>Searches seeds from 1 upward and pins the best valid ones. Returns how many were pinned.</summary>
        public static int FindSeeds(int perLeg, bool onlyEmpty)
        {
            int total = 0;
            var routeMap = LevelGenEditorUtility.FindAsset<RouteMapData>();
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                if (onlyEmpty && stop.layoutSeeds.Count > 0)
                {
                    continue;
                }
                LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
                if (context == null)
                {
                    Debug.LogError(error);
                    return total;
                }
                List<LegLayout> candidates = LegLayoutGenerator.SearchSeeds(context, 1, context.Settings.seedSearchAttempts * SearchMultiplier);
                Undo.RecordObject(stop, "Find Layout Seeds");
                int added = 0;
                foreach (LegLayout candidate in candidates)
                {
                    if (added >= perLeg || !candidate.IsValid)
                    {
                        break;
                    }
                    if (stop.layoutSeeds.Exists(entry => entry.seed == candidate.Seed))
                    {
                        continue;
                    }
                    stop.layoutSeeds.Add(new LayoutSeed { seed = candidate.Seed, note = $"score {candidate.Metrics.Score:0.00}" });
                    added++;
                }
                if (added < perLeg)
                {
                    Debug.LogWarning($"[LevelSeedTools] {stop.displayName}: only {added} valid seed(s) in {candidates.Count} tries.");
                }
                EditorUtility.SetDirty(stop);
                total += added;
            }
            AssetDatabase.SaveAssets();
            return total;
        }
    }
}
