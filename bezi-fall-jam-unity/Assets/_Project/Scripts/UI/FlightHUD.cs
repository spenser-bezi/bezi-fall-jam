using System.Collections.Generic;
using FallIsLife.Core;
using FallIsLife.Flight;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>
    /// Flight HUD: route progress up top, speedometer and altimeter bottom left, flock and Food bottom center,
    /// abilities bottom right, plus hazard callouts and world-space straggler markers.
    /// </summary>
    public class FlightHUD : UIScreen
    {
        private const string FlightCodeName = "flight-code";
        private const string RouteFromName = "route-from";
        private const string RouteToName = "route-to";
        private const string ProgressDotName = "progress-dot";
        private const string GaugeHostName = "speed-gauge-host";
        private const string AltimeterHostName = "altimeter-host";
        private const string EtaName = "eta-label";
        private const string ProgressFillName = "progress-fill";
        private const string TrafficWarningName = "traffic-warning";
        private const string GeeseLabelName = "geese-label";
        private const string GeeseIconsName = "geese-icons";
        private const string FoodFillName = "food-fill";
        private const string WindLabelName = "wind-label";
        private const string MarkerLayerName = "marker-layer";
        private const string TightenLabelName = "tighten-label";
        private const string AbilityBarName = "ability-bar";
        private const string HiddenClass = "hidden";
        private const string LowMeterClass = "hud-food__fill--low";
        private const string MarkerClass = "straggler-marker";
        private const string FlightCodeFormat = "HONK-{0:00}";
        private const float MarkerHeightOffset = 2.5f;
        private const string TailwindColor = "#5FB7B0";
        private const string HeadwindColor = "#E07A2F";
        private const string JetStreamColor = "#F2C46B";
        private const string StormColor = "#FF6B5A";

        [SerializeField] private float warningDisplayDuration = 2.5f;
        [Tooltip("Hazards within this many meters (X) of the leader read as AHEAD instead of left/right.")]
        [SerializeField] private float hazardAheadHalfWidth = 15f;
        [Range(0f, 1f)]
        [SerializeField] private float lowMeterThreshold = 0.25f;
        [Tooltip("Top of the speedometer scale, in mph.")]
        [SerializeField] private float gaugeMaxMph = 80f;
        [SerializeField] private float gaugeTickStepMph = 10f;

        private readonly List<Label> markerPool = new List<Label>();
        private Label flightCodeLabel;
        private Label routeFromLabel;
        private Label routeToLabel;
        private VisualElement progressDot;
        private SpeedGauge speedGauge;
        private Altimeter altimeter;
        private bool altimeterRangeSet;
        private Label etaLabel;
        private VisualElement progressFill;
        private Label trafficWarning;
        private Label geeseLabel;
        private VisualElement geeseIcons;
        private VisualElement foodFill;
        private Label windLabel;
        private VisualElement markerLayer;
        private Label tightenLabel;
        private AbilityBar abilityBar;
        private float warningTimeRemaining;
        private int displayedFlockSize = -1;
        private Camera worldCamera;

        /// <inheritdoc />
        protected override void BindScreen(VisualElement root)
        {
            flightCodeLabel = root.Q<Label>(FlightCodeName);
            routeFromLabel = root.Q<Label>(RouteFromName);
            routeToLabel = root.Q<Label>(RouteToName);
            progressDot = root.Q<VisualElement>(ProgressDotName);
            speedGauge = new SpeedGauge();
            speedGauge.SetScale(gaugeMaxMph, gaugeTickStepMph);
            root.Q<VisualElement>(GaugeHostName)?.Insert(0, speedGauge);
            altimeter = new Altimeter();
            root.Q<VisualElement>(AltimeterHostName)?.Add(altimeter);
            altimeterRangeSet = false;
            etaLabel = root.Q<Label>(EtaName);
            progressFill = root.Q<VisualElement>(ProgressFillName);
            trafficWarning = root.Q<Label>(TrafficWarningName);
            geeseLabel = root.Q<Label>(GeeseLabelName);
            geeseIcons = root.Q<VisualElement>(GeeseIconsName);
            foodFill = root.Q<VisualElement>(FoodFillName);
            windLabel = root.Q<Label>(WindLabelName);
            markerLayer = root.Q<VisualElement>(MarkerLayerName);
            tightenLabel = root.Q<Label>(TightenLabelName);
            abilityBar = new AbilityBar(root.Q<VisualElement>(AbilityBarName));
            trafficWarning?.AddToClassList(HiddenClass);

            GameEvents.FlockSizeChanged += HandleFlockSizeChanged;
            GameEvents.ResourceChanged += HandleResourceChanged;
            GameEvents.LegProgressChanged += HandleProgressChanged;
            GameEvents.HazardWarning += HandleHazardWarning;
        }

        /// <inheritdoc />
        protected override void OnDisable()
        {
            GameEvents.FlockSizeChanged -= HandleFlockSizeChanged;
            GameEvents.ResourceChanged -= HandleResourceChanged;
            GameEvents.LegProgressChanged -= HandleProgressChanged;
            GameEvents.HazardWarning -= HandleHazardWarning;
            base.OnDisable();
        }

        /// <inheritdoc />
        protected override void Update()
        {
            base.Update();
            FlightSceneController flight = FlightSceneController.Current;
            if (flight == null || !flight.IsReady || flight.Leader == null)
            {
                return;
            }

            RunState run = flight.RunState;
            flightCodeLabel.text = $"{string.Format(FlightCodeFormat, run.DayIndex)}  ·  DAY {run.DayIndex} OF {run.TotalLegs}";
            routeFromLabel.text = run.CurrentStop != null ? run.CurrentStop.displayName : string.Empty;
            routeToLabel.text = run.NextStop != null ? run.NextStop.displayName : string.Empty;
            etaLabel.text = $"ETA {UIFormat.Duration(flight.Progress.EtaSeconds)}";

            LeaderGooseController leader = flight.Leader;
            speedGauge.SetValue(leader.ForwardSpeed * UIFormat.MphPerMetersPerSecond, leader.BoostSpeed > 0.5f, Time.deltaTime);
            if (!altimeterRangeSet && flight.FlightBalance != null)
            {
                FallIsLife.Data.FlightBalance balance = flight.FlightBalance;
                altimeter.SetRange(balance.minAltitude, balance.maxAltitude, balance.lowBandMaxAltitude, balance.midBandMaxAltitude);
                altimeterRangeSet = true;
            }
            altimeter.SetValue(
                leader.Altitude,
                $"{Mathf.RoundToInt(leader.Altitude * UIFormat.FeetPerMeterDisplay)} ft",
                leader.CurrentBand.ToString().ToUpperInvariant(),
                leader.IsInJetStream);
            windLabel.text = WindText(leader, flight.Resources.IsInStorm);
            UpdateTightenLabel(leader);
            abilityBar.Refresh(flight.Flock.Abilities, flight.Input);

            if (displayedFlockSize != flight.Flock.FlockSize)
            {
                HandleFlockSizeChanged(flight.Flock.FlockSize);
            }

            UpdateWarning();
            UpdateStragglerMarkers(flight.Flock);
        }

        private static string WindText(LeaderGooseController leader, bool inStorm)
        {
            string text = string.Empty;
            if (leader.LegWind > 0f)
            {
                text = $"<color={TailwindColor}>TAILWIND</color>";
            }
            else if (leader.LegWind < 0f)
            {
                text = $"<color={HeadwindColor}>HEADWIND</color>";
            }
            if (leader.IsInJetStream)
            {
                text += (text.Length > 0 ? "\n" : string.Empty) + $"<color={JetStreamColor}>JET STREAM</color>";
            }
            if (inStorm)
            {
                text += (text.Length > 0 ? "\n" : string.Empty) + $"<color={StormColor}>STORM</color>";
            }
            return text;
        }

        private void UpdateTightenLabel(LeaderGooseController leader)
        {
            if (tightenLabel == null)
            {
                return;
            }
            if (leader.IsTightening)
            {
                tightenLabel.text = $"V TIGHT {leader.TightenTimeRemaining:0.0}";
            }
            else if (leader.TightenCooldownRemaining > 0f)
            {
                tightenLabel.text = $"V {leader.TightenCooldownRemaining:0.0}s";
            }
            else
            {
                tightenLabel.text = string.Empty;
            }
        }

        private void HandleFlockSizeChanged(int newSize)
        {
            displayedFlockSize = newSize;
            if (geeseLabel != null)
            {
                geeseLabel.text = newSize.ToString();
            }
            FlightSceneController flight = FlightSceneController.Current;
            int startSize = flight != null && flight.Flock != null ? flight.Flock.StartingSize : newSize;
            UIFormat.FillGooseIcons(geeseIcons, newSize, Mathf.Max(0, startSize - newSize));
        }

        private void HandleResourceChanged(ResourceType type, float normalizedValue)
        {
            if (type != ResourceType.Food)
            {
                return;
            }
            UIFormat.SetFill(foodFill, normalizedValue);
            foodFill?.EnableInClassList(LowMeterClass, normalizedValue <= lowMeterThreshold);
        }

        private void HandleProgressChanged(float normalizedProgress)
        {
            UIFormat.SetFill(progressFill, normalizedProgress);
            if (progressDot != null)
            {
                progressDot.style.left = Length.Percent(Mathf.Clamp01(normalizedProgress) * UIFormat.PercentScale);
            }
        }

        private void HandleHazardWarning(string label, Vector3 worldPosition)
        {
            if (trafficWarning == null)
            {
                return;
            }
            FlightSceneController flight = FlightSceneController.Current;
            float leaderX = flight != null && flight.Leader != null ? flight.Leader.transform.position.x : 0f;
            float offsetX = worldPosition.x - leaderX;
            if (Mathf.Abs(offsetX) <= hazardAheadHalfWidth)
            {
                trafficWarning.text = $"{label.ToUpperInvariant()} AHEAD";
            }
            else
            {
                trafficWarning.text = offsetX > 0f ? $"{label.ToUpperInvariant()}  »" : $"«  {label.ToUpperInvariant()}";
            }
            trafficWarning.RemoveFromClassList(HiddenClass);
            warningTimeRemaining = warningDisplayDuration;
        }

        private void UpdateWarning()
        {
            if (warningTimeRemaining <= 0f)
            {
                return;
            }
            warningTimeRemaining -= Time.deltaTime;
            if (warningTimeRemaining <= 0f)
            {
                trafficWarning?.AddToClassList(HiddenClass);
            }
        }

        private void UpdateStragglerMarkers(FlockController flock)
        {
            if (markerLayer == null)
            {
                return;
            }
            if (worldCamera == null)
            {
                worldCamera = Camera.main;
            }

            int used = 0;
            if (worldCamera != null && Root.panel != null)
            {
                foreach (FollowerGoose follower in flock.Followers)
                {
                    if (follower == null || follower.State != GooseState.Straggling)
                    {
                        continue;
                    }
                    Vector3 worldPosition = follower.transform.position + Vector3.up * MarkerHeightOffset;
                    if (worldCamera.WorldToViewportPoint(worldPosition).z <= 0f)
                    {
                        continue;
                    }
                    Label marker = GetMarker(used++);
                    Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(Root.panel, worldPosition, worldCamera);
                    marker.style.left = panelPosition.x;
                    marker.style.top = panelPosition.y;
                    marker.text = $"{follower.StragglerTimeRemaining:0.0}";
                    marker.RemoveFromClassList(HiddenClass);
                }
            }

            for (int i = used; i < markerPool.Count; i++)
            {
                markerPool[i].AddToClassList(HiddenClass);
            }
        }

        private Label GetMarker(int index)
        {
            while (markerPool.Count <= index)
            {
                Label marker = UIFormat.Label(string.Empty, MarkerClass);
                marker.pickingMode = PickingMode.Ignore;
                markerLayer.Add(marker);
                markerPool.Add(marker);
            }
            return markerPool[index];
        }
    }
}
