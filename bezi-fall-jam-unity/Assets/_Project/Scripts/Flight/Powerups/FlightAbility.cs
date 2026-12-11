using FallIsLife.Core;
using FallIsLife.Data;

namespace FallIsLife.Flight
{
    /// <summary>
    /// Runtime state of one owned powerup during a leg: charges, the active window, and the recharge.
    /// Plain C#, ticked by FlockController; the HUD reads it to draw the ability icon.
    /// </summary>
    public abstract class FlightAbility
    {
        protected FlightAbility(PowerupDefinition definition, int level)
        {
            Definition = definition;
            Level = level;
        }

        public PowerupDefinition Definition { get; }
        public PowerupType Type => Definition.Type;
        public int Level { get; }

        /// <summary>Uses available right now.</summary>
        public abstract int Charges { get; }

        /// <summary>Uses that can be stored at once.</summary>
        public abstract int MaxCharges { get; }

        /// <summary>True while the effect is running.</summary>
        public abstract bool IsActive { get; }

        /// <summary>Share of the active window left (1 = just fired, 0 = over).</summary>
        public abstract float ActiveFraction { get; }

        /// <summary>Seconds until the next charge comes back (0 when full).</summary>
        public abstract float RechargeRemaining { get; }

        /// <summary>Share of the current recharge still to go (1 = just started, 0 = done).</summary>
        public abstract float RechargeFraction { get; }

        /// <summary>Uses a charge and starts the effect. Returns false when none is available.</summary>
        public abstract bool TryActivate();

        /// <summary>Advances the active window and the recharge.</summary>
        public abstract void Tick(float deltaTime);
    }
}
