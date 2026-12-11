using FallIsLife.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>Vector icons for powerups and feathers, drawn with Painter2D inside a rect (no texture assets needed).</summary>
    public static class PowerupGlyphs
    {
        private const float StrokeScale = 0.11f;
        private const float ArrowHeadScale = 0.13f;
        private const float ArrowHeadAngle = 40f;

        /// <summary>Draws the icon for a powerup type.</summary>
        public static void Draw(Painter2D painter, PowerupType type, Rect rect, Color color)
        {
            switch (type)
            {
                case PowerupType.Boost: DrawBoost(painter, rect, color); break;
                case PowerupType.Gather: DrawGather(painter, rect, color); break;
            }
        }

        /// <summary>Two forward chevrons.</summary>
        public static void DrawBoost(Painter2D painter, Rect rect, Color color)
        {
            PrepareStroke(painter, rect, color);
            Polyline(painter, rect, new Vector2(0.24f, 0.56f), new Vector2(0.5f, 0.3f), new Vector2(0.76f, 0.56f));
            Polyline(painter, rect, new Vector2(0.24f, 0.78f), new Vector2(0.5f, 0.52f), new Vector2(0.76f, 0.78f));
        }

        /// <summary>Four arrows converging on a center dot.</summary>
        public static void DrawGather(Painter2D painter, Rect rect, Color color)
        {
            PrepareStroke(painter, rect, color);
            Arrow(painter, rect, new Vector2(0.14f, 0.14f), new Vector2(0.36f, 0.36f));
            Arrow(painter, rect, new Vector2(0.86f, 0.14f), new Vector2(0.64f, 0.36f));
            Arrow(painter, rect, new Vector2(0.14f, 0.86f), new Vector2(0.36f, 0.64f));
            Arrow(painter, rect, new Vector2(0.86f, 0.86f), new Vector2(0.64f, 0.64f));
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(Point(rect, new Vector2(0.5f, 0.5f)), rect.width * 0.09f, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
        }

        /// <summary>A feather (store currency).</summary>
        public static void DrawFeather(Painter2D painter, Rect rect, Color vaneColor, Color quillColor)
        {
            painter.fillColor = vaneColor;
            painter.BeginPath();
            painter.MoveTo(Point(rect, new Vector2(0.26f, 0.8f)));
            painter.QuadraticCurveTo(Point(rect, new Vector2(0.12f, 0.3f)), Point(rect, new Vector2(0.82f, 0.12f)));
            painter.QuadraticCurveTo(Point(rect, new Vector2(0.78f, 0.66f)), Point(rect, new Vector2(0.26f, 0.8f)));
            painter.ClosePath();
            painter.Fill();

            painter.strokeColor = quillColor;
            painter.lineWidth = Mathf.Max(1f, rect.width * 0.06f);
            painter.lineCap = LineCap.Round;
            Polyline(painter, rect, new Vector2(0.16f, 0.9f), new Vector2(0.7f, 0.26f));
        }

        private static void PrepareStroke(Painter2D painter, Rect rect, Color color)
        {
            painter.strokeColor = color;
            painter.lineWidth = Mathf.Max(1f, rect.width * StrokeScale);
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
        }

        private static void Arrow(Painter2D painter, Rect rect, Vector2 from, Vector2 to)
        {
            Polyline(painter, rect, from, to);
            Vector2 back = (from - to).normalized * ArrowHeadScale;
            Vector2 left = (Vector2)(Quaternion.Euler(0f, 0f, ArrowHeadAngle) * back);
            Vector2 right = (Vector2)(Quaternion.Euler(0f, 0f, -ArrowHeadAngle) * back);
            Polyline(painter, rect, to + left, to, to + right);
        }

        private static void Polyline(Painter2D painter, Rect rect, params Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(Point(rect, points[0]));
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(Point(rect, points[i]));
            }
            painter.Stroke();
        }

        private static Vector2 Point(Rect rect, Vector2 unit) => new Vector2(rect.x + unit.x * rect.width, rect.y + unit.y * rect.height);
    }
}
