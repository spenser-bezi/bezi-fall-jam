using System.Collections.Generic;
using FallIsLife.Flight;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>Fills a HUD container with one AbilityIconElement per owned powerup and keeps them updated.</summary>
    public class AbilityBar
    {
        private readonly VisualElement container;
        private readonly List<AbilityIconElement> icons = new List<AbilityIconElement>();
        private FlightAbilities bound;

        public AbilityBar(VisualElement barContainer)
        {
            container = barContainer;
        }

        /// <summary>Rebuilds when the ability set changes, then refreshes every icon. Call every frame.</summary>
        public void Refresh(FlightAbilities abilities, FlightInputReader input)
        {
            if (container == null || abilities == null)
            {
                return;
            }
            if (abilities != bound)
            {
                Rebuild(abilities);
            }
            foreach (AbilityIconElement icon in icons)
            {
                icon.Refresh(input != null ? input.GetPowerupKeyLabel(icon.Ability.Type) : string.Empty);
            }
        }

        private void Rebuild(FlightAbilities abilities)
        {
            bound = abilities;
            container.Clear();
            icons.Clear();
            foreach (FlightAbility ability in abilities.All)
            {
                var icon = new AbilityIconElement();
                icon.Bind(ability);
                container.Add(icon);
                icons.Add(icon);
            }
        }
    }
}
