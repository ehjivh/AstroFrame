using System.Numerics;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace AstroFrame.App.Rendering;

/// <summary>
/// 気象庁天気コードに応じたシンプルな天気アイコンを Win2D で描画する。
/// </summary>
public static class WeatherIconRenderer
{
    public static void Draw(CanvasDrawingSession ds, float cx, float cy, float size, string? weatherCode, ThemePalette palette)
    {
        try
        {
            string kind = JmaWeatherParser.GetIconKind(weatherCode);
            float r = size * 0.28f;
            var sunColor = palette.SunColor;
            var cloudColor = palette.Foreground;
            var rainColor = palette.IsRedMode ? palette.Subtext : palette.Accent;

            switch (kind)
            {
                case "sunny":
                    DrawSun(ds, cx, cy, r, sunColor);
                    break;
                case "partly_cloudy":
                    DrawSun(ds, cx - r * 0.45f, cy - r * 0.35f, r * 0.72f, sunColor);
                    DrawCloud(ds, cx + r * 0.15f, cy + r * 0.25f, r * 1.15f, cloudColor);
                    break;
                case "cloudy":
                    DrawCloud(ds, cx, cy + r * 0.1f, r * 1.3f, cloudColor);
                    break;
                case "cloudy_rain":
                    DrawCloud(ds, cx, cy - r * 0.18f, r * 1.15f, cloudColor);
                    DrawRainDrops(ds, cx, cy + r * 0.55f, r * 0.85f, rainColor);
                    break;
                case "rain":
                    DrawCloud(ds, cx, cy - r * 0.22f, r * 1.2f, cloudColor);
                    DrawRainDrops(ds, cx, cy + r * 0.55f, r * 0.95f, rainColor);
                    break;
                case "snow":
                    DrawCloud(ds, cx, cy - r * 0.22f, r * 1.2f, cloudColor);
                    ds.FillCircle(cx - r * 0.55f, cy + r * 0.65f, r * 0.15f, palette.Foreground);
                    ds.FillCircle(cx, cy + r * 0.78f, r * 0.15f, palette.Foreground);
                    ds.FillCircle(cx + r * 0.55f, cy + r * 0.65f, r * 0.15f, palette.Foreground);
                    break;
                default:
                    ds.DrawCircle(cx, cy, r, palette.Line, 2f);
                    break;
            }
        }
        catch
        {
            // 無視
        }
    }

    private static void DrawSun(CanvasDrawingSession ds, float cx, float cy, float r, Color color)
    {
        ds.FillCircle(cx, cy, r * 0.82f, color);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0;
            var p1 = new Vector2(cx + (float)(r * 1.12 * Math.Cos(a)), cy + (float)(r * 1.12 * Math.Sin(a)));
            var p2 = new Vector2(cx + (float)(r * 1.48 * Math.Cos(a)), cy + (float)(r * 1.48 * Math.Sin(a)));
            ds.DrawLine(p1, p2, color, 2.2f);
        }
    }

    private static void DrawCloud(CanvasDrawingSession ds, float cx, float cy, float r, Color color)
    {
        ds.FillCircle(cx - r * 0.45f, cy + r * 0.08f, r * 0.42f, color);
        ds.FillCircle(cx, cy - r * 0.16f, r * 0.52f, color);
        ds.FillCircle(cx + r * 0.48f, cy + r * 0.1f, r * 0.38f, color);
        ds.FillRoundedRectangle(cx - r * 0.75f, cy + r * 0.05f, r * 1.5f, r * 0.45f, r * 0.18f, r * 0.18f, color);
    }

    private static void DrawRainDrops(CanvasDrawingSession ds, float cx, float cy, float span, Color color)
    {
        for (int i = -1; i <= 1; i++)
        {
            float x = cx + i * span * 0.55f;
            ds.DrawLine(x, cy, x - 3f, cy + 9f, color, 2.2f);
        }
    }
}
