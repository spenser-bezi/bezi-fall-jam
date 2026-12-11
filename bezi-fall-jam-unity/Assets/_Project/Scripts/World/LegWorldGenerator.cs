using System.Collections.Generic;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Runtime side of level generation. At the start of a leg it builds the leg's layout (a pinned seed from the
    /// destination's pool, see LegLayoutGenerator), then streams hex tile rows (pooled) and the layout's hazards
    /// and collectables around the leader as it flies.
    /// </summary>
    public class LegWorldGenerator : MonoBehaviour
    {
        [SerializeField] private WorldGenSettings settings;
        [SerializeField] private LevelCatalog catalog;
        [SerializeField] private FlightBalance flightBalance;
        [SerializeField] private FlockBalance flockBalance;

        private readonly Dictionary<int, List<PooledTile>> activeRows = new Dictionary<int, List<PooledTile>>();
        private readonly Dictionary<GameObject, Stack<GameObject>> pool = new Dictionary<GameObject, Stack<GameObject>>();
        private readonly List<int> rowsToRecycle = new List<int>();
        private readonly List<Placement> orderedPlacements = new List<Placement>();
        private readonly List<GameObject> spawned = new List<GameObject>();
        private Transform target;
        private Vector3 origin;
        private int nextPlacement;
        private bool isRunning;

        private struct PooledTile
        {
            public GameObject prefab;
            public GameObject instance;
        }

        public WorldGenSettings Settings => settings;
        public LevelCatalog Catalog => catalog;

        /// <summary>The layout being flown (null before BeginLeg).</summary>
        public LegLayout Layout { get; private set; }

        /// <summary>Builds the leg's layout and starts streaming it around the leader. Called by FlightSceneController.</summary>
        public void BeginLeg(RestStopData destination, int maxRow, int runSeed, Transform followTarget)
        {
            var context = new LegGenerationContext(destination, maxRow, settings, catalog, flightBalance, flockBalance);
            Layout = LegLayoutGenerator.GenerateForRun(context, runSeed);
            LogLayout(destination);

            target = followTarget;
            origin = new Vector3(0f, 0f, followTarget.position.z);
            ClearSpawned();
            RecycleAllRows();

            orderedPlacements.Clear();
            orderedPlacements.AddRange(Layout.Placements);
            orderedPlacements.Sort((a, b) => a.Position.z.CompareTo(b.Position.z));
            nextPlacement = 0;

            isRunning = true;
            UpdateRows();
            UpdatePlacements();

            if (destination.leg.HasFog)
            {
                RenderSettings.fogDensity *= settings.fogDensityMultiplier;
            }
        }

        private void Update()
        {
            if (isRunning && target != null)
            {
                UpdateRows();
                UpdatePlacements();
            }
        }

        private void OnDestroy()
        {
            ClearSpawned();
        }

        private void LogLayout(RestStopData destination)
        {
            LegMetrics metrics = Layout.Metrics;
            string status = Layout.IsValid ? "valid" : "INVALID";
            Debug.Log($"[LegWorldGenerator] {destination.displayName}: seed {Layout.Seed} ({status}), difficulty {Layout.Context.Difficulty:0.00}, " +
                      $"{metrics.HazardCount} hazards, {metrics.FoodPlaced:0}/{metrics.FoodBudget:0} food, {metrics.Narrowing.Count} tighten(s).");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            foreach (LayoutSeed pinned in destination.layoutSeeds)
            {
                if (pinned.seed == Layout.Seed && !string.IsNullOrEmpty(pinned.approvedFingerprint) &&
                    pinned.approvedFingerprint != Layout.ComputeFingerprint())
                {
                    Debug.LogWarning($"[LegWorldGenerator] {destination.displayName} seed {Layout.Seed} changed since it was approved. Re-review it in Fall Is Life > Level Review.");
                }
            }
            foreach (LayoutIssue issue in Layout.Issues)
            {
                if (issue.Severity != IssueSeverity.Info)
                {
                    Debug.LogWarning($"[LegWorldGenerator] {destination.displayName} seed {Layout.Seed}: {issue}");
                }
            }
#endif
        }

        // ------------------------------------------------------------ tiles

        private void UpdateRows()
        {
            HexGrid grid = Layout.Ground.Grid;
            int currentRow = grid.WorldZToRow(target.position.z - origin.z);
            int firstRow = currentRow - settings.rowsBehind;
            int lastRow = currentRow + settings.rowsAhead;

            rowsToRecycle.Clear();
            foreach (int row in activeRows.Keys)
            {
                if (row < firstRow || row > lastRow)
                {
                    rowsToRecycle.Add(row);
                }
            }
            foreach (int row in rowsToRecycle)
            {
                RecycleRow(row);
            }

            for (int row = firstRow; row <= lastRow; row++)
            {
                if (!activeRows.ContainsKey(row))
                {
                    BuildRow(row);
                }
            }
        }

        private void BuildRow(int row)
        {
            LegGroundMap ground = Layout.Ground;
            var tiles = new List<PooledTile>(settings.columns);
            for (int column = ground.MinColumn; column <= ground.MaxColumn; column++)
            {
                GameObject prefab = ground.GetTilePrefab(column, row);
                if (prefab == null)
                {
                    continue;
                }
                GameObject instance = GetFromPool(prefab);
                instance.transform.SetPositionAndRotation(origin + ground.Grid.OffsetToWorld(column, row), Quaternion.identity);
                tiles.Add(new PooledTile { prefab = prefab, instance = instance });
            }
            activeRows[row] = tiles;
        }

        private GameObject GetFromPool(GameObject prefab)
        {
            if (pool.TryGetValue(prefab, out Stack<GameObject> stack) && stack.Count > 0)
            {
                GameObject pooled = stack.Pop();
                pooled.SetActive(true);
                return pooled;
            }
            return Instantiate(prefab, transform);
        }

        private void RecycleRow(int row)
        {
            if (!activeRows.TryGetValue(row, out List<PooledTile> tiles))
            {
                return;
            }
            foreach (PooledTile tile in tiles)
            {
                if (tile.instance == null)
                {
                    continue;
                }
                tile.instance.SetActive(false);
                if (!pool.TryGetValue(tile.prefab, out Stack<GameObject> stack))
                {
                    stack = new Stack<GameObject>();
                    pool[tile.prefab] = stack;
                }
                stack.Push(tile.instance);
            }
            activeRows.Remove(row);
        }

        private void RecycleAllRows()
        {
            rowsToRecycle.Clear();
            rowsToRecycle.AddRange(activeRows.Keys);
            foreach (int row in rowsToRecycle)
            {
                RecycleRow(row);
            }
        }

        // ------------------------------------------------------------ hazards and collectables

        private void UpdatePlacements()
        {
            float spawnLimit = target.position.z - origin.z + settings.spawnAheadDistance;
            while (nextPlacement < orderedPlacements.Count && orderedPlacements[nextPlacement].Position.z <= spawnLimit)
            {
                Spawn(orderedPlacements[nextPlacement++]);
            }

            float despawnZ = target.position.z - settings.despawnBehindDistance;
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                GameObject item = spawned[i];
                if (item == null)
                {
                    spawned.RemoveAt(i);
                }
                else if (item.transform.position.z < despawnZ)
                {
                    Destroy(item);
                    spawned.RemoveAt(i);
                }
            }
        }

        private void Spawn(Placement placement)
        {
            if (placement.Definition == null || placement.Definition.prefab == null)
            {
                return;
            }
            GameObject instance = Instantiate(placement.Definition.prefab, origin + placement.Position, Quaternion.identity, transform);
            spawned.Add(instance);
            if (placement.Definition is HazardDefinition hazard && instance.TryGetComponent(out Obstacle obstacle))
            {
                obstacle.Initialize(hazard, target);
            }
            else if (placement.Definition is CollectableDefinition collectable && instance.TryGetComponent(out Pickup pickup))
            {
                pickup.Initialize(collectable);
            }
        }

        private void ClearSpawned()
        {
            foreach (GameObject item in spawned)
            {
                if (item != null)
                {
                    Destroy(item);
                }
            }
            spawned.Clear();
        }
    }
}
