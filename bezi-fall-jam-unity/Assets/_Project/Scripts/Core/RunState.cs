using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Core
{
    /// <summary>Outcome of the whole run.</summary>
    public enum RunOutcome
    {
        InProgress,
        Won,
        Lost
    }

    /// <summary>
    /// Plain C# state for one migration run. Owned by GameFlowManager and read by every phase scene.
    /// </summary>
    public class RunState
    {
        /// <summary>1-based day of the leg that is planned or being flown next.</summary>
        public int DayIndex { get; set; } = 1;
        /// <summary>Seed for this run: picks the route connections and each leg's pinned layout seed.</summary>
        public int Seed { get; private set; }
        /// <summary>This run's connections between rest stops.</summary>
        public RouteGraph Route { get; private set; } = new RouteGraph();
        public RestStopData CurrentStop { get; set; }
        public RestStopData NextStop { get; set; }
        public int FlockSize { get; set; }
        public int StartingFlockSize { get; set; }
        public float Food { get; set; }
        public int TotalLegs { get; set; }
        public int TotalRecruits { get; set; }
        public int SnacksEaten { get; set; }
        /// <summary>Store currency, earned per leg and spent at the night store.</summary>
        public int Feathers { get; set; }
        /// <summary>Powerup levels bought this run (all locked at the start).</summary>
        public PowerupLoadout Powerups { get; } = new PowerupLoadout();
        public RunOutcome Outcome { get; set; } = RunOutcome.InProgress;
        public bool IsDebugRun { get; set; }
        public NightReport LastNight { get; set; }
        public List<LegResult> History { get; } = new List<LegResult>();
        public List<RestStopData> VisitedStops { get; } = new List<RestStopData>();
        public Dictionary<GooseLossReason, int> GeeseLostByReason { get; } = new Dictionary<GooseLossReason, int>();

        /// <summary>Creates a fresh run at the route's start stop using balance start values and a random seed.</summary>
        public static RunState CreateNew(RouteMapData routeMap, FlockBalance flockBalance, ResourceBalance resourceBalance)
        {
            return CreateNew(routeMap, flockBalance, resourceBalance, System.Environment.TickCount);
        }

        /// <summary>Creates a fresh run with a specific seed (same seed = same route connections and leg layouts).</summary>
        public static RunState CreateNew(RouteMapData routeMap, FlockBalance flockBalance, ResourceBalance resourceBalance, int seed)
        {
            var state = new RunState
            {
                Seed = seed,
                Route = RouteGraph.Create(routeMap, seed),
                CurrentStop = routeMap != null ? routeMap.startStop : null,
                FlockSize = flockBalance.startingFlockSize,
                StartingFlockSize = flockBalance.startingFlockSize,
                Food = resourceBalance.startingFood,
                TotalLegs = routeMap != null ? routeMap.TotalLegs : 0
            };
            if (state.CurrentStop != null)
            {
                state.VisitedStops.Add(state.CurrentStop);
            }
            foreach (GooseLossReason reason in System.Enum.GetValues(typeof(GooseLossReason)))
            {
                state.GeeseLostByReason[reason] = 0;
            }
            return state;
        }

        /// <summary>Adds feathers earned on a leg to the purse and to the last night's report.</summary>
        public void AwardFeathers(int amount)
        {
            if (amount <= 0)
            {
                return;
            }
            Feathers += amount;
            if (LastNight != null)
            {
                LastNight.feathersEarned += amount;
            }
        }

        /// <summary>Total geese that ever belonged to the flock this run (start + recruits).</summary>
        public int TotalGeeseThisRun => StartingFlockSize + TotalRecruits;

        /// <summary>Returns how many geese were lost for a reason across the run.</summary>
        public int GetLost(GooseLossReason reason)
        {
            return GeeseLostByReason.TryGetValue(reason, out int count) ? count : 0;
        }

        /// <summary>Folds a completed leg into the run totals.</summary>
        public void ApplyLegResult(LegResult result)
        {
            History.Add(result);
            FlockSize = result.geeseAtEnd;
            Food = result.foodAtEnd;
            TotalRecruits += result.recruits;
            SnacksEaten += result.snacksEaten;
            foreach (GooseLossReason reason in System.Enum.GetValues(typeof(GooseLossReason)))
            {
                GeeseLostByReason[reason] = GetLost(reason) + result.GetLost(reason);
            }
        }

        /// <summary>
        /// Applies the GDD §6 feeding rule plus overnight recruits at the current stop and returns the report.
        /// refillFraction = min(1, capacity / flockSize); meter += (max - meter) * refillFraction.
        /// </summary>
        public NightReport ApplyNightRest(RestStopData stop, LegResult lastLeg, ResourceBalance resourceBalance, FlockBalance flockBalance)
        {
            var report = new NightReport
            {
                dayCompleted = DayIndex,
                lakeName = stop != null ? stop.displayName : string.Empty,
                geeseStartedLeg = lastLeg.geeseAtStart,
                geeseArrived = FlockSize,
                foodBefore = Food
            };

            if (stop != null && FlockSize > 0)
            {
                float foodRefill = Mathf.Min(1f, (float)stop.foodCapacity / FlockSize);
                Food += (resourceBalance.maxMeter - Food) * foodRefill;

                int recruits = stop.recruitsOnArrival;
                foreach (RouteTraitData trait in stop.leg.traits)
                {
                    if (trait == null || trait.recruitsBonus <= 0)
                    {
                        continue;
                    }
                    recruits += trait.recruitsBonus;
                    report.traitMessages.Add($"{trait.displayName}: {trait.recruitsBonus} geese joined you!");
                }

                int roomInFlock = flockBalance.maxFlockSize - FlockSize;
                int acceptedRecruits = Mathf.Clamp(recruits, 0, roomInFlock);
                FlockSize += acceptedRecruits;
                TotalRecruits += acceptedRecruits;
                report.geeseRecruited = acceptedRecruits;
            }

            report.foodAfter = Food;
            LastNight = report;
            return report;
        }

        /// <summary>Star rating per GDD §9: arrive, arrive with the two-star minimum, arrive with the starting flock size.</summary>
        public int CalculateStars(FlockBalance flockBalance)
        {
            if (Outcome != RunOutcome.Won || FlockSize <= 0)
            {
                return 0;
            }
            if (FlockSize >= StartingFlockSize)
            {
                return flockBalance.maxStars;
            }
            if (FlockSize >= flockBalance.twoStarMinGeese)
            {
                return flockBalance.maxStars - 1;
            }
            return 1;
        }
    }
}
