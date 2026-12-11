using System.Collections.Generic;
using System.IO;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>
    /// Fall Is Life > Level Review: generate any leg with any seed, read its metrics and issues, preview it in the
    /// Scene view, manage the leg's pinned seed pool (pin, approve, remove, find new seeds), and capture review
    /// sheets for the team.
    /// </summary>
    public class LevelReviewWindow : EditorWindow
    {
        private const string MenuPath = "Fall Is Life/Level Review";
        private const int SeedsToFind = 3;
        private const int SearchMultiplier = 4;
        private const float PreviewPathHeightOffset = 0.5f;

        private readonly List<RestStopData> stops = new List<RestStopData>();
        private int stopIndex;
        private int seed = 1;
        private LegLayout layout;
        private GameObject previewRoot;
        private Vector2 scroll;
        private string lastOutput;

        [MenuItem(MenuPath, false, 60)]
        public static void Open()
        {
            GetWindow<LevelReviewWindow>("Level Review").Show();
        }

        private void OnEnable()
        {
            RefreshStops();
            SceneView.duringSceneGui += DrawSceneOverlay;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawSceneOverlay;
            ClearPreview();
        }

        private void RefreshStops()
        {
            stops.Clear();
            stops.AddRange(LevelGenEditorUtility.GetLegStops(LevelGenEditorUtility.FindAsset<RouteMapData>()));
            stopIndex = Mathf.Clamp(stopIndex, 0, Mathf.Max(0, stops.Count - 1));
        }

        private RestStopData CurrentStop => stops.Count > 0 ? stops[stopIndex] : null;

        private void OnGUI()
        {
            if (stops.Count == 0)
            {
                EditorGUILayout.HelpBox("No route map with legs found.", MessageType.Warning);
                if (GUILayout.Button("Refresh"))
                {
                    RefreshStops();
                }
                return;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawGenerationControls();
            EditorGUILayout.Space();
            DrawSeedPool();
            EditorGUILayout.Space();
            DrawLayoutReport();
            EditorGUILayout.Space();
            DrawCaptureControls();
            EditorGUILayout.EndScrollView();
        }

        private void DrawGenerationControls()
        {
            EditorGUILayout.LabelField("Leg", EditorStyles.boldLabel);
            var labels = new string[stops.Count];
            for (int i = 0; i < stops.Count; i++)
            {
                labels[i] = $"Row {stops[i].row}: {stops[i].displayName}";
            }
            int newIndex = EditorGUILayout.Popup("Destination", stopIndex, labels);
            if (newIndex != stopIndex)
            {
                stopIndex = newIndex;
                layout = null;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                seed = EditorGUILayout.IntField("Seed", seed);
                if (GUILayout.Button("◀", GUILayout.Width(28)))
                {
                    seed--;
                    Generate();
                }
                if (GUILayout.Button("▶", GUILayout.Width(28)))
                {
                    seed++;
                    Generate();
                }
                if (GUILayout.Button("Random", GUILayout.Width(64)))
                {
                    seed = Random.Range(1, 1000000);
                    Generate();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate"))
                {
                    Generate();
                }
                if (GUILayout.Button(previewRoot != null ? "Rebuild Scene Preview" : "Build Scene Preview"))
                {
                    Generate();
                    BuildPreview();
                }
                using (new EditorGUI.DisabledScope(previewRoot == null))
                {
                    if (GUILayout.Button("Clear Preview"))
                    {
                        ClearPreview();
                    }
                }
            }
        }

        private void DrawSeedPool()
        {
            RestStopData stop = CurrentStop;
            EditorGUILayout.LabelField($"Pinned seeds ({stop.layoutSeeds.Count})", EditorStyles.boldLabel);
            if (stop.layoutSeeds.Count == 0)
            {
                EditorGUILayout.HelpBox("No pinned seeds: the game searches for a valid seed at runtime. Pin reviewed seeds so every run uses a layout the team approved.", MessageType.Info);
            }
            for (int i = 0; i < stop.layoutSeeds.Count; i++)
            {
                LayoutSeed pinned = stop.layoutSeeds[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    string status = string.IsNullOrEmpty(pinned.approvedFingerprint) ? "unreviewed" : "approved";
                    if (layout != null && layout.Seed == pinned.seed && layout.Context.Destination == stop)
                    {
                        status = LevelReviewCapture.GetReviewStatus(layout);
                    }
                    EditorGUILayout.LabelField($"{pinned.seed}", GUILayout.Width(80));
                    EditorGUILayout.LabelField(status, GUILayout.Width(80));
                    pinned.note = EditorGUILayout.TextField(pinned.note);
                    if (GUILayout.Button("Load", GUILayout.Width(48)))
                    {
                        seed = pinned.seed;
                        Generate();
                    }
                    if (GUILayout.Button("Remove", GUILayout.Width(60)))
                    {
                        ModifyStop(stop, "Remove Layout Seed", () => stop.layoutSeeds.RemoveAt(i));
                        GUIUtility.ExitGUI();
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(layout == null))
                {
                    if (GUILayout.Button("Pin Current Seed"))
                    {
                        Pin(stop, layout, false);
                    }
                    if (GUILayout.Button("Approve Current Seed"))
                    {
                        Pin(stop, layout, true);
                    }
                }
                if (GUILayout.Button($"Find {SeedsToFind} New Seeds"))
                {
                    FindSeeds(stop);
                }
            }
        }

        private void DrawLayoutReport()
        {
            if (layout == null)
            {
                EditorGUILayout.HelpBox("Press Generate to build this leg.", MessageType.None);
                return;
            }
            LegGenerationContext context = layout.Context;
            LegMetrics metrics = layout.Metrics;
            LegTargets targets = context.Targets;
            EditorGUILayout.LabelField("Layout", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Status", layout.IsValid ? "Valid" : "INVALID", layout.IsValid ? EditorStyles.label : EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Difficulty", $"{context.Difficulty:0.00} (row {context.Row}, hazard pips {context.Leg.EffectiveHazardLevel})");
            EditorGUILayout.LabelField("Leg", $"{context.LegLength:0} m at {context.ForwardSpeed:0.0} m/s = {context.FlightSeconds:0.0} s");
            EditorGUILayout.LabelField("Encounters", $"{metrics.EncounterCount} patterns, {metrics.HazardCount} hazards ({metrics.HazardsPerTenSeconds:0.0} per 10 s)");
            EditorGUILayout.LabelField("Reaction", $"target every {targets.reactionInterval:0.0} s, longest gap {metrics.MaxHazardGapSeconds:0.0} s");
            EditorGUILayout.LabelField("Straight flight", $"low {metrics.MaxIdleLowSeconds:0.0} s (max {targets.maxIdleSeconds:0.0} s), any altitude {metrics.MaxIdleAnySeconds:0.0} s");
            EditorGUILayout.LabelField("Tightening", $"{metrics.Narrowing.Count} (budget {Mathf.RoundToInt(targets.narrowingBudget)}), longest {metrics.LongestNarrowingSeconds:0.0} s");
            EditorGUILayout.LabelField("Food", $"{metrics.FoodPlaced:0} of {metrics.FoodBudget:0} budget ({metrics.RewardCollectables} reward, {metrics.ScatterCollectables} scattered)");
            EditorGUILayout.LabelField("Fingerprint", layout.ComputeFingerprint());

            foreach (LayoutIssue issue in layout.Issues)
            {
                MessageType type = issue.Severity == IssueSeverity.Error ? MessageType.Error :
                    issue.Severity == IssueSeverity.Warning ? MessageType.Warning : MessageType.Info;
                EditorGUILayout.HelpBox(issue.Message, type);
            }

            EditorGUILayout.LabelField("Patterns", EditorStyles.miniBoldLabel);
            foreach (Encounter encounter in layout.Encounters)
            {
                string flags = (encounter.Pattern.requiresNarrowing ? " [tighten]" : string.Empty) + (encounter.IsFixed ? " [fixed]" : string.Empty);
                EditorGUILayout.LabelField($"{encounter.StartZ:0} m", $"{encounter.Pattern.DisplayName}{flags}", EditorStyles.miniLabel);
            }
        }

        private void DrawCaptureControls()
        {
            EditorGUILayout.LabelField("Review sheets", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(layout == null))
                {
                    if (GUILayout.Button("Capture Current Seed"))
                    {
                        lastOutput = LevelReviewCapture.Capture(new List<LegLayout> { layout }, LevelReviewCapture.DefaultOutputFolder());
                    }
                }
                if (GUILayout.Button("Capture All Legs"))
                {
                    lastOutput = LevelReviewCapture.CaptureAll(LevelReviewCapture.DefaultOutputFolder());
                }
            }
            if (!string.IsNullOrEmpty(lastOutput))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.SelectableLabel(lastOutput, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                    if (GUILayout.Button("Open Folder", GUILayout.Width(90)))
                    {
                        EditorUtility.RevealInFinder(lastOutput);
                    }
                }
            }
        }

        // ------------------------------------------------------------ actions

        private void Generate()
        {
            LegGenerationContext context = LevelGenEditorUtility.CreateContext(CurrentStop, out string error);
            if (context == null)
            {
                Debug.LogError($"[LevelReview] {error}");
                return;
            }
            layout = LegLayoutGenerator.Generate(context, seed);
            if (previewRoot != null)
            {
                BuildPreview();
            }
            Repaint();
            SceneView.RepaintAll();
        }

        private void Pin(RestStopData stop, LegLayout pinnedLayout, bool approve)
        {
            ModifyStop(stop, approve ? "Approve Layout Seed" : "Pin Layout Seed", () =>
            {
                LayoutSeed existing = stop.layoutSeeds.Find(entry => entry.seed == pinnedLayout.Seed);
                if (existing == null)
                {
                    existing = new LayoutSeed { seed = pinnedLayout.Seed };
                    stop.layoutSeeds.Add(existing);
                }
                if (approve)
                {
                    existing.approvedFingerprint = pinnedLayout.ComputeFingerprint();
                }
            });
        }

        private void FindSeeds(RestStopData stop)
        {
            LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
            if (context == null)
            {
                Debug.LogError($"[LevelReview] {error}");
                return;
            }
            int firstSeed = Random.Range(1, 1000000);
            List<LegLayout> candidates = LegLayoutGenerator.SearchSeeds(context, firstSeed, context.Settings.seedSearchAttempts * SearchMultiplier);
            int added = 0;
            ModifyStop(stop, "Find Layout Seeds", () =>
            {
                foreach (LegLayout candidate in candidates)
                {
                    if (added >= SeedsToFind || !candidate.IsValid)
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
            });
            if (added == 0)
            {
                Debug.LogWarning($"[LevelReview] No valid seed found for {stop.displayName} in {candidates.Count} tries. Check the issues of the best candidate (seed {candidates[0].Seed}).");
                seed = candidates[0].Seed;
            }
            else
            {
                seed = stop.layoutSeeds[stop.layoutSeeds.Count - added].seed;
            }
            Generate();
        }

        private static void ModifyStop(RestStopData stop, string undoName, System.Action change)
        {
            Undo.RecordObject(stop, undoName);
            change();
            EditorUtility.SetDirty(stop);
            AssetDatabase.SaveAssetIfDirty(stop);
        }

        private void BuildPreview()
        {
            ClearPreview();
            if (layout == null)
            {
                return;
            }
            previewRoot = LevelPreviewBuilder.Build(layout, HideFlags.DontSave);
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                view.Frame(new Bounds(new Vector3(0f, 0f, layout.Context.LegLength * 0.5f), new Vector3(140f, 40f, layout.Context.LegLength)), false);
            }
        }

        private void ClearPreview()
        {
            if (previewRoot != null)
            {
                DestroyImmediate(previewRoot);
            }
            previewRoot = null;
        }

        private void DrawSceneOverlay(SceneView view)
        {
            if (layout == null || previewRoot == null)
            {
                return;
            }
            Handles.color = Color.green;
            for (int i = 1; i < layout.SafePath.Count; i++)
            {
                Handles.DrawAAPolyLine(4f, layout.SafePath[i - 1] + Vector3.up * PreviewPathHeightOffset, layout.SafePath[i] + Vector3.up * PreviewPathHeightOffset);
            }
            foreach (Placement placement in layout.Placements)
            {
                Handles.color = LevelPreviewBuilder.GetColor(placement, layout.Context.Flight);
                foreach (Bounds volume in placement.Definition.volumes)
                {
                    Handles.DrawWireCube(placement.Position + volume.center, volume.size);
                }
            }
            Handles.color = new Color(0.65f, 0.35f, 1f);
            foreach (NarrowingSegment segment in layout.Metrics.Narrowing)
            {
                Vector3 start = new Vector3(0f, 1f, segment.StartZ);
                Vector3 end = new Vector3(0f, 1f, segment.EndZ);
                Handles.DrawAAPolyLine(10f, start, end);
                Handles.Label(start + Vector3.up * 3f, "TIGHTEN");
            }
        }
    }
}
