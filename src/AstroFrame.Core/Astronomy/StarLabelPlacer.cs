namespace AstroFrame.Core.Astronomy;

public readonly record struct LabelRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public bool Intersects(LabelRect other, float padding = 2f) =>
        OverlapArea(other, padding) > 0f;

    public float OverlapArea(LabelRect other, float padding = 2f)
    {
        float x1 = Math.Max(X - padding, other.X);
        float y1 = Math.Max(Y - padding, other.Y);
        float x2 = Math.Min(Right + padding, other.Right);
        float y2 = Math.Min(Bottom + padding, other.Bottom);
        if (x2 <= x1 || y2 <= y1) return 0f;
        return (x2 - x1) * (y2 - y1);
    }
}

/// <summary>
/// 星図上のラベルがアイコンや他ラベルと重なりにくい配置を計算する。
/// </summary>
public static class StarLabelPlacer
{
    public static LabelRect PlaceNearPoint(
        float anchorX,
        float anchorY,
        float labelWidth,
        float labelHeight,
        float offset,
        IReadOnlyList<LabelRect> occupied,
        LabelRect? bounds = null,
        float padding = 2f)
    {
        float w = Math.Max(1f, labelWidth);
        float h = Math.Max(1f, labelHeight);
        float farX = offset + 14f;
        float stepY = h + 6f;

        var candidates = new (float X, float Y)[]
        {
            // 第1リング（近傍8方向）
            (anchorX + offset, anchorY - h / 2f),                   // 右
            (anchorX + offset, anchorY - offset - h * 0.5f),        // 右上
            (anchorX + offset, anchorY + offset * 0.4f),            // 右下
            (anchorX - offset - w, anchorY - h / 2f),               // 左
            (anchorX - offset - w, anchorY - offset - h * 0.5f),    // 左上
            (anchorX - offset - w, anchorY + offset * 0.4f),        // 左下
            (anchorX - w / 2f, anchorY - offset - h),               // 上中央
            (anchorX - w / 2f, anchorY + offset),                   // 下中央

            // 第2リング（外側回避）
            (anchorX + offset, anchorY - h / 2f - stepY),           // 右・さらに上
            (anchorX + offset, anchorY - h / 2f + stepY),           // 右・さらに下
            (anchorX + farX, anchorY - h / 2f),                     // さらに右
            (anchorX - farX - w, anchorY - h / 2f),                 // さらに左
            (anchorX - offset - w, anchorY - h / 2f - stepY),       // 左・さらに上
            (anchorX - offset - w, anchorY - h / 2f + stepY),       // 左・さらに下
            (anchorX - w / 2f, anchorY - offset - h - stepY),       // さらに上中央
            (anchorX - w / 2f, anchorY + offset + stepY),           // さらに下中央
        };

        LabelRect bestRect = Clamp(new LabelRect(candidates[0].X, candidates[0].Y, w, h), bounds);
        float bestOverlap = float.MaxValue;

        foreach (var (cx, cy) in candidates)
        {
            var rect = Clamp(new LabelRect(cx, cy, w, h), bounds);
            float overlap = 0f;
            for (int i = 0; i < occupied.Count; i++)
            {
                overlap += rect.OverlapArea(occupied[i], padding);
            }

            if (overlap <= 0f)
            {
                return rect;
            }
            if (overlap < bestOverlap)
            {
                bestOverlap = overlap;
                bestRect = rect;
            }
        }

        return bestRect;
    }

    private static LabelRect Clamp(LabelRect rect, LabelRect? bounds)
    {
        if (!bounds.HasValue) return rect;
        var b = bounds.Value;
        float x = rect.X;
        float y = rect.Y;
        if (x < b.X) x = b.X;
        if (x + rect.Width > b.Right) x = Math.Max(b.X, b.Right - rect.Width);
        if (y < b.Y) y = b.Y;
        if (y + rect.Height > b.Bottom) y = Math.Max(b.Y, b.Bottom - rect.Height);
        return new LabelRect(x, y, rect.Width, rect.Height);
    }
}
