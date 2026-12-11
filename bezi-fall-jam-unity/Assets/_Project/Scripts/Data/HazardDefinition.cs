using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>A hazard the flock must avoid (GDD §5.8). Placed by encounter patterns and fixed placements.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Hazard Definition", fileName = "Hazard_")]
    public class HazardDefinition : SpawnableDefinition
    {
        public bool warnsOnHud;
        [Tooltip("Crosses the whole corridor at its altitude (e.g. a plane). The validator blocks the full width.")]
        public bool crossesCorridor;
    }
}
