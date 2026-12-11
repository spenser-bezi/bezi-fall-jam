using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Wind Waker-style wind around the flock. Every couple of seconds one long, thin white ribbon draws itself in
    /// near the flock, flows back past the V with a gentle wave and often a curl, then erases from its tail.
    /// Ribbons are LineRenderers in this object's local space. It sits on a child of the leader, which only
    /// translates, so wisps never bank. Spawn rate and flow speed scale with the leader's forward speed.
    /// </summary>
    public class WindWisps : MonoBehaviour
    {
        private const int PointsPerWisp = 56;
        private const float TwoPi = Mathf.PI * 2f;
        private const float DrawInShare = 0.6f;     // share of the lifetime spent drawing the head forward
        private const float EraseStartShare = 0.4f; // when the tail starts following the head

        [SerializeField] private Material material;
        [SerializeField] private int maxWisps = 3;
        [Tooltip("Seconds between wisps (random in this range) at the reference speed.")]
        [SerializeField] private Vector2 spawnIntervalRange = new Vector2(2.5f, 5.5f);

        [Header("Placement (local space; the flock flies along +Z)")]
        [SerializeField] private Vector3 spawnCenter = new Vector3(0f, 2f, 10f);
        [SerializeField] private Vector3 spawnExtents = new Vector3(20f, 4f, 8f);
        [Tooltip("Wisps start at least this far to the side of the leader, so they flow around the flock's edges.")]
        [SerializeField] private float centerClearance = 9f;

        [Header("Shape")]
        [SerializeField] private Vector2 lengthRange = new Vector2(10f, 16f);
        [SerializeField] private float maxWidth = 0.18f;
        [Range(0f, 1f)] [SerializeField] private float opacity = 0.55f;
        [SerializeField] private float waveAmplitude = 0.4f;
        [SerializeField] private Vector2 waveCyclesRange = new Vector2(0.8f, 1.6f);
        [Range(0f, 1f)] [SerializeField] private float curlChance = 0.5f;
        [SerializeField] private Vector2 curlRadiusRange = new Vector2(0.7f, 1.2f);
        [Tooltip("Share of the ribbon's length the curl takes up.")]
        [SerializeField] private float curlSpan = 0.22f;

        [Header("Motion")]
        [SerializeField] private Vector2 lifetimeRange = new Vector2(1.8f, 2.6f);
        [Tooltip("How fast a wisp flows back past the flock, in m/s, at the reference speed.")]
        [SerializeField] private float flowSpeed = 14f;
        [SerializeField] private float referenceSpeed = 14f;
        [SerializeField] private Vector2 speedScaleRange = new Vector2(0.6f, 1.8f);

        private class Wisp
        {
            public LineRenderer line;
            public bool active;
            public float age;
            public float lifetime;
            public Vector3 origin;
            public float length;
            public Vector3 waveAxis;
            public float waveCycles;
            public float wavePhase;
            public bool hasCurl;
            public float curlStart;
            public float curlRadius;
            public Vector3 curlAxis;
        }

        private readonly List<Wisp> wisps = new List<Wisp>();
        private readonly Vector3[] points = new Vector3[PointsPerWisp];
        private LeaderGooseController leader;
        private float timeUntilSpawn;

        private void Awake()
        {
            leader = GetComponentInParent<LeaderGooseController>();
            for (int i = 0; i < maxWisps; i++)
            {
                wisps.Add(CreateWisp(i));
            }
            timeUntilSpawn = Random.Range(0f, spawnIntervalRange.x);
        }

        private void OnDisable()
        {
            foreach (Wisp wisp in wisps)
            {
                Deactivate(wisp);
            }
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }
            float speedScale = 1f;
            if (leader != null && referenceSpeed > 0f)
            {
                speedScale = Mathf.Clamp(leader.ForwardSpeed / referenceSpeed, speedScaleRange.x, speedScaleRange.y);
            }

            timeUntilSpawn -= deltaTime * speedScale;
            if (timeUntilSpawn <= 0f)
            {
                timeUntilSpawn = Random.Range(spawnIntervalRange.x, spawnIntervalRange.y);
                Spawn();
            }

            foreach (Wisp wisp in wisps)
            {
                if (wisp.active)
                {
                    UpdateWisp(wisp, deltaTime, speedScale);
                }
            }
        }

        private void Spawn()
        {
            Wisp wisp = wisps.Find(w => !w.active);
            if (wisp == null)
            {
                return;
            }
            wisp.active = true;
            wisp.age = 0f;
            wisp.lifetime = Random.Range(lifetimeRange.x, lifetimeRange.y);
            float side = Random.value < 0.5f ? -1f : 1f;
            float lateral = side * Random.Range(Mathf.Min(centerClearance, spawnExtents.x), spawnExtents.x);
            wisp.origin = spawnCenter + new Vector3(lateral, Random.Range(-spawnExtents.y, spawnExtents.y),
                Random.Range(-spawnExtents.z, spawnExtents.z));
            wisp.length = Random.Range(lengthRange.x, lengthRange.y);
            wisp.waveAxis = Vector3.Slerp(Vector3.right, Vector3.up, Random.value).normalized;
            wisp.waveCycles = Random.Range(waveCyclesRange.x, waveCyclesRange.y);
            wisp.wavePhase = Random.Range(0f, TwoPi);
            wisp.hasCurl = Random.value < curlChance;
            wisp.curlStart = Random.Range(0.25f, 0.75f - curlSpan);
            wisp.curlRadius = Random.Range(curlRadiusRange.x, curlRadiusRange.y);
            // Tilt the curl between flat and upright, curling away from the flock, so it reads as a loop.
            wisp.curlAxis = Vector3.Slerp(Vector3.right * side, Vector3.up, Random.Range(0.2f, 0.6f)).normalized;
            wisp.line.gameObject.SetActive(true);
        }

        private void UpdateWisp(Wisp wisp, float deltaTime, float speedScale)
        {
            wisp.age += deltaTime * speedScale;
            float t = wisp.age / wisp.lifetime;
            if (t >= 1f)
            {
                Deactivate(wisp);
                return;
            }
            wisp.origin += Vector3.back * (flowSpeed * speedScale * deltaTime);

            float head = Mathf.Clamp01(t / DrawInShare);
            float tail = Mathf.Clamp01((t - EraseStartShare) / (1f - EraseStartShare));
            for (int i = 0; i < PointsPerWisp; i++)
            {
                float u = Mathf.Lerp(tail, head, i / (PointsPerWisp - 1f));
                points[i] = wisp.origin + Shape(wisp, u);
            }
            wisp.line.positionCount = PointsPerWisp;
            wisp.line.SetPositions(points);
            // Thin at birth and death, full width in the middle of its life.
            wisp.line.widthMultiplier = maxWidth * Mathf.Sqrt(Mathf.Sin(Mathf.PI * t));
        }

        /// <summary>Point on the ribbon at u (0 = front end, 1 = back end) relative to its origin.</summary>
        private Vector3 Shape(Wisp wisp, float u)
        {
            Vector3 point = new Vector3(0f, 0f, -u * wisp.length);
            point += wisp.waveAxis * (waveAmplitude * Mathf.Sin(u * wisp.waveCycles * TwoPi + wisp.wavePhase));
            if (wisp.hasCurl && curlSpan > 0f)
            {
                float k = (u - wisp.curlStart) / curlSpan;
                if (k > 0f && k < 1f)
                {
                    // One loop: swing out and forward against the flow, then back in.
                    float theta = k * TwoPi;
                    point += wisp.curlAxis * (wisp.curlRadius * (1f - Mathf.Cos(theta)));
                    point.z += wisp.curlRadius * Mathf.Sin(theta);
                }
            }
            return point;
        }

        private void Deactivate(Wisp wisp)
        {
            wisp.active = false;
            if (wisp.line != null)
            {
                wisp.line.positionCount = 0;
                wisp.line.gameObject.SetActive(false);
            }
        }

        private Wisp CreateWisp(int index)
        {
            var lineObject = new GameObject($"Wisp_{index}");
            lineObject.transform.SetParent(transform, false);
            lineObject.layer = gameObject.layer;
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 3;
            line.numCornerVertices = 3;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            // Taper both ends so each wisp reads as a brush stroke.
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.2f, 1f), new Keyframe(0.75f, 1f),
                new Keyframe(1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(opacity, 0.2f), new GradientAlphaKey(opacity, 0.8f),
                    new GradientAlphaKey(0f, 1f) });
            line.colorGradient = gradient;
            lineObject.SetActive(false);
            return new Wisp { line = line };
        }
    }
}
