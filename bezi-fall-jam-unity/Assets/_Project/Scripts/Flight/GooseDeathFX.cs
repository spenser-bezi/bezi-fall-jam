using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Feathers and a little cartoon blood for a goose that was shot: a burst at the hit, a sparse trail while it
    /// falls, a puff when it hits the ground. Both particle systems simulate in world space so the trail stays
    /// behind. Spawned and moved by FollowerGoose while it dies; cleans itself up once its particles are gone.
    /// </summary>
    public class GooseDeathFX : MonoBehaviour
    {
        [SerializeField] private ParticleSystem feathers;
        [SerializeField] private ParticleSystem blood;
        [SerializeField] private int hitFeathers = 18;
        [SerializeField] private int hitBlood = 10;
        [SerializeField] private int impactFeathers = 10;
        [SerializeField] private int impactBlood = 4;
        [Tooltip("Seconds between trail feathers while falling.")]
        [SerializeField] private float trailInterval = 0.1f;
        [Range(0f, 1f)] [SerializeField] private float trailBloodChance = 0.3f;
        [Tooltip("Seconds to keep the object alive after release so the last particles can finish.")]
        [SerializeField] private float lingerTime = 2.5f;

        private float trailTimer;
        private bool trailing;

        /// <summary>The shot landed: big burst, then start trailing.</summary>
        public void Hit(Vector3 position)
        {
            transform.position = position;
            Emit(feathers, hitFeathers);
            Emit(blood, hitBlood);
            trailing = true;
        }

        /// <summary>Keeps the emitter on the falling goose.</summary>
        public void Follow(Vector3 position)
        {
            transform.position = position;
        }

        /// <summary>The goose hit the ground.</summary>
        public void Impact(Vector3 position)
        {
            transform.position = position;
            trailing = false;
            Emit(feathers, impactFeathers);
            Emit(blood, impactBlood);
        }

        /// <summary>Stops emitting and removes the object once the last particles are done.</summary>
        public void Release()
        {
            trailing = false;
            Destroy(gameObject, lingerTime);
        }

        private void Update()
        {
            if (!trailing)
            {
                return;
            }
            trailTimer -= Time.deltaTime;
            if (trailTimer > 0f)
            {
                return;
            }
            trailTimer = trailInterval;
            Emit(feathers, 1);
            if (Random.value < trailBloodChance)
            {
                Emit(blood, 1);
            }
        }

        private void Emit(ParticleSystem system, int count)
        {
            if (system != null && count > 0)
            {
                system.Emit(count);
            }
        }
    }
}
