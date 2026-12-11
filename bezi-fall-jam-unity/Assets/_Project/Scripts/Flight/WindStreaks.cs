using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Scales the wind-streak particles around the flock with the leader's forward speed: faster flight plays the
    /// streaks faster and emits more of them (a tailwind or jet stream reads as rushing air, a headwind as calmer).
    /// Lives on the WindStreaks child of the leader, which only translates, so the streaks never bank.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class WindStreaks : MonoBehaviour
    {
        [SerializeField] private float referenceSpeed = 14f;
        [SerializeField] private Vector2 speedScaleRange = new Vector2(0.5f, 2f);

        private ParticleSystem streaks;
        private LeaderGooseController leader;
        private float baseRate;

        private void Awake()
        {
            streaks = GetComponent<ParticleSystem>();
            leader = GetComponentInParent<LeaderGooseController>();
            baseRate = streaks.emission.rateOverTimeMultiplier;
        }

        private void Update()
        {
            if (leader == null || referenceSpeed <= 0f)
            {
                return;
            }
            float speedScale = Mathf.Clamp(leader.ForwardSpeed / referenceSpeed, speedScaleRange.x, speedScaleRange.y);
            ParticleSystem.MainModule main = streaks.main;
            main.simulationSpeed = speedScale;
            ParticleSystem.EmissionModule emission = streaks.emission;
            emission.rateOverTimeMultiplier = baseRate * speedScale;
        }
    }
}
