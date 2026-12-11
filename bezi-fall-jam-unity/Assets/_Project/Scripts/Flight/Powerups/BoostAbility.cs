using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Quack-fired speed boost. Charges stack up to the level's max and refill one at a time.
    /// Firing while already boosting stacks the duration.
    /// </summary>
    public class BoostAbility : FlightAbility
    {
        private readonly BoostPowerupDefinition.Level stats;
        private int charges;
        private float activeRemaining;
        private float activePeak;
        private float rechargeElapsed;

        public BoostAbility(BoostPowerupDefinition definition, int level) : base(definition, level)
        {
            stats = definition.GetLevel(level);
            charges = MaxCharges;
        }

        /// <summary>Forward speed added while boosting (m/s).</summary>
        public float SpeedBonus => IsActive ? stats.speedBonus : 0f;

        public override int Charges => charges;
        public override int MaxCharges => Mathf.Max(1, stats.charges);
        public override bool IsActive => activeRemaining > 0f;
        public override float ActiveFraction => activePeak > 0f ? Mathf.Clamp01(activeRemaining / activePeak) : 0f;
        public override float RechargeRemaining => charges < MaxCharges ? Mathf.Max(0f, stats.rechargeSeconds - rechargeElapsed) : 0f;
        public override float RechargeFraction => charges < MaxCharges && stats.rechargeSeconds > 0f ? RechargeRemaining / stats.rechargeSeconds : 0f;

        public override bool TryActivate()
        {
            if (charges <= 0)
            {
                return false;
            }
            if (charges == MaxCharges)
            {
                rechargeElapsed = 0f;
            }
            charges--;
            activeRemaining += stats.duration;
            activePeak = activeRemaining;
            return true;
        }

        public override void Tick(float deltaTime)
        {
            activeRemaining = Mathf.Max(0f, activeRemaining - deltaTime);
            if (charges >= MaxCharges)
            {
                return;
            }
            rechargeElapsed += deltaTime;
            if (rechargeElapsed >= stats.rechargeSeconds)
            {
                rechargeElapsed -= stats.rechargeSeconds;
                charges++;
            }
        }
    }
}
