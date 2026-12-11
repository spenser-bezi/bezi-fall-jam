using System;
using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Where the terrain planner may put a feature.</summary>
    [Flags]
    public enum TerrainFeatureRole
    {
        None = 0,
        /// <summary>Outside the flight corridor: frames the leg and hides the edge of the world.</summary>
        Backdrop = 1,
        /// <summary>Inside the corridor: a landmark the flock must route around.</summary>
        Corridor = 2,
        /// <summary>Part of a town core on settlement legs.</summary>
        Town = 4
    }

    /// <summary>
    /// A large hazard that is part of the landscape (mountains, skyscrapers). The terrain planner places it on the
    /// hex grid with its whole footprint reserved, the ground streamer spawns it with the tiles, and the validator
    /// treats its volumes like any other hazard. Rebuilt from the FBX by Fall Is Life > Level Gen > Rebuild Terrain Kit.
    /// </summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Terrain Feature", fileName = "Feature_")]
    public class TerrainFeatureDefinition : HazardDefinition
    {
        [Header("Terrain")]
        public TerrainFeatureRole roles = TerrainFeatureRole.Backdrop;
        [Tooltip("Hexes covered, as Unity axial (q, r) offsets from the anchor. Read from the SOCKET_Hex_* markers.")]
        public List<Vector2Int> footprint = new List<Vector2Int> { Vector2Int.zero };
        [Tooltip("Tile spawned under each footprint hex. Empty = the feature is the ground itself (mountains).")]
        public GameObject footprintTile;
        [Tooltip("Keep these many hexes around the footprint free of other features.")]
        [Min(0)] public int clearance = 1;
    }
}
