using System.Collections.Generic;
using FallIsLife.Core;
using FallIsLife.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>
    /// The night store: builds a card per powerup in the catalog, shows the feather balance, and buys levels.
    /// Plain C# owned by NightSummaryScreen, which handles navigation.
    /// </summary>
    public class StorePanel
    {
        private const string CardsName = "store-cards";
        private const string BalanceName = "feather-balance";
        private const string BalanceIconName = "feather-balance-icon";
        private static readonly Color FeatherColor = new Color(0.95f, 0.77f, 0.42f);

        private readonly RunState run;
        private readonly List<PowerupCardElement> cards = new List<PowerupCardElement>();
        private readonly Label balanceLabel;

        public StorePanel(VisualElement root, RunState runState, PowerupCatalog catalog)
        {
            run = runState;
            balanceLabel = root.Q<Label>(BalanceName);
            VisualElement balanceIcon = root.Q<VisualElement>(BalanceIconName);
            if (balanceIcon != null)
            {
                balanceIcon.Clear();
                GlyphElement feather = GlyphElement.Feather(FeatherColor);
                feather.AddToClassList("feather-glyph");
                feather.AddToClassList("feather-glyph--large");
                balanceIcon.Add(feather);
            }

            VisualElement cardContainer = root.Q<VisualElement>(CardsName);
            cardContainer?.Clear();
            if (catalog != null && cardContainer != null)
            {
                foreach (PowerupDefinition powerup in catalog.All)
                {
                    PowerupDefinition captured = powerup;
                    var card = new PowerupCardElement(powerup, () => Buy(captured));
                    cardContainer.Add(card);
                    cards.Add(card);
                }
            }
            Refresh();
        }

        public int CardCount => cards.Count;

        /// <summary>Highlights one card (-1 or out of range clears the highlight).</summary>
        public void SetSelected(int index)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].SetSelected(i == index);
            }
        }

        /// <summary>Buys the next level of the card at <paramref name="index"/>. Returns true on success.</summary>
        public bool BuyAt(int index)
        {
            return index >= 0 && index < cards.Count && Buy(cards[index].Definition);
        }

        private bool Buy(PowerupDefinition powerup)
        {
            if (run == null || !PowerupStore.TryPurchase(run, powerup))
            {
                return false;
            }
            Refresh();
            return true;
        }

        private void Refresh()
        {
            if (run == null)
            {
                return;
            }
            if (balanceLabel != null)
            {
                balanceLabel.text = run.Feathers.ToString();
            }
            foreach (PowerupCardElement card in cards)
            {
                card.Refresh(run);
            }
        }
    }
}
