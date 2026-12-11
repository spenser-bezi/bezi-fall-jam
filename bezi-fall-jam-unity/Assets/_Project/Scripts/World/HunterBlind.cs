using System.Collections.Generic;
using FallIsLife.Core;
using FallIsLife.Flight;
using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Hunter in a duck blind. Its trigger covers the Low band above the blind: flying Mid or High passes safely.
    /// Raises the HUD "HUNTERS" warning as the flock approaches. While geese are in range it picks a goose and aims
    /// at it (red aim line, blinking light), then fires: that goose is knocked out of formation (honk to recall it).
    /// HunterShotEffects shows the aim line, tracer, smoke and feathers. Limited shots.
    /// </summary>
    public class HunterBlind : Obstacle
    {
        public const string WarningLabel = "HUNTERS";
        private const float LookAfterShotSeconds = 1.2f;

        private enum HunterState { Idle, Aiming, Reloading, OutOfShots }

        [Tooltip("Raise the HUD warning when the flock leader is this many meters (along Z) from the blind.")]
        [SerializeField] private float warningDistance = 55f;
        [SerializeField] private float aimDuration = 0.9f;
        [SerializeField] private float reloadDuration = 1.6f;
        [Min(1)] [SerializeField] private int maxShots = 2;
        [Tooltip("Minimum seconds between voice callouts when geese re-enter range.")]
        [SerializeField] private float calloutCooldown = 4f;

        [Header("Telegraph")]
        [SerializeField] private Light aimLight;
        [SerializeField] private float aimLightIntensity = 6f;
        [SerializeField] private float aimBlinkFrequency = 14f;
        [SerializeField] private Light muzzleFlash;
        [SerializeField] private float muzzleFlashIntensity = 12f;
        [SerializeField] private float muzzleFlashDuration = 0.08f;
        [SerializeField] private HunterShotEffects effects;
        [Tooltip("A shot kills the follower it hits (it falls out of the sky). The leader is never killed by a shot: it wobbles.")]
        [SerializeField] private bool shotsAreLethal = true;
        [Tooltip("Extra push from the shot on a killed goose, in m/s.")]
        [SerializeField] private float shotImpulse = 4f;

        private readonly HashSet<GooseAgent> geeseInRange = new HashSet<GooseAgent>();
        private readonly List<GooseAgent> shotCandidates = new List<GooseAgent>();
        private HunterState state = HunterState.Idle;
        private float stateTimer;
        private float flashTimer;
        private int shotsFired;
        private bool hasWarned;
        private bool hadGeeseInRange;
        private float lastCalloutTime = float.NegativeInfinity;
        private GooseAgent aimTarget;
        private HunterLook look;
        private GooseAgent lastShot;
        private float lastShotTime = float.NegativeInfinity;

        /// <summary>The goose being aimed at, or the one just shot (briefly, while reloading); null when waiting.</summary>
        public Transform LookTarget
        {
            get
            {
                if (aimTarget != null)
                {
                    return aimTarget.transform;
                }
                bool justShot = lastShot != null && Time.time - lastShotTime < LookAfterShotSeconds;
                return justShot ? lastShot.transform : null;
            }
        }

        private void Start()
        {
            look = GetComponentInChildren<HunterLook>(true);
            SetLight(aimLight, 0f);
            SetLight(muzzleFlash, 0f);
        }

        /// <inheritdoc />
        protected override void OnGooseEnter(GooseAgent goose)
        {
            geeseInRange.Add(goose);
        }

        /// <inheritdoc />
        protected override void OnGooseExit(GooseAgent goose)
        {
            geeseInRange.Remove(goose);
        }

        private void Update()
        {
            UpdateWarning();
            UpdateMuzzleFlash();
            geeseInRange.RemoveWhere(goose => goose == null || !goose.IsActiveInFlock);
            UpdateCallout();

            switch (state)
            {
                case HunterState.Idle:
                    if (geeseInRange.Count > 0)
                    {
                        state = HunterState.Aiming;
                        stateTimer = aimDuration;
                        aimTarget = PickVictim();
                    }
                    break;
                case HunterState.Aiming:
                    UpdateAiming();
                    break;
                case HunterState.Reloading:
                    stateTimer -= Time.deltaTime;
                    if (stateTimer <= 0f)
                    {
                        state = HunterState.Idle;
                    }
                    break;
            }
        }

        private void UpdateWarning()
        {
            if (hasWarned || Target == null)
            {
                return;
            }
            float distanceAhead = transform.position.z - Target.position.z;
            if (distanceAhead <= warningDistance)
            {
                hasWarned = true;
                GameEvents.RaiseHazardWarning(WarningLabel, transform.position);
            }
        }

        /// <summary>Hunter voice callout when geese fly into range (not once the hunter is out of shots).</summary>
        private void UpdateCallout()
        {
            bool hasGeeseInRange = geeseInRange.Count > 0;
            if (hasGeeseInRange && !hadGeeseInRange && state != HunterState.OutOfShots
                && Time.time - lastCalloutTime >= calloutCooldown)
            {
                lastCalloutTime = Time.time;
                GameEvents.RaiseHunterSpotted(transform.position);
                GameEvents.RaiseHunterCalledOut(transform.position, look != null && look.IsFemale);
            }
            hadGeeseInRange = hasGeeseInRange;
        }

        private void UpdateAiming()
        {
            if (geeseInRange.Count == 0)
            {
                // The flock climbed or slipped out of range before the shot: stand down.
                SetLight(aimLight, 0f);
                effects?.HideAim();
                aimTarget = null;
                state = HunterState.Idle;
                return;
            }
            if (aimTarget == null || !geeseInRange.Contains(aimTarget))
            {
                aimTarget = PickVictim();  // the target left range: swing to another goose
            }
            if (aimTarget != null)
            {
                effects?.ShowAim(aimTarget.transform.position);
            }

            stateTimer -= Time.deltaTime;
            float blink = Mathf.Sin(Time.time * aimBlinkFrequency) > 0f ? 1f : 0f;
            SetLight(aimLight, blink * aimLightIntensity);
            if (stateTimer > 0f)
            {
                return;
            }

            SetLight(aimLight, 0f);
            Fire();
            shotsFired++;
            state = shotsFired >= maxShots ? HunterState.OutOfShots : HunterState.Reloading;
            stateTimer = reloadDuration;
        }

        private void Fire()
        {
            flashTimer = muzzleFlashDuration;
            SetLight(muzzleFlash, muzzleFlashIntensity);
            GameEvents.RaiseHunterShot(transform.position);

            GooseAgent victim = aimTarget != null && geeseInRange.Contains(aimTarget) ? aimTarget : PickVictim();
            aimTarget = null;
            lastShot = victim;
            lastShotTime = Time.time;
            effects?.PlayShot(victim != null ? victim.transform.position : (Vector3?)null);
            if (victim == null)
            {
                return;
            }
            FollowerGoose follower = victim.IsLeader ? null : victim.GetComponent<FollowerGoose>();
            if (shotsAreLethal && follower != null && victim.Flock != null)
            {
                Vector3 push = (victim.transform.position - transform.position).normalized * shotImpulse + Vector3.up * 2f;
                victim.Flock.KillFollower(follower, GooseLossReason.Shot, push);
            }
            else
            {
                victim.OnObstacleHit(this);
            }
        }

        /// <summary>Prefers a follower in range; the leader is only targeted when it is alone in range.</summary>
        private GooseAgent PickVictim()
        {
            shotCandidates.Clear();
            GooseAgent leaderInRange = null;
            foreach (GooseAgent goose in geeseInRange)
            {
                if (goose.IsLeader)
                {
                    leaderInRange = goose;
                }
                else
                {
                    shotCandidates.Add(goose);
                }
            }
            if (shotCandidates.Count > 0)
            {
                return shotCandidates[Random.Range(0, shotCandidates.Count)];
            }
            return leaderInRange;
        }

        private void UpdateMuzzleFlash()
        {
            if (flashTimer <= 0f)
            {
                return;
            }
            flashTimer -= Time.deltaTime;
            if (flashTimer <= 0f)
            {
                SetLight(muzzleFlash, 0f);
            }
        }

        private static void SetLight(Light light, float intensity)
        {
            if (light != null)
            {
                light.intensity = intensity;
                light.enabled = intensity > 0f;
            }
        }
    }
}
