using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Gives each goose its own plumage: on spawn the body draws with one of a few palette variants that recolor only
    /// the goose swatches (back, breast, neck, chinstrap), so some geese are darker, paler, warmer or greyer.
    /// Variants are M_Palette_Goose_* materials over T_Palette_Fall_Goose_* textures (blender/scripts/characters/
    /// goose_variants.py). The default palette material stays in the pool.
    /// </summary>
    public class GooseLook : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer body;
        [Tooltip("Plumage materials to pick from (include the default M_Palette_Fall to keep classic geese).")]
        [SerializeField] private Material[] plumageVariants = new Material[0];

        private void Awake()
        {
            if (body == null || plumageVariants.Length == 0)
            {
                return;
            }
            Material plumage = plumageVariants[Random.Range(0, plumageVariants.Length)];
            if (plumage != null)
            {
                body.sharedMaterial = plumage;
            }
        }
    }
}
