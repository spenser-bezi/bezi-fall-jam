using FallIsLife.Core;
using FallIsLife.Flight;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>Pause overlay during Flight: Resume, return to the Main Menu, or adjust the camera angle and zoom.</summary>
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
        private const float PitchStep = 1f;
        private const float ZoomStep = 0.05f;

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
            BindSettingSlider(root, PitchSliderName, PitchValueName, CameraSettings.MinPitch, CameraSettings.MaxPitch,
                CameraSettings.Pitch, PitchStep, value => CameraSettings.Pitch = value, value => $"{value:0}°");
            BindSettingSlider(root, ZoomSliderName, ZoomValueName, CameraSettings.MinZoom, CameraSettings.MaxZoom,
                CameraSettings.Zoom, ZoomStep, value => CameraSettings.Zoom = value, value => $"{value:0.0#}×");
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

        /// <summary>Binds a slider + value label to a camera setting; changes apply live.</summary>
        private void BindSettingSlider(VisualElement root, string sliderName, string valueLabelName, float min, float max,
            float current, float step, System.Action<float> apply, System.Func<float, string> format)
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
            slider.SetValueWithoutNotify(current);
            if (valueLabel != null)
            {
                valueLabel.text = format(current);
            }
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

        private void HandlePauseChanged(bool isPaused)
        {
            isShown = isPaused;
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
