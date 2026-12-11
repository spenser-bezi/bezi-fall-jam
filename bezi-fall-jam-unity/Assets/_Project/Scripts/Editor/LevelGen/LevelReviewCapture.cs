using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FallIsLife.EditorTools
{
    /// <summary>
    /// Renders review sheets for generated legs: a top-down render with an overlay (hazards by altitude band,
    /// collectables, example safe path, tighten stretches), a side elevation, and a chase-camera view, plus an
    /// index.md with every leg's metrics. Output goes to LevelReview/ at the repository root (git-ignored).
    /// Run from Fall Is Life > Level Review, or in batch mode:
    /// Unity -batchmode -quit -projectPath ... -executeMethod FallIsLife.EditorTools.LevelReviewCapture.CaptureAllBatch
    /// </summary>
    public static class LevelReviewCapture
    {
        private const float PixelsPerMeter = 4f;
        private const float SidePixelsPerMeter = 5f;
        private const float MarginMeters = 20f;
        private const float LateralViewHalfWidth = 80f;
        private const float SidePanelTopAltitude = 46f;
        private const int StatusStripHeight = 10;
        private const int NarrowingStripHeight = 8;
        private const int GapBetweenPanels = 6;
        private const int ViewWidth = 1600;
        private const int ViewHeight = 900;
        private const float CameraHeight = 300f;
        private const int CandidatesPerUnpinnedStop = 3;
        private const string OutputArgument = "-levelReviewOut";

        private static readonly Color Background = new Color(0.12f, 0.12f, 0.14f);
        private static readonly Color PathColor = new Color(0.25f, 1f, 0.35f);
        private static readonly Color NarrowingColor = new Color(0.65f, 0.35f, 1f);
        private static readonly Color GuideColor = new Color(1f, 1f, 1f, 0.35f);
        private static readonly Color ValidColor = new Color(0.2f, 0.75f, 0.3f);
        private static readonly Color InvalidColor = new Color(0.9f, 0.2f, 0.2f);

        /// <summary>Batch-mode entry point: captures every leg and exits.</summary>
        public static void CaptureAllBatch()
        {
            string output = GetArgument(OutputArgument) ?? DefaultOutputFolder();
            string index = CaptureAll(output);
            Debug.Log($"[LevelReviewCapture] Wrote {index}");
        }

        /// <summary>Default output: LevelReview/yyyy-MM-dd_HHmm next to the Unity project.</summary>
        public static string DefaultOutputFolder()
        {
            string repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(repositoryRoot, "LevelReview", DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Captures every pinned seed of every leg (or the best few candidate seeds for legs with none pinned)
        /// and writes index.md. Returns the index path.
        /// </summary>
        public static string CaptureAll(string outputFolder)
        {
            var routeMap = LevelGenEditorUtility.FindAsset<RouteMapData>();
            var layouts = new List<LegLayout>();
            foreach (RestStopData stop in LevelGenEditorUtility.GetLegStops(routeMap))
            {
                LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
                if (context == null)
                {
                    Debug.LogError($"[LevelReviewCapture] {error}");
                    return null;
                }
                if (stop.layoutSeeds.Count > 0)
                {
                    foreach (LayoutSeed pinned in stop.layoutSeeds)
                    {
                        layouts.Add(LegLayoutGenerator.Generate(context, pinned.seed));
                    }
                }
                else
                {
                    List<LegLayout> candidates = LegLayoutGenerator.SearchSeeds(context, 1, context.Settings.seedSearchAttempts);
                    for (int i = 0; i < Mathf.Min(CandidatesPerUnpinnedStop, candidates.Count); i++)
                    {
                        layouts.Add(candidates[i]);
                    }
                }
            }
            return Capture(layouts, outputFolder);
        }

        /// <summary>Captures the given layouts and writes index.md. Returns the index path.</summary>
        public static string Capture(IReadOnlyList<LegLayout> layouts, string outputFolder)
        {
            Directory.CreateDirectory(outputFolder);
            SceneSetup[] previousSetup = Application.isBatchMode ? null : EditorSceneManager.GetSceneManagerSetup();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return null;
            }

            // Opening a scene unloads unreferenced assets (the stops), so remember stop + seed and regenerate after.
            var requests = new List<(string stopGuid, int seed)>();
            foreach (LegLayout requested in layouts)
            {
                requests.Add((AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(requested.Context.Destination)), requested.Seed));
            }

            var rows = new List<string>();
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                for (int i = 0; i < requests.Count; i++)
                {
                    var stop = AssetDatabase.LoadAssetAtPath<RestStopData>(AssetDatabase.GUIDToAssetPath(requests[i].stopGuid));
                    LegGenerationContext context = LevelGenEditorUtility.CreateContext(stop, out string error);
                    if (context == null)
                    {
                        Debug.LogError($"[LevelReviewCapture] {error}");
                        continue;
                    }
                    LegLayout layout = LegLayoutGenerator.Generate(context, requests[i].seed);
                    string baseName = $"{layout.Context.Row}_{Sanitize(layout.Context.Destination.name)}_seed{layout.Seed}";
                    EditorUtility.DisplayProgressBar("Level Review", baseName, i / (float)Mathf.Max(1, layouts.Count));
                    CaptureLayout(layout, outputFolder, baseName);
                    rows.Add(BuildIndexRow(layout, baseName));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (previousSetup != null && previousSetup.Length > 0)
                {
                    EditorSceneManager.RestoreSceneManagerSetup(previousSetup);
                }
            }

            string indexPath = Path.Combine(outputFolder, "index.md");
            File.WriteAllText(indexPath, BuildIndex(rows));
            return indexPath;
        }

        private static void CaptureLayout(LegLayout layout, string folder, string baseName)
        {
            GameObject root = LevelPreviewBuilder.Build(layout, HideFlags.None);
            try
            {
                float zMin = -MarginMeters;
                float zMax = layout.Context.LegLength + MarginMeters;
                int width = Mathf.CeilToInt((zMax - zMin) * PixelsPerMeter);
                int topHeight = Mathf.CeilToInt(2f * LateralViewHalfWidth * PixelsPerMeter);
                Color32[] top = RenderTopDown(zMin, zMax, width, topHeight);

                int sideHeight = Mathf.CeilToInt(SidePanelTopAltitude * SidePixelsPerMeter);
                int totalHeight = sideHeight + GapBetweenPanels + topHeight + NarrowingStripHeight + StatusStripHeight;
                var canvas = new ReviewCanvas(width, totalHeight, Background);
                int topY = sideHeight + GapBetweenPanels;
                canvas.Blit(top, width, topHeight, topY);
                DrawTopOverlay(canvas, layout, zMin, topY, topHeight);
                DrawSidePanel(canvas, layout, zMin, sideHeight);
                DrawStrips(canvas, layout, zMin, topY + topHeight);
                WritePng(canvas.ToTexture(), Path.Combine(folder, baseName + ".png"));

                Texture2D view = RenderChaseView(layout);
                WritePng(view, Path.Combine(folder, baseName + "_view.png"));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------ rendering

        private static Color32[] RenderTopDown(float zMin, float zMax, int width, int height)
        {
            var cameraObject = new GameObject("ReviewCamera");
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = LateralViewHalfWidth;
                camera.aspect = width / (float)height;
                camera.nearClipPlane = 1f;
                camera.farClipPlane = CameraHeight * 2f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;
                // Screen right = +Z (flight direction), screen up = -X (the flock's left).
                camera.transform.SetPositionAndRotation(new Vector3(0f, CameraHeight, (zMin + zMax) * 0.5f), Quaternion.Euler(90f, -90f, 0f));
                return RenderToPixels(camera, width, height);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        private static Texture2D RenderChaseView(LegLayout layout)
        {
            var cameraObject = new GameObject("ReviewChaseCamera");
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.fieldOfView = 50f;
                camera.nearClipPlane = 0.5f;
                camera.farClipPlane = 1500f;
                camera.aspect = ViewWidth / (float)ViewHeight;
                Vector3 position = new Vector3(0f, 55f, -45f);
                Vector3 lookAt = new Vector3(0f, 0f, layout.Context.LegLength * 0.35f);
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
                Color32[] pixels = RenderToPixels(camera, ViewWidth, ViewHeight);
                var texture = new Texture2D(ViewWidth, ViewHeight, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture;
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        private static Color32[] RenderToPixels(Camera camera, int width, int height)
        {
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    camera.Render();
                }
                RenderTexture.active = target;
                var readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readback.Apply();
                Color32[] pixels = readback.GetPixels32();
                Object.DestroyImmediate(readback);
                return pixels;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        // ------------------------------------------------------------ overlays

        private static void DrawTopOverlay(ReviewCanvas canvas, LegLayout layout, float zMin, int panelY, int panelHeight)
        {
            LegGenerationContext context = layout.Context;
            float U(float z) => (z - zMin) * PixelsPerMeter;
            float V(float x) => panelY + (LateralViewHalfWidth - x) * PixelsPerMeter;

            float corridor = context.Settings.corridorHalfWidth;
            canvas.Line(U(0f), V(corridor), U(context.LegLength), V(corridor), GuideColor, 1);
            canvas.Line(U(0f), V(-corridor), U(context.LegLength), V(-corridor), GuideColor, 1);
            canvas.Line(U(context.ActiveStart), panelY, U(context.ActiveStart), panelY + panelHeight, GuideColor, 1);
            canvas.Line(U(context.ActiveEnd), panelY, U(context.ActiveEnd), panelY + panelHeight, GuideColor, 1);

            foreach (Encounter encounter in layout.Encounters)
            {
                canvas.Line(U(encounter.StartZ), panelY, U(encounter.StartZ), panelY + 14, Color.white, 2);
            }

            foreach (Placement placement in layout.Placements)
            {
                Color color = LevelPreviewBuilder.GetColor(placement, context.Flight);
                if (placement.IsHazard)
                {
                    foreach (Bounds volume in placement.Definition.volumes)
                    {
                        Vector3 min = placement.Position + volume.min;
                        Vector3 max = placement.Position + volume.max;
                        if (placement.Hazard.crossesCorridor)
                        {
                            min.x = -LateralViewHalfWidth;
                            max.x = LateralViewHalfWidth;
                        }
                        canvas.FillRect(U(min.z), V(min.x), U(max.z), V(max.x), new Color(color.r, color.g, color.b, 0.25f));
                        canvas.StrokeRect(U(min.z), V(min.x), U(max.z), V(max.x), color, 2);
                    }
                    Vector2 drift = placement.Definition.driftExtents;
                    if (drift.x > 0f)
                    {
                        canvas.Line(U(placement.Position.z), V(placement.Position.x - drift.x), U(placement.Position.z), V(placement.Position.x + drift.x), color, 1);
                    }
                    continue;
                }
                float amount = placement.Collectable != null ? placement.Collectable.budgetCost : 1f;
                float radius = Mathf.Clamp(3f + amount, 4f, 14f);
                canvas.FillCircle(U(placement.Position.z), V(placement.Position.x), radius, color);
                if (placement.Source != PlacementSource.Scatter)
                {
                    canvas.StrokeCircle(U(placement.Position.z), V(placement.Position.x), radius + 2f, Color.black, 2f);
                }
            }

            for (int i = 1; i < layout.SafePath.Count; i++)
            {
                Vector3 a = layout.SafePath[i - 1];
                Vector3 b = layout.SafePath[i];
                canvas.Line(U(a.z), V(a.x), U(b.z), V(b.x), PathColor, 3);
            }
        }

        private static void DrawSidePanel(ReviewCanvas canvas, LegLayout layout, float zMin, int panelHeight)
        {
            LegGenerationContext context = layout.Context;
            FlightBalance flight = context.Flight;
            float U(float z) => (z - zMin) * PixelsPerMeter;
            float W(float y) => y * SidePixelsPerMeter;

            canvas.FillRect(0, 0, canvas.Width, panelHeight, new Color(0.18f, 0.2f, 0.24f));
            canvas.FillRect(0, 0, canvas.Width, W(flight.minAltitude), new Color(0.25f, 0.3f, 0.2f));
            foreach (float altitude in new[] { flight.lowBandMaxAltitude, flight.midBandMaxAltitude, flight.maxAltitude })
            {
                canvas.Line(0, W(altitude), canvas.Width, W(altitude), GuideColor, 1);
            }

            foreach (Placement placement in layout.Placements)
            {
                Color color = LevelPreviewBuilder.GetColor(placement, flight);
                if (placement.IsHazard)
                {
                    foreach (Bounds volume in placement.Definition.volumes)
                    {
                        Vector3 min = placement.Position + volume.min;
                        Vector3 max = placement.Position + volume.max;
                        canvas.FillRect(U(min.z), W(min.y), U(max.z), W(max.y), new Color(color.r, color.g, color.b, 0.3f));
                        canvas.StrokeRect(U(min.z), W(min.y), U(max.z), W(max.y), color, 1);
                    }
                    continue;
                }
                float y = placement.Definition.groundAnchored ? flight.minAltitude : placement.Position.y;
                canvas.FillCircle(U(placement.Position.z), W(y), 4f, color);
            }

            for (int i = 1; i < layout.SafePath.Count; i++)
            {
                Vector3 a = layout.SafePath[i - 1];
                Vector3 b = layout.SafePath[i];
                canvas.Line(U(a.z), W(a.y), U(b.z), W(b.y), PathColor, 2);
            }
        }

        private static void DrawStrips(ReviewCanvas canvas, LegLayout layout, float zMin, int y)
        {
            float U(float z) => (z - zMin) * PixelsPerMeter;
            foreach (NarrowingSegment segment in layout.Metrics.Narrowing)
            {
                canvas.FillRect(U(segment.StartZ), y, U(segment.EndZ), y + NarrowingStripHeight - 1, NarrowingColor);
            }
            int statusY = y + NarrowingStripHeight;
            canvas.FillRect(0, statusY, canvas.Width, statusY + StatusStripHeight - 1, layout.IsValid ? ValidColor : InvalidColor);
        }

        // ------------------------------------------------------------ index

        private static string BuildIndexRow(LegLayout layout, string baseName)
        {
            LegMetrics metrics = layout.Metrics;
            LegGenerationContext context = layout.Context;
            string review = GetReviewStatus(layout);
            var issues = new StringBuilder();
            foreach (LayoutIssue issue in layout.Issues)
            {
                if (issue.Severity != IssueSeverity.Info)
                {
                    issues.Append(issue.Severity == IssueSeverity.Error ? "❌ " : "⚠️ ").Append(issue.Message).Append("<br>");
                }
            }
            return string.Format(CultureInfo.InvariantCulture,
                "| {0} | {1} | {2:0.00} | {3} | {4} | {5} | {6} | {7:0.0} | {8:0.0}s / {9:0.0}s | {10:0.0}s (any {11:0.0}s) | {12} | {13:0}/{14:0} | {15} | [sheet]({16}.png) · [view]({16}_view.png) |",
                context.Row, context.Destination.displayName, context.Difficulty, layout.Seed, layout.IsValid ? "✅" : "❌", review,
                metrics.HazardCount, metrics.HazardsPerTenSeconds, metrics.MaxHazardGapSeconds, context.Targets.reactionInterval * 2f,
                metrics.MaxIdleLowSeconds, metrics.MaxIdleAnySeconds, metrics.Narrowing.Count, metrics.FoodPlaced, metrics.FoodBudget,
                issues.Length > 0 ? issues.ToString() : "—", baseName);
        }

        /// <summary>Approved (fingerprint matches), changed since approval, unreviewed, or a candidate (not pinned).</summary>
        public static string GetReviewStatus(LegLayout layout)
        {
            foreach (LayoutSeed pinned in layout.Context.Destination.layoutSeeds)
            {
                if (pinned.seed != layout.Seed)
                {
                    continue;
                }
                if (string.IsNullOrEmpty(pinned.approvedFingerprint))
                {
                    return "unreviewed";
                }
                return pinned.approvedFingerprint == layout.ComputeFingerprint() ? "approved" : "changed";
            }
            return "candidate";
        }

        private static string BuildIndex(List<string> rows)
        {
            var builder = new StringBuilder();
            builder.AppendLine("# Level review");
            builder.AppendLine();
            builder.AppendLine($"Generated {DateTime.Now:yyyy-MM-dd HH:mm}. Each sheet: top = top-down (flight left to right, flock's left side up), bottom = side elevation.");
            builder.AppendLine();
            builder.AppendLine("Legend: red = low hazards, orange = mid, magenta = high; yellow = food (bigger = more food), cyan = thermal, white = lost goose; ringed = pattern reward slot; green line = example safe path; purple strip = must tighten; bottom bar green/red = valid/invalid; white ticks = encounter starts.");
            builder.AppendLine();
            builder.AppendLine("| Row | Leg to | Difficulty | Seed | Valid | Review | Hazards | Hazards/10s | Max hazard gap / limit | Max straight flight (low) | Tightens | Food / budget | Issues | Images |");
            builder.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (string row in rows)
            {
                builder.AppendLine(row);
            }
            return builder.ToString();
        }

        private static void WritePng(Texture2D texture, string path)
        {
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static string Sanitize(string name)
        {
            var builder = new StringBuilder(name.Length);
            foreach (char character in name)
            {
                builder.Append(char.IsLetterOrDigit(character) ? character : '_');
            }
            return builder.ToString();
        }

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length - 1; i++)
            {
                if (arguments[i] == name)
                {
                    return arguments[i + 1];
                }
            }
            return null;
        }
    }
}
