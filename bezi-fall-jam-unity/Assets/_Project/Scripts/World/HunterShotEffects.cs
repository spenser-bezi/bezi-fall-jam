using UnityEngine;
using UnityEngine.Rendering;

namespace FallIsLife.World
{
    /// <summary>
    /// Makes hunter shots readable from the chase camera: a pulsing red aim line from the barrel to the targeted goose
    /// while the hunter aims, then a bright tracer, a muzzle smoke puff and a burst of feathers at the goose that was
    /// hit. Driven by HunterBlind; lives on the same prefab.
    /// </summary>
    public class HunterShotEffects : MonoBehaviour
    {
        private const float SkyShotDistance = 30f;

        [SerializeField] private Transform muzzle;
        [Tooltip("Kicks the hunter's gun back on each shot.")]
        [SerializeField] private HunterAim aim;
        [SerializeField] private Material lineMaterial;
        [Tooltip("World-space smoke particles at the muzzle; emitted on each shot.")]
        [SerializeField] private ParticleSystem muzzleSmoke;
        [Tooltip("World-space feather particles; emitted at the goose that was hit.")]
        [SerializeField] private ParticleSystem feathers;
        [SerializeField] private int smokeCount = 6;
        [SerializeField] private int featherCount = 14;
        [Tooltip("Aim at the goose's body, not its feet.")]
        [SerializeField] private float targetHeightOffset = 0.3f;

        [Header("Aim line")]
        [SerializeField] private Color aimColor = new Color(1f, 0.2f, 0.15f, 0.85f);
        [SerializeField] private float aimWidth = 0.22f;
        [SerializeField] private float aimPulseFrequency = 10f;

        [Header("Tracer")]
        [SerializeField] private Color tracerColor = new Color(1f, 0.95f, 0.7f, 1f);
        [SerializeField] private float tracerWidth = 0.55f;
        [SerializeField] private float tracerDuration = 0.2f;

        private LineRenderer aimLine;
        private LineRenderer tracer;
        private float tracerTimeRemaining;

        private Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position;

        private void Awake()
        {
            aimLine = CreateLine("AimLine", aimColor);
            tracer = CreateLine("ShotTracer", tracerColor);
        }

        /// <summary>Draws (or moves) the aim line to the targeted goose.</summary>
        public void ShowAim(Vector3 targetPosition)
        {
            aimLine.enabled = true;
            aimLine.SetPosition(0, MuzzlePosition);
            aimLine.SetPosition(1, targetPosition + Vector3.up * targetHeightOffset);
            float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * aimPulseFrequency);
            aimLine.widthMultiplier = aimWidth * pulse;
        }

        /// <summary>Hides the aim line (the hunter stood down or fired).</summary>
        public void HideAim()
        {
            if (aimLine != null)
            {
                aimLine.enabled = false;
            }
        }

        /// <summary>Tracer and smoke for a shot; feathers too when a goose was hit (null means a miss into the sky).</summary>
        public void PlayShot(Vector3? hitPosition)
        {
            HideAim();
            aim?.Kick();
            Vector3 from = MuzzlePosition;
            Vector3 to = hitPosition.HasValue
                ? hitPosition.Value + Vector3.up * targetHeightOffset
                : from + Vector3.up * SkyShotDistance;
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, to);
            tracer.widthMultiplier = tracerWidth;
            tracer.enabled = true;
            tracerTimeRemaining = tracerDuration;

            if (muzzleSmoke != null)
            {
                muzzleSmoke.Emit(smokeCount);
            }
            if (feathers != null && hitPosition.HasValue)
            {
                var emitParams = new ParticleSystem.EmitParams { position = to, applyShapeToPosition = true };
                feathers.Emit(emitParams, featherCount);
            }
        }

        private void Update()
        {
            if (tracerTimeRemaining <= 0f)
            {
                return;
            }
            tracerTimeRemaining -= Time.deltaTime;
            if (tracerTimeRemaining <= 0f)
            {
                tracer.enabled = false;
                return;
            }
            tracer.widthMultiplier = tracerWidth * (tracerTimeRemaining / tracerDuration);
        }

        private LineRenderer CreateLine(string lineName, Color color)
        {
            var lineObject = new GameObject(lineName);
            lineObject.transform.SetParent(transform, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.sharedMaterial = lineMaterial;
            line.startColor = color;
            line.endColor = color;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }
    }
}
