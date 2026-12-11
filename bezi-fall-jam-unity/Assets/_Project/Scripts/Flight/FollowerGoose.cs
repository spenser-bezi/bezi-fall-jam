using FallIsLife.Core;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Follower behaviour: SmoothDamp toward its V slot, drift away while straggling (GDD §5.5),
    /// and fly off when leaving the flock ("joined another flock").
    /// </summary>
    [RequireComponent(typeof(GooseAgent))]
    public class FollowerGoose : MonoBehaviour
    {
        private const float StragglerRollAmplitude = 35f;
        private const float StragglerRollFrequency = 5f;
        private const float BankFromLateralSpeedDivisor = 10f;
        private const float MaxVisualBankAngle = 25f;

        // Wing flap speed (Animator FlapSpeed: 0 glide, 1 cruise, 2 max). Mirrors the leader's climb/glide feel.
        private const float CruiseFlapSpeed = 1f;
        private const float PersonalFlapVariation = 0.1f;
        private const float CatchUpFlapBoost = 0.5f;
        private const float CatchUpRelativeSpeed = 4f;
        private const float ClimbFlapBoost = 0.8f;
        private const float GlideFlapReduction = 0.6f;
        private const float VerticalSpeedForFullEffect = 6f;
        private const float StragglerFlapSpeed = 1.5f;
        private const float LeavingFlapSpeed = 1.2f;
        private const float FlapChangeRate = 3f;            // FlapSpeed units per second: eases flap/glide switches

        // Occasional short glides between flaps, like real geese in a V.
        private const float GlideIntervalMin = 5f;
        private const float GlideIntervalMax = 12f;
        private const float GlideDurationMin = 0.6f;
        private const float GlideDurationMax = 1.4f;
        private const float GlideFlapSpeed = 0.15f;
        private const float ClimbCancelsGlide = 0.3f;

        // Per-goose look. Visual only: moves VisualRoot, never this transform or its collider.
        private const float SizeVariation = 0.08f;
        private const float BobLateral = 0.3f;              // meters
        private const float BobVertical = 0.45f;
        private const float BobForward = 0.5f;
        private const float BobFrequencyMin = 0.2f;         // noise cycles per second
        private const float BobFrequencyMax = 0.45f;
        private const float WobblePitch = 5f;               // degrees
        private const float WobbleYaw = 6f;
        private const float WobbleRoll = 5f;
        private const float NoiseSeedRange = 1000f;

        private GooseAgent agent;
        private FlockController flock;
        private FlockBalance balance;
        private Vector3 slotOffset;
        private Vector3 smoothVelocity;
        private Vector3 stragglerOffset;
        private float stragglerSide;
        private Vector3 leaveDirection;
        private float leaveTimeRemaining;
        private Vector3 lastPosition;
        private float personalFlapScale = 1f;
        private float smoothedFlap = CruiseFlapSpeed;
        private float glideTimer;
        private float glideRemaining;
        private float noiseSeed;
        private float bobFrequency;

        public GooseAgent Agent => agent;
        public GooseState State => agent.State;

        /// <summary>Seconds left before this straggler is lost (0 when not straggling).</summary>
        public float StragglerTimeRemaining { get; private set; }

        /// <summary>Straggler time left as 0-1 (1 = just started straggling).</summary>
        public float StragglerTimeNormalized => balance != null && balance.stragglerDuration > 0f ? StragglerTimeRemaining / balance.stragglerDuration : 0f;

        private void Awake()
        {
            agent = GetComponent<GooseAgent>();
        }

        /// <summary>Links the follower to its flock. Called by FlockController on spawn.</summary>
        public void Initialize(FlockController owner, FlockBalance flockBalance)
        {
            flock = owner;
            balance = flockBalance;
            agent.Initialize(owner);
            lastPosition = transform.position;
            personalFlapScale = 1f + Random.Range(-PersonalFlapVariation, PersonalFlapVariation);
            glideTimer = Random.Range(GlideIntervalMin, GlideIntervalMax);
            noiseSeed = Random.Range(0f, NoiseSeedRange);
            bobFrequency = Random.Range(BobFrequencyMin, BobFrequencyMax);
            if (agent.VisualRoot != null)
            {
                agent.VisualRoot.localScale = Vector3.one * (1f + Random.Range(-SizeVariation, SizeVariation));
            }
        }

        /// <summary>Sets the slot offset relative to the leader (world axes; the flock always faces +Z).</summary>
        public void SetSlotOffset(Vector3 offset)
        {
            slotOffset = offset;
        }

        /// <summary>Knocks the follower out of formation for the straggler duration.</summary>
        public void BeginStraggling()
        {
            if (agent.State != GooseState.InFormation)
            {
                return;
            }
            agent.SetState(GooseState.Straggling);
            StragglerTimeRemaining = balance.stragglerDuration;
            stragglerOffset = Vector3.zero;
            stragglerSide = slotOffset.x >= 0f ? 1f : -1f;
            agent.AnimationDriver?.TriggerTumble();
        }

        /// <summary>Returns a straggler to its slot (honk recall or proximity).</summary>
        public void Rejoin()
        {
            if (agent.State != GooseState.Straggling)
            {
                return;
            }
            agent.SetState(GooseState.InFormation);
            StragglerTimeRemaining = 0f;
            stragglerOffset = Vector3.zero;
        }

        /// <summary>Flies off and despawns ("joined another flock").</summary>
        public void BeginLeaving()
        {
            agent.SetState(GooseState.Leaving);
            StragglerTimeRemaining = 0f;
            leaveTimeRemaining = balance.leaveDuration;
            float side = slotOffset.x >= 0f ? 1f : -1f;
            leaveDirection = new Vector3(side, 1f, -1f).normalized;
        }

        private void Update()
        {
            if (flock == null)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            switch (agent.State)
            {
                case GooseState.InFormation:
                    MoveTowardSlot(deltaTime);
                    break;
                case GooseState.Straggling:
                    UpdateStraggling(deltaTime);
                    break;
                case GooseState.Leaving:
                    UpdateLeaving(deltaTime);
                    break;
            }
            UpdateVisuals(deltaTime);
            lastPosition = transform.position;
        }

        private void MoveTowardSlot(float deltaTime)
        {
            Vector3 target = flock.LeaderPosition + slotOffset;
            transform.position = Vector3.SmoothDamp(transform.position, target, ref smoothVelocity, balance.followerSmoothTime, Mathf.Infinity, deltaTime);
        }

        private void UpdateStraggling(float deltaTime)
        {
            stragglerOffset += new Vector3(stragglerSide * balance.stragglerDriftOutSpeed, 0f, -balance.stragglerDriftBackSpeed) * deltaTime;
            Vector3 target = flock.LeaderPosition + slotOffset + stragglerOffset;
            transform.position = Vector3.SmoothDamp(transform.position, target, ref smoothVelocity, balance.followerSmoothTime, Mathf.Infinity, deltaTime);

            StragglerTimeRemaining = Mathf.Max(0f, StragglerTimeRemaining - deltaTime);
            if (StragglerTimeRemaining <= 0f)
            {
                flock.HandleStragglerExpired(this);
            }
        }

        private void UpdateLeaving(float deltaTime)
        {
            transform.position += leaveDirection * balance.leaveSpeed * deltaTime;
            leaveTimeRemaining -= deltaTime;
            if (leaveTimeRemaining <= 0f)
            {
                Destroy(gameObject);
            }
        }

        private void UpdateVisuals(float deltaTime)
        {
            if (agent.VisualRoot == null || deltaTime <= 0f)
            {
                return;
            }

            float lateralSpeed = (transform.position.x - lastPosition.x) / deltaTime;
            float bank = Mathf.Clamp(lateralSpeed / BankFromLateralSpeedDivisor, GooseAnimationDriver.MinBank, GooseAnimationDriver.MaxBank);
            float roll = -bank * MaxVisualBankAngle;
            if (agent.State == GooseState.Straggling)
            {
                roll += Mathf.Sin(Time.time * StragglerRollFrequency) * StragglerRollAmplitude;
            }

            // Each goose drifts, bobs and wobbles a little on its own slow noise so the V doesn't look rigid.
            float t = Time.time * bobFrequency;
            agent.VisualRoot.localPosition = new Vector3(Noise(t, 11f) * BobLateral, Noise(t, 23f) * BobVertical,
                Noise(t, 37f) * BobForward);
            float pitch = Noise(t * 1.3f, 41f) * WobblePitch;
            float yaw = Noise(t * 0.9f, 53f) * WobbleYaw;
            roll += Noise(t * 1.1f, 67f) * WobbleRoll;
            agent.VisualRoot.localRotation = Quaternion.Euler(pitch, yaw, roll);

            agent.AnimationDriver?.SetBank(bank);
            smoothedFlap = Mathf.MoveTowards(smoothedFlap, CalculateFlapSpeed(deltaTime), FlapChangeRate * deltaTime);
            agent.AnimationDriver?.SetFlapSpeed(smoothedFlap);
        }

        /// <summary>Smooth per-goose noise in -1..1.</summary>
        private float Noise(float time, float channel)
        {
            return Mathf.Clamp(Mathf.PerlinNoise(noiseSeed + channel, time) * 2f - 1f, -1f, 1f);
        }

        /// <summary>Counts down to the next short glide; returns true while gliding (a hard climb cancels it).</summary>
        private bool UpdateGlide(float deltaTime, float climb)
        {
            if (glideRemaining > 0f)
            {
                glideRemaining -= deltaTime;
                return climb < ClimbCancelsGlide;
            }
            glideTimer -= deltaTime;
            if (glideTimer <= 0f)
            {
                glideTimer = Random.Range(GlideIntervalMin, GlideIntervalMax);
                glideRemaining = Random.Range(GlideDurationMin, GlideDurationMax);
            }
            return false;
        }

        /// <summary>Cruise flap with a personal pace and occasional glides; harder while moving relative to the leader or climbing, easier descending.</summary>
        private float CalculateFlapSpeed(float deltaTime)
        {
            switch (agent.State)
            {
                case GooseState.Straggling:
                    return StragglerFlapSpeed * personalFlapScale;
                case GooseState.Leaving:
                    return LeavingFlapSpeed * personalFlapScale;
            }

            Vector3 velocity = (transform.position - lastPosition) / deltaTime;
            float climb = Mathf.Clamp(velocity.y / VerticalSpeedForFullEffect, -1f, 1f);
            if (UpdateGlide(deltaTime, climb))
            {
                return GlideFlapSpeed;
            }
            float flap = CruiseFlapSpeed + Mathf.Max(0f, climb) * ClimbFlapBoost - Mathf.Max(0f, -climb) * GlideFlapReduction;
            // Moving relative to the leader means changing slots or catching up (in steady flight it is ~0).
            Vector3 leaderVelocity = flock.Leader != null ? flock.Leader.Velocity : velocity;
            flap += Mathf.Clamp01((velocity - leaderVelocity).magnitude / CatchUpRelativeSpeed) * CatchUpFlapBoost;
            return flap * personalFlapScale;
        }
    }
}
