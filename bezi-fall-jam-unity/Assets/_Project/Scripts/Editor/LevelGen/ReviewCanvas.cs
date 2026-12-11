using UnityEngine;

namespace FallIsLife.EditorTools
{
    /// <summary>Tiny CPU drawing surface for review sheets (rects, lines, circles with alpha blending).</summary>
    public sealed class ReviewCanvas
    {
        public int Width { get; }
        public int Height { get; }
        public Color32[] Pixels { get; }

        public ReviewCanvas(int width, int height, Color background)
        {
            Width = width;
            Height = height;
            Pixels = new Color32[width * height];
            Color32 fill = background;
            for (int i = 0; i < Pixels.Length; i++)
            {
                Pixels[i] = fill;
            }
        }

        /// <summary>Copies a texture's pixels into a horizontal band starting at row <paramref name="y"/>.</summary>
        public void Blit(Color32[] source, int sourceWidth, int sourceHeight, int y)
        {
            for (int row = 0; row < sourceHeight && row + y < Height; row++)
            {
                if (row + y < 0)
                {
                    continue;
                }
                for (int column = 0; column < sourceWidth && column < Width; column++)
                {
                    Pixels[(row + y) * Width + column] = source[row * sourceWidth + column];
                }
            }
        }

        public void Plot(int x, int y, Color color)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height)
            {
                return;
            }
            int index = y * Width + x;
            if (color.a >= 1f)
            {
                Pixels[index] = color;
                return;
            }
            Color existing = Pixels[index];
            Pixels[index] = Color.Lerp(existing, new Color(color.r, color.g, color.b, 1f), color.a);
        }

        public void FillRect(float x0, float y0, float x1, float y1, Color color)
        {
            int minX = Mathf.FloorToInt(Mathf.Min(x0, x1));
            int maxX = Mathf.CeilToInt(Mathf.Max(x0, x1));
            int minY = Mathf.FloorToInt(Mathf.Min(y0, y1));
            int maxY = Mathf.CeilToInt(Mathf.Max(y0, y1));
            for (int y = Mathf.Max(0, minY); y <= Mathf.Min(Height - 1, maxY); y++)
            {
                for (int x = Mathf.Max(0, minX); x <= Mathf.Min(Width - 1, maxX); x++)
                {
                    Plot(x, y, color);
                }
            }
        }

        public void StrokeRect(float x0, float y0, float x1, float y1, Color color, int thickness)
        {
            Line(x0, y0, x1, y0, color, thickness);
            Line(x1, y0, x1, y1, color, thickness);
            Line(x1, y1, x0, y1, color, thickness);
            Line(x0, y1, x0, y0, color, thickness);
        }

        public void Line(float x0, float y0, float x1, float y1, Color color, int thickness)
        {
            float length = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            int steps = Mathf.Max(1, Mathf.CeilToInt(length));
            int half = thickness / 2;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                for (int dx = -half; dx <= half; dx++)
                {
                    for (int dy = -half; dy <= half; dy++)
                    {
                        Plot(x + dx, y + dy, color);
                    }
                }
            }
        }

        public void FillCircle(float centerX, float centerY, float radius, Color color)
        {
            int r = Mathf.CeilToInt(radius);
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy <= radius * radius)
                    {
                        Plot(Mathf.RoundToInt(centerX) + dx, Mathf.RoundToInt(centerY) + dy, color);
                    }
                }
            }
        }

        public void StrokeCircle(float centerX, float centerY, float radius, Color color, float thickness)
        {
            int r = Mathf.CeilToInt(radius + thickness);
            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    if (distance >= inner && distance <= outer)
                    {
                        Plot(Mathf.RoundToInt(centerX) + dx, Mathf.RoundToInt(centerY) + dy, color);
                    }
                }
            }
        }

        public Texture2D ToTexture()
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(Pixels);
            texture.Apply();
            return texture;
        }
    }
}
