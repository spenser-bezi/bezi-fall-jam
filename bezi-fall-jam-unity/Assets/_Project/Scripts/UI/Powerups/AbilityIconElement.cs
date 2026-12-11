using FallIsLife.Flight;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>
    /// One HUD ability, Overwatch style: a round dial with the glyph, a radial sweep while recharging, a draining ring
    /// while active, the seconds left when no charge is ready, charge pips, and the key that fires it.
    /// </summary>
    public class AbilityIconElement : VisualElement
    {
        private const string RootClass = "ability";
        private const string DialClass = "ability__dial";
        private const string CooldownClass = "ability__cooldown";
        private const string KeyClass = "ability__key";
        private const string ChargeRowClass = "ability__charges";
        private const string ChargeClass = "ability__charge";
        private const string ChargeFilledClass = "ability__charge--filled";
        private const string ActiveClass = "ability--active";
        private const string EmptyClass = "ability--empty";
        private const float RingWidth = 4f;
        private const float GlyphInset = 0.26f;
        private const float TopAngle = -90f;
        private const float FullTurn = 360f;

        private static readonly Color DialColor = new Color(0.17f, 0.18f, 0.35f, 0.9f);
        private static readonly Color CooldownShade = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color IdleRing = new Color(1f, 1f, 1f, 0.18f);
        private static readonly Color ReadyGlyph = new Color(0.96f, 0.95f, 0.92f);
        private static readonly Color EmptyGlyph = new Color(0.6f, 0.6f, 0.65f);
        private static readonly Color ActiveRing = new Color(0.95f, 0.77f, 0.42f);
        private static readonly Color RechargeRing = new Color(0.96f, 0.95f, 0.92f, 0.85f);

        private readonly VisualElement dial;
        private readonly Label cooldownLabel;
        private readonly Label keyLabel;
        private readonly VisualElement chargeRow;
        private FlightAbility ability;
        private int shownMaxCharges = -1;

        public AbilityIconElement()
        {
            AddToClassList(RootClass);
            pickingMode = PickingMode.Ignore;

            dial = new VisualElement { pickingMode = PickingMode.Ignore };
            dial.AddToClassList(DialClass);
            dial.generateVisualContent += DrawDial;
            Add(dial);

            cooldownLabel = UIFormat.Label(string.Empty, CooldownClass);
            cooldownLabel.pickingMode = PickingMode.Ignore;
            dial.Add(cooldownLabel);

            chargeRow = new VisualElement { pickingMode = PickingMode.Ignore };
            chargeRow.AddToClassList(ChargeRowClass);
            Add(chargeRow);

            keyLabel = UIFormat.Label(string.Empty, KeyClass);
            keyLabel.pickingMode = PickingMode.Ignore;
            Add(keyLabel);
        }

        public FlightAbility Ability => ability;

        /// <summary>Points the icon at an ability.</summary>
        public void Bind(FlightAbility flightAbility)
        {
            ability = flightAbility;
            shownMaxCharges = -1;
        }

        /// <summary>Updates text, pips and the dial from the ability's current state. Call every frame.</summary>
        public void Refresh(string key)
        {
            if (ability == null)
            {
                return;
            }
            keyLabel.text = key;

            bool isEmpty = ability.Charges <= 0 && !ability.IsActive;
            EnableInClassList(ActiveClass, ability.IsActive);
            EnableInClassList(EmptyClass, isEmpty);
            cooldownLabel.text = isEmpty ? Mathf.CeilToInt(ability.RechargeRemaining).ToString() : string.Empty;

            RefreshCharges();
            dial.MarkDirtyRepaint();
        }

        private void RefreshCharges()
        {
            int max = ability.MaxCharges;
            if (max != shownMaxCharges)
            {
                shownMaxCharges = max;
                chargeRow.Clear();
                if (max > 1)
                {
                    for (int i = 0; i < max; i++)
                    {
                        var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                        pip.AddToClassList(ChargeClass);
                        chargeRow.Add(pip);
                    }
                }
            }
            for (int i = 0; i < chargeRow.childCount; i++)
            {
                chargeRow[i].EnableInClassList(ChargeFilledClass, i < ability.Charges);
            }
        }

        private void DrawDial(MeshGenerationContext context)
        {
            Rect rect = dial.contentRect;
            if (ability == null || rect.width <= 0f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f - RingWidth * 0.5f;
            Color accent = ability.Definition.accentColor;
            bool hasCharge = ability.Charges > 0 || ability.IsActive;

            FillCircle(painter, center, radius, DialColor);

            float glyphSize = radius * 2f * (1f - GlyphInset);
            var glyphRect = new Rect(center.x - glyphSize * 0.5f, center.y - glyphSize * 0.5f, glyphSize, glyphSize);
            PowerupGlyphs.Draw(painter, ability.Type, glyphRect, hasCharge ? ReadyGlyph : EmptyGlyph);

            bool isRecharging = ability.Charges < ability.MaxCharges && !ability.IsActive;
            if (!hasCharge)
            {
                FillPie(painter, center, radius, ability.RechargeFraction, CooldownShade);
            }

            StrokeArc(painter, center, radius, 1f, hasCharge ? accent : IdleRing);
            if (ability.IsActive)
            {
                StrokeArc(painter, center, radius, ability.ActiveFraction, ActiveRing);
            }
            else if (isRecharging)
            {
                StrokeArc(painter, center, radius, 1f - ability.RechargeFraction, RechargeRing);
            }
        }

        private static void FillCircle(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(FullTurn));
            painter.Fill();
        }

        /// <summary>Clockwise pie from 12 o'clock covering <paramref name="fraction"/> of the circle.</summary>
        private static void FillPie(Painter2D painter, Vector2 center, float radius, float fraction, Color color)
        {
            if (fraction <= 0f)
            {
                return;
            }
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(center);
            painter.Arc(center, radius, Angle.Degrees(TopAngle), Angle.Degrees(TopAngle + FullTurn * Mathf.Clamp01(fraction)));
            painter.ClosePath();
            painter.Fill();
        }

        /// <summary>Clockwise ring arc from 12 o'clock covering <paramref name="fraction"/> of the circle.</summary>
        private static void StrokeArc(Painter2D painter, Vector2 center, float radius, float fraction, Color color)
        {
            if (fraction <= 0f)
            {
                return;
            }
            painter.strokeColor = color;
            painter.lineWidth = RingWidth;
            painter.lineCap = LineCap.Butt;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(TopAngle), Angle.Degrees(TopAngle + FullTurn * Mathf.Clamp01(fraction)));
            painter.Stroke();
        }
    }
}
