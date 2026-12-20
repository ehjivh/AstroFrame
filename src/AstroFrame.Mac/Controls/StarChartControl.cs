using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Models;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

/// <summary>
/// 「今の空」の星図を Avalonia DrawingContext で描画するカスタムコントロール。
/// 天頂中心・地平線外周・北上・東左の円盤投影（Windows 版 StarChartRenderer と同じ方位系）。
/// </summary>
public sealed class StarChartControl : Control
{
    private LocationProfile _profile = LocationProfile.Defaults[0];
    private DateTimeOffset _timestamp = DateTimeOffset.Now;
    private StarChartDisplayOptions _options = new AppSettings().GetStarChartOptions();
    private ThemePalette _palette = ThemePalette.Dark;
    private bool _compact;

    public void Update(
        LocationProfile profile,
        DateTimeOffset timestamp,
        StarChartDisplayOptions options,
        ThemePalette palette,
        bool compact = false)
    {
        _profile = profile;
        _timestamp = timestamp;
        _options = options;
        _palette = palette;
        _compact = compact;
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
            var bgBrush = new SolidColorBrush(_palette.Background);
            var fgBrush = new SolidColorBrush(_palette.Foreground);
            var subBrush = new SolidColorBrush(_palette.Subtext);
            var lineBrush = new SolidColorBrush(_palette.Line);
            var faintBrush = new SolidColorBrush(_palette.Faint);
            var sunBrush = new SolidColorBrush(_palette.SunColor);
            var planetBrush = new SolidColorBrush(_palette.PlanetColor);

            context.DrawRectangle(bgBrush, null, new Rect(0, 0, width, height));

            double margin = _compact ? 34.0 : 44.0;
            double cx = width / 2.0;
            double cy = height / 2.0;
            double radius = Math.Max(40.0, Math.Min(width, height) / 2.0 - margin);
            double jd = AstronomyCalculator.JdFromDateTimeOffset(_timestamp);

            var dottedPen = new Pen(lineBrush, 1.0, dashStyle: DashStyle.Dot);
            var dashedPen = new Pen(lineBrush, 1.2, dashStyle: DashStyle.Dash);
            var horizonPen = new Pen(fgBrush, 2.6);
            var constLinePen = new Pen(faintBrush, 1.0);
            var planetPen = new Pen(planetBrush, 1.8);

            var labelTypeface = new Typeface(ThemePalette.DefaultFontFamily, FontStyle.Normal, FontWeight.Normal);
            var boldTypeface = new Typeface(ThemePalette.DefaultFontFamily, FontStyle.Normal, FontWeight.SemiBold);
            var dirTypeface = new Typeface(ThemePalette.DefaultFontFamily, FontStyle.Normal, FontWeight.Bold);
            double labelSize = _compact ? 11.5 : 13.0;
            double boldSize = _compact ? 12.5 : 14.0;
            double dirSize = _compact ? 14.0 : 16.0;

            var occupiedLabels = new List<LabelRect>();
            var chartBounds = new LabelRect(4f, 4f, (float)Math.Max(1.0, width - 8.0), (float)Math.Max(1.0, height - 8.0));

            // グリッド（方位線30°ごと・高度円30°/60°・点線）
            if (_options.ShowGrid)
            {
                for (int az = 0; az < 360; az += 30)
                {
                    double a = az * Math.PI / 180.0;
                    context.DrawLine(
                        dottedPen,
                        new Point(cx, cy),
                        new Point(cx - radius * Math.Sin(a), cy - radius * Math.Cos(a)));
                }
                context.DrawEllipse(null, dottedPen, new Point(cx, cy), radius * 2.0 / 3.0, radius * 2.0 / 3.0);
                context.DrawEllipse(null, dottedPen, new Point(cx, cy), radius / 3.0, radius / 3.0);
            }

            // 地平線（太い実線）
            context.DrawEllipse(null, horizonPen, new Point(cx, cy), radius, radius);

            // 方位ラベル（北上・東左・南下・西右）
            var northFt = MakeText("北", dirTypeface, dirSize, fgBrush);
            var southFt = MakeText("南", dirTypeface, dirSize, fgBrush);
            var eastFt = MakeText("東", dirTypeface, dirSize, fgBrush);
            var westFt = MakeText("西", dirTypeface, dirSize, fgBrush);
            context.DrawText(northFt, new Point(cx - northFt.Width / 2.0, cy - radius - northFt.Height - 6.0));
            context.DrawText(southFt, new Point(cx - southFt.Width / 2.0, cy + radius + 6.0));
            context.DrawText(eastFt, new Point(cx - radius - eastFt.Width - 8.0, cy - eastFt.Height / 2.0));
            context.DrawText(westFt, new Point(cx + radius + 8.0, cy - westFt.Height / 2.0));

            // 黄道線（破線）
            if (_options.ShowEcliptic)
            {
                Point? prevEcl = null;
                for (int lam = 0; lam <= 360; lam += 3)
                {
                    var pt = AstronomyCalculator.GetEclipticPoint(lam, jd);
                    var h = AstronomyCalculator.EquatorialToHorizontal(pt.RaDeg, pt.DecDeg, jd, _profile.Latitude, _profile.Longitude);
                    if (h.AltitudeDeg >= -1.0)
                    {
                        var (ex, ey) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                        var cur = new Point(ex, ey);
                        if (prevEcl.HasValue)
                        {
                            context.DrawLine(dashedPen, prevEcl.Value, cur);
                        }
                        prevEcl = cur;
                    }
                    else
                    {
                        prevEcl = null;
                    }
                }
            }

            // 恒星投影
            var catalog = StarCatalog.Default;
            var projected = new Dictionary<int, (double X, double Y, double Alt, double Mag)>();
            for (int i = 0; i < catalog.Stars.Count; i++)
            {
                var star = catalog.Stars[i];
                var h = AstronomyCalculator.EquatorialToHorizontal(star.RaDeg, star.DecDeg, jd, _profile.Latitude, _profile.Longitude);
                if (h.AltitudeDeg < -2.0)
                {
                    continue;
                }
                var (x, y) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                projected[i] = (x, y, h.AltitudeDeg, star.Mag);
            }

            // 日本式星座線（藤井結び）
            var centroids = new Dictionary<string, (double X, double Y, double Alt, int N)>(StringComparer.Ordinal);
            foreach (var seg in catalog.Segments)
            {
                if (!projected.TryGetValue(seg.StartIndex, out var a) || !projected.TryGetValue(seg.EndIndex, out var b))
                {
                    continue;
                }
                if (_options.ShowLines)
                {
                    context.DrawLine(constLinePen, new Point(a.X, a.Y), new Point(b.X, b.Y));
                }
                centroids.TryGetValue(seg.Constellation, out var c);
                centroids[seg.Constellation] = (c.X + a.X + b.X, c.Y + a.Y + b.Y, c.Alt + a.Alt + b.Alt, c.N + 2);
            }

            // 恒星描画
            foreach (var p in projected.Values)
            {
                double r = p.Mag < 0 ? 3.8 : p.Mag < 1 ? 3.2 : p.Mag < 2 ? 2.5 : p.Mag < 3 ? 2.0 : 1.4;
                context.DrawEllipse(fgBrush, null, new Point(p.X, p.Y), r, r);
            }

            // 星座名
            if (_options.ShowConstellationNames)
            {
                foreach (var (abbr, c) in centroids)
                {
                    if (c.N >= 4 && c.Alt / c.N > 15.0 && catalog.ConstellationNames.TryGetValue(abbr, out var name))
                    {
                        var ft = MakeText(name, labelTypeface, labelSize, subBrush);
                        double lx = c.X / c.N - ft.Width / 2.0;
                        double ly = c.Y / c.N - ft.Height / 2.0;
                        context.DrawText(ft, new Point(lx, ly));
                        occupiedLabels.Add(new LabelRect((float)lx, (float)ly, (float)ft.Width, (float)ft.Height));
                    }
                }
            }

            // 明るい恒星名（重なり回避付き）
            if (_options.ShowStarNames)
            {
                foreach (var bright in catalog.BrightStars)
                {
                    if (bright.Mag < 1.5 && projected.TryGetValue(bright.StarIndex, out var p) && p.Alt > 10.0)
                    {
                        var ft = MakeText(bright.NameJa, labelTypeface, labelSize, fgBrush);
                        var rect = StarLabelPlacer.PlaceNearPoint(
                            (float)p.X,
                            (float)p.Y,
                            (float)ft.Width,
                            (float)ft.Height,
                            6f,
                            occupiedLabels,
                            chartBounds,
                            padding: 2f);
                        context.DrawText(ft, new Point(rect.X, rect.Y));
                        occupiedLabels.Add(rect);
                    }
                }
            }

            bool showSunMoonLabel = _options.ShowPlanetNames || _options.ShowStarNames;

            // 太陽
            var sun = AstronomyCalculator.GetSunPosition(jd);
            var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, _profile.Latitude, _profile.Longitude);
            if (sunH.AltitudeDeg >= -2.0)
            {
                var (sx, sy) = StarCatalog.ProjectAltAz(sunH.AltitudeDeg, sunH.AzimuthDeg, cx, cy, radius);
                context.DrawEllipse(sunBrush, null, new Point(sx, sy), 9.0, 9.0);
                if (showSunMoonLabel)
                {
                    var ft = MakeText("太陽", boldTypeface, boldSize, fgBrush);
                    var rect = StarLabelPlacer.PlaceNearPoint(
                        (float)sx, (float)sy, (float)ft.Width, (float)ft.Height, 12f, occupiedLabels, chartBounds, padding: 2f);
                    context.DrawText(ft, new Point(rect.X, rect.Y));
                    occupiedLabels.Add(rect);
                }
            }

            // 月
            var moon = AstronomyCalculator.GetMoonPosition(jd);
            var moonH = AstronomyCalculator.EquatorialToHorizontal(moon.RaDeg, moon.DecDeg, jd, _profile.Latitude, _profile.Longitude);
            if (moonH.AltitudeDeg >= -2.0)
            {
                var (mx, my) = StarCatalog.ProjectAltAz(moonH.AltitudeDeg, moonH.AzimuthDeg, cx, cy, radius);
                var phase = AstronomyCalculator.GetMoonPhase(jd);
                MoonPhaseControl.Draw(context, mx, my, 10.5, phase.Illumination, phase.IsWaxing, _palette);
                if (showSunMoonLabel)
                {
                    var ft = MakeText("月", boldTypeface, boldSize, fgBrush);
                    var rect = StarLabelPlacer.PlaceNearPoint(
                        (float)mx, (float)my, (float)ft.Width, (float)ft.Height, 13f, occupiedLabels, chartBounds, padding: 2f);
                    context.DrawText(ft, new Point(rect.X, rect.Y));
                    occupiedLabels.Add(rect);
                }
            }

            // 惑星
            if (_options.ShowPlanets)
            {
                foreach (var key in AstronomyCalculator.PlanetKeys)
                {
                    var pos = AstronomyCalculator.GetPlanetPosition(key, jd);
                    var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jd, _profile.Latitude, _profile.Longitude);
                    if (h.AltitudeDeg < -2.0)
                    {
                        continue;
                    }
                    var (px, py) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                    context.DrawRectangle(bgBrush, planetPen, new Rect(px - 4.0, py - 4.0, 8.0, 8.0));
                    if (_options.ShowPlanetNames)
                    {
                        var ft = MakeText(pos.NameJa, boldTypeface, boldSize, planetBrush);
                        var rect = StarLabelPlacer.PlaceNearPoint(
                            (float)px, (float)py, (float)ft.Width, (float)ft.Height, 8f, occupiedLabels, chartBounds, padding: 2f);
                        context.DrawText(ft, new Point(rect.X, rect.Y));
                        occupiedLabels.Add(rect);
                    }
                }
            }
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }

    private static FormattedText MakeText(string text, Typeface typeface, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);
}
