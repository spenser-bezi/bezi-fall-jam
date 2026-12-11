using System.Collections.Generic;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>Finds the project's level generation assets and builds generation contexts in the editor.</summary>
    public static class LevelGenEditorUtility
    {
        /// <summary>Loads the first asset of a type in the project (null when none).</summary>
        public static T FindAsset<T>() where T : Object
        {
            string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
            return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        /// <summary>Loads every asset of a type in the project.</summary>
        public static List<T> FindAssets<T>() where T : Object
        {
            var assets = new List<T>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null)
                {
                    assets.Add(asset);
                }
            }
            return assets;
        }

        /// <summary>The route map plus every stop that has a leg (row 1 and later), in route order.</summary>
        public static List<RestStopData> GetLegStops(RouteMapData routeMap)
        {
            var stops = new List<RestStopData>();
            if (routeMap == null)
            {
                return stops;
            }
            foreach (RestStopData stop in routeMap.allStops)
            {
                if (stop != null && stop.row > 0)
                {
                    stops.Add(stop);
                }
            }
            stops.Sort((a, b) => a.row != b.row ? a.row.CompareTo(b.row) : routeMap.allStops.IndexOf(a).CompareTo(routeMap.allStops.IndexOf(b)));
            return stops;
        }

        /// <summary>Builds a generation context for a stop from the project's assets. Returns null if any is missing.</summary>
        public static LegGenerationContext CreateContext(RestStopData stop, out string error)
        {
            error = null;
            var routeMap = FindAsset<RouteMapData>();
            var settings = FindAsset<WorldGenSettings>();
            var catalog = FindAsset<LevelCatalog>();
            var flight = FindAsset<FlightBalance>();
            var flock = FindAsset<FlockBalance>();
            if (stop == null || routeMap == null || settings == null || catalog == null || flight == null || flock == null)
            {
                error = "Missing a stop, RouteMapData, WorldGenSettings, LevelCatalog, FlightBalance or FlockBalance asset.";
                return null;
            }
            return new LegGenerationContext(stop, routeMap.MaxRow, settings, catalog, flight, flock);
        }
    }
}
