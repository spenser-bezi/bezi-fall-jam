using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FallIsLife.Core;
using FallIsLife.Data;
using FallIsLife.World;
using UnityEditor;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>
    /// Rebuilds the TerrainKit from the art: bakes the lake kit manifest into lookup tables, and builds a prefab plus
    /// a TerrainFeatureDefinition for every mountain and skyscraper FBX. Footprints come from the SOCKET_Hex_* markers
    /// and validator volumes from slicing the mesh into altitude bands, so new terrain art only needs a re-run.
    /// Hand-tuned fields on existing definitions (roles, weight, difficulty, tags) are kept.
    /// </summary>
    public static class TerrainKitBuilder
    {
        private const string MenuPath = "Fall Is Life/Level Gen/Rebuild Terrain Kit";
        private const string KitPath = "Assets/_Project/Data/LevelGen/TerrainKit.asset";
        private const string FeatureFolder = "Assets/_Project/Data/LevelGen/Terrain";
        private const string PrefabFolder = "Assets/_Project/Prefabs/World/Terrain";
        private const string TilesFolder = "Assets/_Project/Art/Environment/Tiles";
        private const string ObstacleArtFolder = "Assets/_Project/Art/Environment/Obstacles";
        private const string ManifestPath = "Assets/_Project/Art/Environment/Tiles/LakeKit/LakeKitManifest.json";
        private const string PlazaTileName = "SM_Tile_Base";
        private const string RiverSourceName = "SM_Tile_River_Source";
        private const string SocketPrefix = "SOCKET_Hex";
        private const string ObstacleLayerName = "Obstacle";
        private const float VolumePadding = 0.5f;
        private const float GroundSkip = 0.5f;
        private static readonly float[] BandEdges = { GroundSkip, 10f, 18f, 26f, 34f, 42f };
        private static readonly string[] FeaturePrefixes = { "SM_Mountain_", "SM_Skyscraper_" };

        /// <summary>Local socket a river mesh's current flows from (from blender lake_kit_tools RIVER_FLOW_SOCKETS).</summary>
        private static readonly Dictionary<string, int> RiverUpstream = new Dictionary<string, int>
        {
            { "SM_Tile_River_Straight", 0 },
            { "SM_Tile_River_Bend", 0 }
        };

        [MenuItem(MenuPath, false, 63)]
        public static void Rebuild()
        {
            TerrainKit kit = LoadOrCreateKit();
            var log = new StringBuilder("[TerrainKitBuilder] ");
            ImportLakeKit(kit, log);
            BuildFeatures(kit, log);
            WireDefaults(kit);
            CheckLakeOrientation(kit, log);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log(log.ToString());
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void RebuildBatch() => Rebuild();

        private static TerrainKit LoadOrCreateKit()
        {
            var kit = AssetDatabase.LoadAssetAtPath<TerrainKit>(KitPath);
            if (kit != null)
            {
                return kit;
            }
            kit = ScriptableObject.CreateInstance<TerrainKit>();
            AssetDatabase.CreateAsset(kit, KitPath);
            return kit;
        }

        // ------------------------------------------------------------ lake kit

        private static void ImportLakeKit(TerrainKit kit, StringBuilder log)
        {
            var manifestAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(ManifestPath);
            if (manifestAsset == null)
            {
                log.Append("No lake kit manifest; lake tiles unchanged. ");
                return;
            }
            var manifest = (Dictionary<string, object>)MiniJson.Parse(manifestAsset.text);
            Dictionary<string, GameObject> models = FindModels(TilesFolder);
            var lakeTiles = (Dictionary<string, object>)manifest["lakeTiles"];

            kit.lakeShapes.Clear();
            kit.lakeLookup.Clear();
            var shapeIndex = new Dictionary<string, int>();
            int missing = 0;
            foreach (KeyValuePair<string, object> pair in lakeTiles)
            {
                var entry = (Dictionary<string, object>)pair.Value;
                string canonical = (string)entry["canonical"];
                if (!shapeIndex.TryGetValue(canonical, out int index))
                {
                    var shape = new LakeTileShape { canonical = canonical };
                    var meshes = (List<object>)entry["meshes"];
                    var weights = (List<object>)entry["weights"];
                    for (int i = 0; i < meshes.Count; i++)
                    {
                        if (models.TryGetValue((string)meshes[i], out GameObject mesh))
                        {
                            shape.variants.Add(new LakeTileVariant { mesh = mesh, weight = System.Convert.ToSingle(weights[i], CultureInfo.InvariantCulture) });
                        }
                        else
                        {
                            missing++;
                        }
                    }
                    index = kit.lakeShapes.Count;
                    shapeIndex[canonical] = index;
                    kit.lakeShapes.Add(shape);
                }
                var lookup = new LakeTileLookup { code = pair.Key, shape = index, exact = !entry.ContainsKey("exact") || (bool)entry["exact"] };
                foreach (object yaw in (List<object>)entry["yawSteps"])
                {
                    lookup.yawSteps.Add(System.Convert.ToInt32(yaw, CultureInfo.InvariantCulture));
                }
                kit.lakeLookup.Add(lookup);
            }

            kit.riverTiles.Clear();
            foreach (KeyValuePair<string, object> pair in (Dictionary<string, object>)manifest["riverTiles"])
            {
                var meshes = (List<object>)((Dictionary<string, object>)pair.Value)["meshes"];
                string name = (string)meshes[0];
                if (!models.TryGetValue(name, out GameObject mesh))
                {
                    missing++;
                    continue;
                }
                kit.riverTiles.Add(new RiverTile
                {
                    canonical = pair.Key,
                    mesh = mesh,
                    upstreamSide = RiverUpstream.TryGetValue(name, out int upstream) ? upstream : -1
                });
            }
            models.TryGetValue(RiverSourceName, out kit.riverSource);
            log.Append($"Lake kit: {kit.lakeShapes.Count} shapes, {kit.lakeLookup.Count} codes, {kit.riverTiles.Count} river tiles");
            log.Append(missing > 0 ? $", {missing} meshes MISSING. " : ". ");
        }

        private static Dictionary<string, GameObject> FindModels(string folder)
        {
            var models = new Dictionary<string, GameObject>();
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model != null)
                {
                    models[Path.GetFileNameWithoutExtension(path)] = model;
                }
            }
            return models;
        }

        /// <summary>
        /// Confirms the Blender-to-Unity axis mapping in-engine: the water of SM_Tile_Lake_WLLLLL (code W on side 0)
        /// must lie toward -Z. If not, every lake and river tile would face the wrong way.
        /// </summary>
        private static void CheckLakeOrientation(TerrainKit kit, StringBuilder log)
        {
            GameObject model = null;
            foreach (LakeTileShape shape in kit.lakeShapes)
            {
                if (shape.canonical == "WLLLLL" && shape.variants.Count > 0)
                {
                    model = shape.variants[0].mesh;
                }
            }
            if (model == null)
            {
                return;
            }
            GameObject instance = Object.Instantiate(model);
            try
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (MeshRenderer meshRenderer in instance.GetComponentsInChildren<MeshRenderer>())
                {
                    Mesh mesh = meshRenderer.GetComponent<MeshFilter>().sharedMesh;
                    Material[] materials = meshRenderer.sharedMaterials;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                    {
                        if (materials[sub] == null || !materials[sub].name.Contains("Water"))
                        {
                            continue;
                        }
                        Vector3[] vertices = mesh.vertices;
                        foreach (int index in mesh.GetTriangles(sub))
                        {
                            sum += meshRenderer.transform.TransformPoint(vertices[index]);
                            count++;
                        }
                    }
                }
                if (count == 0)
                {
                    log.Append("Orientation check: no water submesh found on WLLLLL. ");
                }
                else if (sum.z / count < 0f)
                {
                    log.Append($"Orientation check OK: WLLLLL water centroid z = {sum.z / count:0.0} (side 0 = -Z). ");
                }
                else
                {
                    Debug.LogError($"[TerrainKitBuilder] Lake kit faces the wrong way: WLLLLL water centroid z = {sum.z / count:0.0}, expected < 0. Fix the axis mapping before using lake tiles.");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // ------------------------------------------------------------ features

        private static void BuildFeatures(TerrainKit kit, StringBuilder log)
        {
            EnsureFolder(FeatureFolder);
            EnsureFolder(PrefabFolder);
            Dictionary<string, GameObject> tiles = FindModels(TilesFolder);
            tiles.TryGetValue(PlazaTileName, out GameObject plaza);
            int built = 0;
            foreach (KeyValuePair<string, GameObject> pair in FindModels(ObstacleArtFolder))
            {
                if (!IsFeature(pair.Key))
                {
                    continue;
                }
                TerrainFeatureDefinition definition = LoadOrCreateDefinition(pair.Key, out bool created);
                if (created)
                {
                    ApplyDefaults(definition, pair.Key, plaza);
                }
                definition.footprint = ReadFootprint(pair.Value);
                definition.volumes = ComputeVolumes(pair.Value, definition.footprint);
                definition.prefab = BuildPrefab(pair.Key, pair.Value, definition);
                EditorUtility.SetDirty(definition);
                if (!kit.features.Contains(definition))
                {
                    kit.features.Add(definition);
                }
                log.Append($"\n  {pair.Key}: {definition.footprint.Count} hex, {definition.volumes.Count} volumes, roles {definition.roles}");
                built++;
            }
            kit.features.RemoveAll(feature => feature == null);
            log.Append($"\nFeatures: {built}. ");
        }

        private static bool IsFeature(string name)
        {
            foreach (string prefix in FeaturePrefixes)
            {
                if (name.StartsWith(prefix))
                {
                    return true;
                }
            }
            return false;
        }

        private static TerrainFeatureDefinition LoadOrCreateDefinition(string meshName, out bool created)
        {
            string path = $"{FeatureFolder}/Feature_{meshName.Substring("SM_".Length)}.asset";
            var definition = AssetDatabase.LoadAssetAtPath<TerrainFeatureDefinition>(path);
            created = definition == null;
            if (created)
            {
                definition = ScriptableObject.CreateInstance<TerrainFeatureDefinition>();
                AssetDatabase.CreateAsset(definition, path);
            }
            return definition;
        }

        /// <summary>
        /// First-build defaults from docs/assets/obstacles-large.md: only the massifs and the single peak go in the
        /// corridor (no slots to misjudge), the rest frame the leg, skyscrapers form town skylines.
        /// </summary>
        private static void ApplyDefaults(TerrainFeatureDefinition definition, string meshName, GameObject plaza)
        {
            definition.displayName = ObjectNames.NicifyVariableName(meshName.Substring("SM_".Length).Replace('_', ' '));
            definition.groundAnchored = true;
            definition.band = AltitudeBand.High;
            definition.warnsOnHud = false;
            definition.weight = 1f;
            definition.clearance = 1;
            switch (meshName)
            {
                case "SM_Mountain_Peak":
                    definition.roles = TerrainFeatureRole.Backdrop | TerrainFeatureRole.Corridor;
                    definition.minDifficulty = 0.25f;
                    break;
                case "SM_Mountain_Massif_4Hex":
                    definition.roles = TerrainFeatureRole.Backdrop | TerrainFeatureRole.Corridor;
                    definition.minDifficulty = 0.4f;
                    definition.weight = 1.5f;
                    break;
                case "SM_Mountain_Massif_7Hex":
                    definition.roles = TerrainFeatureRole.Backdrop | TerrainFeatureRole.Corridor;
                    definition.minDifficulty = 0.6f;
                    definition.weight = 1.5f;
                    break;
                default:
                    if (meshName.StartsWith("SM_Skyscraper_"))
                    {
                        definition.roles = TerrainFeatureRole.Town;
                        definition.footprintTile = plaza;
                        definition.clearance = 0;
                    }
                    else
                    {
                        definition.roles = TerrainFeatureRole.Backdrop;
                        definition.weight = meshName.Contains("Range") ? 1.5f : 0.8f;
                    }
                    break;
            }
        }

        /// <summary>Footprint hexes (Unity axial, relative to the pivot) from the SOCKET_Hex_* markers; one hex if none.</summary>
        private static List<Vector2Int> ReadFootprint(GameObject model)
        {
            var footprint = new List<Vector2Int>();
            var grid = new HexGrid(10f);
            foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.StartsWith(SocketPrefix))
                {
                    continue;
                }
                Vector3 local = model.transform.InverseTransformPoint(child.position);
                int q = Mathf.RoundToInt(local.x / grid.ColumnSpacing);
                int r = Mathf.RoundToInt(local.z / grid.RowSpacing - q * 0.5f);
                var axial = new Vector2Int(q, r);
                if (!footprint.Contains(axial))
                {
                    footprint.Add(axial);
                }
            }
            if (!footprint.Contains(Vector2Int.zero))
            {
                footprint.Insert(0, Vector2Int.zero);
            }
            return footprint;
        }

        /// <summary>
        /// Validator volumes: the mesh is sliced into altitude bands and, per footprint hex, each band's slice becomes
        /// one box (triangles clipped to the band, so tall faces with no vertices mid-band still count). Conservative:
        /// slots and notches inside a box count as blocked.
        /// </summary>
        private static List<Bounds> ComputeVolumes(GameObject model, List<Vector2Int> footprint)
        {
            var grid = new HexGrid(10f);
            var centers = new List<Vector3>();
            foreach (Vector2Int hex in footprint)
            {
                centers.Add(grid.AxialToWorld(hex.x, hex.y));
            }
            int bandCount = BandEdges.Length;
            var boxes = new Bounds?[footprint.Count, bandCount];
            GameObject instance = Object.Instantiate(model);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var clipped = new List<Vector3>(8);
            try
            {
                foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>())
                {
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null)
                    {
                        continue;
                    }
                    Vector3[] vertices = mesh.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        vertices[i] = filter.transform.TransformPoint(vertices[i]);
                    }
                    int[] triangles = mesh.triangles;
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        Vector3 a = vertices[triangles[t]];
                        Vector3 b = vertices[triangles[t + 1]];
                        Vector3 c = vertices[triangles[t + 2]];
                        int hex = NearestHex(centers, (a + b + c) / 3f);
                        for (int band = 0; band < bandCount; band++)
                        {
                            float low = BandEdges[band];
                            float high = band + 1 < bandCount ? BandEdges[band + 1] : float.MaxValue;
                            ClipToBand(a, b, c, low, high, clipped);
                            foreach (Vector3 point in clipped)
                            {
                                if (boxes[hex, band].HasValue)
                                {
                                    Bounds box = boxes[hex, band].Value;
                                    box.Encapsulate(point);
                                    boxes[hex, band] = box;
                                }
                                else
                                {
                                    boxes[hex, band] = new Bounds(point, Vector3.zero);
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
            var volumes = new List<Bounds>();
            for (int hex = 0; hex < footprint.Count; hex++)
            {
                for (int band = 0; band < bandCount; band++)
                {
                    if (!boxes[hex, band].HasValue)
                    {
                        continue;
                    }
                    Bounds box = boxes[hex, band].Value;
                    box.Expand(new Vector3(VolumePadding * 2f, 0f, VolumePadding * 2f));
                    volumes.Add(box);
                }
            }
            return volumes;
        }

        private static int NearestHex(List<Vector3> centers, Vector3 point)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < centers.Count; i++)
            {
                float dx = centers[i].x - point.x;
                float dz = centers[i].z - point.z;
                float distance = dx * dx + dz * dz;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Points of a triangle's part inside the band low ≤ y &lt; high: its vertices inside plus edge crossings.</summary>
        private static void ClipToBand(Vector3 a, Vector3 b, Vector3 c, float low, float high, List<Vector3> points)
        {
            points.Clear();
            float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
            float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
            if (maxY < low || minY >= high)
            {
                return;
            }
            AddIfInside(a, low, high, points);
            AddIfInside(b, low, high, points);
            AddIfInside(c, low, high, points);
            AddCrossings(a, b, low, high, points);
            AddCrossings(b, c, low, high, points);
            AddCrossings(c, a, low, high, points);
        }

        private static void AddIfInside(Vector3 point, float low, float high, List<Vector3> points)
        {
            if (point.y >= low && point.y < high)
            {
                points.Add(point);
            }
        }

        private static void AddCrossings(Vector3 from, Vector3 to, float low, float high, List<Vector3> points)
        {
            foreach (float plane in new[] { low, high })
            {
                if (float.IsInfinity(plane) || plane == float.MaxValue)
                {
                    continue;
                }
                if ((from.y - plane) * (to.y - plane) < 0f)
                {
                    points.Add(Vector3.Lerp(from, to, (plane - from.y) / (to.y - from.y)));
                }
            }
        }

        /// <summary>
        /// Prefab: root with the FBX as "Visual". Corridor features also get a kinematic Rigidbody, a StaticObstacle
        /// and convex mesh triggers on the Obstacle layer (closer to the visible shape than the validator boxes).
        /// </summary>
        private static GameObject BuildPrefab(string meshName, GameObject model, TerrainFeatureDefinition definition)
        {
            string path = $"{PrefabFolder}/Terrain_{meshName.Substring("SM_".Length)}.prefab";
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.name = "Visual";
                visual.transform.SetParent(root.transform, false);
                if ((definition.roles & TerrainFeatureRole.Corridor) != 0)
                {
                    int layer = LayerMask.NameToLayer(ObstacleLayerName);
                    root.layer = layer;
                    var body = root.AddComponent<Rigidbody>();
                    body.isKinematic = true;
                    body.useGravity = false;
                    root.AddComponent<StaticObstacle>();
                    foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>())
                    {
                        if (filter.sharedMesh == null)
                        {
                            continue;
                        }
                        filter.gameObject.layer = layer;
                        var collider = filter.gameObject.AddComponent<MeshCollider>();
                        collider.sharedMesh = filter.sharedMesh;
                        collider.convex = true;
                        collider.isTrigger = true;
                    }
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------ wiring

        /// <summary>Fills empty references with the project's standard assets and hooks the kit into the catalog.</summary>
        private static void WireDefaults(TerrainKit kit)
        {
            if (kit.lakeBiome == null)
            {
                kit.lakeBiome = FindNamed<BiomeData>("Biome_Lake");
            }
            if (kit.riverBiome == null)
            {
                kit.riverBiome = FindNamed<BiomeData>("Biome_River");
            }
            if (kit.foothillBiome == null)
            {
                kit.foothillBiome = FindNamed<BiomeData>("Biome_Hills");
            }
            if (kit.fallbackLandBiome == null)
            {
                kit.fallbackLandBiome = FindNamed<BiomeData>("Biome_Farm");
            }
            if (kit.settlementTag == null)
            {
                kit.settlementTag = FindNamed<SpawnTag>("Tag_settlement");
            }
            if (kit.hillsTag == null)
            {
                kit.hillsTag = FindNamed<SpawnTag>("Tag_hills");
            }
            if (kit.plainsTile == null)
            {
                FindModels(TilesFolder).TryGetValue(PlazaTileName, out kit.plainsTile);
            }
            if (kit.townFill.Count == 0)
            {
                foreach (string biomeName in new[] { "Biome_Farm", "Biome_AppleOrchard", "Biome_Cornfield", "Biome_Forest", "Biome_PumpkinPatch" })
                {
                    BiomeData biome = FindNamed<BiomeData>(biomeName);
                    if (biome != null)
                    {
                        kit.townFill.Add(biome);
                    }
                }
            }
            foreach (LevelCatalog catalog in LevelGenEditorUtility.FindAssets<LevelCatalog>())
            {
                if (catalog.terrain == null)
                {
                    catalog.terrain = kit;
                    EditorUtility.SetDirty(catalog);
                }
            }
        }

        private static T FindNamed<T>(string assetName) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{assetName} t:{typeof(T).Name}"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && asset.name == assetName)
                {
                    return asset;
                }
            }
            return null;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        // ------------------------------------------------------------ json

        /// <summary>Just enough JSON for the lake kit manifest (objects, arrays, strings, numbers, booleans, null).</summary>
        private static class MiniJson
        {
            public static object Parse(string text)
            {
                int index = 0;
                return ReadValue(text, ref index);
            }

            private static object ReadValue(string text, ref int index)
            {
                SkipSpace(text, ref index);
                char next = text[index];
                switch (next)
                {
                    case '{':
                        return ReadObject(text, ref index);
                    case '[':
                        return ReadArray(text, ref index);
                    case '"':
                        return ReadString(text, ref index);
                    case 't':
                        index += 4;
                        return true;
                    case 'f':
                        index += 5;
                        return false;
                    case 'n':
                        index += 4;
                        return null;
                    default:
                        return ReadNumber(text, ref index);
                }
            }

            private static Dictionary<string, object> ReadObject(string text, ref int index)
            {
                var result = new Dictionary<string, object>();
                index++;
                while (true)
                {
                    SkipSpace(text, ref index);
                    if (text[index] == '}')
                    {
                        index++;
                        return result;
                    }
                    string key = ReadString(text, ref index);
                    SkipSpace(text, ref index);
                    index++; // ':'
                    result[key] = ReadValue(text, ref index);
                    SkipSpace(text, ref index);
                    if (text[index] == ',')
                    {
                        index++;
                    }
                }
            }

            private static List<object> ReadArray(string text, ref int index)
            {
                var result = new List<object>();
                index++;
                while (true)
                {
                    SkipSpace(text, ref index);
                    if (text[index] == ']')
                    {
                        index++;
                        return result;
                    }
                    result.Add(ReadValue(text, ref index));
                    SkipSpace(text, ref index);
                    if (text[index] == ',')
                    {
                        index++;
                    }
                }
            }

            private static string ReadString(string text, ref int index)
            {
                var builder = new StringBuilder();
                index++;
                while (text[index] != '"')
                {
                    if (text[index] == '\\')
                    {
                        index++;
                        char escaped = text[index];
                        builder.Append(escaped == 'n' ? '\n' : escaped == 't' ? '\t' : escaped);
                    }
                    else
                    {
                        builder.Append(text[index]);
                    }
                    index++;
                }
                index++;
                return builder.ToString();
            }

            private static double ReadNumber(string text, ref int index)
            {
                int start = index;
                while (index < text.Length && "+-0123456789.eE".IndexOf(text[index]) >= 0)
                {
                    index++;
                }
                return double.Parse(text.Substring(start, index - start), CultureInfo.InvariantCulture);
            }

            private static void SkipSpace(string text, ref int index)
            {
                while (index < text.Length && char.IsWhiteSpace(text[index]))
                {
                    index++;
                }
            }
        }
    }
}
