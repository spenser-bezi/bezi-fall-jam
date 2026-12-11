using System;
using UnityEngine;

namespace FallIsLife.Flight
{
    /// <summary>Player-adjustable flight camera settings, persisted in PlayerPrefs.</summary>
    public static class CameraSettings
    {
        public const float DefaultPitch = 25f;
        public const float MinPitch = 20f;
        public const float MaxPitch = 60f;

        public const float DefaultZoom = 2f;
        public const float MinZoom = 0.75f;
        public const float MaxZoom = 9f;

        private const string PitchKey = "CameraPitch";
        private const string ZoomKey = "CameraZoom";

        /// <summary>Raised when any camera setting changes.</summary>
        public static event Action Changed;

        /// <summary>Camera downward pitch in degrees (lower = flatter, sees further ahead).</summary>
        public static float Pitch
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(PitchKey, DefaultPitch), MinPitch, MaxPitch);
            set => Set(PitchKey, Mathf.Clamp(value, MinPitch, MaxPitch));
        }

        /// <summary>Zoom multiplier: the rig's base follow distance is divided by this (higher = closer).</summary>
        public static float Zoom
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(ZoomKey, DefaultZoom), MinZoom, MaxZoom);
            set => Set(ZoomKey, Mathf.Clamp(value, MinZoom, MaxZoom));
        }

        private static void Set(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            Changed?.Invoke();
        }
    }
}
