using FallIsLife.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>A static vector icon: a powerup glyph or a feather. Size it with USS.</summary>
    public class GlyphElement : VisualElement
    {
        private static readonly Color QuillColor = new Color(0.35f, 0.25f, 0.2f);

        private readonly PowerupType? powerup;
        private Color color;

        private GlyphElement(PowerupType? powerupType, Color glyphColor)
        {
            powerup = powerupType;
            color = glyphColor;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>Icon for a powerup.</summary>
        public static GlyphElement ForPowerup(PowerupType type, Color color) => new GlyphElement(type, color);

        /// <summary>Feather (store currency) icon.</summary>
        public static GlyphElement Feather(Color color) => new GlyphElement(null, color);

        public Color Color
        {
            get => color;
            set
            {
                color = value;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }
            if (powerup.HasValue)
            {
                PowerupGlyphs.Draw(context.painter2D, powerup.Value, rect, color);
            }
            else
            {
                PowerupGlyphs.DrawFeather(context.painter2D, rect, color, QuillColor);
            }
        }
    }
}
