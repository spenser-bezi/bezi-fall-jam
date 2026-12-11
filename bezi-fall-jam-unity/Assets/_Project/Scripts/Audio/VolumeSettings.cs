using System;
using UnityEngine;

namespace FallIsLife.Audio
{
    /// <summary>Player-adjustable music and SFX volume (0–1), persisted in PlayerPrefs.</summary>
    public static class VolumeSettings
    {
        public const float DefaultMusic = 0.5f;
        public const float DefaultSfx = 1f;

        private const string MusicKey = "MusicVolume";
        private const string SfxKey = "SfxVolume";

        /// <summary>Raised when any volume setting changes.</summary>
        public static event Action Changed;

        public static float Music
        {
            get => Get(MusicKey, DefaultMusic);
            set => Set(MusicKey, value);
        }

        public static float Sfx
        {
            get => Get(SfxKey, DefaultSfx);
            set => Set(SfxKey, value);
        }

        private static float Get(string key, float defaultValue) => Mathf.Clamp01(PlayerPrefs.GetFloat(key, defaultValue));

        private static void Set(string key, float value)
        {
            PlayerPrefs.SetFloat(key, Mathf.Clamp01(value));
            Changed?.Invoke();
        }
    }
}
