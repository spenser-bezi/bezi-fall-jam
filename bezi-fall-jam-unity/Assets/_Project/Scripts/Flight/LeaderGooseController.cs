using FallIsLife.Core;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Player-controlled lead goose: automatic forward flight along +Z with wind, lateral steering,
    /// climb/dive, soft lateral walls, wobble on collision, thermal lift, and auto-landing (GDD §5.2).
    /// </summary>
    [RequireComponent(typeof(GooseAgent))]
    public class LeaderGooseController : MonoBehaviour
    {
        private const float CruiseFlapSpeed = 1f;
        private const float ClimbFlapBoost = 0.8f;
        private const float GlideFlapReduction = 0.6f;
        private const float BoostRampSpeed = 30f;
        private const float BoostFlapBoost = 0.7f;

        private FlightBalance balance;
        private FlightInputReader input;
        private GooseAgent agent;
        private float legWind;
        private float jetStreamBonus;
        private float flightTime;
        private float smoothedBank;
        private float bankVelocity;
        private float wobbleTimeRemaining;
        private float thermalTimeRemaining;
        private float thermalClimbRate;
        private bool controlsEnabled;
        private bool isInitialized;
        private float maxTightenDuration = float.PositiveInfinity;
        private float tightenCooldown;
        private float tightenTime;
        private BoostAbility boost;
        private float boostSpeed;

        /// <summary>Current altitude band (GDD §5.3).</summary>
        public AltitudeBand CurrentBand { get; private set; } = AltitudeBand.Low;

        /// <summary>True while the V is tightened: honk held, limited to a max duration, then a cooldown.</summary>
        public bool IsTightening { get; private set; }

        /// <summary>Seconds left before the V can tighten again (0 = ready).</summary>
        public float TightenCooldownRemaining { get; private set; }

        /// <summary>Seconds the V can stay tightened before it is forced open.</summary>
        public float TightenTimeRemaining => IsTightening ? Mathf.Max(0f, maxTightenDuration - tightenTime) : 0f;

        /// <summary>World-space velocity this frame (m/s).</summary>
        public Vector3 Velocity { get; private set; }

        /// <summary>Current forward ground speed (m/s).</summary>
        public float ForwardSpeed => Velocity.z;

        /// <summary>Height above the ground plane in meters.</summary>
        public float Altitude => transform.position.y;

        /// <summary>True during the post-collision wobble.</summary>
        public bool IsWobbling => wobbleTimeRemaining > 0f;

        /// <summary>True once the auto-landing sequence started.</summary>
        public bool IsLanding { get; private set; }

        /// <summary>True while the jet stream bonus is active (High band on a jet-stream leg).</summary>
        public bool IsInJetStream => jetStreamBonus > 0f && CurrentBand == AltitudeBand.High;

        /// <summary>Signed leg wind in m/s (positive = tailwind).</summary>
        public float LegWind => legWind;

        /// <summary>Raw lateral steer input this frame (-1..1), used for camera drift and HUD.</summary>
        public float SteerInput { get; private set; }

        public GooseAgent Agent => agent;

        /// <summary>True while the player can fire powerups (flying, not landing, controls on).</summary>
        public bool CanUsePowerups => isInitialized && controlsEnabled && !IsLanding;

        /// <summary>Extra forward speed from Boost right now (m/s, ramps in and out).</summary>
        public float BoostSpeed => boostSpeed;

        private void Awake()
        {
            agent = GetComponent<GooseAgent>();
        }

        /// <summary>Configures the leader for a leg. Called by FlockController.</summary>
        public void Initialize(FlightBalance flightBalance, FlightInputReader inputReader, float windSpeed, float jetStream)
        {
            balance = flightBalance;
            input = inputReader;
            legWind = Mathf.Clamp(windSpeed, -balance.maxWindModifier, balance.maxWindModifier);
            jetStreamBonus = jetStream;
            controlsEnabled = true;
            flightTime = 0f;
            isInitialized = true;
            CurrentBand = balance.GetBand(Altitude);
        }

        /// <summary>Sets the tighten limit and cooldown (FlockBalance). Called by FlockController.</summary>
        public void ConfigureTighten(float maxDuration, float cooldown)
        {
            maxTightenDuration = maxDuration > 0f ? maxDuration : float.PositiveInfinity;
            tightenCooldown = Mathf.Max(0f, cooldown);
        }

        /// <summary>Links the Boost powerup (null when not owned). Called by FlockController.</summary>
        public void SetBoost(BoostAbility boostAbility)
        {
            boost = boostAbility;
        }

        /// <summary>Starts the 1.5 s collision wobble (reduced control + roll shake).</summary>
        public void BeginWobble()
        {
            wobbleTimeRemaining = balance.leaderWobbleDuration;
            agent.AnimationDriver?.TriggerTumble();
        }

        /// <summary>Adds a free climb of <paramref name="climbMeters"/> spread over the thermal duration.</summary>
        public void ApplyThermalLift(float climbMeters)
        {
            thermalTimeRemaining = balance.thermalDuration;
            thermalClimbRate = balance.thermalDuration > 0f ? climbMeters / balance.thermalDuration : 0f;
        }

        /// <summary>Starts the automatic landing: input off, descend to minimum altitude while gliding forward.</summary>
        public void BeginLanding()
        {
            IsLanding = true;
            controlsEnabled = false;
        }

        /// <summary>Stops all player control (e.g. when the flock is gone).</summary>
        public void DisableControls()
        {
            controlsEnabled = false;
            IsTightening = false;
        }

        private void Update()
        {
            if (!isInitialized)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            flightTime += deltaTime;
            wobbleTimeRemaining = Mathf.Max(0f, wobbleTimeRemaining - deltaTime);
            UpdateTighten(deltaTime);

            Vector2 steer = controlsEnabled ? input.Steer : Vector2.zero;
            if (IsWobbling)
            {
                steer *= balance.wobbleControlMultiplier;
            }
            SteerInput = steer.x;

            Vector3 position = transform.position;
            Vector3 velocity = Vector3.zero;

            float targetBoost = boost != null && !IsLanding ? boost.SpeedBonus : 0f;
            boostSpeed = Mathf.MoveTowards(boostSpeed, targetBoost, BoostRampSpeed * deltaTime);
            velocity.z = CalculateForwardSpeed() + boostSpeed;
            velocity.x = steer.x * balance.lateralSteerSpeed + CalculateSoftWallPush(position.x);
            velocity.y = CalculateVerticalSpeed(steer.y, deltaTime);

            position += velocity * deltaTime;
            float hardBound = balance.lateralBound + balance.softWallWidth;
            position.x = Mathf.Clamp(position.x, -hardBound, hardBound);
            position.y = Mathf.Clamp(position.y, balance.minAltitude, balance.maxAltitude);
            transform.position = position;

            Velocity = velocity;
            CurrentBand = balance.GetBand(position.y);
            UpdateVisuals(steer, deltaTime);
        }

        /// <summary>Tightening starts on a new honk hold when off cooldown, ends on release or at the max duration.</summary>
        private void UpdateTighten(float deltaTime)
        {
            bool wantsTighten = controlsEnabled && input != null && input.HonkHeld;
            if (IsTightening)
            {
                tightenTime += deltaTime;
                if (!wantsTighten || tightenTime >= maxTightenDuration)
                {
                    IsTightening = false;
                    TightenCooldownRemaining = tightenCooldown;
                }
                return;
            }

            TightenCooldownRemaining = Mathf.Max(0f, TightenCooldownRemaining - deltaTime);
            if (wantsTighten && input.HonkHoldStarted && TightenCooldownRemaining <= 0f)
            {
                IsTightening = true;
                tightenTime = 0f;
            }
        }

        private float CalculateForwardSpeed()
        {
            float speed = balance.baseForwardSpeed + legWind;
            if (IsInJetStream)
            {
                speed += jetStreamBonus;
            }
            speed = Mathf.Max(balance.minForwardSpeed, speed);

            float takeoffFactor = balance.takeoffDuration > 0f ? Mathf.Clamp01(flightTime / balance.takeoffDuration) : 1f;
            return speed * Mathf.SmoothStep(0f, 1f, takeoffFactor);
        }

        private float CalculateSoftWallPush(float x)
        {
            float overshoot = Mathf.Abs(x) - balance.lateralBound;
            if (overshoot <= 0f)
            {
                return 0f;
            }
            float strength = balance.softWallWidth > 0f ? Mathf.Clamp01(overshoot / balance.softWallWidth) : 1f;
            return -Mathf.Sign(x) * balance.softWallPushSpeed * strength;
        }

        private float CalculateVerticalSpeed(float climbInput, float deltaTime)
        {
            if (IsLanding)
            {
                return -balance.climbSpeed;
            }

            float verticalSpeed = climbInput * balance.climbSpeed;
            if (thermalTimeRemaining > 0f)
            {
                verticalSpeed += thermalClimbRate;
                thermalTimeRemaining = Mathf.Max(0f, thermalTimeRemaining - deltaTime);
            }
            return verticalSpeed;
        }

        private void UpdateVisuals(Vector2 steer, float deltaTime)
        {
            smoothedBank = Mathf.SmoothDamp(smoothedBank, steer.x, ref bankVelocity, balance.bankSmoothTime, Mathf.Infinity, deltaTime);
            float roll = -smoothedBank * balance.maxBankAngle;
            if (IsWobbling)
            {
                roll += Mathf.Sin(Time.time * balance.wobbleRollFrequency) * balance.wobbleRollAmplitude;
            }
            if (agent.VisualRoot != null)
            {
                agent.VisualRoot.localRotation = Quaternion.Euler(0f, 0f, roll);
            }

            GooseAnimationDriver driver = agent.AnimationDriver;
            if (driver != null)
            {
                float flapSpeed = CruiseFlapSpeed + Mathf.Max(0f, steer.y) * ClimbFlapBoost - Mathf.Max(0f, -steer.y) * GlideFlapReduction;
                if (boostSpeed > 0f)
                {
                    flapSpeed += BoostFlapBoost;
                }
                driver.SetFlapSpeed(flapSpeed);
                driver.SetBank(smoothedBank);
            }
        }
    }
}
