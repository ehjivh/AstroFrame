using System.Numerics;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

namespace AstroFrame.App.Rendering;

/// <summary>
/// 電池残量履歴（7日分）および SwitchBot 気温履歴（7日分）を Win2D で折れ線グラフ描画する。
/// </summary>
public static class HistoryChartRenderer
{
    public static void DrawBatteryChart(CanvasDrawingSession ds, float width, float height, IReadOnlyList<BatterySample> samples, ThemePalette palette, string? fontFamily = null)
    {
        if (width <= 1f || height <= 1f) return;
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            var fmt = new CanvasTextFormat { FontSize = 12f, FontFamily = font };
            if (samples.Count == 0)
            {
                ds.DrawText("電池履歴データはまだありません（電池搭載機で5分ごとに記録）", 16f, height / 2f - 10f, palette.Subtext, fmt);
                return;
            }

            float left = 42f, right = width - 16f, top = 16f, bottom = height - 28f;
            float plotW = Math.Max(40f, right - left);
            float plotH = Math.Max(40f, bottom - top);

            foreach (int pct in new[] { 0, 25, 50, 75, 100 })
            {
                float y = bottom - pct / 100f * plotH;
                ds.DrawLine(left, y, right, y, palette.Line, 1.0f);
                ds.DrawText($"{pct}%", 4f, y - 8f, palette.Subtext, fmt);
            }

            var ordered = samples.OrderBy(s => s.TimestampUnix).ToList();
            long minT = ordered[0].TimestampUnix;
            long maxT = Math.Max(minT + 1, ordered[^1].TimestampUnix);

            Vector2? prev = null;
            foreach (var s in ordered)
            {
                float x = left + (float)(s.TimestampUnix - minT) / (maxT - minT) * plotW;
                float y = bottom - s.Percent / 100f * plotH;
                var cur = new Vector2(x, y);
                if (prev.HasValue)
                {
                    ds.DrawLine(prev.Value, cur, palette.Accent, 2.0f);
                }
                prev = cur;
            }

            var startLocal = DateTimeOffset.FromUnixTimeSeconds(minT).ToLocalTime();
            var endLocal = DateTimeOffset.FromUnixTimeSeconds(maxT).ToLocalTime();
            ds.DrawText($"{startLocal:MM/dd HH:mm}", left, bottom + 6f, palette.Subtext, fmt);
            ds.DrawText($"{endLocal:MM/dd HH:mm}", Math.Max(left + 80f, right - 82f), bottom + 6f, palette.Subtext, fmt);
        }
        catch
        {
            // 無視
        }
    }

    public static void DrawTemperatureChart(CanvasDrawingSession ds, float width, float height, IReadOnlyList<TemperatureSample> samples, ThemePalette palette, string? fontFamily = null)
    {
        if (width <= 1f || height <= 1f) return;
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            var fmt = new CanvasTextFormat { FontSize = 12f, FontFamily = font };
            if (samples.Count == 0)
            {
                ds.DrawText("気温履歴データはまだありません（SwitchBot 有効時に15分ごとに記録）", 16f, height / 2f - 10f, palette.Subtext, fmt);
                return;
            }

            float left = 46f, right = width - 16f, top = 16f, bottom = height - 28f;
            float plotW = Math.Max(40f, right - left);
            float plotH = Math.Max(40f, bottom - top);

            double minTemp = Math.Floor(samples.Min(s => s.TemperatureC) - 2);
            double maxTemp = Math.Ceiling(samples.Max(s => s.TemperatureC) + 2);
            if (maxTemp <= minTemp) maxTemp = minTemp + 5;

            for (int i = 0; i <= 4; i++)
            {
                double val = minTemp + (maxTemp - minTemp) * i / 4.0;
                float y = bottom - (float)(i / 4.0) * plotH;
                ds.DrawLine(left, y, right, y, palette.Line, 1.0f);
                ds.DrawText($"{val:F0}℃", 4f, y - 8f, palette.Subtext, fmt);
            }

            long minT = samples.Min(s => s.TimestampUnix);
            long maxT = Math.Max(minT + 1, samples.Max(s => s.TimestampUnix));

            var colors = palette.IsRedMode
                ? new[]
                {
                    palette.Accent,
                    palette.Foreground,
                    palette.Subtext,
                }
                : new[]
                {
                    palette.Accent,
                    Windows.UI.Color.FromArgb(255, 255, 175, 95),
                    Windows.UI.Color.FromArgb(255, 120, 225, 165),
                };
            int colorIdx = 0;
            foreach (var group in samples.GroupBy(s => s.DeviceId))
            {
                var lineColor = colors[colorIdx % colors.Length];
                colorIdx++;
                Vector2? prev = null;
                foreach (var s in group.OrderBy(x => x.TimestampUnix))
                {
                    float x = left + (float)(s.TimestampUnix - minT) / (maxT - minT) * plotW;
                    float y = bottom - (float)((s.TemperatureC - minTemp) / (maxTemp - minTemp)) * plotH;
                    var cur = new Vector2(x, y);
                    if (prev.HasValue)
                    {
                        ds.DrawLine(prev.Value, cur, lineColor, 2.0f);
                    }
                    prev = cur;
                }
            }

            var startLocal = DateTimeOffset.FromUnixTimeSeconds(minT).ToLocalTime();
            var endLocal = DateTimeOffset.FromUnixTimeSeconds(maxT).ToLocalTime();
            ds.DrawText($"{startLocal:MM/dd HH:mm}", left, bottom + 6f, palette.Subtext, fmt);
            ds.DrawText($"{endLocal:MM/dd HH:mm}", Math.Max(left + 80f, right - 82f), bottom + 6f, palette.Subtext, fmt);
        }
        catch
        {
            // 無視
        }
    }
}
