using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Pulls the flock together: while active, stragglers in range rejoin and the V closes tighter than the
    /// base honk-hold tighten. One charge, with a cooldown that starts when the effect ends.
    /// </summary>
    public class GatherAbility : FlightAbility
    {
        private readonly GatherPowerupDefinition.Level stats;
        private float activeRemaining;
        private float cooldownRemaining;

        public GatherAbility(GatherPowerupDefinition definition, int level) : base(definition, level)
        {
            stats = definition.GetLevel(level);
        }

        /// <summary>V spacing multiplier while gathered.</summary>
        public float SpacingMultiplier => stats.spacingMultiplier;

        /// <summary>Stragglers this close to the leader rejoin while gathered.</summary>
        public float RecallRadius => stats.recallRadius;

        public override int Charges => IsActive || cooldownRemaining > 0f ? 0 : 1;
        public override int MaxCharges => 1;
        public override bool IsActive => activeRemaining > 0f;
        public override float ActiveFraction => stats.duration > 0f ? Mathf.Clamp01(activeRemaining / stats.duration) : 0f;
        public override float RechargeRemaining => IsActive ? activeRemaining + stats.cooldown : cooldownRemaining;
        public override float RechargeFraction => IsActive ? 1f : (stats.cooldown > 0f ? Mathf.Clamp01(cooldownRemaining / stats.cooldown) : 0f);

        public override bool TryActivate()
        {
            if (Charges <= 0)
            {
                return false;
            }
            activeRemaining = stats.duration;
            return true;
        }

        public override void Tick(float deltaTime)
        {
            if (IsActive)
            {
                activeRemaining -= deltaTime;
                if (activeRemaining <= 0f)
                {
                    activeRemaining = 0f;
                    cooldownRemaining = stats.cooldown;
                }
                return;
            }
            cooldownRemaining = Mathf.Max(0f, cooldownRemaining - deltaTime);
        }
    }
}
