using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

/// <summary>
/// 1〜12の数字付きアナログ時計（秒針あり）を Avalonia DrawingContext で描画する。
/// </summary>
public sealed class AnalogClockControl : Control
{
    private DateTimeOffset _now = DateTimeOffset.Now;
    private ThemePalette _palette = ThemePalette.Dark;
    private FontFamily _fontFamily = ThemePalette.DefaultFontFamily;
    private bool _showSeconds = true;

    public void Update(DateTimeOffset now, ThemePalette palette, FontFamily? fontFamily = null, bool showSeconds = true)
    {
        _now = now;
        _palette = palette;
        _fontFamily = fontFamily ?? ThemePalette.DefaultFontFamily;
        _showSeconds = showSeconds;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 1 || height <= 1)
        {
            return;
        }

        try
        {
            double cx = width / 2.0;
            double cy = height / 2.0;
            double radius = Math.Max(20.0, Math.Min(width, height) * 0.42);
            var center = new Point(cx, cy);

            var fgBrush = new SolidColorBrush(_palette.Foreground);
            var subBrush = new SolidColorBrush(_palette.Subtext);
            var lineBrush = new SolidColorBrush(_palette.Line);
            var accentBrush = new SolidColorBrush(_palette.Accent);

            var outerPen = new Pen(fgBrush, 3.0);
            var innerPen = new Pen(lineBrush, 1.0);
            context.DrawEllipse(null, outerPen, center, radius, radius);
            context.DrawEllipse(null, innerPen, center, radius - 8.0, radius - 8.0);

            var majorTickPen = new Pen(fgBrush, 3.5);
            var minorTickPen = new Pen(subBrush, 1.2);
            for (int i = 0; i < 60; i++)
            {
                double angle = (i * 6.0 - 90.0) * Math.PI / 180.0;
                bool major = i % 5 == 0;
                double inner = radius - (major ? 22.0 : 11.0);
                double outer = radius - 4.0;
                var p1 = new Point(cx + inner * Math.Cos(angle), cy + inner * Math.Sin(angle));
                var p2 = new Point(cx + outer * Math.Cos(angle), cy + outer * Math.Sin(angle));
                context.DrawLine(major ? majorTickPen : minorTickPen, p1, p2);
            }

            // 文字盤の数字（1〜12）
            double numRadius = radius * 0.77;
            double fontSize = Math.Clamp(radius * 0.14, 11.0, 34.0);
            var typeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Bold);
            for (int hour = 1; hour <= 12; hour++)
            {
                double angle = (hour * 30.0 - 90.0) * Math.PI / 180.0;
                double nx = cx + numRadius * Math.Cos(angle);
                double ny = cy + numRadius * Math.Sin(angle);
                var ft = new FormattedText(
                    hour.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    fontSize,
                    fgBrush);
                context.DrawText(ft, new Point(nx - ft.Width / 2.0, ny - ft.Height / 2.0));
            }

            // 時針
            double hourAngle = (((_now.Hour % 12) + _now.Minute / 60.0) * 30.0 - 90.0) * Math.PI / 180.0;
            var hourPen = new Pen(fgBrush, 7.0, lineCap: PenLineCap.Round);
            context.DrawLine(
                hourPen,
                center,
                new Point(cx + radius * 0.50 * Math.Cos(hourAngle), cy + radius * 0.50 * Math.Sin(hourAngle)));

            // 分針
            double minAngle = ((_now.Minute + _now.Second / 60.0) * 6.0 - 90.0) * Math.PI / 180.0;
            var minPen = new Pen(fgBrush, 4.5, lineCap: PenLineCap.Round);
            context.DrawLine(
                minPen,
                center,
                new Point(cx + radius * 0.72 * Math.Cos(minAngle), cy + radius * 0.72 * Math.Sin(minAngle)));

            // 秒針
            if (_showSeconds)
            {
                double secAngle = (_now.Second * 6.0 - 90.0) * Math.PI / 180.0;
                var secPen = new Pen(accentBrush, 1.8, lineCap: PenLineCap.Round);
                var secTail = new Point(cx - radius * 0.14 * Math.Cos(secAngle), cy - radius * 0.14 * Math.Sin(secAngle));
                var secTip = new Point(cx + radius * 0.80 * Math.Cos(secAngle), cy + radius * 0.80 * Math.Sin(secAngle));
                context.DrawLine(secPen, secTail, secTip);
            }

            context.DrawEllipse(accentBrush, null, center, 7.0, 7.0);
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }
}
