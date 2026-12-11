using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>The route map (GDD §3 / §8): rest stops in rows. Connections are randomized per run (see RouteGraph).</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Route Map", fileName = "RouteMap_")]
    public class RouteMapData : ScriptableObject
    {
        public RestStopData startStop;
        public RestStopData destinationStop;
        [Tooltip("Stops in each row are listed left to right on the chart in this order.")]
        public List<RestStopData> allStops = new List<RestStopData>();

        [Header("Path randomization")]
        [Tooltip("Builds new connections between rows every run. Off = use each stop's authored Next Stops.")]
        public bool randomizePaths = true;
        [Tooltip("Most choices a stop offers for the next day.")]
        [Min(1)] public int maxOptionsPerStop = 2;
        [Tooltip("Chance to add each extra (non-crossing) connection after every stop is connected.")]
        [Range(0f, 1f)] public float extraConnectionChance = 0.5f;

        /// <summary>Number of legs in a run (the destination's row index).</summary>
        public int TotalLegs => destinationStop != null ? destinationStop.row : 0;

        /// <summary>Highest row index among all stops.</summary>
        public int MaxRow
        {
            get
            {
                int maxRow = 0;
                foreach (RestStopData stop in allStops)
                {
                    if (stop != null && stop.row > maxRow)
                    {
                        maxRow = stop.row;
                    }
                }
                return maxRow;
            }
        }

        /// <summary>Longest leg distance on the map, used to scale leg-length bars.</summary>
        public float MaxLegDistance
        {
            get
            {
                float maxDistance = 0f;
                foreach (RestStopData stop in allStops)
                {
                    if (stop != null && stop.leg.distanceMeters > maxDistance)
                    {
                        maxDistance = stop.leg.distanceMeters;
                    }
                }
                return maxDistance;
            }
        }

        /// <summary>Returns all stops in a row, in allStops order (left to right on the chart).</summary>
        public List<RestStopData> GetStopsInRow(int row)
        {
            var stops = new List<RestStopData>();
            foreach (RestStopData stop in allStops)
            {
                if (stop != null && stop.row == row)
                {
                    stops.Add(stop);
                }
            }
            return stops;
        }
    }
}
