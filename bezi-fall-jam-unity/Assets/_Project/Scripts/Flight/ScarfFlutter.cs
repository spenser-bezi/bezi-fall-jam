using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Makes the leader's scarf tails flap in the wind. Each LateUpdate (after the Animator) the skinned scarf is
    /// baked to a mesh and its tail vertices are lifted and rippled by a wave that travels from the knot to the tips.
    /// The baked mesh draws in place of the skinned renderer. How far a vertex is along its tail comes from its skin
    /// weight on the body bone (0 at the knot, rising toward the tips; see goose_geometry.build_scarf_builder).
    /// Flaps faster and wider with the leader's forward speed when a LeaderGooseController is above it.
    /// </summary>
    public class ScarfFlutter : MonoBehaviour
    {
        private const string BodyBoneName = "body";
        private const string FlutterObjectName = "SM_Scarf_Flutter";
        private const float TwoPi = Mathf.PI * 2f;

        [SerializeField] private SkinnedMeshRenderer scarf;

        [Header("Shape")]
        [Tooltip("Body-bone weight at the tail tips (SCARF_TAIL_BODY_BLEND in the art pipeline).")]
        [SerializeField] private float tipBodyWeight = 0.8f;
        [Tooltip("How quickly the flap grows from knot to tip (1 = linear).")]
        [SerializeField] private float amplitudeCurve = 1.6f;
        [Tooltip("Maximum upward flap at the tips, in meters.")]
        [SerializeField] private float liftAmplitude = 0.14f;
        [Tooltip("Share of the lift that is always applied, so the tails stream up off the back instead of dipping into it.")]
        [Range(0f, 1f)] [SerializeField] private float baseLift = 0.5f;
        [Tooltip("Side-to-side flap at the tips, in meters.")]
        [SerializeField] private float swayAmplitude = 0.05f;

        [Header("Motion")]
        [Tooltip("Flaps per second at the reference speed.")]
        [SerializeField] private float frequency = 2.4f;
        [Tooltip("Radians of wave travel from knot to tip.")]
        [SerializeField] private float waveLength = 3.2f;
        [Tooltip("Phase change per meter across the scarf, so the two tails and the ribbon edges flap out of step.")]
        [SerializeField] private float phasePerMeterAcross = 9f;
        [SerializeField] private float referenceSpeed = 14f;
        [SerializeField] private Vector2 speedScaleRange = new Vector2(0.6f, 1.6f);

        private Mesh bakedMesh;
        private GameObject flutterObject;
        private LeaderGooseController leader;
        private float[] tailAmount;
        private float[] acrossPhase;
        private readonly List<Vector3> vertexList = new List<Vector3>();
        private float wavePhase;
        private bool isReady;
        private bool hasAcrossPhase;

        private void Awake()
        {
            if (scarf == null)
            {
                scarf = GetComponentInChildren<SkinnedMeshRenderer>(true);
            }
            leader = GetComponentInParent<LeaderGooseController>();
            isReady = scarf != null && scarf.sharedMesh != null && CacheTailAmounts();
        }

        private void OnEnable()
        {
            if (!isReady)
            {
                return;
            }
            if (flutterObject == null)
            {
                CreateFlutterRenderer();
            }
            flutterObject.SetActive(true);
            scarf.forceRenderingOff = true;
        }

        private void OnDisable()
        {
            if (scarf != null)
            {
                scarf.forceRenderingOff = false;
            }
            if (flutterObject != null)
            {
                flutterObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (flutterObject != null)
            {
                Destroy(flutterObject);
            }
            if (bakedMesh != null)
            {
                Destroy(bakedMesh);
            }
        }

        private void LateUpdate()
        {
            if (!isReady || !scarf.gameObject.activeInHierarchy)
            {
                return;
            }

            float speedScale = 1f;
            if (leader != null && referenceSpeed > 0f)
            {
                speedScale = Mathf.Clamp(leader.ForwardSpeed / referenceSpeed, speedScaleRange.x, speedScaleRange.y);
            }
            wavePhase = (wavePhase + Time.deltaTime * frequency * speedScale * TwoPi) % (TwoPi * 1000f);

            scarf.BakeMesh(bakedMesh, false);
            bakedMesh.GetVertices(vertexList);
            int count = Mathf.Min(vertexList.Count, tailAmount.Length);
            if (count == 0)
            {
                // Baking failed: fall back to the normal (still) scarf rather than hiding it.
                Debug.LogWarning($"[ScarfFlutter] Could not bake {scarf.name}; scarf will not flutter.");
                isReady = false;
                OnDisable();
                return;
            }
            if (!hasAcrossPhase)
            {
                // The source mesh is not Read/Write (art import rule), so read positions from the first bake.
                for (int i = 0; i < count; i++)
                {
                    acrossPhase[i] = vertexList[i].x * phasePerMeterAcross;
                }
                hasAcrossPhase = count > 0;
            }
            float lift = liftAmplitude * Mathf.Lerp(1f, speedScale, 0.5f);
            for (int i = 0; i < count; i++)
            {
                float t = tailAmount[i];
                if (t <= 0f)
                {
                    continue;
                }
                float strength = Mathf.Pow(t, amplitudeCurve);
                float phase = wavePhase - waveLength * t + acrossPhase[i];
                Vector3 v = vertexList[i];
                v.y += lift * strength * (baseLift + (1f - baseLift) * Mathf.Sin(phase));
                v.x += swayAmplitude * strength * Mathf.Sin(phase * 0.5f + 1.3f);
                vertexList[i] = v;
            }
            bakedMesh.SetVertices(vertexList);  // keep the baked normals: recalculating would smooth the flat facets
            bakedMesh.RecalculateBounds();
        }

        /// <summary>Reads each vertex's position along its tail from the body-bone skin weight.</summary>
        private bool CacheTailAmounts()
        {
            int bodyIndex = -1;
            Transform[] bones = scarf.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && bones[i].name == BodyBoneName)
                {
                    bodyIndex = i;
                    break;
                }
            }
            if (bodyIndex < 0)
            {
                Debug.LogWarning($"[ScarfFlutter] No '{BodyBoneName}' bone on {scarf.name}; scarf will not flutter.");
                return false;
            }

            Mesh mesh = scarf.sharedMesh;
            int vertexCount = mesh.vertexCount;
            tailAmount = new float[vertexCount];
            acrossPhase = new float[vertexCount];
            var bonesPerVertex = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            int weightIndex = 0;
            for (int v = 0; v < vertexCount; v++)
            {
                float bodyWeight = 0f;
                int influences = bonesPerVertex[v];
                for (int k = 0; k < influences; k++)
                {
                    BoneWeight1 weight = weights[weightIndex + k];
                    if (weight.boneIndex == bodyIndex)
                    {
                        bodyWeight = weight.weight;
                    }
                }
                weightIndex += influences;
                tailAmount[v] = tipBodyWeight > 0f ? Mathf.Clamp01(bodyWeight / tipBodyWeight) : 0f;
            }
            return true;
        }

        private void CreateFlutterRenderer()
        {
            bakedMesh = new Mesh { name = scarf.sharedMesh.name + "_Flutter" };
            bakedMesh.MarkDynamic();

            flutterObject = new GameObject(FlutterObjectName);
            flutterObject.layer = scarf.gameObject.layer;
            Transform flutterTransform = flutterObject.transform;
            flutterTransform.SetParent(scarf.transform, false);

            var filter = flutterObject.AddComponent<MeshFilter>();
            filter.sharedMesh = bakedMesh;
            var meshRenderer = flutterObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = scarf.sharedMaterials;
            meshRenderer.shadowCastingMode = scarf.shadowCastingMode;
            meshRenderer.receiveShadows = scarf.receiveShadows;
            meshRenderer.lightProbeUsage = scarf.lightProbeUsage;
        }
    }
}
