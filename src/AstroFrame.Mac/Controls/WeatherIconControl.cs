using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

/// <summary>
/// 気象庁天気コードに応じた天気アイコンを Avalonia DrawingContext で描画するカスタムコントロール。
/// Windows 版 WeatherIconRenderer の図形を移植。
/// </summary>
public sealed class WeatherIconControl : Control
{
    private string? _weatherCode;
    private ThemePalette _palette = ThemePalette.Dark;

    public void Update(string? weatherCode, ThemePalette palette)
    {
        _weatherCode = weatherCode;
        _palette = palette;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 1 || h <= 1 || string.IsNullOrEmpty(_weatherCode))
        {
            return;
        }
        double cx = w / 2.0;
        double cy = h / 2.0;
        double size = Math.Min(w, h) * 0.9;
        Draw(context, cx, cy, size, _weatherCode, _palette);
    }

    public static void Draw(
        DrawingContext context,
        double cx,
        double cy,
        double size,
        string? weatherCode,
        ThemePalette palette)
    {
        try
        {
            string kind = JmaWeatherParser.GetIconKind(weatherCode);
            double r = size * 0.28;
            var sunColor = palette.SunColor;
            var cloudColor = palette.Foreground;
            var rainColor = palette.IsRedMode ? palette.Subtext : palette.Accent;

            switch (kind)
            {
                case "sunny":
                    DrawSun(context, cx, cy, r, sunColor);
                    break;
                case "partly_cloudy":
                    DrawSun(context, cx - r * 0.45, cy - r * 0.35, r * 0.72, sunColor);
                    DrawCloud(context, cx + r * 0.15, cy + r * 0.25, r * 1.15, cloudColor);
                    break;
                case "cloudy":
                    DrawCloud(context, cx, cy + r * 0.1, r * 1.3, cloudColor);
                    break;
                case "cloudy_rain":
                    DrawCloud(context, cx, cy - r * 0.18, r * 1.15, cloudColor);
                    DrawRainDrops(context, cx, cy + r * 0.55, r * 0.85, rainColor);
                    break;
                case "rain":
                    DrawCloud(context, cx, cy - r * 0.22, r * 1.2, cloudColor);
                    DrawRainDrops(context, cx, cy + r * 0.55, r * 0.95, rainColor);
                    break;
                case "snow":
                {
                    DrawCloud(context, cx, cy - r * 0.22, r * 1.2, cloudColor);
                    var snowBrush = new SolidColorBrush(palette.Foreground);
                    double sr = r * 0.15;
                    context.DrawEllipse(snowBrush, null, new Point(cx - r * 0.55, cy + r * 0.65), sr, sr);
                    context.DrawEllipse(snowBrush, null, new Point(cx, cy + r * 0.78), sr, sr);
                    context.DrawEllipse(snowBrush, null, new Point(cx + r * 0.55, cy + r * 0.65), sr, sr);
                    break;
                }
                default:
                    context.DrawEllipse(null, new Pen(new SolidColorBrush(palette.Line), 2.0), new Point(cx, cy), r, r);
                    break;
            }
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }

    private static void DrawSun(DrawingContext context, double cx, double cy, double r, Color color)
    {
        var brush = new SolidColorBrush(color);
        var pen = new Pen(brush, 2.2);
        context.DrawEllipse(brush, null, new Point(cx, cy), r * 0.82, r * 0.82);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0;
            var p1 = new Point(cx + r * 1.12 * Math.Cos(a), cy + r * 1.12 * Math.Sin(a));
            var p2 = new Point(cx + r * 1.48 * Math.Cos(a), cy + r * 1.48 * Math.Sin(a));
            context.DrawLine(pen, p1, p2);
        }
    }

    private static void DrawCloud(DrawingContext context, double cx, double cy, double r, Color color)
    {
        var brush = new SolidColorBrush(color);
        context.DrawEllipse(brush, null, new Point(cx - r * 0.45, cy + r * 0.08), r * 0.42, r * 0.42);
        context.DrawEllipse(brush, null, new Point(cx, cy - r * 0.16), r * 0.52, r * 0.52);
        context.DrawEllipse(brush, null, new Point(cx + r * 0.48, cy + r * 0.1), r * 0.38, r * 0.38);
        var baseRect = new Rect(cx - r * 0.75, cy + r * 0.05, r * 1.5, r * 0.45);
        context.DrawRectangle(brush, null, new RoundedRect(baseRect, r * 0.18, r * 0.18));
    }

    private static void DrawRainDrops(DrawingContext context, double cx, double cy, double span, Color color)
    {
        var pen = new Pen(new SolidColorBrush(color), 2.2);
        for (int i = -1; i <= 1; i++)
        {
            double x = cx + i * span * 0.55;
            context.DrawLine(pen, new Point(x, cy), new Point(x - 3.0, cy + 9.0));
        }
    }
}
