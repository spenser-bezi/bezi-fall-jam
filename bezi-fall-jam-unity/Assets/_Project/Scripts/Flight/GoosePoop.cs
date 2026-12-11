using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Cosmetic goose dropping: falls with the flock's momentum, splats on the ground, lingers, then shrinks away.
    /// Spawned by FlockPooper. The ground is treated as a flat plane (tiles have no colliders).
    /// </summary>
    public class GoosePoop : MonoBehaviour
    {
        [SerializeField] private Transform drop;
        [SerializeField] private Transform splat;
        [SerializeField] private float gravity = 14f;
        [SerializeField] private float groundHeight = 0.04f;
        [Tooltip("Safety net: destroy a dropping that somehow never reaches the ground.")]
        [SerializeField] private float maxFallTime = 8f;
        [SerializeField] private Vector2 splatScaleRange = new Vector2(0.8f, 1.2f);
        [Tooltip("Seconds the splat takes to pop out to full size.")]
        [SerializeField] private float splatPopDuration = 0.12f;
        [SerializeField] private float splatLifetime = 6f;
        [SerializeField] private float shrinkDuration = 1f;

        private Vector3 velocity;
        private Vector3 splatFullScale;
        private bool hasLanded;
        private float timer;

        /// <summary>Starts the fall with an initial world velocity (usually the flock's velocity).</summary>
        public void Launch(Vector3 initialVelocity)
        {
            velocity = initialVelocity;
        }

        private void Awake()
        {
            if (splat != null)
            {
                splat.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            timer += deltaTime;
            if (hasLanded)
            {
                UpdateSplat();
                return;
            }

            velocity.y -= gravity * deltaTime;
            Vector3 position = transform.position + velocity * deltaTime;
            if (position.y <= groundHeight)
            {
                Land(new Vector3(position.x, groundHeight, position.z));
                return;
            }
            transform.position = position;
            if (drop != null && velocity.sqrMagnitude > Mathf.Epsilon)
            {
                drop.rotation = Quaternion.FromToRotation(Vector3.up, -velocity.normalized);  // tip trails the fall
            }
            if (timer > maxFallTime)
            {
                Destroy(gameObject);
            }
        }

        private void Land(Vector3 point)
        {
            hasLanded = true;
            timer = 0f;
            transform.SetPositionAndRotation(point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            if (drop != null)
            {
                drop.gameObject.SetActive(false);
            }
            if (splat == null)
            {
                Destroy(gameObject);
                return;
            }
            splatFullScale = splat.localScale * Random.Range(splatScaleRange.x, splatScaleRange.y);
            splat.localScale = Vector3.zero;
            splat.gameObject.SetActive(true);
        }

        private void UpdateSplat()
        {
            if (timer < splatPopDuration)
            {
                splat.localScale = splatFullScale * Mathf.SmoothStep(0f, 1f, timer / splatPopDuration);
                return;
            }
            float shrink = shrinkDuration > 0f ? (timer - splatLifetime) / shrinkDuration : 1f;
            splat.localScale = splatFullScale * (1f - Mathf.Clamp01(shrink));
            if (shrink >= 1f)
            {
                Destroy(gameObject);
            }
        }
    }
}
