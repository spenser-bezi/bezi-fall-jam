using System;
using System.Collections.Generic;
using UnityEngine;

namespace FallIsLife.Data
{
    /// <summary>What a pattern slot asks for.</summary>
    public enum SlotRole
    {
        Hazard,
        Collectable
    }

    /// <summary>How a slot picks its height.</summary>
    public enum SlotAltitude
    {
        [Tooltip("Ground when the definition is ground-anchored, otherwise a random height in its band.")]
        Definition,
        [Tooltip("Uses the slot's altitude (airborne definitions only).")]
        Fixed
    }

    /// <summary>One spot in an encounter pattern, filled with any definition that carries one of its tags.</summary>
    [Serializable]
    public class PatternSlot
    {
        public SlotRole role = SlotRole.Hazard;
        [Tooltip("Filled with a definition carrying at least one of these tags.")]
        public List<SpawnTag> tags = new List<SpawnTag>();
        [Tooltip("X = lateral meters from the corridor center, Y = meters forward from the pattern start.")]
        public Vector2 position;
        public SlotAltitude altitudeMode = SlotAltitude.Definition;
        [Tooltip("Meters above ground when Altitude Mode is Fixed.")]
        public float altitude = 8f;
        [Tooltip("Chance this slot is used at all. Below 1 makes the pattern vary between seeds.")]
        [Range(0f, 1f)] public float chance = 1f;
    }

    /// <summary>
    /// A small authored set piece (slalom, tall gate, go-high wall, snack trail...). The generator chains patterns
    /// along a leg to hit the leg's difficulty and pacing targets. Slots ask for tags, so new hazards and
    /// collectables appear inside existing patterns automatically.
    /// </summary>
    [CreateAssetMenu(menuName = "Fall Is Life/Level Gen/Encounter Pattern", fileName = "Pattern_")]
    public class EncounterPattern : ScriptableObject
    {
        public string displayName;
        [Tooltip("Route traits that boost one of these tags make this pattern more likely.")]
        public List<SpawnTag> tags = new List<SpawnTag>();
        [Tooltip("Meters of leg this pattern occupies.")]
        [Min(1f)] public float length = 30f;
        [Tooltip("How hard the pattern is to fly through (0 = trivial, 1 = hardest).")]
        [Range(0f, 1f)] public float difficulty = 0.3f;
        [Tooltip("Leg difficulty window (0-1) where this pattern can be picked.")]
        [Range(0f, 1f)] public float minDifficulty;
        [Range(0f, 1f)] public float maxDifficulty = 1f;
        [Min(0f)] public float weight = 1f;
        [Tooltip("May be flipped left/right.")]
        public bool mirrorable = true;
        [Tooltip("Random lateral offset (+/- meters) applied to the whole pattern.")]
        [Min(0f)] public float lateralShift = 10f;
        [Tooltip("The flock must tighten (narrow) to pass. Limited per leg and spaced by the tighten cooldown.")]
        public bool requiresNarrowing;
        [Tooltip("A calm stretch: collectables only. Used after narrowing and at the end of the leg.")]
        public bool isBreather;
        public List<PatternSlot> slots = new List<PatternSlot>();

        /// <summary>Name shown in review sheets.</summary>
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        /// <summary>True when the pattern can be used at a leg difficulty.</summary>
        public bool FitsDifficulty(float legDifficulty) => legDifficulty >= minDifficulty && legDifficulty <= maxDifficulty;
    }
}
