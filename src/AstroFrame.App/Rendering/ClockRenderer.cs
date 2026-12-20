using System.Numerics;
using AstroFrame.Core.Models;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

namespace AstroFrame.App.Rendering;

/// <summary>
/// Win2D でアナログ時計を描画する。
/// </summary>
public static class ClockRenderer
{
    public static void DrawAnalogClock(
        CanvasDrawingSession ds,
        float width,
        float height,
        DateTimeOffset now,
        ThemePalette palette,
        string? fontFamily = null)
    {
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            float cx = width / 2f;
            float cy = height / 2f;
            float radius = Math.Max(20f, Math.Min(width, height) * 0.42f);

            ds.DrawCircle(cx, cy, radius, palette.Foreground, 3.0f);
            ds.DrawCircle(cx, cy, radius - 8f, palette.Line, 1.0f);

            for (int i = 0; i < 60; i++)
            {
                double angle = (i * 6.0 - 90.0) * Math.PI / 180.0;
                bool major = i % 5 == 0;
                float inner = radius - (major ? 22f : 11f);
                float outer = radius - 4f;
                var p1 = new Vector2(cx + (float)(inner * Math.Cos(angle)), cy + (float)(inner * Math.Sin(angle)));
                var p2 = new Vector2(cx + (float)(outer * Math.Cos(angle)), cy + (float)(outer * Math.Sin(angle)));
                ds.DrawLine(p1, p2, major ? palette.Foreground : palette.Subtext, major ? 3.5f : 1.2f);
            }

            // 文字盤の数字（1〜12）
            float numRadius = radius * 0.77f;
            float fontSize = Math.Clamp(radius * 0.14f, 11f, 34f);
            using var numFormat = new CanvasTextFormat
            {
                FontSize = fontSize,
                FontFamily = font,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            };
            for (int hour = 1; hour <= 12; hour++)
            {
                double angle = (hour * 30.0 - 90.0) * Math.PI / 180.0;
                float nx = cx + (float)(numRadius * Math.Cos(angle));
                float ny = cy + (float)(numRadius * Math.Sin(angle));
                using var layout = new CanvasTextLayout(ds, hour.ToString(), numFormat, 120f, 120f);
                var bounds = layout.LayoutBounds;
                float drawX = nx - (float)(bounds.X + bounds.Width / 2.0);
                float drawY = ny - (float)(bounds.Y + bounds.Height / 2.0);
                ds.DrawTextLayout(layout, drawX, drawY, palette.Foreground);
            }

            using var handStyle = new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round };

            // 時針
            double hourAngle = (((now.Hour % 12) + now.Minute / 60.0) * 30.0 - 90.0) * Math.PI / 180.0;
            ds.DrawLine(
                cx, cy,
                cx + (float)(radius * 0.50 * Math.Cos(hourAngle)),
                cy + (float)(radius * 0.50 * Math.Sin(hourAngle)),
                palette.Foreground,
                7.0f,
                handStyle);

            // 分針
            double minAngle = ((now.Minute + now.Second / 60.0) * 6.0 - 90.0) * Math.PI / 180.0;
            ds.DrawLine(
                cx, cy,
                cx + (float)(radius * 0.72 * Math.Cos(minAngle)),
                cy + (float)(radius * 0.72 * Math.Sin(minAngle)),
                palette.Foreground,
                4.5f,
                handStyle);

            ds.FillCircle(cx, cy, 8f, palette.Accent);
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }
}
