using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Everything the generator needs for one leg, plus the targets derived from the leg's metadata
    /// (route row, hazard pips, snack density, traits, wind, length).
    /// </summary>
    public sealed class LegGenerationContext
    {
        public RestStopData Destination { get; }
        public LegSettings Leg { get; }
        public int Row { get; }
        public int MaxRow { get; }
        public WorldGenSettings Settings { get; }
        public LevelCatalog Catalog { get; }
        public FlightBalance Flight { get; }
        public FlockBalance FlockBalance { get; }

        /// <summary>0 = easiest leg of the run, 1 = hardest. Rows dominate; hazard pips shift within a row.</summary>
        public float Difficulty { get; }
        public LegTargets Targets { get; }
        public float ForwardSpeed { get; }
        public float LegLength { get; }
        public float FlightSeconds { get; }
        public float FoodBudget { get; }
        public int ThermalCount { get; }
        public FlockFootprint Footprint { get; }

        /// <summary>Start of the stretch where hazards are placed (leg-local meters).</summary>
        public float ActiveStart => Mathf.Min(Settings.legStartClearDistance, LegLength * 0.5f);

        /// <summary>End of the stretch where hazards are placed (leg-local meters).</summary>
        public float ActiveEnd => Mathf.Max(ActiveStart, LegLength - Settings.legEndClearDistance);

        public LegGenerationContext(RestStopData destination, int maxRow, WorldGenSettings settings, LevelCatalog catalog,
            FlightBalance flight, FlockBalance flockBalance)
        {
            Destination = destination;
            Leg = destination.leg;
            Row = destination.row;
            MaxRow = maxRow;
            Settings = settings;
            Catalog = catalog;
            Flight = flight;
            FlockBalance = flockBalance;

            Difficulty = CalculateDifficulty(Row, maxRow, Leg.EffectiveHazardLevel, settings.hazardPipStep);
            Targets = settings.GetTargets(Difficulty);
            float wind = Mathf.Clamp(Leg.windSpeed, -flight.maxWindModifier, flight.maxWindModifier);
            ForwardSpeed = Mathf.Max(flight.minForwardSpeed, flight.baseForwardSpeed + wind);
            LegLength = Mathf.Max(0f, Leg.distanceMeters);
            FlightSeconds = LegLength / ForwardSpeed;
            FoodBudget = FlightSeconds * settings.GetFoodPerSecond(Leg.snackDensity) * Mathf.Max(0f, Leg.SnackMultiplier);
            ThermalCount = Mathf.RoundToInt(settings.GetThermals(Leg.snackDensity));
            Footprint = new FlockFootprint(flockBalance, settings.validationFlockSize);
        }

        /// <summary>
        /// Difficulty in [0, 1]. Each route row adds one step; each hazard pip above/below 2 adds hazardPipStep.
        /// With a step of 0.5 or less, every leg in row N is at least as hard as every leg in row N-1.
        /// </summary>
        public static float CalculateDifficulty(int row, int maxRow, int effectiveHazard, float hazardPipStep)
        {
            float pipOffset = hazardPipStep * (effectiveHazard - 2);
            float range = Mathf.Max(0, maxRow - 1) + 2f * hazardPipStep;
            if (range <= 0f)
            {
                return 0f;
            }
            float rating = Mathf.Max(0, row - 1) + pipOffset + hazardPipStep;
            return Mathf.Clamp01(rating / range);
        }

        /// <summary>Converts meters along the leg to seconds of flight.</summary>
        public float MetersToSeconds(float meters) => meters / ForwardSpeed;
    }
}
