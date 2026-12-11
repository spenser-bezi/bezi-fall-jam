using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>Something the flock flies through to collect (GDD §5.7): food, thermals, lost geese.</summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Collectable Definition", fileName = "Collectable_")]
    public class CollectableDefinition : SpawnableDefinition
    {
        public PickupType type;
        [Tooltip("Food points, geese, or thermal climb meters, depending on type.")]
        public float amount = 1f;
        [Tooltip("How much of the leg's collectable budget one of these uses. Food usually uses its amount.")]
        [Min(0f)] public float budgetCost = 1f;
        [Tooltip("Can be scattered on the safe path to fill the leg's budget. Turn off for reward-only items placed by pattern slots.")]
        public bool scatter = true;
    }
}
