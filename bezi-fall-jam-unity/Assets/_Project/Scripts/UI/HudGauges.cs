using UnityEngine;
using UnityEngine.UIElements;

namespace FallIsLife.UI
{
    /// <summary>Round speedometer: 270 degree arc with ticks, a filled sweep, and the speed in the middle.</summary>
    public class SpeedGauge : VisualElement
    {
        private const float StartAngle = 135f;
        private const float Sweep = 270f;
        private const float ArcWidth = 7f;
        private const float Inset = 10f;
        private const float SmoothRate = 8f;
        private const int MinorTicksPerMajor = 2;

        private static readonly Color Backdrop = new Color(0.07f, 0.08f, 0.15f, 0.38f);
        private static readonly Color Track = new Color(1f, 1f, 1f, 0.14f);
        private static readonly Color Tick = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color MinorTick = new Color(1f, 1f, 1f, 0.25f);
        private static readonly Color Fill = new Color(0.88f, 0.48f, 0.18f);
        private static readonly Color BoostFill = new Color(0.95f, 0.77f, 0.42f);
        private static readonly Color Tip = new Color(0.96f, 0.95f, 0.92f);

        private readonly Label valueLabel;
        private float maxValue = 80f;
        private float tickStep = 10f;
        private float shown;
        private bool boosting;

        public SpeedGauge()
        {
            AddToClassList("speed-gauge");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            valueLabel = UIFormat.Label("0", "speed-gauge__value");
            valueLabel.pickingMode = PickingMode.Ignore;
            Add(valueLabel);
            Label unit = UIFormat.Label("MPH", "speed-gauge__unit");
            unit.pickingMode = PickingMode.Ignore;
            Add(unit);
        }

        /// <summary>Sets the gauge scale.</summary>
        public void SetScale(float max, float step)
        {
            maxValue = Mathf.Max(1f, max);
            tickStep = Mathf.Max(1f, step);
        }

        /// <summary>Eases toward the given speed. Call every frame.</summary>
        public void SetValue(float value, bool isBoosting, float deltaTime)
        {
            shown = Mathf.Lerp(shown, value, 1f - Mathf.Exp(-SmoothRate * deltaTime));
            valueLabel.text = Mathf.RoundToInt(shown).ToString();
            if (boosting != isBoosting)
            {
                boosting = isBoosting;
                EnableInClassList("speed-gauge--boost", boosting);
            }
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }
            Painter2D painter = context.painter2D;
            Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f - Inset;

            painter.fillColor = Backdrop;
            painter.BeginPath();
            painter.Arc(center, radius + Inset - 2f, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();

            painter.lineCap = LineCap.Round;
            StrokeArc(painter, center, radius, 1f, Track, ArcWidth);

            float minorStep = tickStep / MinorTicksPerMajor;
            int tickCount = Mathf.FloorToInt(maxValue / minorStep);
            painter.lineCap = LineCap.Butt;
            for (int i = 0; i <= tickCount; i++)
            {
                bool major = i % MinorTicksPerMajor == 0;
                float angle = (StartAngle + Sweep * (i * minorStep / maxValue)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float outer = radius - ArcWidth;
                float inner = outer - (major ? 9f : 5f);
                painter.strokeColor = major ? Tick : MinorTick;
                painter.lineWidth = major ? 2f : 1.5f;
                painter.BeginPath();
                painter.MoveTo(center + dir * inner);
                painter.LineTo(center + dir * outer);
                painter.Stroke();
            }

            float fraction = Mathf.Clamp01(shown / maxValue);
            if (fraction <= 0.001f)
            {
                return;
            }
            Color fill = boosting ? BoostFill : Fill;
            painter.lineCap = LineCap.Round;
            if (boosting)
            {
                StrokeArc(painter, center, radius, fraction, new Color(fill.r, fill.g, fill.b, 0.3f), ArcWidth + 8f);
            }
            StrokeArc(painter, center, radius, fraction, fill, ArcWidth);

            float tipAngle = (StartAngle + Sweep * fraction) * Mathf.Deg2Rad;
            Vector2 tip = center + new Vector2(Mathf.Cos(tipAngle), Mathf.Sin(tipAngle)) * radius;
            painter.fillColor = Tip;
            painter.BeginPath();
            painter.Arc(tip, ArcWidth * 0.5f + 1.5f, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
        }

        private static void StrokeArc(Painter2D painter, Vector2 center, float radius, float fraction, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(StartAngle), Angle.Degrees(StartAngle + Sweep * fraction));
            painter.Stroke();
        }
    }

    /// <summary>Vertical altimeter: thin track with band dividers and a marker carrying the altitude readout.</summary>
    public class Altimeter : VisualElement
    {
        private const float TrackX = 4f;
        private const float TrackPad = 6f;

        private static readonly Color Track = new Color(1f, 1f, 1f, 0.18f);
        private static readonly Color Divider = new Color(1f, 1f, 1f, 0.5f);
        private static readonly Color Marker = new Color(0.96f, 0.95f, 0.92f);
        private static readonly Color JetStream = new Color(0.37f, 0.72f, 0.69f, 0.8f);

        private readonly VisualElement markerGroup;
        private readonly Label valueLabel;
        private readonly Label bandLabel;
        private float min = 0f;
        private float max = 1f;
        private float lowMax = 0.33f;
        private float midMax = 0.66f;
        private float normalized;
        private bool jetStream;

        public Altimeter()
        {
            AddToClassList("altimeter");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;

            markerGroup = new VisualElement { pickingMode = PickingMode.Ignore };
            markerGroup.AddToClassList("altimeter__marker");
            valueLabel = UIFormat.Label(string.Empty, "altimeter__value");
            bandLabel = UIFormat.Label(string.Empty, "altimeter__band");
            markerGroup.Add(valueLabel);
            markerGroup.Add(bandLabel);
            Add(markerGroup);
        }

        /// <summary>Sets the altitude range and band boundaries in meters.</summary>
        public void SetRange(float minAltitude, float maxAltitude, float lowBandMax, float midBandMax)
        {
            min = minAltitude;
            max = Mathf.Max(minAltitude + 0.01f, maxAltitude);
            lowMax = lowBandMax;
            midMax = midBandMax;
        }

        /// <summary>Updates the marker. Call every frame.</summary>
        public void SetValue(float altitude, string readout, string band, bool inJetStream)
        {
            normalized = Mathf.InverseLerp(min, max, altitude);
            jetStream = inJetStream;
            valueLabel.text = readout;
            bandLabel.text = band;
            float y = TrackY(normalized);
            if (!float.IsNaN(y))
            {
                markerGroup.style.top = y;
            }
            MarkDirtyRepaint();
        }

        private float TrackY(float t)
        {
            float height = contentRect.height;
            if (height <= 0f)
            {
                return float.NaN;
            }
            return Mathf.Lerp(height - TrackPad, TrackPad, t);
        }

        private void Draw(MeshGenerationContext context)
        {
            if (contentRect.height <= 0f)
            {
                return;
            }
            Painter2D painter = context.painter2D;
            float top = TrackY(1f);
            float bottom = TrackY(0f);

            painter.lineCap = LineCap.Round;
            painter.lineWidth = 3f;
            painter.strokeColor = Track;
            painter.BeginPath();
            painter.MoveTo(new Vector2(TrackX, top));
            painter.LineTo(new Vector2(TrackX, bottom));
            painter.Stroke();

            float midTop = TrackY(Mathf.InverseLerp(min, max, midMax));
            if (jetStream)
            {
                painter.strokeColor = JetStream;
                painter.BeginPath();
                painter.MoveTo(new Vector2(TrackX, top));
                painter.LineTo(new Vector2(TrackX, midTop));
                painter.Stroke();
            }

            painter.lineCap = LineCap.Butt;
            painter.lineWidth = 1.5f;
            painter.strokeColor = Divider;
            foreach (float boundary in new[] { lowMax, midMax })
            {
                float y = TrackY(Mathf.InverseLerp(min, max, boundary));
                painter.BeginPath();
                painter.MoveTo(new Vector2(TrackX - 4f, y));
                painter.LineTo(new Vector2(TrackX + 4f, y));
                painter.Stroke();
            }

            painter.fillColor = Marker;
            painter.BeginPath();
            painter.Arc(new Vector2(TrackX, TrackY(normalized)), 4.5f, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Fill();
        }
    }
}
