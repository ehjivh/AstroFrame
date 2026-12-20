using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Models;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Controls;

public enum StarChartMode
{
    CurrentSky,
    Ecliptic,
    SolarSystem,
}

/// <summary>
/// 「今の空」「黄道図」「太陽系」を Avalonia DrawingContext で描画するカスタムコントロール。
/// Windows 版 StarChartRenderer と同じ方位系・投影・内容を使用する。
/// </summary>
public sealed class StarChartControl : Control
{
    private StarChartMode _mode = StarChartMode.CurrentSky;
    private LocationProfile _profile = LocationProfile.Defaults[0];
    private DateTimeOffset _timestamp = DateTimeOffset.Now;
    private StarChartDisplayOptions _options = new AppSettings().GetStarChartOptions();
    private ThemePalette _palette = ThemePalette.Dark;
    private FontFamily _fontFamily = ThemePalette.DefaultFontFamily;
    private IssPass? _issPass;
    private IReadOnlyList<SatelliteEntry> _satelliteEntries = Array.Empty<SatelliteEntry>();
    private IReadOnlyList<AircraftInfo> _aircraftList = Array.Empty<AircraftInfo>();
    private DateTimeOffset? _aircraftFetchedAt;
    private bool _aircraftStale;
    private bool _compact;

    public void Update(
        LocationProfile profile,
        DateTimeOffset timestamp,
        StarChartDisplayOptions options,
        ThemePalette palette,
        bool compact = false)
    {
        Update(StarChartMode.CurrentSky, profile, timestamp, options, palette, null, null, null, null, null, false, compact);
    }

    public void Update(
        StarChartMode mode,
        LocationProfile profile,
        DateTimeOffset timestamp,
        StarChartDisplayOptions options,
        ThemePalette palette,
        FontFamily? fontFamily = null,
        IssPass? issPass = null,
        IReadOnlyList<SatelliteEntry>? satelliteEntries = null,
        IReadOnlyList<AircraftInfo>? aircraftList = null,
        DateTimeOffset? aircraftFetchedAt = null,
        bool aircraftStale = false,
        bool compact = false)
    {
        _mode = mode;
        _profile = profile;
        _timestamp = timestamp;
        _options = options;
        _palette = palette;
        _fontFamily = fontFamily ?? ThemePalette.DefaultFontFamily;
        _issPass = issPass;
        _satelliteEntries = satelliteEntries ?? Array.Empty<SatelliteEntry>();
        _aircraftList = aircraftList ?? Array.Empty<AircraftInfo>();
        _aircraftFetchedAt = aircraftFetchedAt;
        _aircraftStale = aircraftStale;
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
            context.DrawRectangle(new SolidColorBrush(_palette.Background), null, new Rect(0, 0, width, height));
            switch (_mode)
            {
                case StarChartMode.Ecliptic:
                    DrawEclipticChart(context, width, height);
                    break;
                case StarChartMode.SolarSystem:
                    DrawSolarSystem(context, width, height);
                    break;
                default:
                    DrawCurrentSky(context, width, height);
                    break;
            }
        }
        catch
        {
            // 描画例外でアプリを落とさない
        }
    }

    private void DrawCurrentSky(DrawingContext context, double width, double height)
    {
        var bgBrush = new SolidColorBrush(_palette.Background);
        var fgBrush = new SolidColorBrush(_palette.Foreground);
        var subBrush = new SolidColorBrush(_palette.Subtext);
        var lineBrush = new SolidColorBrush(_palette.Line);
        var faintBrush = new SolidColorBrush(_palette.Faint);
        var accentBrush = new SolidColorBrush(_palette.Accent);
        var sunBrush = new SolidColorBrush(_palette.SunColor);
        var planetBrush = new SolidColorBrush(_palette.PlanetColor);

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
        var issPen = new Pen(accentBrush, 2.0);

        var labelTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Normal);
        var boldTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.SemiBold);
        var dirTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Bold);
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
                        (float)p.X, (float)p.Y, (float)ft.Width, (float)ft.Height, 6f, occupiedLabels, chartBounds, padding: 2f);
                    context.DrawText(ft, new Point(rect.X, rect.Y));
                    occupiedLabels.Add(rect);
                }
            }
        }

        // ISS 次回可視通過経路
        if (_options.ShowIss && _issPass is { Path.Count: > 0 })
        {
            Point? prev = null;
            foreach (var aa in _issPass.Path)
            {
                var (px, py) = StarCatalog.ProjectAltAz(aa.AltitudeDeg, aa.AzimuthDeg, cx, cy, radius);
                var cur = new Point(px, py);
                if (prev.HasValue)
                {
                    context.DrawLine(issPen, prev.Value, cur);
                }
                context.DrawEllipse(accentBrush, null, cur, 2.4, 2.4);
                prev = cur;
            }
            if (prev.HasValue && (_options.ShowSatelliteNames || _options.ShowStarNames))
            {
                string issText = $"ISS {_issPass.StartTime:HH:mm}";
                var ft = MakeText(issText, boldTypeface, boldSize, accentBrush);
                var rect = StarLabelPlacer.PlaceNearPoint(
                    (float)prev.Value.X, (float)prev.Value.Y, (float)ft.Width, (float)ft.Height, 8f, occupiedLabels, chartBounds, padding: 2f);
                context.DrawText(ft, new Point(rect.X, rect.Y));
                occupiedLabels.Add(rect);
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

        // 人工衛星レイヤー（既定 ON、太陽高度 -6°未満、仰角 10°以上、ISS 除外）
        if (_options.ShowSatellites && _satelliteEntries.Count > 0)
        {
            var satBrush = new SolidColorBrush(_palette.SatelliteColor);
            var satPen = new Pen(satBrush, 1.6);
            var visibleSats = TlePropagator.GetVisibleSatellites(
                _satelliteEntries, _timestamp.ToUnixTimeSeconds(), _profile.Latitude, _profile.Longitude);
            foreach (var sat in visibleSats)
            {
                var (sx, sy) = StarCatalog.ProjectAltAz(sat.AltitudeDeg, sat.AzimuthDeg, cx, cy, radius);
                const double d = 6.5;
                context.DrawLine(satPen, new Point(sx, sy - d), new Point(sx + d, sy));
                context.DrawLine(satPen, new Point(sx + d, sy), new Point(sx, sy + d));
                context.DrawLine(satPen, new Point(sx, sy + d), new Point(sx - d, sy));
                context.DrawLine(satPen, new Point(sx - d, sy), new Point(sx, sy - d));
                context.DrawEllipse(satBrush, null, new Point(sx, sy), 1.5, 1.5);
                if (_options.ShowSatelliteNames)
                {
                    var ft = MakeText(sat.Name, labelTypeface, labelSize, satBrush);
                    var rect = StarLabelPlacer.PlaceNearPoint(
                        (float)sx, (float)sy, (float)ft.Width, (float)ft.Height, (float)(d + 5.0), occupiedLabels, chartBounds, padding: 2f);
                    context.DrawText(ft, new Point(rect.X, rect.Y));
                    occupiedLabels.Add(rect);
                }
            }
        }

        // 飛行機レイヤー（既定 OFF、2段ラベル・白縁取り・衝突回避付き）
        if (_options.ShowAircraft)
        {
            var acBrush = new SolidColorBrush(_palette.AircraftColor);
            var outlineColor = GetLabelOutlineColor(_palette);
            var routeSize = _compact ? 10.5 : 12.0;

            var projectedAircraft = new List<(AircraftInfo Info, double X, double Y)>(_aircraftList.Count);
            foreach (var ac in _aircraftList)
            {
                var (ax, ay) = StarCatalog.ProjectAltAz(ac.ElevationDeg, ac.AzimuthDeg, cx, cy, radius);
                projectedAircraft.Add((ac, ax, ay));
                occupiedLabels.Add(new LabelRect((float)(ax - 11.0), (float)(ay - 11.0), 22f, 22f));
            }

            foreach (var (ac, x, y) in projectedAircraft)
            {
                DrawAircraftIcon(context, x, y, ac.TrackDeg ?? ac.AzimuthDeg, acBrush);
            }

            if (_options.ShowAircraftNames)
            {
                const double lineGap = 1.5;
                foreach (var (ac, x, y) in projectedAircraft)
                {
                    var (primary, route) = AircraftFilter.FormatLabelLines(ac);
                    var primaryFt = MakeText(primary, boldTypeface, boldSize, acBrush);
                    var primaryOutlineFt = MakeText(primary, boldTypeface, boldSize, new SolidColorBrush(outlineColor));

                    if (route is not null)
                    {
                        var routeFt = MakeText(route, boldTypeface, routeSize, acBrush);
                        var routeOutlineFt = MakeText(route, boldTypeface, routeSize, new SolidColorBrush(outlineColor));

                        double totalW = Math.Max(primaryFt.Width, routeFt.Width);
                        double totalH = primaryFt.Height + lineGap + routeFt.Height;
                        var placed = StarLabelPlacer.PlaceNearPoint(
                            (float)x, (float)y, (float)totalW, (float)totalH, 13f, occupiedLabels, chartBounds, padding: 3f);
                        occupiedLabels.Add(placed);

                        DrawOutlinedText(context, primaryFt, primaryOutlineFt, placed.X, placed.Y);
                        DrawOutlinedText(context, routeFt, routeOutlineFt, placed.X, placed.Y + primaryFt.Height + lineGap);
                    }
                    else
                    {
                        var placed = StarLabelPlacer.PlaceNearPoint(
                            (float)x, (float)y, (float)primaryFt.Width, (float)primaryFt.Height, 13f, occupiedLabels, chartBounds, padding: 3f);
                        occupiedLabels.Add(placed);

                        DrawOutlinedText(context, primaryFt, primaryOutlineFt, placed.X, placed.Y);
                    }
                }
            }

            if (_aircraftFetchedAt.HasValue)
            {
                string staleText = _aircraftStale ? " 前回値" : string.Empty;
                var acFt = MakeText($"AC {_aircraftFetchedAt.Value:HH:mm}{staleText}", labelTypeface, labelSize, subBrush);
                context.DrawText(acFt, new Point(Math.Max(6.0, cx - radius), Math.Min(height - acFt.Height - 4.0, cy + radius + 8.0)));
            }
        }
    }

    private void DrawEclipticChart(DrawingContext context, double width, double height)
    {
        double todayMidnight = AstronomyCalculator.JstMidnightJd(_timestamp.Year, _timestamp.Month, _timestamp.Day);
        var sunToday = AstronomyCalculator.GetSunEvents(_profile.Latitude, _profile.Longitude, todayMidnight);
        var sunTomorrow = AstronomyCalculator.GetSunEvents(_profile.Latitude, _profile.Longitude, todayMidnight + 1.0);

        var panels = new List<(string Title, double Jd)>();
        if (sunToday.SunsetJd.HasValue)
        {
            panels.Add(("日の入30分後", sunToday.SunsetJd.Value + 30.0 / 1440.0));
        }
        if (sunTomorrow.SunriseJd.HasValue)
        {
            panels.Add(("日の出30分前", sunTomorrow.SunriseJd.Value - 30.0 / 1440.0));
        }
        if (panels.Count == 0)
        {
            return;
        }

        var fgBrush = new SolidColorBrush(_palette.Foreground);
        var subBrush = new SolidColorBrush(_palette.Subtext);
        var lineBrush = new SolidColorBrush(_palette.Line);
        var faintBrush = new SolidColorBrush(_palette.Faint);
        var planetBrush = new SolidColorBrush(_palette.PlanetColor);

        var horizonPen = new Pen(fgBrush, 2.0);
        var gridPen = new Pen(lineBrush, 1.0);
        var eclPen = new Pen(subBrush, 2.0);
        var constLinePen = new Pen(faintBrush, 1.0);

        var titleTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Bold);
        var labelTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Normal);

        double gap = 16.0;
        double panelH = (height - gap * (panels.Count + 1)) / panels.Count;

        for (int pi = 0; pi < panels.Count; pi++)
        {
            var (title, jd) = panels[pi];
            double top = gap + pi * (panelH + gap);
            double headerH = 34.0;
            double plotX = 48.0;
            double plotW = Math.Max(100.0, width - plotX - 24.0);
            double plotY = top + headerH;
            double plotH = Math.Max(80.0, panelH - headerH - 30.0);

            var sun = AstronomyCalculator.GetSunPosition(jd);
            var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, _profile.Latitude, _profile.Longitude);
            double centerAz = sunH.AzimuthDeg;
            var localTime = AstronomyCalculator.JdToDateTimeOffset(jd).ToOffset(_timestamp.Offset);

            var titleFt = MakeText(
                $"{title}　{localTime:MM/dd HH:mm}（中心方位 {centerAz:F0}°・{_profile.Label}）",
                titleTypeface,
                16.0,
                fgBrush);
            context.DrawText(titleFt, new Point(12.0, top + 6.0));
            context.DrawLine(horizonPen, new Point(plotX, plotY + plotH), new Point(plotX + plotW, plotY + plotH));

            if (_options.ShowGrid)
            {
                for (int alt = 10; alt <= 50; alt += 10)
                {
                    double y = plotY + plotH - alt / 50.0 * plotH;
                    context.DrawLine(gridPen, new Point(plotX, y), new Point(plotX + plotW, y));
                    var altFt = MakeText($"{alt}°", labelTypeface, 12.0, subBrush);
                    context.DrawText(altFt, new Point(8.0, y - 8.0));
                }
                for (int d = -60; d <= 60; d += 15)
                {
                    double x = plotX + (d + 60.0) / 120.0 * plotW;
                    context.DrawLine(gridPen, new Point(x, plotY), new Point(x, plotY + plotH));
                }
            }

            for (double az = Math.Ceiling((centerAz - 60.0) / 22.5) * 22.5; az <= centerAz + 60.0; az += 22.5)
            {
                double d = ((az - centerAz + 540.0) % 360.0) - 180.0;
                double x = plotX + (d + 60.0) / 120.0 * plotW;
                var azFt = MakeText(AstronomyCalculator.AzimuthNameJa((az + 360.0) % 360.0), labelTypeface, 12.0, subBrush);
                context.DrawText(azFt, new Point(x - azFt.Width / 2.0, plotY + plotH + 6.0));
            }

            bool TryProject(double ra, double dec, out double x, out double y, out double alt)
            {
                var h = AstronomyCalculator.EquatorialToHorizontal(ra, dec, jd, _profile.Latitude, _profile.Longitude);
                double d = ((h.AzimuthDeg - centerAz + 540.0) % 360.0) - 180.0;
                alt = h.AltitudeDeg;
                if (d < -62.0 || d > 62.0 || alt < -3.0 || alt > 52.0)
                {
                    x = y = 0;
                    return false;
                }
                x = plotX + (d + 60.0) / 120.0 * plotW;
                y = plotY + plotH - Math.Max(alt, 0.0) / 50.0 * plotH;
                return true;
            }

            // 黄道線
            if (_options.ShowEcliptic)
            {
                Point? prevEcl = null;
                for (int lam = 0; lam <= 360; lam += 2)
                {
                    var pt = AstronomyCalculator.GetEclipticPoint(lam, jd);
                    if (TryProject(pt.RaDeg, pt.DecDeg, out double x, out double y, out _))
                    {
                        var cur = new Point(x, y);
                        if (prevEcl.HasValue)
                        {
                            context.DrawLine(eclPen, prevEcl.Value, cur);
                        }
                        prevEcl = cur;
                    }
                    else
                    {
                        prevEcl = null;
                    }
                }
            }

            // 恒星と星座線
            var catalog = StarCatalog.Default;
            var proj = new Dictionary<int, (double X, double Y)>();
            for (int i = 0; i < catalog.Stars.Count; i++)
            {
                var st = catalog.Stars[i];
                if (TryProject(st.RaDeg, st.DecDeg, out double x, out double y, out _))
                {
                    proj[i] = (x, y);
                }
            }
            if (_options.ShowLines)
            {
                foreach (var seg in catalog.Segments)
                {
                    if (proj.TryGetValue(seg.StartIndex, out var a) && proj.TryGetValue(seg.EndIndex, out var b))
                    {
                        context.DrawLine(constLinePen, new Point(a.X, a.Y), new Point(b.X, b.Y));
                    }
                }
            }
            foreach (var (idx, p) in proj)
            {
                double r = catalog.Stars[idx].Mag < 2 ? 2.5 : 1.5;
                context.DrawEllipse(fgBrush, null, new Point(p.X, p.Y), r, r);
            }

            // 月
            var moon = AstronomyCalculator.GetMoonPosition(jd);
            if (TryProject(moon.RaDeg, moon.DecDeg, out double mx, out double my, out _))
            {
                var phase = AstronomyCalculator.GetMoonPhase(jd);
                MoonPhaseControl.Draw(context, mx, my, 10.0, phase.Illumination, phase.IsWaxing, _palette);
                if (_options.ShowPlanetNames || _options.ShowStarNames)
                {
                    var moonFt = MakeText("月", labelTypeface, 12.0, fgBrush);
                    context.DrawText(moonFt, new Point(mx + 12.0, my - 8.0));
                }
            }

            // 惑星
            if (_options.ShowPlanets)
            {
                foreach (var key in AstronomyCalculator.PlanetKeys)
                {
                    var pos = AstronomyCalculator.GetPlanetPosition(key, jd);
                    if (TryProject(pos.RaDeg, pos.DecDeg, out double x, out double y, out double alt) && alt > -1.0)
                    {
                        context.DrawEllipse(planetBrush, null, new Point(x, y), 5.0, 5.0);
                        if (_options.ShowPlanetNames)
                        {
                            var pFt = MakeText(pos.NameJa, labelTypeface, 12.0, planetBrush);
                            context.DrawText(pFt, new Point(x + 7.0, y - 16.0));
                        }
                    }
                }
            }
        }
    }

    private void DrawSolarSystem(DrawingContext context, double width, double height)
    {
        double jd = AstronomyCalculator.JdFromDateTimeOffset(_timestamp);
        double cx = _compact ? width / 2.0 : width * 0.40;
        double cy = height / 2.0;
        double maxR = Math.Max(40.0, Math.Min(height, _compact ? width : width * 0.72) / 2.0 - 28.0);
        double OrbitRadius(double au) => maxR * Math.Sqrt(au / 30.1);

        var specs = _palette.IsRedMode
            ? new (string Key, double Size, Color Color, bool Ring)[]
            {
                ("mercury", 4.0, Color.FromArgb(255, 175, 48, 38), false),
                ("venus", 6.0, Color.FromArgb(255, 225, 70, 56), false),
                ("earth", 6.5, Color.FromArgb(255, 245, 86, 70), false),
                ("mars", 5.5, Color.FromArgb(255, 210, 56, 44), false),
                ("jupiter", 11.0, Color.FromArgb(255, 235, 76, 60), false),
                ("saturn", 9.5, Color.FromArgb(255, 200, 62, 50), true),
                ("uranus", 7.5, Color.FromArgb(255, 165, 46, 36), false),
                ("neptune", 7.5, Color.FromArgb(255, 145, 40, 32), false),
            }
            : new (string Key, double Size, Color Color, bool Ring)[]
            {
                ("mercury", 4.0, Color.FromArgb(255, 190, 190, 190), false),
                ("venus", 6.0, Color.FromArgb(255, 240, 215, 160), false),
                ("earth", 6.5, Color.FromArgb(255, 100, 175, 255), false),
                ("mars", 5.5, Color.FromArgb(255, 235, 120, 95), false),
                ("jupiter", 11.0, Color.FromArgb(255, 220, 185, 145), false),
                ("saturn", 9.5, Color.FromArgb(255, 235, 215, 160), true),
                ("uranus", 7.5, Color.FromArgb(255, 150, 220, 230), false),
                ("neptune", 7.5, Color.FromArgb(255, 110, 145, 240), false),
            };

        var fgBrush = new SolidColorBrush(_palette.Foreground);
        var subBrush = new SolidColorBrush(_palette.Subtext);
        var faintBrush = new SolidColorBrush(_palette.Faint);
        var orbitPen = new Pen(new SolidColorBrush(_palette.Line), 1.0);
        var sunBrush = new SolidColorBrush(_palette.SunColor);

        var labelTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Normal);
        var titleTypeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.SemiBold);

        var positions = new List<(string Name, double R, double Lon, double Size, Color Color, bool Ring)>();
        foreach (var sp in specs)
        {
            var pos = AstronomyCalculator.GetHeliocentric(sp.Key, jd);
            if (_options.ShowGrid)
            {
                double orbR = OrbitRadius(pos.SemiMajorAxisAu);
                context.DrawEllipse(null, orbitPen, new Point(cx, cy), orbR, orbR);
            }
            positions.Add((pos.NameJa, pos.R, pos.LonDeg, sp.Size, sp.Color, sp.Ring));
        }

        // 太陽
        context.DrawEllipse(sunBrush, null, new Point(cx, cy), 12.0, 12.0);
        if (_options.ShowPlanetNames)
        {
            var sunFt = MakeText("太陽", labelTypeface, 13.0, fgBrush);
            context.DrawText(sunFt, new Point(cx - sunFt.Width / 2.0, cy + 14.0));
        }

        double infoX = width * 0.78;
        double listY = 30.0;
        if (!_compact)
        {
            var dateFt = MakeText($"{_timestamp:yyyy/MM/dd}", labelTypeface, 13.0, subBrush);
            context.DrawText(dateFt, new Point(infoX, listY));
            listY += 28.0;
        }

        foreach (var p in positions)
        {
            double rp = OrbitRadius(p.R);
            double rad = p.Lon * Math.PI / 180.0;
            double x = cx + rp * Math.Cos(rad);
            double y = cy - rp * Math.Sin(rad);
            if (_options.ShowPlanets)
            {
                var pBrush = new SolidColorBrush(p.Color);
                context.DrawEllipse(pBrush, null, new Point(x, y), p.Size, p.Size);
                if (p.Ring)
                {
                    context.DrawEllipse(null, new Pen(pBrush, 1.6), new Point(x, y), p.Size * 1.9, p.Size * 0.55);
                }
                if (_options.ShowPlanetNames)
                {
                    var pFt = MakeText(p.Name, labelTypeface, 13.0, fgBrush);
                    context.DrawText(pFt, new Point(x + p.Size + 5.0, y - 8.0));
                }
            }
            if (!_compact)
            {
                var nameFt = MakeText(p.Name, titleTypeface, 14.0, fgBrush);
                var auFt = MakeText($"{p.R:F2} AU", labelTypeface, 13.0, subBrush);
                context.DrawText(nameFt, new Point(infoX, listY));
                context.DrawText(auFt, new Point(infoX + 74.0, listY));
                listY += 28.0;
            }
        }

        if (!_compact)
        {
            var noteFt = MakeText("軌道半径は √a 比例", labelTypeface, 13.0, faintBrush);
            context.DrawText(noteFt, new Point(infoX, listY + 12.0));
        }
    }

    private static void DrawAircraftIcon(DrawingContext context, double x, double y, double trackDeg, IBrush brush)
    {
        // 天球投影（北上・東左）に合わせて進行方向へ回転させる
        double trk = trackDeg * Math.PI / 180.0;
        double vx = -Math.Sin(trk);
        double vy = -Math.Cos(trk);
        double px = -vy;
        double py = vx;

        Point Pt(double forward, double side) => new(x + vx * forward + px * side, y + vy * forward + py * side);

        var geometry = new StreamGeometry();
        using (var gc = geometry.Open())
        {
            gc.BeginFigure(Pt(11.0, 0.0), isFilled: true);    // 機首先端
            gc.LineTo(Pt(8.0, 1.5));                            // 機首右肩
            gc.LineTo(Pt(2.8, 1.7));                            // 主翼付け根（前・右）
            gc.LineTo(Pt(-2.2, 10.5));                          // 右主翼先端（前縁）
            gc.LineTo(Pt(-4.2, 10.2));                          // 右主翼先端（後縁）
            gc.LineTo(Pt(-1.4, 1.6));                           // 主翼付け根（後・右）
            gc.LineTo(Pt(-6.5, 1.1));                           // 水平尾翼付け根（前・右）
            gc.LineTo(Pt(-9.0, 4.4));                           // 右水平尾翼先端（前縁）
            gc.LineTo(Pt(-10.2, 4.0));                          // 右水平尾翼先端（後縁）
            gc.LineTo(Pt(-8.6, 0.8));                           // 水平尾翼付け根（後・右）
            gc.LineTo(Pt(-10.4, 0.0));                          // 尾端
            gc.LineTo(Pt(-8.6, -0.8));                          // 水平尾翼付け根（後・左）
            gc.LineTo(Pt(-10.2, -4.0));                         // 左水平尾翼先端（後縁）
            gc.LineTo(Pt(-9.0, -4.4));                          // 左水平尾翼先端（前縁）
            gc.LineTo(Pt(-6.5, -1.1));                          // 水平尾翼付け根（前・左）
            gc.LineTo(Pt(-1.4, -1.6));                          // 主翼付け根（後・左）
            gc.LineTo(Pt(-4.2, -10.2));                         // 左主翼先端（後縁）
            gc.LineTo(Pt(-2.2, -10.5));                         // 左主翼先端（前縁）
            gc.LineTo(Pt(2.8, -1.7));                           // 主翼付け根（前・左）
            gc.LineTo(Pt(8.0, -1.5));                           // 機首左肩
            gc.EndFigure(isClosed: true);
        }

        context.DrawGeometry(brush, null, geometry);
    }

    private static Color GetLabelOutlineColor(ThemePalette palette)
    {
        if (!palette.IsRedMode && palette.Background.R > 128)
        {
            return Color.FromArgb(245, 255, 255, 255);
        }
        return Color.FromArgb(245, palette.Background.R, palette.Background.G, palette.Background.B);
    }

    private static void DrawOutlinedText(
        DrawingContext context,
        FormattedText fillText,
        FormattedText outlineText,
        double x,
        double y,
        double r = 1.6)
    {
        context.DrawText(outlineText, new Point(x - r, y));
        context.DrawText(outlineText, new Point(x + r, y));
        context.DrawText(outlineText, new Point(x, y - r));
        context.DrawText(outlineText, new Point(x, y + r));
        context.DrawText(outlineText, new Point(x - r, y - r));
        context.DrawText(outlineText, new Point(x + r, y - r));
        context.DrawText(outlineText, new Point(x - r, y + r));
        context.DrawText(outlineText, new Point(x + r, y + r));
        context.DrawText(fillText, new Point(x, y));
    }

    private static FormattedText MakeText(string text, Typeface typeface, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);
}
