using System.Globalization;

namespace AstroFrame.Core.Astronomy;

public sealed record TleElements(
    double EpochUnixSeconds,
    double InclinationRad,
    double RaanRad,
    double Eccentricity,
    double ArgPerigeeRad,
    double MeanAnomalyRad,
    double MeanMotionRadPerSec,
    double SemiMajorAxisKm);

public sealed record SatelliteEntry(string Name, int NoradId, TleElements Elements);

public readonly record struct EciPosition(double X, double Y, double Z, double R);

public readonly record struct TopocentricAltAz(double AltitudeDeg, double AzimuthDeg, double RangeKm);

public sealed record VisibleSatellite(
    string Name,
    int NoradId,
    double AltitudeDeg,
    double AzimuthDeg,
    double RangeKm);

public sealed record IssPass(
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    double MaxAltitudeDeg,
    IReadOnlyList<TopocentricAltAz> Path);

/// <summary>
/// TLE（CelesTrak）を Kepler＋J2 永年項で近似伝播する計算器。
/// 【重要】SGP4 ではないため、新しい TLE でも数分程度、古い TLE ではさらに誤差が増える。
/// Kindle 版 astroframe_iss.lua / astroframe_satellites.lua / main.lua _iss_pass の移植。
/// </summary>
public static class TlePropagator
{
    public const string IssTleUrl = "https://celestrak.org/NORAD/elements/gp.php?CATNR=25544&FORMAT=TLE";
    public const string VisualSatellitesTleUrl = "https://celestrak.org/NORAD/elements/gp.php?GROUP=visual&FORMAT=TLE";
    public const int CacheIntervalSeconds = 43200; // 12時間
    public const int IssNoradId = 25544;
    public const double SatelliteMinElevationDeg = 10.0;
    public const int SatelliteMaxCount = 5;

    private const double Mu = 398600.8; // km^3/s^2
    private const double EarthRadiusKm = 6378.137;
    private const double J2 = 1.08262668e-3;

    public static TleElements? ParseTle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string? line1 = null, line2 = null;
        foreach (var raw in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.StartsWith("1 ", StringComparison.Ordinal)) line1 = raw;
            else if (raw.StartsWith("2 ", StringComparison.Ordinal)) line2 = raw;
        }
        if (line1 is null || line2 is null || line1.Length < 32 || line2.Length < 63) return null;

        if (!TryDouble(line1.AsSpan(18, 2), out double epochYear)
            || !TryDouble(line1.AsSpan(20, 12), out double epochDay)
            || !TryDouble(line2.AsSpan(8, 8), out double incl)
            || !TryDouble(line2.AsSpan(17, 8), out double raan)
            || !TryDouble("0." + line2.Substring(26, 7).Trim(), out double ecc)
            || !TryDouble(line2.AsSpan(34, 8), out double argp)
            || !TryDouble(line2.AsSpan(43, 8), out double ma)
            || !TryDouble(line2.AsSpan(52, 11), out double mm))
        {
            return null;
        }

        int year = epochYear < 57 ? 2000 + (int)epochYear : 1900 + (int)epochYear;
        var jan1Utc = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        double epochUnix = jan1Utc.ToUnixTimeSeconds() + (epochDay - 1.0) * 86400.0;
        double n = mm * 2.0 * Math.PI / 86400.0;
        if (n <= 0) return null;
        double a = Math.Pow(Mu / (n * n), 1.0 / 3.0);

        return new TleElements(
            epochUnix,
            incl * Math.PI / 180.0,
            raan * Math.PI / 180.0,
            ecc,
            argp * Math.PI / 180.0,
            ma * Math.PI / 180.0,
            n,
            a);
    }

    public static IReadOnlyList<SatelliteEntry> ParseGroup(string? text, bool excludeIss = true)
    {
        var entries = new List<SatelliteEntry>();
        if (string.IsNullOrWhiteSpace(text)) return entries;

        string? name = null;
        string? line1 = null;
        foreach (var raw in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.StartsWith("1 ", StringComparison.Ordinal))
            {
                line1 = raw;
            }
            else if (raw.StartsWith("2 ", StringComparison.Ordinal))
            {
                if (line1 is not null && line1.Length >= 7)
                {
                    if (int.TryParse(line1.AsSpan(2, 5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int norad)
                        && (!excludeIss || norad != IssNoradId))
                    {
                        var tle = ParseTle(line1 + "\n" + raw);
                        if (tle is not null)
                        {
                            entries.Add(new SatelliteEntry(name ?? $"NORAD {norad}", norad, tle));
                        }
                    }
                }
                name = null;
                line1 = null;
            }
            else
            {
                string trimmed = raw.StartsWith("0 ", StringComparison.Ordinal) ? raw[2..].Trim() : raw.Trim();
                name = string.IsNullOrEmpty(trimmed) ? null : trimmed;
                line1 = null;
            }
        }
        return entries;
    }

    /// <summary>
    /// 指定 Unix 時刻（UTC）における ECI 座標（km）を Kepler＋J2 永年項で近似計算する。
    /// </summary>
    public static EciPosition PropagateEci(TleElements tle, double unixSeconds)
    {
        double dt = unixSeconds - tle.EpochUnixSeconds;
        double a = tle.SemiMajorAxisKm;
        double e = tle.Eccentricity;
        double i = tle.InclinationRad;
        double p = a * (1.0 - e * e);
        double factor = -1.5 * J2 * Math.Pow(EarthRadiusKm / p, 2) * tle.MeanMotionRadPerSec;

        double raan = tle.RaanRad + factor * Math.Cos(i) * dt;
        double argp = tle.ArgPerigeeRad + factor * (2.5 * Math.Pow(Math.Sin(i), 2) - 2.0) * dt;
        double ma = tle.MeanAnomalyRad + tle.MeanMotionRadPerSec * dt
            + factor * Math.Sqrt(1.0 - e * e) * (1.5 * Math.Pow(Math.Sin(i), 2) - 1.0) * dt;

        double ea = ma;
        for (int iter = 0; iter < 8; iter++)
        {
            ea -= (ea - e * Math.Sin(ea) - ma) / (1.0 - e * Math.Cos(ea));
        }

        double nu = Math.Atan2(Math.Sqrt(1.0 - e * e) * Math.Sin(ea), Math.Cos(ea) - e);
        double r = a * (1.0 - e * Math.Cos(ea));
        double u = argp + nu;
        double cw = Math.Cos(raan), sw = Math.Sin(raan);
        double ci = Math.Cos(i), si = Math.Sin(i);
        double cu = Math.Cos(u), su = Math.Sin(u);
        return new EciPosition(
            r * (cw * cu - sw * su * ci),
            r * (sw * cu + cw * su * ci),
            r * su * si,
            r);
    }

    public static TopocentricAltAz ToAltAz(EciPosition pos, double unixSeconds, double latDeg, double lonDeg)
    {
        double jd = AstronomyCalculator.JdFromUnix(unixSeconds);
        double g = AstronomyCalculator.Gmst(jd) * Math.PI / 180.0;
        double lat = latDeg * Math.PI / 180.0;
        double lon = lonDeg * Math.PI / 180.0;
        double theta = g + lon;

        double ox = EarthRadiusKm * Math.Cos(lat) * Math.Cos(theta);
        double oy = EarthRadiusKm * Math.Cos(lat) * Math.Sin(theta);
        double oz = EarthRadiusKm * Math.Sin(lat);
        double dx = pos.X - ox, dy = pos.Y - oy, dz = pos.Z - oz;
        double range = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (range < 1e-6) return new TopocentricAltAz(90, 0, 0);

        double south = Math.Sin(lat) * Math.Cos(theta) * dx
            + Math.Sin(lat) * Math.Sin(theta) * dy
            - Math.Cos(lat) * dz;
        double east = -Math.Sin(theta) * dx + Math.Cos(theta) * dy;
        double up = Math.Cos(lat) * Math.Cos(theta) * dx
            + Math.Cos(lat) * Math.Sin(theta) * dy
            + Math.Sin(lat) * dz;

        double alt = Math.Asin(Math.Clamp(up / range, -1.0, 1.0)) * 180.0 / Math.PI;
        double az = AstronomyCalculator.Norm360(Math.Atan2(east, -south) * 180.0 / Math.PI);
        return new TopocentricAltAz(alt, az, range);
    }

    public static bool IsSunlit(EciPosition pos, (double X, double Y, double Z) sunEciUnit)
    {
        double dot = pos.X * sunEciUnit.X + pos.Y * sunEciUnit.Y + pos.Z * sunEciUnit.Z;
        if (dot > 0) return true;
        double perp2 = pos.R * pos.R - dot * dot;
        return perp2 > EarthRadiusKm * EarthRadiusKm;
    }

    public static (double X, double Y, double Z) SunEciUnitVector(SunPosition sun)
    {
        double ra = sun.RaDeg * Math.PI / 180.0;
        double dec = sun.DecDeg * Math.PI / 180.0;
        return (Math.Cos(dec) * Math.Cos(ra), Math.Cos(dec) * Math.Sin(ra), Math.Sin(dec));
    }

    /// <summary>
    /// 太陽高度が -6° 未満のときに日照下で仰角 10° 以上の明るい人工衛星を最大 5 機返す（高度の高い順）。
    /// </summary>
    public static IReadOnlyList<VisibleSatellite> GetVisibleSatellites(
        IReadOnlyList<SatelliteEntry> entries,
        double unixSeconds,
        double latDeg,
        double lonDeg,
        double minElevationDeg = SatelliteMinElevationDeg,
        int maxCount = SatelliteMaxCount)
    {
        double jd = AstronomyCalculator.JdFromUnix(unixSeconds);
        var sun = AstronomyCalculator.GetSunPosition(jd);
        var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, latDeg, lonDeg);
        if (sunH.AltitudeDeg >= -6.0)
        {
            return Array.Empty<VisibleSatellite>();
        }

        var sunUnit = SunEciUnitVector(sun);
        var visible = new List<VisibleSatellite>();
        foreach (var entry in entries)
        {
            var pos = PropagateEci(entry.Elements, unixSeconds);
            var aa = ToAltAz(pos, unixSeconds, latDeg, lonDeg);
            if (aa.AltitudeDeg >= minElevationDeg && IsSunlit(pos, sunUnit))
            {
                visible.Add(new VisibleSatellite(entry.Name, entry.NoradId, aa.AltitudeDeg, aa.AzimuthDeg, aa.RangeKm));
            }
        }

        visible.Sort((a, b) => b.AltitudeDeg.CompareTo(a.AltitudeDeg));
        if (visible.Count > maxCount)
        {
            visible.RemoveRange(maxCount, visible.Count - maxCount);
        }
        return visible;
    }

    /// <summary>
    /// 現在時刻から 36 時間以内の次回 ISS 可視通過（日照下・太陽高度 -6° 未満・最大高度 10° 以上）を探索する。
    /// </summary>
    public static IssPass? FindNextIssPass(
        TleElements tle,
        DateTimeOffset now,
        double latDeg,
        double lonDeg,
        int horizonHours = 36,
        double minMaxAltitudeDeg = 10.0)
    {
        long startUnix = now.ToUnixTimeSeconds();
        startUnix -= startUnix % 30;
        long endUnix = startUnix + horizonHours * 3600L;

        DateTimeOffset? passStart = null;
        DateTimeOffset passEnd = default;
        double maxAlt = 0;
        List<TopocentricAltAz>? path = null;

        for (long t = startUnix; t < endUnix; t += 30)
        {
            var pos = PropagateEci(tle, t);
            var aa = ToAltAz(pos, t, latDeg, lonDeg);
            bool visible = false;
            if (aa.AltitudeDeg > 0)
            {
                double jd = AstronomyCalculator.JdFromUnix(t);
                var sun = AstronomyCalculator.GetSunPosition(jd);
                var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, latDeg, lonDeg);
                if (sunH.AltitudeDeg < -6.0)
                {
                    visible = IsSunlit(pos, SunEciUnitVector(sun));
                }
            }

            if (visible)
            {
                var dto = DateTimeOffset.FromUnixTimeSeconds(t).ToOffset(now.Offset);
                if (passStart is null)
                {
                    passStart = dto;
                    maxAlt = 0;
                    path = new List<TopocentricAltAz>();
                }
                passEnd = dto;
                if (aa.AltitudeDeg > maxAlt) maxAlt = aa.AltitudeDeg;
                path!.Add(aa);
            }
            else if (passStart is not null)
            {
                if (maxAlt >= minMaxAltitudeDeg)
                {
                    return new IssPass(passStart.Value, passEnd, maxAlt, path!);
                }
                passStart = null;
                path = null;
            }
        }

        if (passStart is not null && maxAlt >= minMaxAltitudeDeg && path is not null)
        {
            return new IssPass(passStart.Value, passEnd, maxAlt, path);
        }
        return null;
    }

    private static bool TryDouble(ReadOnlySpan<char> span, out double value) =>
        double.TryParse(span.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool TryDouble(string str, out double value) =>
        double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
