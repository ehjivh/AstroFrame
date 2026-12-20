using System.Numerics;
using Microsoft.Graphics.Canvas;

namespace AstroFrame.App.Rendering;

/// <summary>
/// Win2D で月相図を描画する。
/// </summary>
public static class MoonRenderer
{
    public static void Draw(CanvasDrawingSession ds, float cx, float cy, float radius, double illumination, bool isWaxing, ThemePalette palette)
    {
        if (radius < 2f) return;
        try
        {
            float clamped = (float)Math.Clamp(illumination, 0.0, 1.0);
            ds.FillCircle(cx, cy, radius, palette.MoonDark);

            // 輝面を水平スキャンラインで描画（ターミネーターは楕円近似）
            double k = 2.0 * clamped - 1.0; // -1=新月, 0=半月, +1=満月
            int rInt = (int)Math.Ceiling(radius);
            for (int dy = -rInt; dy <= rInt; dy++)
            {
                double under = radius * radius - dy * dy;
                if (under <= 0) continue;
                float half = (float)Math.Sqrt(under);
                float term = (float)(half * k);

                float xStart, xEnd;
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
                    ds.DrawLine(new Vector2(xStart, cy + dy), new Vector2(xEnd, cy + dy), palette.MoonLit, 1.2f);
                }
            }

            ds.DrawCircle(cx, cy, radius, palette.Subtext, 1.2f);
        }
        catch
        {
            // 描画例外でアプリ全体を落とさない
        }
    }
}
