using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>Why a placement exists.</summary>
    public enum PlacementSource
    {
        Pattern,
        Fixed,
        Scatter,
        /// <summary>Added by the generator to break a straight lane or fill a gap between hazards.</summary>
        Filler,
        /// <summary>A terrain feature in the corridor (mountain). Spawned with the ground, not by the placement streamer.</summary>
        Terrain
    }

    /// <summary>One hazard or collectable in a leg. Position is leg-local: X lateral, Y altitude, Z meters from the start.</summary>
    public sealed class Placement
    {
        public SpawnableDefinition Definition;
        public Vector3 Position;
        public PlacementSource Source;
        /// <summary>Index into LegLayout.Encounters, or -1.</summary>
        public int EncounterIndex = -1;

        public bool IsHazard => Definition is HazardDefinition;
        public HazardDefinition Hazard => Definition as HazardDefinition;
        public CollectableDefinition Collectable => Definition as CollectableDefinition;
    }

    /// <summary>One placed encounter pattern.</summary>
    public sealed class Encounter
    {
        public EncounterPattern Pattern;
        public float StartZ;
        public float EndZ;
        public bool Mirrored;
        public float LateralOffset;
        public bool IsFixed;
    }

    /// <summary>A stretch where the flock had to tighten to pass.</summary>
    public struct NarrowingSegment
    {
        public float StartZ;
        public float EndZ;
    }

    /// <summary>How serious a validation finding is.</summary>
    public enum IssueSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>One validation finding.</summary>
    public struct LayoutIssue
    {
        public IssueSeverity Severity;
        public string Message;

        public override string ToString() => $"[{Severity}] {Message}";
    }

    /// <summary>Numbers the team reviews for each leg.</summary>
    public sealed class LegMetrics
    {
        public bool HasSafePath;
        public float BlockedAtZ = -1f;
        public readonly List<NarrowingSegment> Narrowing = new List<NarrowingSegment>();
        public float LongestNarrowingSeconds;
        public float ShortestNarrowingGapSeconds = float.PositiveInfinity;
        public float MaxIdleLowSeconds;
        public float MaxIdleAnySeconds;
        public float MaxHazardGapSeconds;
        public float HazardsPerTenSeconds;
        public int HazardCount;
        public int EncounterCount;
        public float FoodPlaced;
        public float FoodBudget;
        public int RewardCollectables;
        public int ScatterCollectables;
        public int RemovedUnreachable;
        public int FillerHazards;
        public float Score;
    }

    /// <summary>
    /// A fully generated leg: ground (as a deterministic map), encounters, placements, an example safe path,
    /// metrics and validation issues. The same seed always gives the same layout for the same content.
    /// </summary>
    public sealed class LegLayout
    {
        public LegGenerationContext Context { get; }
        public int Seed { get; }
        public LegGroundMap Ground { get; }
        public List<Encounter> Encounters { get; } = new List<Encounter>();
        public List<Placement> Placements { get; } = new List<Placement>();
        public List<Vector3> SafePath { get; } = new List<Vector3>();
        public List<LayoutIssue> Issues { get; } = new List<LayoutIssue>();
        public LegMetrics Metrics { get; } = new LegMetrics();

        public LegLayout(LegGenerationContext context, int seed)
        {
            Context = context;
            Seed = seed;
            Ground = new LegGroundMap(context, seed);
        }

        /// <summary>True when no validation error was found.</summary>
        public bool IsValid
        {
            get
            {
                foreach (LayoutIssue issue in Issues)
                {
                    if (issue.Severity == IssueSeverity.Error)
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        /// <summary>Adds a validation finding.</summary>
        public void AddIssue(IssueSeverity severity, string message)
        {
            Issues.Add(new LayoutIssue { Severity = severity, Message = message });
        }

        /// <summary>
        /// Short hash of everything that was placed. Stored with an approved seed so the review tool can tell when
        /// new content or tuning changed what that seed generates.
        /// </summary>
        public string ComputeFingerprint()
        {
            var builder = new StringBuilder();
            CultureInfo invariant = CultureInfo.InvariantCulture;
            foreach (Placement placement in Placements)
            {
                builder.Append(placement.Definition != null ? placement.Definition.name : "null").Append('@')
                    .Append(placement.Position.x.ToString("0.0", invariant)).Append(',')
                    .Append(placement.Position.y.ToString("0.0", invariant)).Append(',')
                    .Append(placement.Position.z.ToString("0.0", invariant)).Append(';');
            }
            int lastRow = Ground.Grid.WorldZToRow(Context.LegLength);
            for (int row = 0; row <= lastRow; row++)
            {
                for (int column = Ground.MinColumn; column <= Ground.MaxColumn; column++)
                {
                    BiomeData biome = Ground.GetBiome(column, row);
                    builder.Append(biome != null ? biome.id : "-").Append('|');
                }
            }
            return StableHash.Hash(builder.ToString()).ToString("x8");
        }
    }
}
