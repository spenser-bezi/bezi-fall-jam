using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Animates the hunter in the blind: turns the body to face the goose it is aiming at and tilts the arms and
    /// shotgun (pivoting at the shoulders) to point at it, kicks back on each shot, and slowly scans the sky while
    /// waiting. Reads the target from HunterBlind; the model is SM_Hunter_Body (yaw) + SM_Hunter_Gun (pitch),
    /// both built facing local -Z.
    /// </summary>
    public class HunterAim : MonoBehaviour
    {
        [SerializeField] private HunterBlind hunter;
        [Tooltip("Turns around Y to face the target (holds SM_Hunter_Body).")]
        [SerializeField] private Transform yawPivot;
        [Tooltip("Child of the yaw pivot at the shoulders (holds SM_Hunter_Gun).")]
        [SerializeField] private Transform gunPivot;
        [SerializeField] private Transform muzzle;

        [Header("Tracking")]
        [SerializeField] private float turnSpeed = 220f;     // degrees per second
        [SerializeField] private float gunSpeed = 260f;
        [Tooltip("Aim at the goose's body, not its feet.")]
        [SerializeField] private float targetHeightOffset = 0.3f;

        [Header("Waiting")]
        [SerializeField] private float scanAngle = 35f;
        [SerializeField] private float scanFrequency = 0.25f;
        [SerializeField] private float idleGunBob = 6f;      // degrees

        [Header("Recoil")]
        [Tooltip("How far toward straight up the gun kicks on a shot (0-1).")]
        [SerializeField] private float recoilKick = 0.3f;
        [SerializeField] private float recoilRecovery = 4f;  // kick fades per second

        private Quaternion yawRest;
        private Quaternion gunRest;
        private Vector3 gunRestDirection;  // muzzle direction from the gun pivot, in yaw-pivot space, at rest
        private float scanPhase;
        private float recoil;
        private bool isReady;

        /// <summary>Kicks the gun back for a shot (called by HunterShotEffects).</summary>
        public void Kick()
        {
            recoil = recoilKick;
        }

        private void Awake()
        {
            isReady = yawPivot != null && gunPivot != null && muzzle != null;
            if (!isReady)
            {
                return;
            }
            yawRest = yawPivot.localRotation;
            gunRest = gunPivot.localRotation;
            gunRestDirection = (yawPivot.InverseTransformPoint(muzzle.position) - gunPivot.localPosition).normalized;
            scanPhase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void LateUpdate()
        {
            if (!isReady)
            {
                return;
            }
            float deltaTime = Time.deltaTime;
            recoil = Mathf.MoveTowards(recoil, 0f, recoilRecovery * recoilKick * deltaTime);

            Transform target = hunter != null ? hunter.LookTarget : null;
            Quaternion yawGoal;
            Vector3 gunDirection;
            if (target != null)
            {
                Vector3 aimPoint = target.position + Vector3.up * targetHeightOffset;
                Vector3 flat = aimPoint - yawPivot.position;
                flat.y = 0f;
                // The model faces local -Z, so point +Z away from the target.
                Quaternion worldYaw = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(-flat.normalized, Vector3.up) : yawPivot.rotation;
                yawGoal = Quaternion.Inverse(ParentRotation(yawPivot)) * worldYaw;
                gunDirection = yawPivot.InverseTransformDirection(aimPoint - gunPivot.position).normalized;
            }
            else
            {
                float t = Time.time * scanFrequency * Mathf.PI * 2f + scanPhase;
                yawGoal = yawRest * Quaternion.Euler(0f, Mathf.Sin(t) * scanAngle, 0f);
                gunDirection = Quaternion.AngleAxis(Mathf.Sin(t * 1.7f) * idleGunBob, Vector3.right) * gunRestDirection;
            }

            yawPivot.localRotation = Quaternion.RotateTowards(yawPivot.localRotation, yawGoal, turnSpeed * deltaTime);

            Vector3 kicked = Vector3.Slerp(gunDirection, Vector3.up, recoil);
            Quaternion gunGoal = Quaternion.FromToRotation(gunRestDirection, kicked) * gunRest;
            gunPivot.localRotation = recoil > 0f
                ? gunGoal  // the kick snaps; recovery is the fade back
                : Quaternion.RotateTowards(gunPivot.localRotation, gunGoal, gunSpeed * deltaTime);
        }

        private static Quaternion ParentRotation(Transform child)
        {
            return child.parent != null ? child.parent.rotation : Quaternion.identity;
        }
    }
}
