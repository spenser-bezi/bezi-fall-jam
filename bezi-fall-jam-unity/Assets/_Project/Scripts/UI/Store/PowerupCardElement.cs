using System;
using FallIsLife.Core;
using FallIsLife.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>One powerup in the night store: glyph, name, level pips, current and next stats, and the buy button.</summary>
    public class PowerupCardElement : VisualElement
    {
        private const string RootClass = "store-card";
        private const string SelectedClass = "store-card--selected";
        private const string OwnedClass = "store-card--owned";
        private const string HeaderClass = "store-card__header";
        private const string BadgeClass = "store-card__badge";
        private const string GlyphClass = "store-card__glyph";
        private const string TitleBlockClass = "store-card__title-block";
        private const string TitleClass = "store-card__title";
        private const string LevelRowClass = "store-card__levels";
        private const string LevelPipClass = "store-card__level";
        private const string LevelPipFilledClass = "store-card__level--filled";
        private const string DescriptionClass = "store-card__description";
        private const string StatClass = "store-card__stat";
        private const string StatNextClass = "store-card__stat--next";
        private const string BuyClass = "store-card__buy";
        private const string BuyDisabledClass = "store-card__buy--disabled";
        private const string BuyTextClass = "store-card__buy-text";
        private const string FeatherClass = "feather-glyph";
        private static readonly Color GlyphColor = new Color(0.96f, 0.95f, 0.92f);
        private static readonly Color FeatherColor = new Color(0.96f, 0.95f, 0.92f);

        private readonly PowerupDefinition definition;
        private readonly VisualElement levelRow;
        private readonly Label currentStat;
        private readonly Label nextStat;
        private readonly Button buyButton;
        private readonly Label buyText;
        private readonly GlyphElement buyFeather;

        public PowerupCardElement(PowerupDefinition powerup, Action onBuy)
        {
            definition = powerup;
            AddToClassList(RootClass);

            var header = new VisualElement();
            header.AddToClassList(HeaderClass);
            var badge = new VisualElement();
            badge.AddToClassList(BadgeClass);
            badge.style.backgroundColor = powerup.accentColor;
            GlyphElement glyph = GlyphElement.ForPowerup(powerup.Type, GlyphColor);
            glyph.AddToClassList(GlyphClass);
            badge.Add(glyph);
            header.Add(badge);

            var titleBlock = new VisualElement();
            titleBlock.AddToClassList(TitleBlockClass);
            titleBlock.Add(UIFormat.Label(powerup.displayName, TitleClass));
            levelRow = new VisualElement();
            levelRow.AddToClassList(LevelRowClass);
            for (int i = 0; i < powerup.MaxLevel; i++)
            {
                var pip = new VisualElement();
                pip.AddToClassList(LevelPipClass);
                levelRow.Add(pip);
            }
            titleBlock.Add(levelRow);
            header.Add(titleBlock);
            Add(header);

            Label description = UIFormat.Label(powerup.description, DescriptionClass);
            Add(description);
            currentStat = UIFormat.Label(string.Empty, StatClass);
            nextStat = UIFormat.Label(string.Empty, StatClass, StatNextClass);
            Add(currentStat);
            Add(nextStat);

            buyButton = new Button(onBuy) { focusable = false, text = string.Empty };
            buyButton.AddToClassList("button");
            buyButton.AddToClassList(BuyClass);
            buyText = UIFormat.Label(string.Empty, BuyTextClass);
            buyText.pickingMode = PickingMode.Ignore;
            buyFeather = GlyphElement.Feather(FeatherColor);
            buyFeather.AddToClassList(FeatherClass);
            buyButton.Add(buyText);
            buyButton.Add(buyFeather);
            Add(buyButton);
        }

        public PowerupDefinition Definition => definition;

        /// <summary>Highlights the card for keyboard/gamepad selection.</summary>
        public void SetSelected(bool isSelected) => EnableInClassList(SelectedClass, isSelected);

        /// <summary>Redraws level, stats, and the buy button for the run's current loadout and feathers.</summary>
        public void Refresh(RunState run)
        {
            int level = run.Powerups.GetLevel(definition.Type);
            EnableInClassList(OwnedClass, level > 0);
            for (int i = 0; i < levelRow.childCount; i++)
            {
                levelRow[i].EnableInClassList(LevelPipFilledClass, i < level);
            }

            PurchaseBlock block = PowerupStore.CheckPurchase(run, definition);
            bool isMaxed = block == PurchaseBlock.MaxLevel;
            currentStat.text = level > 0 ? $"Now: {definition.DescribeLevel(level)}" : "Not owned yet";
            nextStat.text = isMaxed ? "Fully powered up!" : $"Next: {definition.DescribeLevel(level + 1)}";

            buyButton.SetEnabled(block == PurchaseBlock.None);
            buyButton.EnableInClassList(BuyDisabledClass, block != PurchaseBlock.None);
            buyFeather.style.display = isMaxed ? DisplayStyle.None : DisplayStyle.Flex;
            if (isMaxed)
            {
                buyText.text = "MAXED";
            }
            else
            {
                string verb = level == 0 ? "Unlock" : $"Lv {level + 1}";
                buyText.text = $"{verb}  {PowerupStore.NextCost(run, definition)}";
            }
        }
    }
}
