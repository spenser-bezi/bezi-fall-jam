using System;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Core
{
    /// <summary>
    /// Global game events (contract, see Foundation plan section 4).
    /// Prefer adding new events over renaming or removing existing ones.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<GamePhase> PhaseChanged;
        public static event Action<int> FlockSizeChanged;
        public static event Action<GooseLossReason> GooseLost;
        public static event Action GooseRecruited;
        public static event Action<ResourceType, float> ResourceChanged;
        public static event Action<float> LegProgressChanged;
        public static event Action<LegResult> LegCompleted;
        public static event Action<string, Vector3> HazardWarning;
        public static event Action<bool> HonkPerformed;
        public static event Action<PickupType> PickupCollected;
        public static event Action QuackPerformed;
        public static event Action<Vector3> HunterSpotted;
        /// <summary>A hunter calls out as geese fly into range (position, true for a female hunter): picks the voice.</summary>
        public static event Action<Vector3, bool> HunterCalledOut;
        public static event Action<Vector3> HunterShot;
        public static event Action<PowerupType> PowerupActivated;
        public static event Action<PowerupType, int> PowerupPurchased;

        /// <summary>Clears all subscribers so stale listeners never survive a play session without a domain reload.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearAllSubscribers()
        {
            PhaseChanged = null;
            FlockSizeChanged = null;
            GooseLost = null;
            GooseRecruited = null;
            ResourceChanged = null;
            LegProgressChanged = null;
            LegCompleted = null;
            HazardWarning = null;
            HonkPerformed = null;
            PickupCollected = null;
            QuackPerformed = null;
            HunterSpotted = null;
            HunterCalledOut = null;
            HunterShot = null;
            PowerupActivated = null;
            PowerupPurchased = null;
        }

        /// <summary>Raises <see cref="PhaseChanged"/> after a phase scene finished loading.</summary>
        public static void RaisePhaseChanged(GamePhase phase) => PhaseChanged?.Invoke(phase);

        /// <summary>Raises <see cref="FlockSizeChanged"/> with the new flock size.</summary>
        public static void RaiseFlockSizeChanged(int newSize) => FlockSizeChanged?.Invoke(newSize);

        /// <summary>Raises <see cref="GooseLost"/> when a goose leaves the flock.</summary>
        public static void RaiseGooseLost(GooseLossReason reason) => GooseLost?.Invoke(reason);

        /// <summary>Raises <see cref="GooseRecruited"/> when a goose joins the flock.</summary>
        public static void RaiseGooseRecruited() => GooseRecruited?.Invoke();

        /// <summary>Raises <see cref="ResourceChanged"/> with a normalized (0-1) meter value.</summary>
        public static void RaiseResourceChanged(ResourceType type, float normalizedValue) => ResourceChanged?.Invoke(type, normalizedValue);

        /// <summary>Raises <see cref="LegProgressChanged"/> with normalized leg progress (0-1).</summary>
        public static void RaiseLegProgressChanged(float normalizedProgress) => LegProgressChanged?.Invoke(normalizedProgress);

        /// <summary>Raises <see cref="LegCompleted"/> when a leg ends (landed or flock lost).</summary>
        public static void RaiseLegCompleted(LegResult result) => LegCompleted?.Invoke(result);

        /// <summary>Raises <see cref="HazardWarning"/> so the HUD can show a telegraph (e.g. "TRAFFIC").</summary>
        public static void RaiseHazardWarning(string label, Vector3 worldPosition) => HazardWarning?.Invoke(label, worldPosition);

        /// <summary>Raises <see cref="HonkPerformed"/>. True means a hold (tighten) started, false means a tap.</summary>
        public static void RaiseHonkPerformed(bool isHoldStart) => HonkPerformed?.Invoke(isHoldStart);

        /// <summary>Raises <see cref="PickupCollected"/> when the flock collects a pickup.</summary>
        public static void RaisePickupCollected(PickupType type) => PickupCollected?.Invoke(type);

        /// <summary>Raises <see cref="QuackPerformed"/> when the player presses the quack button.</summary>
        public static void RaiseQuackPerformed() => QuackPerformed?.Invoke();

        /// <summary>Raises <see cref="HunterSpotted"/> when geese fly into a hunter's range (hunter at <paramref name="worldPosition"/>).</summary>
        public static void RaiseHunterSpotted(Vector3 worldPosition) => HunterSpotted?.Invoke(worldPosition);

        /// <summary>Raises <see cref="HunterCalledOut"/> with the hunter's position and whether the hunter is female.</summary>
        public static void RaiseHunterCalledOut(Vector3 worldPosition, bool isFemale) => HunterCalledOut?.Invoke(worldPosition, isFemale);

        /// <summary>Raises <see cref="HunterShot"/> when a hunter fires (hunter at <paramref name="worldPosition"/>).</summary>
        public static void RaiseHunterShot(Vector3 worldPosition) => HunterShot?.Invoke(worldPosition);

        /// <summary>Raises <see cref="PowerupActivated"/> when a powerup fires during flight.</summary>
        public static void RaisePowerupActivated(PowerupType type) => PowerupActivated?.Invoke(type);

        /// <summary>Raises <see cref="PowerupPurchased"/> with the powerup's new level after a store purchase.</summary>
        public static void RaisePowerupPurchased(PowerupType type, int newLevel) => PowerupPurchased?.Invoke(type, newLevel);
    }
}
