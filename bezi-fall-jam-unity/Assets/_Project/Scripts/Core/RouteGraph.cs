using System.Collections.Generic;
using FallIsLife.Data;

namespace FallIsLife.Core
{
    /// <summary>
    /// The connections between rest stops for one run. With path randomization on, each pair of neighbouring rows
    /// gets a new set of non-crossing connections every run: every stop keeps at least one way in and one way out,
    /// and lines never cross on the chart. With it off, the stops' authored Next Stops are used.
    /// </summary>
    public sealed class RouteGraph
    {
        private static readonly IReadOnlyList<RestStopData> NoStops = new List<RestStopData>();

        private readonly Dictionary<RestStopData, List<RestStopData>> nextStops = new Dictionary<RestStopData, List<RestStopData>>();

        /// <summary>Stops reachable from a stop in one leg (left to right order).</summary>
        public IReadOnlyList<RestStopData> GetNextStops(RestStopData stop)
        {
            return stop != null && nextStops.TryGetValue(stop, out List<RestStopData> list) ? list : NoStops;
        }

        /// <summary>True when the graph connects two stops.</summary>
        public bool HasConnection(RestStopData from, RestStopData to)
        {
            return from != null && nextStops.TryGetValue(from, out List<RestStopData> list) && list.Contains(to);
        }

        /// <summary>Builds the run's graph for a route map and seed.</summary>
        public static RouteGraph Create(RouteMapData map, int seed)
        {
            var graph = new RouteGraph();
            if (map == null)
            {
                return graph;
            }
            if (!map.randomizePaths)
            {
                foreach (RestStopData stop in map.allStops)
                {
                    if (stop == null)
                    {
                        continue;
                    }
                    foreach (RestStopData next in stop.nextStops)
                    {
                        if (next != null)
                        {
                            graph.Add(stop, next);
                        }
                    }
                }
                return graph;
            }

            var random = new System.Random(seed);
            int maxRow = map.MaxRow;
            for (int row = 0; row < maxRow; row++)
            {
                List<RestStopData> from = map.GetStopsInRow(row);
                List<RestStopData> to = map.GetStopsInRow(row + 1);
                if (from.Count == 0 || to.Count == 0)
                {
                    continue;
                }
                ConnectRows(graph, from, to, map.maxOptionsPerStop, map.extraConnectionChance, random);
            }
            foreach (List<RestStopData> list in graph.nextStops.Values)
            {
                list.Sort((a, b) => map.allStops.IndexOf(a).CompareTo(map.allStops.IndexOf(b)));
            }
            return graph;
        }

        /// <summary>
        /// A random monotone walk from (first, first) to (last, last) connects every stop on both rows without
        /// crossings; then extra non-crossing connections are added by chance up to the per-stop limit.
        /// </summary>
        private static void ConnectRows(RouteGraph graph, List<RestStopData> from, List<RestStopData> to, int maxOptions, float extraChance, System.Random random)
        {
            var edges = new List<(int from, int to)>();
            int i = 0;
            int j = 0;
            edges.Add((0, 0));
            while (i < from.Count - 1 || j < to.Count - 1)
            {
                bool canAdvanceFrom = i < from.Count - 1;
                bool canAdvanceTo = j < to.Count - 1;
                int choice = canAdvanceFrom && canAdvanceTo ? random.Next(3) : canAdvanceFrom ? 0 : 1;
                if (choice == 0 || choice == 2)
                {
                    i++;
                }
                if (choice == 1 || choice == 2)
                {
                    j++;
                }
                edges.Add((i, j));
            }

            var extras = new List<(int from, int to)>();
            for (int a = 0; a < from.Count; a++)
            {
                for (int b = 0; b < to.Count; b++)
                {
                    if (!edges.Contains((a, b)))
                    {
                        extras.Add((a, b));
                    }
                }
            }
            Shuffle(extras, random);
            foreach ((int a, int b) candidate in extras)
            {
                if (random.NextDouble() >= extraChance || CountFrom(edges, candidate.a) >= maxOptions || Crosses(edges, candidate))
                {
                    continue;
                }
                edges.Add(candidate);
            }

            foreach ((int a, int b) edge in edges)
            {
                graph.Add(from[edge.a], to[edge.b]);
            }
        }

        private static bool Crosses(List<(int from, int to)> edges, (int from, int to) candidate)
        {
            foreach ((int from, int to) edge in edges)
            {
                if ((edge.from - candidate.from) * (edge.to - candidate.to) < 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static int CountFrom(List<(int from, int to)> edges, int from)
        {
            int count = 0;
            foreach ((int from, int to) edge in edges)
            {
                if (edge.from == from)
                {
                    count++;
                }
            }
            return count;
        }

        private static void Shuffle<T>(List<T> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private void Add(RestStopData from, RestStopData to)
        {
            if (!nextStops.TryGetValue(from, out List<RestStopData> list))
            {
                list = new List<RestStopData>();
                nextStops[from] = list;
            }
            if (!list.Contains(to))
            {
                list.Add(to);
            }
        }
    }
}
