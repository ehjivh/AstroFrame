using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

namespace AstroFrame.App.Rendering;

/// <summary>
/// Win2D でアナログ時計を描画する。
/// </summary>
public static class ClockRenderer
{
    public static void DrawAnalogClock(CanvasDrawingSession ds, float width, float height, DateTimeOffset now, ThemePalette palette)
    {
        try
        {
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

            // 時針
            double hourAngle = (((now.Hour % 12) + now.Minute / 60.0) * 30.0 - 90.0) * Math.PI / 180.0;
            ds.DrawLine(
                cx, cy,
                cx + (float)(radius * 0.52 * Math.Cos(hourAngle)),
                cy + (float)(radius * 0.52 * Math.Sin(hourAngle)),
                palette.Foreground,
                7.0f,
                new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });

            // 分針
            double minAngle = ((now.Minute + now.Second / 60.0) * 6.0 - 90.0) * Math.PI / 180.0;
            ds.DrawLine(
                cx, cy,
                cx + (float)(radius * 0.78 * Math.Cos(minAngle)),
                cy + (float)(radius * 0.78 * Math.Sin(minAngle)),
                palette.Foreground,
                4.5f,
                new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });

            ds.FillCircle(cx, cy, 8f, palette.Accent);
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }
}
