using System;
using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>One mesh choice for a lake tile shape.</summary>
    [Serializable]
    public class LakeTileVariant
    {
        public GameObject mesh;
        [Min(0f)] public float weight = 1f;
    }

    /// <summary>A canonical lake tile shape (its edge code at yaw 0) and the meshes that build it.</summary>
    [Serializable]
    public class LakeTileShape
    {
        public string canonical;
        public List<LakeTileVariant> variants = new List<LakeTileVariant>();
    }

    /// <summary>World edge code (side 0 = -Z, clockwise) to shape plus the yaw steps that produce it.</summary>
    [Serializable]
    public class LakeTileLookup
    {
        public string code;
        public int shape;
        public List<int> yawSteps = new List<int>();
        [Tooltip("False when extra river inlets were dropped to the nearest mesh.")]
        public bool exact = true;
    }

    /// <summary>A river tile: its canonical socket code and which local sockets the current runs between.</summary>
    [Serializable]
    public class RiverTile
    {
        public string canonical;
        public GameObject mesh;
        [Tooltip("Local side the mesh's current flows from at _FlowSign = +1. -1 = no flow data (junctions).")]
        public int upstreamSide = -1;
    }

    /// <summary>
    /// The landscape kit the terrain planner builds legs from: the neighbour-adaptive lake and river tiles, the
    /// large terrain features, and how much of each a leg gets. Rebuilt by Fall Is Life > Level Gen > Rebuild
    /// Terrain Kit from the lake kit manifest and the obstacle FBXs; the amounts below are hand-tuned.
    /// </summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Terrain Kit", fileName = "TerrainKit")]
    public class TerrainKit : ScriptableObject
    {
        public const int SideCount = 6;
        public const char Land = 'L';
        public const char Water = 'W';
        public const char River = 'R';

        [Header("Biomes")]
        [Tooltip("Leg biome realized as lake kit water bodies (its weight sets the lake share).")]
        public BiomeData lakeBiome;
        [Tooltip("Leg biome realized as rivers (its weight sets the river count).")]
        public BiomeData riverBiome;
        [Tooltip("Biome used next to mountains when the leg has it (foothills).")]
        public BiomeData foothillBiome;
        [Tooltip("Land biome used when a leg lists only water biomes.")]
        public BiomeData fallbackLandBiome;

        [Header("Lake and river tiles (generated)")]
        public List<LakeTileShape> lakeShapes = new List<LakeTileShape>();
        public List<LakeTileLookup> lakeLookup = new List<LakeTileLookup>();
        public List<RiverTile> riverTiles = new List<RiverTile>();
        [Tooltip("Pond with one river socket on local side 0.")]
        public GameObject riverSource;

        [Header("Features (generated, then tuned per asset)")]
        public List<TerrainFeatureDefinition> features = new List<TerrainFeatureDefinition>();

        [Header("Land")]
        [Tooltip("Average size of a land patch (meters). Larger = bigger fields and forests. Each leg biome's weight is its share of the patches.")]
        public float regionSize = 60f;
        [Tooltip("How much patch borders wobble (meters).")]
        public float regionWarp = 18f;

        [Header("Water")]
        [Tooltip("Fraction of the leg's lake weight share turned into lake hexes.")]
        [Range(0f, 1f)] public float lakeShare = 0.75f;
        public Vector2Int lakeSize = new Vector2Int(4, 13);
        [Tooltip("Destination lake radius in hexes (lateral, forward).")]
        public Vector2 destinationLakeRadius = new Vector2(5.5f, 5f);
        [Tooltip("Destination lake center, in rows past the landing point.")]
        public float destinationLakeOffsetRows = 2.5f;
        [Tooltip("Lake the flock takes off from, radius in hexes (lateral, forward). 0 = none.")]
        public Vector2 startLakeRadius = new Vector2(4.5f, 3.5f);
        [Tooltip("Start lake center, in rows behind the takeoff point.")]
        public float startLakeOffsetRows = 3f;
        [Tooltip("River biome share needed for one river; twice this for two.")]
        public float riverShareForOne = 0.08f;

        [Header("Mountains and towns")]
        [Tooltip("Meters between backdrop mountain slots along each side.")]
        public float backdropSpacing = 75f;
        [Tooltip("Chance a backdrop slot gets a mountain on legs with hills / without.")]
        [Range(0f, 1f)] public float backdropChanceHills = 0.9f;
        [Range(0f, 1f)] public float backdropChanceFlat = 0.35f;
        [Tooltip("Hexes of the corridor edge kept clear of backdrop features (meters past the corridor half-width).")]
        public float backdropInset = 12f;
        [Tooltip("Corridor landmarks per leg at the easiest and hardest difficulty (needs hills on the leg).")]
        public Vector2 corridorFeatures = new Vector2(0f, 1.2f);
        [Tooltip("Chance a hex near the center of a settlement patch is houses; it falls off toward the patch edge.")]
        [Range(0f, 1f)] public float settlementDensity = 0.45f;
        [Tooltip("Of the non-house hexes in a settlement patch, the share that are plain fields.")]
        [Range(0f, 1f)] public float plainsShare = 0.3f;
        [Tooltip("Plain grass tile for open fields between houses.")]
        public GameObject plainsTile;
        [Tooltip("Biomes mixed between the houses of a settlement patch (farms, orchards, woods).")]
        public List<BiomeData> townFill = new List<BiomeData>();
        [Tooltip("Settlement share needed for a town skyline (placed outside the flight bounds).")]
        [Range(0f, 1f)] public float townSettlementShare = 0.25f;
        public Vector2Int townSize = new Vector2Int(2, 4);
        public SpawnTag settlementTag;
        public SpawnTag hillsTag;

        [NonSerialized] private Dictionary<string, LakeTileLookup> lookupByCode;

        /// <summary>Lake tile for a world edge code. Falls back by dropping river inlets, then to a pond.</summary>
        public bool TryGetLakeTile(string code, float roll, out GameObject mesh, out int yawSteps, float yawRoll)
        {
            mesh = null;
            yawSteps = 0;
            if (lookupByCode == null || lookupByCode.Count != lakeLookup.Count)
            {
                lookupByCode = new Dictionary<string, LakeTileLookup>(lakeLookup.Count);
                foreach (LakeTileLookup entry in lakeLookup)
                {
                    lookupByCode[entry.code] = entry;
                }
            }
            if (!lookupByCode.TryGetValue(code, out LakeTileLookup lookup) &&
                !lookupByCode.TryGetValue(code.Replace(River, Land), out lookup))
            {
                return false;
            }
            LakeTileShape shape = lakeShapes[lookup.shape];
            int index = WeightedRandom.PickIndex(shape.variants, variant => variant.mesh != null ? variant.weight : 0f, roll);
            if (index < 0 || lookup.yawSteps.Count == 0)
            {
                return false;
            }
            mesh = shape.variants[index].mesh;
            yawSteps = lookup.yawSteps[Mathf.Min(lookup.yawSteps.Count - 1, (int)(yawRoll * lookup.yawSteps.Count))];
            return true;
        }

        /// <summary>
        /// River tile whose sockets match a world code. Returns the yaw and the flow sign that makes the current run
        /// from the upstream side.
        /// </summary>
        public bool TryGetRiverTile(string code, int upstreamSide, out GameObject mesh, out int yawSteps, out int flowSign)
        {
            mesh = null;
            yawSteps = 0;
            flowSign = 1;
            foreach (RiverTile tile in riverTiles)
            {
                if (tile.mesh == null)
                {
                    continue;
                }
                for (int yaw = 0; yaw < SideCount; yaw++)
                {
                    if (Rotate(tile.canonical, yaw) != code)
                    {
                        continue;
                    }
                    mesh = tile.mesh;
                    yawSteps = yaw;
                    if (tile.upstreamSide >= 0 && upstreamSide >= 0)
                    {
                        flowSign = (tile.upstreamSide + yaw) % SideCount == upstreamSide ? 1 : -1;
                    }
                    return true;
                }
            }
            return false;
        }

        /// <summary>World code of a canonical code turned by yaw steps: local side k lands on world side k + yaw.</summary>
        public static string Rotate(string canonical, int yawSteps)
        {
            var world = new char[SideCount];
            for (int k = 0; k < SideCount; k++)
            {
                world[(k + yawSteps) % SideCount] = canonical[k];
            }
            return new string(world);
        }
    }
}
