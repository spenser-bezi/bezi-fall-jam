using FallIsLife.Data;
using FallIsLife.World;
using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>Instantiates a generated leg (tiles, hazards, collectables) under one root object for previews and captures.</summary>
    public static class LevelPreviewBuilder
    {
        public const string RootName = "LevelPreview (temporary)";
        private const int ExtraRowsBefore = 2;
        private const int ExtraRowsAfter = 3;
        private static readonly int FlowSignId = Shader.PropertyToID("_FlowSign");

        /// <summary>Builds the layout at the world origin (leg start = Z 0). The caller owns and destroys the root.</summary>
        public static GameObject Build(LegLayout layout, HideFlags hideFlags)
        {
            var root = new GameObject(RootName) { hideFlags = hideFlags };
            var tiles = new GameObject("Tiles") { hideFlags = hideFlags };
            tiles.transform.SetParent(root.transform, false);
            var content = new GameObject("Placements") { hideFlags = hideFlags };
            content.transform.SetParent(root.transform, false);

            LegGroundMap ground = layout.Ground;
            int lastRow = ground.Grid.WorldZToRow(layout.Context.LegLength) + ExtraRowsAfter;
            for (int row = -ExtraRowsBefore; row <= lastRow; row++)
            {
                for (int column = ground.MinColumn; column <= ground.MaxColumn; column++)
                {
                    GroundCell cell = ground.GetCell(column, row);
                    if (cell.Prefab == null)
                    {
                        continue;
                    }
                    GameObject tile = Object.Instantiate(cell.Prefab, ground.Grid.OffsetToWorld(column, row), cell.Rotation, tiles.transform);
                    if (cell.Kind == GroundCellKind.River)
                    {
                        var block = new MaterialPropertyBlock();
                        block.SetFloat(FlowSignId, cell.FlowSign < 0 ? -1f : 1f);
                        foreach (Renderer tileRenderer in tile.GetComponentsInChildren<Renderer>())
                        {
                            tileRenderer.SetPropertyBlock(block);
                        }
                    }
                    SetHideFlags(tile, hideFlags);
                }
            }

            foreach (TerrainFeature feature in ground.Features)
            {
                if (feature.Definition == null || feature.Definition.prefab == null || feature.LastRow < -ExtraRowsBefore || feature.FirstRow > lastRow)
                {
                    continue;
                }
                GameObject instance = Object.Instantiate(feature.Definition.prefab, feature.Position, feature.Rotation, tiles.transform);
                instance.name = $"{feature.Definition.name} ({feature.Role})";
                SetHideFlags(instance, hideFlags);
            }

            foreach (Placement placement in layout.Placements)
            {
                if (placement.Definition == null || placement.Definition.prefab == null || placement.Source == PlacementSource.Terrain)
                {
                    continue;
                }
                GameObject instance = Object.Instantiate(placement.Definition.prefab, placement.Position, Quaternion.identity, content.transform);
                instance.name = $"{placement.Definition.name} @ {placement.Position.z:0}m";
                SetHideFlags(instance, hideFlags);
            }
            return root;
        }

        private static void SetHideFlags(GameObject gameObject, HideFlags hideFlags)
        {
            foreach (Transform child in gameObject.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.hideFlags = hideFlags;
            }
        }

        /// <summary>Color used for a placement in previews: hazards by altitude band, collectables by type.</summary>
        public static Color GetColor(Placement placement, FlightBalance flight)
        {
            if (placement.IsHazard)
            {
                float top = placement.Position.y;
                foreach (Bounds volume in placement.Definition.volumes)
                {
                    top = Mathf.Max(top, placement.Position.y + volume.center.y);
                }
                if (placement.Definition.groundAnchored || top < flight.lowBandMaxAltitude)
                {
                    return new Color(0.9f, 0.2f, 0.15f);
                }
                return placement.Position.y < flight.midBandMaxAltitude ? new Color(1f, 0.55f, 0.1f) : new Color(0.85f, 0.2f, 0.85f);
            }
            CollectableDefinition collectable = placement.Collectable;
            switch (collectable != null ? collectable.type : PickupType.Food)
            {
                case PickupType.Thermal:
                    return new Color(0.2f, 0.85f, 1f);
                case PickupType.LostGoose:
                    return Color.white;
                default:
                    return new Color(1f, 0.85f, 0.1f);
            }
        }
    }
}
