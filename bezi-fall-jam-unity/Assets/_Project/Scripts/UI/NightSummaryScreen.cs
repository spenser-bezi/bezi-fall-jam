using FallIsLife.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>
    /// End-of-day screen (GDD §6). The day's overview sits on top (geese that made it, Food tick-up, feathers
    /// earned, trait effects), the lakeside diorama shows through the middle, and the powerup store sits at the
    /// bottom. Left/right moves between store cards and Continue; Submit buys or continues.
    /// </summary>
    public class NightSummaryScreen : UIScreen
    {
        private const string TitleName = "night-title";
        private const string SubtitleName = "night-subtitle";
        private const string GeeseIconsName = "geese-icons";
        private const string FoodFillName = "food-fill";
        private const string FoodValueName = "food-value";
        private const string FeathersEarnedName = "feathers-earned";
        private const string TraitMessagesName = "trait-messages";
        private const string ContinueButtonName = "continue-button";
        private const string TraitMessageClass = "night__trait-message";
        private const string SelectedButtonClass = "button--selected";

        [SerializeField] private float tickUpDuration = 1.5f;

        private NightReport report;
        private StorePanel store;
        private Button continueButton;
        private float maxMeter;
        private VisualElement foodFill;
        private Label foodValue;
        private float elapsed;
        private bool hasContinued;
        private int selectedIndex;
        private bool waitingForGameFlow;

        /// <inheritdoc />
        protected override void BindScreen(VisualElement root)
        {
            elapsed = 0f;
            hasContinued = false;
            GameFlowManager flowManager = GameFlowManager.Instance;
            // Played on its own, the scene loads before the Bootstrapper spawns GameSystems: bind once it exists.
            waitingForGameFlow = flowManager == null;
            RunState run = flowManager != null ? flowManager.RunState : null;
            report = run != null ? run.LastNight : null;
            maxMeter = flowManager != null ? flowManager.ResourceBalance.maxMeter : 0f;

            foodFill = root.Q<VisualElement>(FoodFillName);
            foodValue = root.Q<Label>(FoodValueName);
            continueButton = BindButton(root, ContinueButtonName, Continue);
            store = new StorePanel(root, run, flowManager != null ? flowManager.PowerupCatalog : null);
            Select(store.CardCount);

            if (report == null)
            {
                Debug.LogWarning("[NightSummaryScreen] No night report available.");
                return;
            }

            root.Q<Label>(TitleName).text = $"Day {report.dayCompleted} complete";
            root.Q<Label>(SubtitleName).text = $"{report.geeseArrived} geese made it to {report.lakeName}";
            int lostOnLeg = Mathf.Max(0, report.geeseStartedLeg - report.geeseArrived);
            UIFormat.FillGooseIcons(root.Q<VisualElement>(GeeseIconsName), report.geeseArrived + report.geeseRecruited, lostOnLeg);
            root.Q<Label>(FeathersEarnedName).text = $"+{report.feathersEarned}";

            VisualElement traitMessages = root.Q<VisualElement>(TraitMessagesName);
            traitMessages.Clear();
            foreach (string message in report.traitMessages)
            {
                traitMessages.Add(UIFormat.Label(message, TraitMessageClass));
            }
            ApplyMeters(0f);
        }

        /// <inheritdoc />
        protected override void Update()
        {
            base.Update();
            if (waitingForGameFlow && GameFlowManager.Instance != null)
            {
                BindScreen(Root);
            }
            if (report == null || hasContinued || elapsed >= tickUpDuration)
            {
                return;
            }
            elapsed += Time.deltaTime;
            ApplyMeters(tickUpDuration > 0f ? Mathf.Clamp01(elapsed / tickUpDuration) : 1f);
        }

        /// <inheritdoc />
        protected override void OnNavigate(Vector2 direction)
        {
            if (Mathf.Abs(direction.x) < Mathf.Abs(direction.y))
            {
                return;
            }
            int itemCount = store.CardCount + 1;
            Select((selectedIndex + (direction.x > 0f ? 1 : -1) + itemCount) % itemCount);
        }

        /// <inheritdoc />
        protected override void OnSubmit()
        {
            if (selectedIndex < store.CardCount)
            {
                store.BuyAt(selectedIndex);
                return;
            }
            Continue();
        }

        private void Select(int index)
        {
            selectedIndex = index;
            store.SetSelected(index);
            continueButton?.EnableInClassList(SelectedButtonClass, index == store.CardCount);
        }

        private void ApplyMeters(float progress)
        {
            if (maxMeter <= 0f)
            {
                return;
            }
            float food = Mathf.Lerp(report.foodBefore, report.foodAfter, progress);
            UIFormat.SetFill(foodFill, food / maxMeter);
            if (foodValue != null)
            {
                foodValue.text = $"FOOD {Mathf.RoundToInt(food)}";
            }
        }

        private void Continue()
        {
            if (hasContinued || GameFlowManager.Instance == null)
            {
                return;
            }
            hasContinued = true;
            AcceptsInput = false;
            GameFlowManager.Instance.ContinueFromNight();
        }
    }
}
