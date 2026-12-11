using FallIsLife.Core;
using FallIsLife.Flight;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Places the flock around the Night lake: the scarfed leader on its hero spot near the camera, the rest on
    /// shore and water spots in the background (one goose per spot, in child order, as many as the flock has).
    /// Every goose uses the folded-wing swim pose; now and then a random goose honks.
    /// </summary>
    public class NightLakeFlock : MonoBehaviour
    {
        [SerializeField] private GameObject leaderVisualPrefab;
        [SerializeField] private GameObject followerVisualPrefab;
        [Tooltip("Where the leader stands. Its rotation is the leader's facing.")]
        [SerializeField] private Transform leaderSpot;
        [Tooltip("Children are follower spots, filled in order. Their rotations are the geese facings.")]
        [SerializeField] private Transform followerSpots;
        [Tooltip("Flock size used when the scene runs without a RunState.")]
        [SerializeField] private int previewFlockSize = 12;
        [SerializeField] private Vector2 honkInterval = new Vector2(1.5f, 4f);

        private GooseAnimationDriver[] drivers = new GooseAnimationDriver[0];
        private float nextHonkTime;

        private void Start()
        {
            RunState run = GameFlowManager.Instance != null ? GameFlowManager.Instance.RunState : null;
            int flockSize = run != null ? run.FlockSize : previewFlockSize;
            int followerCount = followerSpots != null ? Mathf.Clamp(flockSize - 1, 0, followerSpots.childCount) : 0;

            drivers = new GooseAnimationDriver[followerCount + 1];
            drivers[0] = Spawn(leaderVisualPrefab, leaderSpot);
            for (int i = 0; i < followerCount; i++)
            {
                drivers[i + 1] = Spawn(followerVisualPrefab, followerSpots.GetChild(i));
            }
            ScheduleHonk();
        }

        private void Update()
        {
            if (Time.time < nextHonkTime || drivers.Length == 0)
            {
                return;
            }
            GooseAnimationDriver driver = drivers[Random.Range(0, drivers.Length)];
            driver?.TriggerHonk();
            ScheduleHonk();
        }

        private GooseAnimationDriver Spawn(GameObject prefab, Transform spot)
        {
            if (prefab == null || spot == null)
            {
                return null;
            }
            GameObject goose = Instantiate(prefab, spot.position, spot.rotation, spot);
            goose.transform.localScale = Vector3.one;
            GooseAnimationDriver driver = goose.AddComponent<GooseAnimationDriver>();
            driver.SetSwimming(true);
            return driver;
        }

        private void ScheduleHonk()
        {
            nextHonkTime = Time.time + Random.Range(honkInterval.x, honkInterval.y);
        }
    }
}
