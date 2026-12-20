using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

/// <summary>
/// SwitchBot 気温履歴（直近7日間）を枠線・塗りなしの折れ線グラフで描画する。
/// Windows 版 HistoryChartRenderer.DrawTemperatureChart 準拠。
/// </summary>
public sealed class TemperatureHistoryChartControl : Control
{
    private IReadOnlyList<TemperatureSample> _samples = Array.Empty<TemperatureSample>();
    private IReadOnlyList<SwitchBotDeviceEntry> _devices = Array.Empty<SwitchBotDeviceEntry>();
    private ThemePalette _palette = ThemePalette.Dark;
    private FontFamily _fontFamily = ThemePalette.DefaultFontFamily;

    public void Update(
        IReadOnlyList<TemperatureSample> samples,
        IReadOnlyList<SwitchBotDeviceEntry> devices,
        ThemePalette palette,
        FontFamily? fontFamily = null)
    {
        _samples = samples ?? Array.Empty<TemperatureSample>();
        _devices = devices ?? Array.Empty<SwitchBotDeviceEntry>();
        _palette = palette;
        _fontFamily = fontFamily ?? ThemePalette.DefaultFontFamily;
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
            var typeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Normal);
            var subBrush = new SolidColorBrush(_palette.Subtext);
            var lineBrush = new SolidColorBrush(_palette.Line);

            if (_samples.Count == 0)
            {
                var emptyFt = MakeText(
                    "気温履歴データはまだありません（SwitchBot 有効時に定期記録）",
                    typeface,
                    12.0,
                    subBrush);
                context.DrawText(emptyFt, new Point(16.0, Math.Max(12.0, height / 2.0 - emptyFt.Height / 2.0)));
                return;
            }

            var colors = _palette.IsRedMode
                ? new[] { _palette.Accent, _palette.Foreground, _palette.Subtext }
                : new[]
                {
                    _palette.Accent,
                    Color.FromArgb(255, 255, 175, 95),
                    Color.FromArgb(255, 120, 225, 165),
                };

            var groups = _samples.GroupBy(s => s.DeviceId).ToList();

            // 上部のデバイス凡例
            double legendY = 6.0;
            double legendX = 46.0;
            for (int i = 0; i < groups.Count; i++)
            {
                string devId = groups[i].Key;
                string label = _devices.FirstOrDefault(d =>
                    string.Equals(d.Id, devId, StringComparison.OrdinalIgnoreCase))?.Label ?? devId;
                var seriesBrush = new SolidColorBrush(colors[i % colors.Length]);
                var pen = new Pen(seriesBrush, 2.5);
                var ft = MakeText(label, typeface, 11.5, subBrush);
                if (legendX + 20.0 + ft.Width > width - 16.0 && i > 0)
                {
                    legendX = 46.0;
                    legendY += 16.0;
                }
                context.DrawLine(pen, new Point(legendX, legendY + ft.Height / 2.0), new Point(legendX + 14.0, legendY + ft.Height / 2.0));
                context.DrawText(ft, new Point(legendX + 18.0, legendY));
                legendX += 30.0 + ft.Width;
            }

            double left = 46.0;
            double right = width - 16.0;
            double top = legendY + 24.0;
            double bottom = height - 28.0;
            double plotW = Math.Max(40.0, right - left);
            double plotH = Math.Max(40.0, bottom - top);

            double minTemp = Math.Floor(_samples.Min(s => s.TemperatureC) - 2.0);
            double maxTemp = Math.Ceiling(_samples.Max(s => s.TemperatureC) + 2.0);
            if (maxTemp <= minTemp)
            {
                maxTemp = minTemp + 5.0;
            }

            var gridPen = new Pen(lineBrush, 1.0);
            for (int i = 0; i <= 4; i++)
            {
                double val = minTemp + (maxTemp - minTemp) * i / 4.0;
                double y = bottom - (i / 4.0) * plotH;
                context.DrawLine(gridPen, new Point(left, y), new Point(right, y));
                var yFt = MakeText($"{val:F0}℃", typeface, 12.0, subBrush);
                context.DrawText(yFt, new Point(4.0, y - yFt.Height / 2.0));
            }

            long minT = _samples.Min(s => s.TimestampUnix);
            long maxT = Math.Max(minT + 1, _samples.Max(s => s.TimestampUnix));

            for (int colorIdx = 0; colorIdx < groups.Count; colorIdx++)
            {
                var seriesPen = new Pen(new SolidColorBrush(colors[colorIdx % colors.Length]), 2.0);
                Point? prev = null;
                foreach (var s in groups[colorIdx].OrderBy(x => x.TimestampUnix))
                {
                    double x = left + (double)(s.TimestampUnix - minT) / (maxT - minT) * plotW;
                    double y = bottom - (s.TemperatureC - minTemp) / (maxTemp - minTemp) * plotH;
                    var cur = new Point(x, y);
                    if (prev.HasValue)
                    {
                        context.DrawLine(seriesPen, prev.Value, cur);
                    }
                    prev = cur;
                }
            }

            var startLocal = DateTimeOffset.FromUnixTimeSeconds(minT).ToLocalTime();
            var endLocal = DateTimeOffset.FromUnixTimeSeconds(maxT).ToLocalTime();
            var startFt = MakeText($"{startLocal:MM/dd HH:mm}", typeface, 12.0, subBrush);
            var endFt = MakeText($"{endLocal:MM/dd HH:mm}", typeface, 12.0, subBrush);
            context.DrawText(startFt, new Point(left, bottom + 6.0));
            context.DrawText(endFt, new Point(Math.Max(left + startFt.Width + 12.0, right - endFt.Width), bottom + 6.0));
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }

    private static FormattedText MakeText(string text, Typeface typeface, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);
}
