using FallIsLife.Core;
using FallIsLife.Data;
using UnityEngine;

namespace FallIsLife.Audio
{
    /// <summary>
    /// Lives on GameSystems. Subscribes to GameEvents and plays clips from SfxLibrary / MusicLibrary.
    /// Empty slots are silently skipped, so look-dev only needs to drop clips into the libraries.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        [SerializeField] private SfxLibrary sfxLibrary;
        [SerializeField] private MusicLibrary musicLibrary;
        [Tooltip("Mix level; scaled by the player's VolumeSettings.Music.")]
        [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.6f;
        [Tooltip("Mix level; scaled by the player's VolumeSettings.Sfx.")]
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.9f;
        [SerializeField] private float minHonkPitch = 0.9f;
        [SerializeField] private float maxHonkPitch = 1.15f;
        [SerializeField] private float minQuackPitch = 0.95f;
        [SerializeField] private float maxQuackPitch = 1.08f;

        [Header("Tighten swoosh")]
        [Range(0f, 1f)] [SerializeField] private float swooshVolume = 0.7f;
        [SerializeField] private float minSwooshPitch = 0.95f;
        [SerializeField] private float maxSwooshPitch = 1.08f;

        [Header("Hunters")]
        [Range(0f, 1f)] [SerializeField] private float gunshotVolume = 0.85f;
        [SerializeField] private float minGunshotPitch = 0.92f;
        [SerializeField] private float maxGunshotPitch = 1.06f;
        [Range(0f, 1f)] [SerializeField] private float hunterVoiceVolume = 1f;
        [SerializeField] private float minHunterVoicePitch = 0.97f;
        [SerializeField] private float maxHunterVoicePitch = 1.03f;

        private AudioSource musicSource;
        private AudioSource sfxSource;
        private AudioSource honkSource;
        private ClipVariationPlayer quackPlayer;
        private ClipVariationPlayer swooshPlayer;
        private ClipVariationPlayer gunshotPlayer;
        private ClipVariationPlayer hunterVoicePlayer;

        public SfxLibrary Sfx => sfxLibrary;
        public MusicLibrary Music => musicLibrary;

        private void Awake()
        {
            musicSource = CreateSource(loop: true);
            sfxSource = CreateSource(loop: false);
            honkSource = CreateSource(loop: false);
            quackPlayer = new ClipVariationPlayer(CreateSource(loop: false));
            swooshPlayer = new ClipVariationPlayer(CreateSource(loop: false));
            gunshotPlayer = new ClipVariationPlayer(CreateSource(loop: false));
            hunterVoicePlayer = new ClipVariationPlayer(CreateSource(loop: false));
            ApplyVolumes();
        }

        private void OnEnable()
        {
            GameEvents.PhaseChanged += HandlePhaseChanged;
            GameEvents.HonkPerformed += HandleHonk;
            GameEvents.QuackPerformed += HandleQuack;
            GameEvents.GooseLost += HandleGooseLost;
            GameEvents.GooseRecruited += HandleGooseRecruited;
            GameEvents.PickupCollected += HandlePickupCollected;
            GameEvents.HazardWarning += HandleHazardWarning;
            GameEvents.HunterCalledOut += HandleHunterCalledOut;
            GameEvents.HunterShot += HandleHunterShot;
            GameEvents.PowerupActivated += HandlePowerupActivated;
            GameEvents.PowerupPurchased += HandlePowerupPurchased;
            VolumeSettings.Changed += ApplyVolumes;
        }

        private void OnDisable()
        {
            GameEvents.PhaseChanged -= HandlePhaseChanged;
            GameEvents.HonkPerformed -= HandleHonk;
            GameEvents.QuackPerformed -= HandleQuack;
            GameEvents.GooseLost -= HandleGooseLost;
            GameEvents.GooseRecruited -= HandleGooseRecruited;
            GameEvents.PickupCollected -= HandlePickupCollected;
            GameEvents.HazardWarning -= HandleHazardWarning;
            GameEvents.HunterCalledOut -= HandleHunterCalledOut;
            GameEvents.HunterShot -= HandleHunterShot;
            GameEvents.PowerupActivated -= HandlePowerupActivated;
            GameEvents.PowerupPurchased -= HandlePowerupPurchased;
            VolumeSettings.Changed -= ApplyVolumes;
        }

        /// <summary>Plays a one-shot clip on the SFX source. Null clips are ignored.</summary>
        public void PlaySfx(AudioClip clip)
        {
            if (clip != null && sfxSource != null)
            {
                sfxSource.PlayOneShot(clip);
            }
        }

        /// <summary>Switches music to a clip (null stops the music).</summary>
        public void PlayMusic(AudioClip clip)
        {
            if (musicSource == null || musicSource.clip == clip)
            {
                return;
            }
            musicSource.Stop();
            musicSource.clip = clip;
            if (clip != null)
            {
                musicSource.Play();
            }
        }

        private void HandlePhaseChanged(GamePhase phase)
        {
            if (musicLibrary != null)
            {
                PlayMusic(musicLibrary.GetMusic(phase));
            }
            if (phase == GamePhase.Flight && sfxLibrary != null)
            {
                PlaySfx(sfxLibrary.stamp);
            }
        }

        private void HandleHonk(bool isHoldStart)
        {
            if (isHoldStart)
            {
                // Holding honk pulls the flock together: whoosh as the geese tighten up.
                swooshPlayer.Play(sfxLibrary != null ? sfxLibrary.swoosh : null, minSwooshPitch, maxSwooshPitch, swooshVolume);
            }

            AudioClip clip = sfxLibrary != null ? SfxLibrary.PickRandom(sfxLibrary.honk) : null;
            if (clip == null || honkSource == null)
            {
                return;
            }
            honkSource.pitch = Random.Range(minHonkPitch, maxHonkPitch);
            honkSource.PlayOneShot(clip);
        }

        private void HandleQuack() => quackPlayer.Play(sfxLibrary != null ? sfxLibrary.quack : null, minQuackPitch, maxQuackPitch);

        // Boost is fired by the quack button, so its sound is the quack itself; Gather swooshes like the tighten.
        private void HandlePowerupActivated(PowerupType type)
        {
            if (type == PowerupType.Gather)
            {
                swooshPlayer.Play(sfxLibrary != null ? sfxLibrary.swoosh : null, minSwooshPitch, maxSwooshPitch, swooshVolume);
            }
        }

        private void HandlePowerupPurchased(PowerupType type, int newLevel) => PlaySfx(sfxLibrary != null ? sfxLibrary.pickup : null);

        private void HandleHunterCalledOut(Vector3 hunterPosition, bool isFemale)
        {
            AudioClip[] voices = null;
            if (sfxLibrary != null)
            {
                bool hasFemaleVoices = sfxLibrary.hunterVoiceFemale != null && sfxLibrary.hunterVoiceFemale.Length > 0;
                voices = isFemale && hasFemaleVoices ? sfxLibrary.hunterVoiceFemale : sfxLibrary.hunterVoice;
            }
            hunterVoicePlayer.Play(voices, minHunterVoicePitch, maxHunterVoicePitch, hunterVoiceVolume);
        }

        private void HandleHunterShot(Vector3 hunterPosition) =>
            gunshotPlayer.Play(sfxLibrary != null ? sfxLibrary.gunshot : null, minGunshotPitch, maxGunshotPitch, gunshotVolume);

        private void HandleGooseLost(GooseLossReason reason) => PlaySfx(sfxLibrary != null ? sfxLibrary.gooseLost : null);

        private void HandleGooseRecruited() => PlaySfx(sfxLibrary != null ? sfxLibrary.gooseRecruited : null);

        private void HandlePickupCollected(PickupType type) => PlaySfx(sfxLibrary != null ? sfxLibrary.pickup : null);

        private void HandleHazardWarning(string label, Vector3 worldPosition) => PlaySfx(sfxLibrary != null ? sfxLibrary.hazardWarning : null);

        private void ApplyVolumes()
        {
            float sfx = sfxVolume * VolumeSettings.Sfx;
            musicSource.volume = musicVolume * VolumeSettings.Music;
            sfxSource.volume = sfx;
            honkSource.volume = sfx;
            quackPlayer.Source.volume = sfx;
            swooshPlayer.Source.volume = sfx;
            gunshotPlayer.Source.volume = sfx;
            hunterVoicePlayer.Source.volume = sfx;
        }

        private AudioSource CreateSource(bool loop)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        /// <summary>Plays a random clip from a set on its own source, never the same clip twice in a row, with pitch variation.</summary>
        private sealed class ClipVariationPlayer
        {
            private int lastIndex = -1;

            public ClipVariationPlayer(AudioSource source)
            {
                Source = source;
            }

            public AudioSource Source { get; }

            public void Play(AudioClip[] clips, float minPitch, float maxPitch, float volumeScale = 1f)
            {
                if (clips == null || clips.Length == 0 || Source == null)
                {
                    return;
                }
                int index = Random.Range(0, clips.Length);
                if (clips.Length > 1 && index == lastIndex)
                {
                    index = (index + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
                }
                lastIndex = index;
                if (clips[index] == null)
                {
                    return;
                }
                Source.pitch = Random.Range(minPitch, maxPitch);
                Source.PlayOneShot(clips[index], volumeScale);
            }
        }
    }
}
