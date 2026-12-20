using System.Numerics;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Models;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Windows.UI;

namespace AstroFrame.App.Rendering;

/// <summary>
/// 星図（今の空）・黄道図・太陽系図を Win2D で描画する。
/// 今の空: 天頂中心・地平線外周・北上・東左、高度円・方位線は点線、地平線は太い実線。
/// </summary>
public static class StarChartRenderer
{
    public static void DrawCurrentSky(
        CanvasDrawingSession ds,
        float width,
        float height,
        LocationProfile profile,
        DateTimeOffset now,
        StarChartDisplayOptions options,
        string? fontFamily,
        IssPass? issPass,
        IReadOnlyList<SatelliteEntry> satelliteEntries,
        IReadOnlyList<AircraftInfo> aircraftList,
        DateTimeOffset? aircraftFetchedAt,
        bool aircraftStale,
        ThemePalette palette)
    {
        if (width <= 1f || height <= 1f) return;
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            float cx = width / 2f;
            float cy = height / 2f;
            float radius = Math.Max(40f, Math.Min(width, height) / 2f - 44f);
            double jd = AstronomyCalculator.JdFromDateTimeOffset(now);

            var dotted = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dot };
            var dashed = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dash };
            var labelFormat = new CanvasTextFormat { FontSize = 13f, FontFamily = font };
            var boldFormat = new CanvasTextFormat { FontSize = 14f, FontFamily = font, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            var routeFormat = new CanvasTextFormat { FontSize = 12f, FontFamily = font, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            var dirFormat = new CanvasTextFormat { FontSize = 16f, FontFamily = font, FontWeight = Microsoft.UI.Text.FontWeights.Bold };
            var occupiedLabels = new List<LabelRect>();
            var chartBounds = new LabelRect(4f, 4f, Math.Max(1f, width - 8f), Math.Max(1f, height - 8f));
            var outlineColor = GetLabelOutlineColor(palette);

            // グリッド（方位線30°ごと・高度円30°/60°・点線）
            if (options.ShowGrid)
            {
                for (int az = 0; az < 360; az += 30)
                {
                    double a = az * Math.PI / 180.0;
                    ds.DrawLine(cx, cy, cx - (float)(radius * Math.Sin(a)), cy - (float)(radius * Math.Cos(a)), palette.Line, 1.0f, dotted);
                }
                ds.DrawCircle(cx, cy, radius * 2f / 3f, palette.Line, 1.0f, dotted);
                ds.DrawCircle(cx, cy, radius / 3f, palette.Line, 1.0f, dotted);
            }
            // 地平線（太い実線）
            ds.DrawCircle(cx, cy, radius, palette.Foreground, 2.8f);

            // 方位ラベル（北上・東左・南下・西右）
            DrawCenteredText(ds, "北", cx, cy - radius - 26f, dirFormat, palette.Foreground);
            DrawCenteredText(ds, "南", cx, cy + radius + 8f, dirFormat, palette.Foreground);
            ds.DrawText("東", cx - radius - 26f, cy - 10f, palette.Foreground, dirFormat);
            ds.DrawText("西", cx + radius + 10f, cy - 10f, palette.Foreground, dirFormat);

            // 黄道線（破線）
            if (options.ShowEcliptic)
            {
                Vector2? prevEcl = null;
                for (int lam = 0; lam <= 360; lam += 3)
                {
                    var pt = AstronomyCalculator.GetEclipticPoint(lam, jd);
                    var h = AstronomyCalculator.EquatorialToHorizontal(pt.RaDeg, pt.DecDeg, jd, profile.Latitude, profile.Longitude);
                    if (h.AltitudeDeg >= -1.0)
                    {
                        var (ex, ey) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                        var cur = new Vector2((float)ex, (float)ey);
                        if (prevEcl.HasValue)
                        {
                            ds.DrawLine(prevEcl.Value, cur, palette.Line, 1.2f, dashed);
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
            var projected = new Dictionary<int, (float X, float Y, double Alt, double Mag)>();
            for (int i = 0; i < catalog.Stars.Count; i++)
            {
                var star = catalog.Stars[i];
                var h = AstronomyCalculator.EquatorialToHorizontal(star.RaDeg, star.DecDeg, jd, profile.Latitude, profile.Longitude);
                if (h.AltitudeDeg < -2.0) continue;
                var (x, y) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                projected[i] = ((float)x, (float)y, h.AltitudeDeg, star.Mag);
            }

            // 日本式星座線（藤井結び）
            var centroids = new Dictionary<string, (double X, double Y, double Alt, int N)>(StringComparer.Ordinal);
            foreach (var seg in catalog.Segments)
            {
                if (!projected.TryGetValue(seg.StartIndex, out var a) || !projected.TryGetValue(seg.EndIndex, out var b))
                {
                    continue;
                }
                if (options.ShowLines)
                {
                    ds.DrawLine(a.X, a.Y, b.X, b.Y, palette.Faint, 1.0f);
                }
                centroids.TryGetValue(seg.Constellation, out var c);
                centroids[seg.Constellation] = (c.X + a.X + b.X, c.Y + a.Y + b.Y, c.Alt + a.Alt + b.Alt, c.N + 2);
            }

            // 恒星描画
            foreach (var p in projected.Values)
            {
                float r = p.Mag < 0 ? 3.8f : p.Mag < 1 ? 3.2f : p.Mag < 2 ? 2.5f : p.Mag < 3 ? 2.0f : 1.4f;
                ds.FillCircle(p.X, p.Y, r, palette.Foreground);
            }

            if (options.ShowConstellationNames)
            {
                foreach (var (abbr, c) in centroids)
                {
                    if (c.N >= 4 && c.Alt / c.N > 15.0 && catalog.ConstellationNames.TryGetValue(abbr, out var name))
                    {
                        float lx = (float)(c.X / c.N);
                        float ly = (float)(c.Y / c.N) - 8f;
                        DrawCenteredText(ds, name, lx, ly, labelFormat, palette.Subtext);
                        float estW = Math.Max(20f, name.Length * 13f);
                        occupiedLabels.Add(new LabelRect(lx - estW / 2f, ly, estW, 16f));
                    }
                }
            }

            if (options.ShowStarNames)
            {
                foreach (var bright in catalog.BrightStars)
                {
                    if (bright.Mag < 1.5 && projected.TryGetValue(bright.StarIndex, out var p) && p.Alt > 10.0)
                    {
                        float lx = p.X + 6f;
                        float ly = p.Y - 8f;
                        ds.DrawText(bright.NameJa, lx, ly, palette.Foreground, labelFormat);
                        float estW = Math.Max(20f, bright.NameJa.Length * 13f);
                        occupiedLabels.Add(new LabelRect(lx, ly, estW, 16f));
                    }
                }
            }

            // ISS 次回可視通過経路
            if (options.ShowIss && issPass is not null && issPass.Path.Count > 0)
            {
                Vector2? prev = null;
                foreach (var aa in issPass.Path)
                {
                    var (px, py) = StarCatalog.ProjectAltAz(aa.AltitudeDeg, aa.AzimuthDeg, cx, cy, radius);
                    var cur = new Vector2((float)px, (float)py);
                    if (prev.HasValue)
                    {
                        ds.DrawLine(prev.Value, cur, palette.Accent, 2.0f);
                    }
                    ds.FillCircle(cur, 2.4f, palette.Accent);
                    prev = cur;
                }
                if (prev.HasValue && (options.ShowSatelliteNames || options.ShowStarNames))
                {
                    string issText = $"ISS {issPass.StartTime:HH:mm}";
                    float lx = prev.Value.X + 8f;
                    float ly = prev.Value.Y - 8f;
                    ds.DrawText(issText, lx, ly, palette.Accent, boldFormat);
                    occupiedLabels.Add(new LabelRect(lx, ly, issText.Length * 8.5f + 4f, 18f));
                }
            }

            bool showSunMoonLabel = options.ShowPlanetNames || options.ShowStarNames;

            // 太陽
            var sun = AstronomyCalculator.GetSunPosition(jd);
            var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, profile.Latitude, profile.Longitude);
            if (sunH.AltitudeDeg >= -2.0)
            {
                var (sx, sy) = StarCatalog.ProjectAltAz(sunH.AltitudeDeg, sunH.AzimuthDeg, cx, cy, radius);
                ds.FillCircle((float)sx, (float)sy, 9f, palette.SunColor);
                if (showSunMoonLabel)
                {
                    float lx = (float)sx + 12f;
                    float ly = (float)sy - 8f;
                    ds.DrawText("太陽", lx, ly, palette.Foreground, boldFormat);
                    occupiedLabels.Add(new LabelRect(lx, ly, 30f, 18f));
                }
            }

            // 月
            var moon = AstronomyCalculator.GetMoonPosition(jd);
            var moonH = AstronomyCalculator.EquatorialToHorizontal(moon.RaDeg, moon.DecDeg, jd, profile.Latitude, profile.Longitude);
            if (moonH.AltitudeDeg >= -2.0)
            {
                var (mx, my) = StarCatalog.ProjectAltAz(moonH.AltitudeDeg, moonH.AzimuthDeg, cx, cy, radius);
                var phase = AstronomyCalculator.GetMoonPhase(jd);
                MoonRenderer.Draw(ds, (float)mx, (float)my, 11f, phase.Illumination, phase.IsWaxing, palette);
                if (showSunMoonLabel)
                {
                    float lx = (float)mx + 14f;
                    float ly = (float)my - 8f;
                    ds.DrawText("月", lx, ly, palette.Foreground, boldFormat);
                    occupiedLabels.Add(new LabelRect(lx, ly, 16f, 18f));
                }
            }

            // 惑星
            if (options.ShowPlanets)
            {
                var planetColor = palette.PlanetColor;
                foreach (var key in AstronomyCalculator.PlanetKeys)
                {
                    var pos = AstronomyCalculator.GetPlanetPosition(key, jd);
                    var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jd, profile.Latitude, profile.Longitude);
                    if (h.AltitudeDeg < -2.0) continue;
                    var (px, py) = StarCatalog.ProjectAltAz(h.AltitudeDeg, h.AzimuthDeg, cx, cy, radius);
                    ds.DrawRectangle((float)px - 4f, (float)py - 4f, 8f, 8f, planetColor, 1.8f);
                    ds.FillRectangle((float)px - 2f, (float)py - 2f, 4f, 4f, palette.Background);
                    if (options.ShowPlanetNames)
                    {
                        float lx = (float)px + 8f;
                        float ly = (float)py - 8f;
                        ds.DrawText(pos.NameJa, lx, ly, planetColor, boldFormat);
                        occupiedLabels.Add(new LabelRect(lx, ly, Math.Max(24f, pos.NameJa.Length * 14f), 18f));
                    }
                }
            }

            // 人工衛星レイヤー（既定 ON、太陽高度 -6°未満、仰角 10°以上、ISS 除外）
            if (options.ShowSatellites && satelliteEntries.Count > 0)
            {
                var satColor = palette.SatelliteColor;
                var visibleSats = TlePropagator.GetVisibleSatellites(
                    satelliteEntries, now.ToUnixTimeSeconds(), profile.Latitude, profile.Longitude);
                foreach (var sat in visibleSats)
                {
                    var (sx, sy) = StarCatalog.ProjectAltAz(sat.AltitudeDeg, sat.AzimuthDeg, cx, cy, radius);
                    float x = (float)sx, y = (float)sy;
                    const float d = 6.5f;
                    ds.DrawLine(x, y - d, x + d, y, satColor, 1.6f);
                    ds.DrawLine(x + d, y, x, y + d, satColor, 1.6f);
                    ds.DrawLine(x, y + d, x - d, y, satColor, 1.6f);
                    ds.DrawLine(x - d, y, x, y - d, satColor, 1.6f);
                    ds.FillCircle(x, y, 1.5f, satColor);
                    if (options.ShowSatelliteNames)
                    {
                        float lx = x + d + 5f;
                        float ly = y - 8f;
                        ds.DrawText(sat.Name, lx, ly, satColor, labelFormat);
                        occupiedLabels.Add(new LabelRect(lx, ly, Math.Max(24f, sat.Name.Length * 8f), 16f));
                    }
                }
            }

            // 飛行機レイヤー（既定 OFF）
            if (options.ShowAircraft)
            {
                var acColor = palette.AircraftColor;
                var projectedAircraft = new List<(AircraftInfo Info, float X, float Y)>(aircraftList.Count);
                foreach (var ac in aircraftList)
                {
                    var (ax, ay) = StarCatalog.ProjectAltAz(ac.ElevationDeg, ac.AzimuthDeg, cx, cy, radius);
                    float x = (float)ax, y = (float)ay;
                    projectedAircraft.Add((ac, x, y));
                    occupiedLabels.Add(new LabelRect(x - 11f, y - 11f, 22f, 22f));
                }

                foreach (var (ac, x, y) in projectedAircraft)
                {
                    DrawAircraftIcon(ds, x, y, ac.TrackDeg ?? ac.AzimuthDeg, acColor);
                }

                if (options.ShowAircraftNames)
                {
                    const float lineGap = 1.5f;
                    foreach (var (ac, x, y) in projectedAircraft)
                    {
                        var (primary, route) = AircraftFilter.FormatLabelLines(ac);
                        using var primaryLayout = new CanvasTextLayout(ds, primary, boldFormat, 240f, 40f);
                        float pW = (float)primaryLayout.LayoutBounds.Width;
                        float pH = (float)primaryLayout.LayoutBounds.Height;
                        float pLeft = (float)primaryLayout.LayoutBounds.X;
                        float pTop = (float)primaryLayout.LayoutBounds.Y;

                        if (route is not null)
                        {
                            using var routeLayout = new CanvasTextLayout(ds, route, routeFormat, 240f, 32f);
                            float rW = (float)routeLayout.LayoutBounds.Width;
                            float rH = (float)routeLayout.LayoutBounds.Height;
                            float rLeft = (float)routeLayout.LayoutBounds.X;
                            float rTop = (float)routeLayout.LayoutBounds.Y;

                            float totalW = Math.Max(pW, rW);
                            float totalH = pH + lineGap + rH;
                            var placed = StarLabelPlacer.PlaceNearPoint(
                                x, y, totalW, totalH, 13f, occupiedLabels, chartBounds, padding: 3f);
                            occupiedLabels.Add(placed);

                            DrawOutlinedTextLayout(ds, primaryLayout, placed.X - pLeft, placed.Y - pTop, acColor, outlineColor);
                            DrawOutlinedTextLayout(ds, routeLayout, placed.X - rLeft, placed.Y + pH + lineGap - rTop, acColor, outlineColor);
                        }
                        else
                        {
                            var placed = StarLabelPlacer.PlaceNearPoint(
                                x, y, pW, pH, 13f, occupiedLabels, chartBounds, padding: 3f);
                            occupiedLabels.Add(placed);

                            DrawOutlinedTextLayout(ds, primaryLayout, placed.X - pLeft, placed.Y - pTop, acColor, outlineColor);
                        }
                    }
                }
                if (aircraftFetchedAt.HasValue)
                {
                    string staleText = aircraftStale ? " 前回値" : string.Empty;
                    ds.DrawText($"AC {aircraftFetchedAt.Value:HH:mm}{staleText}", cx - radius, cy + radius + 10f, palette.Subtext, labelFormat);
                }
            }
        }
        catch
        {
            // 描画例外でアプリ全体を落とさない
        }
    }

    public static void DrawEclipticChart(
        CanvasDrawingSession ds,
        float width,
        float height,
        LocationProfile profile,
        DateTimeOffset now,
        StarChartDisplayOptions options,
        string? fontFamily,
        ThemePalette palette)
    {
        if (width <= 1f || height <= 1f) return;
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            double todayMidnight = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);
            var sunToday = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, todayMidnight);
            var sunTomorrow = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, todayMidnight + 1.0);

            var panels = new List<(string Title, double Jd)>();
            if (sunToday.SunsetJd.HasValue)
            {
                panels.Add(("日の入30分後", sunToday.SunsetJd.Value + 30.0 / 1440.0));
            }
            if (sunTomorrow.SunriseJd.HasValue)
            {
                panels.Add(("日の出30分前", sunTomorrow.SunriseJd.Value - 30.0 / 1440.0));
            }
            if (panels.Count == 0) return;

            float gap = 16f;
            float panelH = (height - gap * (panels.Count + 1)) / panels.Count;
            var titleFormat = new CanvasTextFormat { FontSize = 16f, FontFamily = font, FontWeight = Microsoft.UI.Text.FontWeights.Bold };
            var labelFormat = new CanvasTextFormat { FontSize = 12f, FontFamily = font };

            for (int pi = 0; pi < panels.Count; pi++)
            {
                var (title, jd) = panels[pi];
                float top = gap + pi * (panelH + gap);
                float headerH = 34f;
                float plotX = 48f;
                float plotW = Math.Max(100f, width - plotX - 24f);
                float plotY = top + headerH;
                float plotH = Math.Max(80f, panelH - headerH - 30f);

                var sun = AstronomyCalculator.GetSunPosition(jd);
                var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, profile.Latitude, profile.Longitude);
                double centerAz = sunH.AzimuthDeg;
                var localTime = AstronomyCalculator.JdToDateTimeOffset(jd).ToOffset(now.Offset);

                ds.DrawText($"{title}　{localTime:MM/dd HH:mm}（中心方位 {centerAz:F0}°・{profile.Label}）", 12f, top + 6f, palette.Foreground, titleFormat);
                ds.DrawLine(plotX, plotY + plotH, plotX + plotW, plotY + plotH, palette.Foreground, 2.0f);

                if (options.ShowGrid)
                {
                    for (int alt = 10; alt <= 50; alt += 10)
                    {
                        float y = plotY + plotH - alt / 50f * plotH;
                        ds.DrawLine(plotX, y, plotX + plotW, y, palette.Line, 1.0f);
                        ds.DrawText($"{alt}°", 8f, y - 8f, palette.Subtext, labelFormat);
                    }
                    for (int d = -60; d <= 60; d += 15)
                    {
                        float x = plotX + (d + 60) / 120f * plotW;
                        ds.DrawLine(x, plotY, x, plotY + plotH, palette.Line, 1.0f);
                    }
                }
                for (double az = Math.Ceiling((centerAz - 60) / 22.5) * 22.5; az <= centerAz + 60; az += 22.5)
                {
                    double d = ((az - centerAz + 540.0) % 360.0) - 180.0;
                    float x = plotX + (float)((d + 60.0) / 120.0 * plotW);
                    DrawCenteredText(ds, AstronomyCalculator.AzimuthNameJa((az + 360) % 360), x, plotY + plotH + 6f, labelFormat, palette.Subtext);
                }

                bool TryProject(double ra, double dec, out float x, out float y, out double alt)
                {
                    var h = AstronomyCalculator.EquatorialToHorizontal(ra, dec, jd, profile.Latitude, profile.Longitude);
                    double d = ((h.AzimuthDeg - centerAz + 540.0) % 360.0) - 180.0;
                    alt = h.AltitudeDeg;
                    if (d < -62 || d > 62 || alt < -3 || alt > 52)
                    {
                        x = y = 0;
                        return false;
                    }
                    x = plotX + (float)((d + 60.0) / 120.0 * plotW);
                    y = plotY + plotH - (float)(Math.Max(alt, 0.0) / 50.0 * plotH);
                    return true;
                }

                // 黄道線
                if (options.ShowEcliptic)
                {
                    Vector2? prevEcl = null;
                    for (int lam = 0; lam <= 360; lam += 2)
                    {
                        var pt = AstronomyCalculator.GetEclipticPoint(lam, jd);
                        if (TryProject(pt.RaDeg, pt.DecDeg, out float x, out float y, out _))
                        {
                            var cur = new Vector2(x, y);
                            if (prevEcl.HasValue)
                            {
                                ds.DrawLine(prevEcl.Value, cur, palette.Subtext, 2.0f);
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
                var proj = new Dictionary<int, (float X, float Y)>();
                for (int i = 0; i < catalog.Stars.Count; i++)
                {
                    var st = catalog.Stars[i];
                    if (TryProject(st.RaDeg, st.DecDeg, out float x, out float y, out _))
                    {
                        proj[i] = (x, y);
                    }
                }
                if (options.ShowLines)
                {
                    foreach (var seg in catalog.Segments)
                    {
                        if (proj.TryGetValue(seg.StartIndex, out var a) && proj.TryGetValue(seg.EndIndex, out var b))
                        {
                            ds.DrawLine(a.X, a.Y, b.X, b.Y, palette.Faint, 1.0f);
                        }
                    }
                }
                foreach (var (idx, p) in proj)
                {
                    float r = catalog.Stars[idx].Mag < 2 ? 2.5f : 1.5f;
                    ds.FillCircle(p.X, p.Y, r, palette.Foreground);
                }

                // 月
                var moon = AstronomyCalculator.GetMoonPosition(jd);
                if (TryProject(moon.RaDeg, moon.DecDeg, out float mx, out float my, out _))
                {
                    var phase = AstronomyCalculator.GetMoonPhase(jd);
                    MoonRenderer.Draw(ds, mx, my, 10f, phase.Illumination, phase.IsWaxing, palette);
                    if (options.ShowPlanetNames || options.ShowStarNames)
                    {
                        ds.DrawText("月", mx + 12f, my - 8f, palette.Foreground, labelFormat);
                    }
                }

                // 惑星
                if (options.ShowPlanets)
                {
                    var planetColor = palette.PlanetColor;
                    foreach (var key in AstronomyCalculator.PlanetKeys)
                    {
                        var pos = AstronomyCalculator.GetPlanetPosition(key, jd);
                        if (TryProject(pos.RaDeg, pos.DecDeg, out float x, out float y, out double alt) && alt > -1.0)
                        {
                            ds.FillCircle(x, y, 5f, planetColor);
                            if (options.ShowPlanetNames)
                            {
                                ds.DrawText(pos.NameJa, x + 7f, y - 16f, planetColor, labelFormat);
                            }
                        }
                    }
                }
            }
        }
        catch
        {
            // 無視
        }
    }

    public static void DrawSolarSystem(
        CanvasDrawingSession ds,
        float width,
        float height,
        DateTimeOffset now,
        StarChartDisplayOptions options,
        string? fontFamily,
        bool embedded,
        ThemePalette palette)
    {
        if (width <= 1f || height <= 1f) return;
        try
        {
            string font = string.IsNullOrWhiteSpace(fontFamily) ? AppSettings.DefaultFontFamily : fontFamily;
            double jd = AstronomyCalculator.JdFromDateTimeOffset(now);
            float cx = embedded ? width / 2f : width * 0.40f;
            float cy = height / 2f;
            float maxR = Math.Max(40f, Math.Min(height, embedded ? width : width * 0.72f) / 2f - 28f);
            float OrbitRadius(double au) => maxR * (float)Math.Sqrt(au / 30.1);

            var specs = palette.IsRedMode
                ? new (string Key, float Size, Color Color, bool Ring)[]
                {
                    ("mercury", 4f, Color.FromArgb(255, 175, 48, 38), false),
                    ("venus", 6f, Color.FromArgb(255, 225, 70, 56), false),
                    ("earth", 6.5f, Color.FromArgb(255, 245, 86, 70), false),
                    ("mars", 5.5f, Color.FromArgb(255, 210, 56, 44), false),
                    ("jupiter", 11f, Color.FromArgb(255, 235, 76, 60), false),
                    ("saturn", 9.5f, Color.FromArgb(255, 200, 62, 50), true),
                    ("uranus", 7.5f, Color.FromArgb(255, 165, 46, 36), false),
                    ("neptune", 7.5f, Color.FromArgb(255, 145, 40, 32), false),
                }
                : new (string Key, float Size, Color Color, bool Ring)[]
                {
                    ("mercury", 4f, Color.FromArgb(255, 190, 190, 190), false),
                    ("venus", 6f, Color.FromArgb(255, 240, 215, 160), false),
                    ("earth", 6.5f, Color.FromArgb(255, 100, 175, 255), false),
                    ("mars", 5.5f, Color.FromArgb(255, 235, 120, 95), false),
                    ("jupiter", 11f, Color.FromArgb(255, 220, 185, 145), false),
                    ("saturn", 9.5f, Color.FromArgb(255, 235, 215, 160), true),
                    ("uranus", 7.5f, Color.FromArgb(255, 150, 220, 230), false),
                    ("neptune", 7.5f, Color.FromArgb(255, 110, 145, 240), false),
                };

            var labelFormat = new CanvasTextFormat { FontSize = 13f, FontFamily = font };
            var titleFormat = new CanvasTextFormat { FontSize = 14f, FontFamily = font, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };

            var positions = new List<(string Name, double R, double Lon, float Size, Color Color, bool Ring)>();
            foreach (var sp in specs)
            {
                var pos = AstronomyCalculator.GetHeliocentric(sp.Key, jd);
                if (options.ShowGrid)
                {
                    ds.DrawCircle(cx, cy, OrbitRadius(pos.SemiMajorAxisAu), palette.Line, 1.0f);
                }
                positions.Add((pos.NameJa, pos.R, pos.LonDeg, sp.Size, sp.Color, sp.Ring));
            }

            // 太陽
            ds.FillCircle(cx, cy, 12f, palette.SunColor);
            if (options.ShowPlanetNames)
            {
                DrawCenteredText(ds, "太陽", cx, cy + 14f, labelFormat, palette.Foreground);
            }

            float infoX = width * 0.78f;
            float listY = 30f;
            if (!embedded)
            {
                ds.DrawText($"{now:yyyy/MM/dd}", infoX, listY, palette.Subtext, labelFormat);
                listY += 28f;
            }

            foreach (var p in positions)
            {
                float rp = OrbitRadius(p.R);
                double rad = p.Lon * Math.PI / 180.0;
                float x = cx + rp * (float)Math.Cos(rad);
                float y = cy - rp * (float)Math.Sin(rad);
                if (options.ShowPlanets)
                {
                    ds.FillCircle(x, y, p.Size, p.Color);
                    if (p.Ring)
                    {
                        ds.DrawEllipse(x, y, p.Size * 1.9f, p.Size * 0.55f, p.Color, 1.6f);
                    }
                    if (options.ShowPlanetNames)
                    {
                        ds.DrawText(p.Name, x + p.Size + 5f, y - 8f, palette.Foreground, labelFormat);
                    }
                }
                if (!embedded)
                {
                    ds.DrawText(p.Name, infoX, listY, palette.Foreground, titleFormat);
                    ds.DrawText($"{p.R:F2} AU", infoX + 74f, listY, palette.Subtext, labelFormat);
                    listY += 28f;
                }
            }

            if (!embedded)
            {
                ds.DrawText("軌道半径は √a 比例", infoX, listY + 12f, palette.Faint, labelFormat);
            }
        }
        catch
        {
            // 無視
        }
    }

    private static void DrawAircraftIcon(CanvasDrawingSession ds, float x, float y, double trackDeg, Color color)
    {
        // 天球投影（北上・東左）に合わせて進行方向へ回転させる
        double trk = trackDeg * Math.PI / 180.0;
        float vx = (float)(-Math.Sin(trk));
        float vy = (float)(-Math.Cos(trk));
        float px = -vy;
        float py = vx;

        Vector2 Pt(float forward, float side) => new(x + vx * forward + px * side, y + vy * forward + py * side);

        var points = new[]
        {
            Pt(11.0f, 0.0f),    // 機首先端
            Pt(8.0f, 1.5f),     // 機首右肩
            Pt(2.8f, 1.7f),     // 主翼付け根（前・右）
            Pt(-2.2f, 10.5f),   // 右主翼先端（前縁）
            Pt(-4.2f, 10.2f),   // 右主翼先端（後縁）
            Pt(-1.4f, 1.6f),    // 主翼付け根（後・右）
            Pt(-6.5f, 1.1f),    // 水平尾翼付け根（前・右）
            Pt(-9.0f, 4.4f),    // 右水平尾翼先端（前縁）
            Pt(-10.2f, 4.0f),   // 右水平尾翼先端（後縁）
            Pt(-8.6f, 0.8f),    // 水平尾翼付け根（後・右）
            Pt(-10.4f, 0.0f),   // 尾端
            Pt(-8.6f, -0.8f),   // 水平尾翼付け根（後・左）
            Pt(-10.2f, -4.0f),  // 左水平尾翼先端（後縁）
            Pt(-9.0f, -4.4f),   // 左水平尾翼先端（前縁）
            Pt(-6.5f, -1.1f),   // 水平尾翼付け根（前・左）
            Pt(-1.4f, -1.6f),   // 主翼付け根（後・左）
            Pt(-4.2f, -10.2f),  // 左主翼先端（後縁）
            Pt(-2.2f, -10.5f),  // 左主翼先端（前縁）
            Pt(2.8f, -1.7f),    // 主翼付け根（前・左）
            Pt(8.0f, -1.5f),    // 機首左肩
        };

        using var geometry = CanvasGeometry.CreatePolygon(ds, points);
        ds.FillGeometry(geometry, color);
    }

    private static Color GetLabelOutlineColor(ThemePalette palette)
    {
        if (!palette.IsRedMode && palette.Background.R > 128)
        {
            return Color.FromArgb(245, 255, 255, 255);
        }
        return Color.FromArgb(245, palette.Background.R, palette.Background.G, palette.Background.B);
    }

    private static void DrawOutlinedTextLayout(
        CanvasDrawingSession ds,
        CanvasTextLayout layout,
        float x,
        float y,
        Color fillColor,
        Color outlineColor,
        float outlineRadius = 1.6f)
    {
        try
        {
            using var geometry = CanvasGeometry.CreateText(layout);
            using var strokeStyle = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
            ds.DrawGeometry(geometry, x, y, outlineColor, outlineRadius * 2f, strokeStyle);
            ds.FillGeometry(geometry, x, y, fillColor);
        }
        catch
        {
            float r = outlineRadius;
            ds.DrawTextLayout(layout, x - r, y, outlineColor);
            ds.DrawTextLayout(layout, x + r, y, outlineColor);
            ds.DrawTextLayout(layout, x, y - r, outlineColor);
            ds.DrawTextLayout(layout, x, y + r, outlineColor);
            ds.DrawTextLayout(layout, x - r, y - r, outlineColor);
            ds.DrawTextLayout(layout, x + r, y - r, outlineColor);
            ds.DrawTextLayout(layout, x - r, y + r, outlineColor);
            ds.DrawTextLayout(layout, x + r, y + r, outlineColor);
            ds.DrawTextLayout(layout, x, y, fillColor);
        }
    }

    private static void DrawCenteredText(CanvasDrawingSession ds, string text, float cx, float y, CanvasTextFormat format, Color color)
    {
        using var layout = new CanvasTextLayout(ds, text, format, 200f, 40f);
        float w = (float)layout.LayoutBounds.Width;
        ds.DrawTextLayout(layout, cx - w / 2f, y, color);
    }
}
