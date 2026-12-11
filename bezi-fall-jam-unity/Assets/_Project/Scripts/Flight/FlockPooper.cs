using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Every so often a random goose in formation drops a little poop (cosmetic). Lives on FlightSystems next to
    /// the FlockController; droppings are parented here so they unload with the Flight scene.
    /// </summary>
    public class FlockPooper : MonoBehaviour
    {
        [SerializeField] private FlockController flock;
        [SerializeField] private GoosePoop poopPrefab;
        [Tooltip("Seconds between droppings (random in this range).")]
        [SerializeField] private Vector2 intervalRange = new Vector2(4f, 10f);
        [Tooltip("Drop point behind and below the goose (the flock flies along +Z).")]
        [SerializeField] private Vector3 dropOffset = new Vector3(0f, -0.3f, -0.7f);
        [Tooltip("Share of the flock's velocity the dropping keeps as it falls.")]
        [Range(0f, 1f)] [SerializeField] private float momentumShare = 0.8f;

        private readonly List<GooseAgent> candidates = new List<GooseAgent>();
        private float timeUntilNextDrop;

        private void OnEnable()
        {
            ScheduleNextDrop();
        }

        private void Update()
        {
            if (flock == null || poopPrefab == null || flock.Leader == null || flock.Leader.IsLanding)
            {
                return;
            }
            timeUntilNextDrop -= Time.deltaTime;
            if (timeUntilNextDrop > 0f)
            {
                return;
            }
            ScheduleNextDrop();

            GooseAgent goose = PickGoose();
            if (goose == null)
            {
                return;
            }
            GoosePoop poop = Instantiate(poopPrefab, goose.transform.position + dropOffset, Quaternion.identity, transform);
            poop.Launch(flock.Leader.Velocity * momentumShare);
        }

        private GooseAgent PickGoose()
        {
            candidates.Clear();
            if (flock.Leader.Agent != null && flock.Leader.Agent.IsActiveInFlock)
            {
                candidates.Add(flock.Leader.Agent);
            }
            foreach (FollowerGoose follower in flock.Followers)
            {
                if (follower != null && follower.Agent.IsActiveInFlock)
                {
                    candidates.Add(follower.Agent);
                }
            }
            return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : null;
        }

        private void ScheduleNextDrop()
        {
            timeUntilNextDrop = Random.Range(intervalRange.x, intervalRange.y);
        }
    }
}
