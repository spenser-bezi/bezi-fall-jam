using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// A shot goose's send-off: a translucent ghost of the goose rises from where it was hit, a soft beam of light
    /// shines down, and a little angel flies down, takes the spirit in its hands and carries it up out of frame,
    /// trailing sparkles. The whole scene drifts along with the flock so it stays on screen. Spawned by FollowerGoose
    /// when it dies; destroys itself when done. The angel model (SM_Angel_Body) faces local -Z, toward the chase camera.
    /// </summary>
    public class GooseAscension : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Spirit")]
        [Tooltip("Goose visual used for the ghost (its renderers get the spirit material).")]
        [SerializeField] private GameObject spiritVisualPrefab;
        [SerializeField] private Material spiritMaterial;
        [Tooltip("How far the spirit floats up from the body while the angel comes down.")]
        [SerializeField] private float spiritRise = 2.5f;
        [SerializeField] private float spiritBelowHands = 0.5f;

        [Header("Angel")]
        [SerializeField] private Transform angel;
        [SerializeField] private Transform carryPoint;
        [SerializeField] private Transform leftWing;
        [SerializeField] private Transform rightWing;
        [SerializeField] private float angelStartHeight = 16f;
        [SerializeField] private float descendDuration = 1.1f;
        [SerializeField] private float carryDuration = 2.4f;
        [SerializeField] private float carryHeight = 28f;
        [SerializeField] private float wingFlapFrequency = 3f;
        [SerializeField] private float wingFlapAngle = 35f;

        [Header("Light and sparkles")]
        [SerializeField] private Renderer lightBeam;
        [SerializeField] private float lightBeamAlpha = 0.25f;
        [SerializeField] private float lightFadeDuration = 0.5f;

        [Header("Drift")]
        [Tooltip("Share of the flock's velocity the scene keeps, so it stays near the flock on screen.")]
        [Range(0f, 1f)] [SerializeField] private float driftShare = 0.85f;

        private Transform spirit;
        private Vector3 drift;
        private Vector3 meetPoint;      // where the angel's hands meet the spirit (local)
        private Quaternion leftWingRest;
        private Quaternion rightWingRest;
        private MaterialPropertyBlock beamBlock;
        private Color beamColor = Color.white;
        private float elapsed;
        private bool hasBegun;

        private float TotalDuration => descendDuration + carryDuration;

        /// <summary>Starts the send-off for a goose that died at <paramref name="position"/>.</summary>
        public void Begin(Vector3 position, Vector3 flockVelocity)
        {
            transform.SetPositionAndRotation(position, Quaternion.identity);
            drift = flockVelocity * driftShare;
            if (spiritVisualPrefab != null)
            {
                spirit = Instantiate(spiritVisualPrefab, transform).transform;
                spirit.localPosition = Vector3.zero;
                spirit.localRotation = Quaternion.identity;
                ApplySpiritMaterial(spirit);
            }
            meetPoint = Vector3.up * (spiritRise + spiritBelowHands);
            if (angel != null)
            {
                angel.localPosition = meetPoint + Vector3.up * angelStartHeight;
            }
            if (leftWing != null)
            {
                leftWingRest = leftWing.localRotation;
            }
            if (rightWing != null)
            {
                rightWingRest = rightWing.localRotation;
            }
            if (lightBeam != null)
            {
                beamBlock = new MaterialPropertyBlock();
                beamColor = lightBeam.sharedMaterial != null && lightBeam.sharedMaterial.HasProperty(BaseColorId)
                    ? lightBeam.sharedMaterial.GetColor(BaseColorId) : Color.white;
                SetBeamAlpha(0f);
            }
            hasBegun = true;
        }

        private void Update()
        {
            if (!hasBegun)
            {
                return;
            }
            float deltaTime = Time.deltaTime;
            elapsed += deltaTime;
            transform.position += drift * deltaTime;

            float flap = Mathf.Sin(elapsed * wingFlapFrequency * Mathf.PI * 2f) * wingFlapAngle;
            if (leftWing != null)
            {
                leftWing.localRotation = leftWingRest * Quaternion.Euler(0f, 0f, flap);
            }
            if (rightWing != null)
            {
                rightWing.localRotation = rightWingRest * Quaternion.Euler(0f, 0f, flap);
            }

            if (elapsed < descendDuration)
            {
                float t = elapsed / descendDuration;
                if (angel != null)
                {
                    angel.localPosition = meetPoint + Vector3.up * (angelStartHeight * (1f - Mathf.SmoothStep(0f, 1f, t)));
                }
                if (spirit != null)
                {
                    spirit.localPosition = Vector3.up * (spiritRise * Mathf.SmoothStep(0f, 1f, t))
                        + Vector3.up * (0.15f * Mathf.Sin(elapsed * 6f));
                }
            }
            else
            {
                float t = Mathf.Clamp01((elapsed - descendDuration) / carryDuration);
                if (angel != null)
                {
                    angel.localPosition = meetPoint + Vector3.up * (carryHeight * t * t);  // eases into the climb
                }
                if (spirit != null && carryPoint != null)
                {
                    spirit.position = carryPoint.position + Vector3.down * spiritBelowHands;
                }
            }

            float fadeIn = lightFadeDuration > 0f ? Mathf.Clamp01(elapsed / lightFadeDuration) : 1f;
            float fadeOut = lightFadeDuration > 0f ? Mathf.Clamp01((TotalDuration - elapsed) / lightFadeDuration) : 1f;
            SetBeamAlpha(lightBeamAlpha * Mathf.Min(fadeIn, fadeOut));

            if (elapsed >= TotalDuration)
            {
                Destroy(gameObject);
            }
        }

        private void ApplySpiritMaterial(Transform root)
        {
            if (spiritMaterial == null)
            {
                return;
            }
            // GooseLook has already picked a plumage in Awake; the ghost overrides every renderer.
            foreach (Renderer target in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = new Material[target.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = spiritMaterial;
                }
                target.sharedMaterials = materials;
                target.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void SetBeamAlpha(float alpha)
        {
            if (lightBeam == null || beamBlock == null)
            {
                return;
            }
            Color color = beamColor;
            color.a = alpha;
            beamBlock.SetColor(BaseColorId, color);
            lightBeam.SetPropertyBlock(beamBlock);
            lightBeam.enabled = alpha > 0.001f;
        }
    }
}
