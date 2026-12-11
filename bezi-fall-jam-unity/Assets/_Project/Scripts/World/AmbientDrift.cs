using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Decorative idle motion for set dressing: a vertical bob, a slow spin, a yaw sway, and an optional
    /// looping drift along a local direction. Phase is derived from the start position so neighbors don't sync.
    /// </summary>
    public class AmbientDrift : MonoBehaviour
    {
        private const float PhaseHashScale = 0.137f;

        [SerializeField] private float bobAmplitude = 0.6f;
        [SerializeField] private float bobPeriod = 6f;
        [SerializeField] private float spinDegreesPerSecond;
        [SerializeField] private float swayDegrees;
        [SerializeField] private float swayPeriod = 14f;
        [Tooltip("Local-space velocity in meters per second (relative to the starting rotation).")]
        [SerializeField] private Vector3 driftVelocity;
        [Tooltip("Drift wraps back after travelling this far, centered on the start position. 0 disables wrapping.")]
        [SerializeField] private float driftLoopDistance;

        private Vector3 startPosition;
        private Quaternion startRotation;
        private float phase;

        private void Awake()
        {
            startPosition = transform.localPosition;
            startRotation = transform.localRotation;
            phase = (startPosition.x + startPosition.z) * PhaseHashScale;
        }

        private void Update()
        {
            float time = Time.time;
            Vector3 drift = startRotation * driftVelocity * time;
            if (driftLoopDistance > 0f && driftVelocity.sqrMagnitude > 0f)
            {
                float travelled = Mathf.Repeat(drift.magnitude + driftLoopDistance * 0.5f, driftLoopDistance) - driftLoopDistance * 0.5f;
                drift = drift.normalized * travelled;
            }

            float bob = bobPeriod > 0f ? Mathf.Sin((time / bobPeriod + phase) * Mathf.PI * 2f) * bobAmplitude : 0f;
            transform.localPosition = startPosition + drift + Vector3.up * bob;

            float sway = swayPeriod > 0f ? Mathf.Sin((time / swayPeriod + phase) * Mathf.PI * 2f) * swayDegrees : 0f;
            transform.localRotation = Quaternion.Euler(0f, spinDegreesPerSecond * time + sway, 0f) * startRotation;
        }
    }
}
