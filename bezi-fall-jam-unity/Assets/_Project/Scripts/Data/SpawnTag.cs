using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>
    /// A label that links level content together. Hazards, collectables and biomes carry tags. Encounter pattern
    /// slots and route traits ask for tags instead of naming specific assets, so a new hazard or snack slots into
    /// existing patterns just by carrying the right tags.
    /// </summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Spawn Tag", fileName = "Tag_")]
    public class SpawnTag : ScriptableObject
    {
        [Tooltip("Color used by the level review sheets and the editor preview.")]
        public Color previewColor = Color.white;
    }
}
