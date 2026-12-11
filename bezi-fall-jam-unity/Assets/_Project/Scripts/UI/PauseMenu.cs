using System;
using System.Collections.Generic;
using FallIsLife.Audio;
using FallIsLife.Core;
using FallIsLife.Flight;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>Pause overlay during Flight: Resume, return to the Main Menu, or adjust camera angle/zoom and music/SFX volume.</summary>
    public class PauseMenu : UIScreen
    {
        private const string OverlayName = "pause-overlay";
        private const string ResumeButtonName = "resume-button";
        private const string MenuButtonName = "menu-button";
        private const string HiddenClass = "hidden";
        private const string PitchSliderName = "camera-pitch-slider";
        private const string PitchValueName = "camera-pitch-value";
        private const string ZoomSliderName = "camera-zoom-slider";
        private const string ZoomValueName = "camera-zoom-value";
        private const string MusicSliderName = "music-volume-slider";
        private const string MusicValueName = "music-volume-value";
        private const string SfxSliderName = "sfx-volume-slider";
        private const string SfxValueName = "sfx-volume-value";
        private const float PitchStep = 1f;
        private const float ZoomStep = 0.05f;
        private const float VolumeStep = 0.05f;

        private readonly List<Action> sliderRefreshers = new List<Action>();
        private VisualElement overlay;
        private bool isShown;

        /// <inheritdoc />
        protected override void BindScreen(VisualElement root)
        {
            // Shares a panel with the HUD; without this its root stacks below the HUD, off-screen.
            root.style.position = Position.Absolute;
            root.style.left = 0f;
            root.style.top = 0f;
            root.style.right = 0f;
            root.style.bottom = 0f;
            root.pickingMode = PickingMode.Ignore;
            overlay = root.Q<VisualElement>(OverlayName);
            BindButton(root, ResumeButtonName, Resume);
            BindButton(root, MenuButtonName, QuitToMenu);
            sliderRefreshers.Clear();
            BindSettingSlider(root, PitchSliderName, PitchValueName, CameraSettings.MinPitch, CameraSettings.MaxPitch,
                () => CameraSettings.Pitch, PitchStep, value => CameraSettings.Pitch = value, value => $"{value:0}°");
            BindSettingSlider(root, ZoomSliderName, ZoomValueName, CameraSettings.MinZoom, CameraSettings.MaxZoom,
                () => CameraSettings.Zoom, ZoomStep, value => CameraSettings.Zoom = value, value => $"{value:0.0#}×");
            BindSettingSlider(root, MusicSliderName, MusicValueName, 0f, 1f,
                () => VolumeSettings.Music, VolumeStep, value => VolumeSettings.Music = value, FormatPercent);
            BindSettingSlider(root, SfxSliderName, SfxValueName, 0f, 1f,
                () => VolumeSettings.Sfx, VolumeStep, value => VolumeSettings.Sfx = value, FormatPercent);
            FlightSceneController.PauseChanged += HandlePauseChanged;
            HandlePauseChanged(false);
        }

        /// <inheritdoc />
        protected override void OnDisable()
        {
            FlightSceneController.PauseChanged -= HandlePauseChanged;
            base.OnDisable();
        }

        /// <inheritdoc />
        protected override void OnSubmit()
        {
            if (isShown)
            {
                Resume();
            }
        }

        /// <summary>Binds a slider + value label to a setting; changes apply live, and the slider re-syncs each time the menu opens.</summary>
        private void BindSettingSlider(VisualElement root, string sliderName, string valueLabelName, float min, float max,
            Func<float> read, float step, Action<float> apply, Func<float, string> format)
        {
            Slider slider = root.Q<Slider>(sliderName);
            Label valueLabel = root.Q<Label>(valueLabelName);
            if (slider == null)
            {
                Debug.LogWarning($"[{nameof(PauseMenu)}] Slider '{sliderName}' not found in UXML.");
                return;
            }
            slider.focusable = false;
            slider.lowValue = min;
            slider.highValue = max;
            void Refresh()
            {
                float current = read();
                slider.SetValueWithoutNotify(current);
                if (valueLabel != null)
                {
                    valueLabel.text = format(current);
                }
            }
            Refresh();
            sliderRefreshers.Add(Refresh);
            slider.RegisterValueChangedCallback(evt =>
            {
                float value = Mathf.Round(evt.newValue / step) * step;
                apply(value);
                if (valueLabel != null)
                {
                    valueLabel.text = format(value);
                }
            });
        }

        private static string FormatPercent(float value) => $"{value * 100f:0}%";

        private void HandlePauseChanged(bool isPaused)
        {
            isShown = isPaused;
            if (isPaused)
            {
                // Zoom can change mid-flight via the scroll wheel.
                foreach (Action refresh in sliderRefreshers)
                {
                    refresh();
                }
            }
            overlay?.EnableInClassList(HiddenClass, !isPaused);
        }

        private void Resume()
        {
            FlightSceneController.Current?.SetPaused(false);
        }

        private void QuitToMenu()
        {
            FlightSceneController.Current?.SetPaused(false);
            GameFlowManager.Instance?.ReturnToMainMenu();
        }
    }
}
