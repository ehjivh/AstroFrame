using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

/// <summary>
/// 月相図を Avalonia の DrawingContext で描画するカスタムコントロール。
/// </summary>
public sealed class MoonPhaseControl : Control
{
    private double _illumination = 0.5;
    private bool _isWaxing = true;
    private ThemePalette _palette = ThemePalette.Dark;

    public void Update(double illumination, bool isWaxing, ThemePalette palette)
    {
        _illumination = illumination;
        _isWaxing = isWaxing;
        _palette = palette;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 1 || h <= 1)
        {
            return;
        }
        double cx = w / 2.0;
        double cy = h / 2.0;
        double r = Math.Max(4.0, Math.Min(cx, cy) - 4.0);
        Draw(context, cx, cy, r, _illumination, _isWaxing, _palette);
    }

    public static void Draw(
        DrawingContext context,
        double cx,
        double cy,
        double radius,
        double illumination,
        bool isWaxing,
        ThemePalette palette)
    {
        if (radius < 2.0)
        {
            return;
        }
        try
        {
            double clamped = Math.Clamp(illumination, 0.0, 1.0);
            var darkBrush = new SolidColorBrush(palette.MoonDark);
            var litPen = new Pen(new SolidColorBrush(palette.MoonLit), 1.25);
            var outlinePen = new Pen(new SolidColorBrush(palette.Subtext), 1.2);

            var center = new Point(cx, cy);
            context.DrawEllipse(darkBrush, null, center, radius, radius);

            // 輝面を水平スキャンラインで描画（ターミネーターは楕円近似）
            double k = 2.0 * clamped - 1.0; // -1=新月, 0=半月, +1=満月
            int rInt = (int)Math.Ceiling(radius);
            for (int dy = -rInt; dy <= rInt; dy++)
            {
                double under = radius * radius - dy * dy;
                if (under <= 0.0)
                {
                    continue;
                }
                double half = Math.Sqrt(under);
                double term = half * k;

                double xStart;
                double xEnd;
                if (isWaxing)
                {
                    xStart = cx - term;
                    xEnd = cx + half;
                }
                else
                {
                    xStart = cx - half;
                    xEnd = cx + term;
                }
                if (xEnd > xStart)
                {
                    double y = cy + dy;
                    context.DrawLine(litPen, new Point(xStart, y), new Point(xEnd, y));
                }
            }

            context.DrawEllipse(null, outlinePen, center, radius, radius);
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }
}
