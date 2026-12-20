namespace AstroFrame.Core.Astronomy;

public readonly record struct EclipticPoint(double RaDeg, double DecDeg);

public readonly record struct SunPosition(double RaDeg, double DecDeg, double EclipticLonDeg, double DistanceAu);

public readonly record struct MoonPosition(double RaDeg, double DecDeg, double EclipticLonDeg, double EclipticLatDeg, double DistanceKm);

public sealed record MoonPhaseInfo(
    double AgeDays,
    double Illumination,
    double PhaseAngleDeg,
    double ElongationDeg,
    string PhaseNameJa,
    bool IsWaxing);

public sealed record PlanetPosition(
    string Key,
    string NameJa,
    double RaDeg,
    double DecDeg,
    double DistanceAu,
    double ElongationDeg,
    double PhaseAngleDeg,
    double Magnitude);

public sealed record HeliocentricPosition(
    string Key,
    string NameJa,
    double X,
    double Y,
    double Z,
    double R,
    double LonDeg,
    double SemiMajorAxisAu);

public readonly record struct HorizontalCoord(double AltitudeDeg, double AzimuthDeg);

public readonly record struct CrossingEvent(double Jd, string Kind);

public readonly record struct CulminationEvent(double Jd, double AltitudeDeg);

public sealed record SunEvents(
    double? SunriseJd,
    double? SunsetJd,
    double? CivilDawnJd,
    double? CivilDuskJd,
    double? NauticalDawnJd,
    double? NauticalDuskJd,
    double? AstronomicalDawnJd,
    double? AstronomicalDuskJd,
    CulminationEvent Transit);

public sealed record MoonEvents(
    double? MoonriseJd,
    double? MoonsetJd,
    CulminationEvent Transit);

public sealed record SolarTermInfo(string Current, string NextName, double? NextJd);

public sealed record LunisolarDate(int Month, int Day, bool IsLeapMonth)
{
    public string FormatJa() => IsLeapMonth ? $"閏{Month}月{Day}日" : $"{Month}月{Day}日";
}

/// <summary>
/// 天文計算コア。Kindle 版 astroframe_astronomy.lua（元は Astro_Observing_MCP）からの移植。
/// Meeus 低精度式および JPL 近似ケプラー要素（Standish 1992）に基づく。
/// 観望支援用の精度: 太陽約 0.01°、月約 0.3°、惑星数分角〜0.1°、出没・薄明は数分程度。
/// ΔT・章動・大気差・月視差の補正は行わない。
/// </summary>
public static class AstronomyCalculator
{
    public const double SynodicMonth = 29.530588853;
    public const double NewMoonJd = 2451550.1; // 2000-01-06 18:14 UTC
    private const double AuKm = 149597870.7;

    private static readonly string[] MoonPhaseNames =
    {
        "新月", "三日月", "上弦", "上弦過ぎの月",
        "満月", "満月過ぎの月", "下弦", "有明月",
    };

    private static readonly string[] AzimuthNamesJa =
    {
        "北", "北北東", "北東", "東北東", "東", "東南東", "南東", "南南東",
        "南", "南南西", "南西", "西南西", "西", "西北西", "北西", "北北西",
    };

    public static IReadOnlyList<string> SolarTerms { get; } = new[]
    {
        "春分", "清明", "穀雨", "立夏", "小満", "芒種", "夏至", "小暑",
        "大暑", "立秋", "処暑", "白露", "秋分", "寒露", "霜降", "立冬",
        "小雪", "大雪", "冬至", "小寒", "大寒", "立春", "雨水", "啓蟄",
    };

    public static IReadOnlyList<string> PlanetKeys { get; } = new[]
    {
        "mercury", "venus", "mars", "jupiter", "saturn", "uranus", "neptune",
    };

    public static string GetPlanetNameJa(string key) => key switch
    {
        "mercury" => "水星",
        "venus" => "金星",
        "earth" => "地球",
        "mars" => "火星",
        "jupiter" => "木星",
        "saturn" => "土星",
        "uranus" => "天王星",
        "neptune" => "海王星",
        _ => key,
    };

    private sealed record PlanetElement(
        string Ja,
        double A, double E, double I, double L, double Lp, double Om,
        double Da, double De, double Di, double Dl, double Dlp, double Dom,
        double[]? Extra = null);

    private static readonly Dictionary<string, PlanetElement> PlanetElements = new()
    {
        ["mercury"] = new("水星", 0.38709927, 0.20563593, 7.00497902, 252.25032350, 77.45779628, 48.33076593,
            0.00000037, 0.00001906, -0.00594749, 149472.67411175, 0.16047689, -0.12534081),
        ["venus"] = new("金星", 0.72333566, 0.00677672, 3.39467605, 181.97909950, 131.60246718, 76.67984255,
            0.00000390, -0.00004107, -0.00078890, 58517.81538729, 0.00268329, -0.27769418),
        ["earth"] = new("地球", 1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0,
            0.00000562, -0.00004392, -0.01294668, 35999.37244981, 0.32327364, 0.0),
        ["mars"] = new("火星", 1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891,
            0.00001847, 0.00007882, -0.00813131, 19140.30268499, 0.44441088, -0.29257343),
        ["jupiter"] = new("木星", 5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909,
            -0.00011607, -0.00013253, -0.00183714, 3034.74612775, 0.21252668, 0.20469106,
            new[] { -0.00012452, 0.06064060, -0.35635438, 38.35125000 }),
        ["saturn"] = new("土星", 9.53667594, 0.05386179, 2.48599187, 49.95424423, 92.59887831, 113.66242448,
            -0.00125060, -0.00050991, 0.00193609, 1222.49362201, -0.41897216, -0.28867794,
            new[] { 0.00025899, -0.13434469, 0.87320147, 38.35125000 }),
        ["uranus"] = new("天王星", 19.18916464, 0.04725744, 0.77263783, 313.23810451, 170.95427630, 74.01692503,
            -0.00196176, -0.00004397, -0.00242939, 428.48202785, 0.40805281, 0.04240589,
            new[] { -0.00058331, -0.97731848, 0.17689245, 7.67025000 }),
        ["neptune"] = new("海王星", 30.06992276, 0.00859048, 1.77004347, -55.12002969, 44.96476227, 131.78422574,
            0.00026291, 0.00005105, 0.00035372, 218.45945325, -0.32241464, -0.00508664,
            new[] { -0.00041348, 0.68346318, -0.10162547, 7.67025000 }),
    };

    public static double Norm360(double x)
    {
        double r = x % 360.0;
        if (r < 0) r += 360.0;
        return r;
    }

    public static double Norm180(double x)
    {
        double r = Norm360(x);
        if (r > 180.0) r -= 360.0;
        return r;
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;
    private static double ToDeg(double rad) => rad * 180.0 / Math.PI;
    private static double SinD(double deg) => Math.Sin(ToRad(deg));
    private static double CosD(double deg) => Math.Cos(ToRad(deg));

    public static double JdFromUnix(double unixSeconds) => unixSeconds / 86400.0 + 2440587.5;
    public static double JdFromDateTimeOffset(DateTimeOffset dt) => JdFromUnix(dt.ToUnixTimeMilliseconds() / 1000.0);
    public static double JdToUnix(double jd) => (jd - 2440587.5) * 86400.0;

    public static DateTimeOffset JdToDateTimeOffset(double jd)
    {
        long ms = (long)Math.Round(JdToUnix(jd) * 1000.0);
        return DateTimeOffset.FromUnixTimeMilliseconds(ms);
    }

    private static double JulianCenturies(double jd) => (jd - 2451545.0) / 36525.0;

    public static double Gmst(double jd)
    {
        double t = JulianCenturies(jd);
        double theta = 280.46061837
            + 360.98564736629 * (jd - 2451545.0)
            + 0.000387933 * t * t
            - (t * t * t) / 38710000.0;
        return Norm360(theta);
    }

    public static double Lst(double jd, double lonDeg) => Norm360(Gmst(jd) + lonDeg);

    private static double MeanObliquity(double jd)
    {
        double t = JulianCenturies(jd);
        return 23.0 + (26.0 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60.0) / 60.0;
    }

    private static (double RaDeg, double DecDeg) EclipticToEquatorial(double lambdaDeg, double betaDeg, double jd)
    {
        double eps = MeanObliquity(jd);
        double ra = ToDeg(Math.Atan2(
            SinD(lambdaDeg) * CosD(eps) - Math.Tan(ToRad(betaDeg)) * SinD(eps),
            CosD(lambdaDeg)));
        double dec = ToDeg(Math.Asin(Math.Clamp(
            SinD(betaDeg) * CosD(eps) + CosD(betaDeg) * SinD(eps) * SinD(lambdaDeg), -1.0, 1.0)));
        return (Norm360(ra), dec);
    }

    public static EclipticPoint GetEclipticPoint(double lambdaDeg, double jd)
    {
        var (ra, dec) = EclipticToEquatorial(Norm360(lambdaDeg), 0.0, jd);
        return new EclipticPoint(ra, dec);
    }

    public static SunPosition GetSunPosition(double jd)
    {
        double n = jd - 2451545.0;
        double l = Norm360(280.460 + 0.9856474 * n);
        double g = Norm360(357.528 + 0.9856003 * n);
        double lambda = Norm360(l + 1.915 * SinD(g) + 0.020 * SinD(2 * g));
        double r = 1.00014 - 0.01671 * CosD(g) - 0.00014 * CosD(2 * g);
        var (ra, dec) = EclipticToEquatorial(lambda, 0.0, jd);
        return new SunPosition(ra, dec, lambda, r);
    }

    public static MoonPosition GetMoonPosition(double jd)
    {
        double t = JulianCenturies(jd);
        double lp = Norm360(218.3165 + 481267.8813 * t);
        double d = Norm360(297.8502 + 445267.1115 * t);
        double m = Norm360(357.5291 + 35999.0503 * t);
        double mp = Norm360(134.9634 + 477198.8676 * t);
        double f = Norm360(93.2721 + 483202.0175 * t);

        double lambda = lp
            + 6.289 * SinD(mp)
            + 1.274 * SinD(2 * d - mp)
            + 0.658 * SinD(2 * d)
            + 0.214 * SinD(2 * mp)
            - 0.186 * SinD(m)
            - 0.114 * SinD(2 * f);
        double beta = 5.128 * SinD(f)
            + 0.281 * SinD(mp + f)
            + 0.278 * SinD(mp - f)
            + 0.173 * SinD(2 * d - f);
        double dist = 385001.0
            - 20905.0 * CosD(mp)
            - 3699.0 * CosD(2 * d - mp)
            - 2956.0 * CosD(2 * d)
            - 570.0 * CosD(2 * mp);

        var (ra, dec) = EclipticToEquatorial(Norm360(lambda), beta, jd);
        return new MoonPosition(ra, dec, Norm360(lambda), beta, dist);
    }

    public static MoonPhaseInfo GetMoonPhase(double jd)
    {
        double age = (jd - NewMoonJd) % SynodicMonth;
        if (age < 0) age += SynodicMonth;
        var sun = GetSunPosition(jd);
        var moon = GetMoonPosition(jd);
        double elong = Norm180(moon.EclipticLonDeg - sun.EclipticLonDeg);
        double phaseAngle = ToDeg(Math.Atan2(
            sun.DistanceAu * SinD(Math.Abs(elong)),
            moon.DistanceKm / AuKm - sun.DistanceAu * CosD(elong)));
        double illum = (1.0 + Math.Cos(ToRad(phaseAngle))) / 2.0;
        int idx = (int)Math.Floor(((age / SynodicMonth * 8.0 + 0.5) % 8.0 + 8.0) % 8.0);
        idx = Math.Clamp(idx, 0, MoonPhaseNames.Length - 1);
        return new MoonPhaseInfo(age, illum, phaseAngle, elong, MoonPhaseNames[idx], elong >= 0);
    }

    private static (double X, double Y, double Z) HeliocentricXyz(string planetKey, double jd)
    {
        var el = PlanetElements[planetKey];
        double t = JulianCenturies(jd);
        double a = el.A + el.Da * t;
        double e = el.E + el.De * t;
        double inc = el.I + el.Di * t;
        double l = Norm360(el.L + el.Dl * t);
        double lp = el.Lp + el.Dlp * t;
        double om = el.Om + el.Dom * t;
        if (el.Extra is { Length: 4 } ex)
        {
            l = Norm360(l + ex[0] * t * t + ex[1] * CosD(ex[3] * t) + ex[2] * SinD(ex[3] * t));
        }
        double w = Norm360(lp - om);
        double mAnom = Norm180(l - lp);

        double mRad = ToRad(mAnom);
        double eRad = mRad + e * Math.Sin(mRad) * (1.0 + e * Math.Cos(mRad));
        for (int iter = 0; iter < 8; iter++)
        {
            eRad -= (eRad - e * Math.Sin(eRad) - mRad) / (1.0 - e * Math.Cos(eRad));
        }
        double xp = a * (Math.Cos(eRad) - e);
        double yp = a * (Math.Sqrt(1.0 - e * e) * Math.Sin(eRad));

        double cw = CosD(w), sw = SinD(w);
        double co = CosD(om), so = SinD(om);
        double ci = CosD(inc), si = SinD(inc);
        double x = (cw * co - sw * so * ci) * xp + (-sw * co - cw * so * ci) * yp;
        double y = (cw * so + sw * co * ci) * xp + (-sw * so + cw * co * ci) * yp;
        double z = (sw * si) * xp + (cw * si) * yp;
        return (x, y, z);
    }

    public static PlanetPosition GetPlanetPosition(string planetKey, double jd)
    {
        if (!PlanetElements.TryGetValue(planetKey, out var el) || planetKey == "earth")
        {
            throw new ArgumentException($"未対応の惑星キーです: {planetKey}", nameof(planetKey));
        }
        var (px, py, pz) = HeliocentricXyz(planetKey, jd);
        var (ex, ey, ez) = HeliocentricXyz("earth", jd);
        double gx = px - ex, gy = py - ey, gz = pz - ez;
        double dist = Math.Sqrt(gx * gx + gy * gy + gz * gz);
        double rHelio = Math.Sqrt(px * px + py * py + pz * pz);
        double rEarth = Math.Sqrt(ex * ex + ey * ey + ez * ez);

        double lambda = Norm360(ToDeg(Math.Atan2(gy, gx)));
        double beta = ToDeg(Math.Asin(Math.Clamp(gz / dist, -1.0, 1.0)));
        var (ra, dec) = EclipticToEquatorial(lambda, beta, jd);

        double cosI = Math.Clamp((rHelio * rHelio + dist * dist - rEarth * rEarth) / (2.0 * rHelio * dist), -1.0, 1.0);
        double phaseAngle = ToDeg(Math.Acos(cosI));
        var sun = GetSunPosition(jd);
        double elong = Norm180(lambda - sun.EclipticLonDeg);

        double log = 5.0 * Math.Log10(Math.Max(rHelio * dist, 1e-9));
        double i = phaseAngle;
        double mag = planetKey switch
        {
            "mercury" => -0.42 + log + 0.0380 * i - 0.000273 * i * i + 0.000002 * i * i * i,
            "venus" => -4.40 + log + 0.0009 * i + 0.000239 * i * i - 0.00000065 * i * i * i,
            "mars" => -1.52 + log + 0.016 * i,
            "jupiter" => -9.40 + log + 0.005 * i,
            "saturn" => -8.88 + log + 0.044 * i, // 環の傾き補正なし
            "uranus" => -7.19 + log,
            _ => -6.87 + log,
        };

        return new PlanetPosition(planetKey, el.Ja, ra, dec, dist, elong, phaseAngle, mag);
    }

    public static HeliocentricPosition GetHeliocentric(string planetKey, double jd)
    {
        if (!PlanetElements.TryGetValue(planetKey, out var el))
        {
            throw new ArgumentException($"未対応の惑星キーです: {planetKey}", nameof(planetKey));
        }
        var (x, y, z) = HeliocentricXyz(planetKey, jd);
        return new HeliocentricPosition(
            planetKey, el.Ja, x, y, z,
            Math.Sqrt(x * x + y * y + z * z),
            Norm360(ToDeg(Math.Atan2(y, x))),
            el.A);
    }

    public static HorizontalCoord EquatorialToHorizontal(double raDeg, double decDeg, double jd, double latDeg, double lonDeg)
    {
        double ha = Norm180(Lst(jd, lonDeg) - raDeg);
        double sinAlt = Math.Clamp(SinD(decDeg) * SinD(latDeg) + CosD(decDeg) * CosD(latDeg) * CosD(ha), -1.0, 1.0);
        double alt = ToDeg(Math.Asin(sinAlt));
        double az = ToDeg(Math.Atan2(
            SinD(ha),
            CosD(ha) * SinD(latDeg) - Math.Tan(ToRad(decDeg)) * CosD(latDeg))) + 180.0;
        return new HorizontalCoord(alt, Norm360(az));
    }

    public static string AzimuthNameJa(double azDeg)
    {
        double norm = ((azDeg + 11.25) % 360.0 + 360.0) % 360.0;
        int idx = (int)Math.Floor(norm / 22.5);
        return AzimuthNamesJa[Math.Clamp(idx, 0, 15)];
    }

    public static List<CrossingEvent> FindCrossings(Func<double, double> altFn, double targetAlt, double jdStart, double jdEnd)
    {
        var events = new List<CrossingEvent>();
        const double step = 5.0 / 1440.0;
        double prevJd = jdStart;
        double prevVal = altFn(jdStart) - targetAlt;
        double jd = jdStart + step;
        while (jd <= jdEnd + 1e-9)
        {
            double val = altFn(jd) - targetAlt;
            if ((prevVal < 0 && val >= 0) || (prevVal > 0 && val <= 0))
            {
                double lo = prevJd, hi = jd, loVal = prevVal;
                for (int iter = 0; iter < 40; iter++)
                {
                    double mid = (lo + hi) / 2.0;
                    double midVal = altFn(mid) - targetAlt;
                    if ((loVal < 0 && midVal >= 0) || (loVal > 0 && midVal <= 0))
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                        loVal = midVal;
                    }
                }
                events.Add(new CrossingEvent((lo + hi) / 2.0, prevVal < 0 ? "rise" : "set"));
            }
            prevJd = jd;
            prevVal = val;
            jd += step;
        }
        return events;
    }

    public static CulminationEvent FindCulmination(Func<double, double> altFn, double jdStart, double jdEnd)
    {
        const double step = 5.0 / 1440.0;
        double bestJd = jdStart, bestAlt = -90.0;
        for (double jd = jdStart; jd <= jdEnd; jd += step)
        {
            double alt = altFn(jd);
            if (alt > bestAlt)
            {
                bestAlt = alt;
                bestJd = jd;
            }
        }
        double a = bestJd - step, b = bestJd + step;
        double gr = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double c = b - gr * (b - a);
        double d = a + gr * (b - a);
        for (int iter = 0; iter < 30; iter++)
        {
            if (altFn(c) < altFn(d)) a = c; else b = d;
            c = b - gr * (b - a);
            d = a + gr * (b - a);
        }
        double jdC = (a + b) / 2.0;
        return new CulminationEvent(jdC, altFn(jdC));
    }

    public static Func<double, double> SunAltitudeFn(double latDeg, double lonDeg) => jd =>
    {
        var sun = GetSunPosition(jd);
        return EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, latDeg, lonDeg).AltitudeDeg;
    };

    public static Func<double, double> MoonAltitudeFn(double latDeg, double lonDeg) => jd =>
    {
        var moon = GetMoonPosition(jd);
        return EquatorialToHorizontal(moon.RaDeg, moon.DecDeg, jd, latDeg, lonDeg).AltitudeDeg;
    };

    public static SunEvents GetSunEvents(double latDeg, double lonDeg, double dayStartJd)
    {
        var fn = SunAltitudeFn(latDeg, lonDeg);
        double jdEnd = dayStartJd + 1.0;

        (double? Rise, double? Set) Pick(double target)
        {
            double? rise = null, set = null;
            foreach (var ev in FindCrossings(fn, target, dayStartJd, jdEnd))
            {
                if (ev.Kind == "rise" && rise is null) rise = ev.Jd;
                if (ev.Kind == "set" && set is null) set = ev.Jd;
            }
            return (rise, set);
        }

        var (sunrise, sunset) = Pick(-0.833);
        var (civilDawn, civilDusk) = Pick(-6.0);
        var (nauticalDawn, nauticalDusk) = Pick(-12.0);
        var (astroDawn, astroDusk) = Pick(-18.0);
        return new SunEvents(
            sunrise, sunset,
            civilDawn, civilDusk,
            nauticalDawn, nauticalDusk,
            astroDawn, astroDusk,
            FindCulmination(fn, dayStartJd, jdEnd));
    }

    public static MoonEvents GetMoonEvents(double latDeg, double lonDeg, double dayStartJd)
    {
        var fn = MoonAltitudeFn(latDeg, lonDeg);
        double? rise = null, set = null;
        foreach (var ev in FindCrossings(fn, 0.125, dayStartJd, dayStartJd + 1.0))
        {
            if (ev.Kind == "rise" && rise is null) rise = ev.Jd;
            if (ev.Kind == "set" && set is null) set = ev.Jd;
        }
        return new MoonEvents(rise, set, FindCulmination(fn, dayStartJd, dayStartJd + 1.0));
    }

    private static double? SolarLongitudeCrossing(double targetDeg, double jdStart)
    {
        double Diff(double jd) => Norm180(GetSunPosition(jd).EclipticLonDeg - targetDeg);
        double lo = jdStart, hi = jdStart + 40.0;
        if (Diff(lo) > 0) return null;
        for (int iter = 0; iter < 60; iter++)
        {
            double mid = (lo + hi) / 2.0;
            if (Diff(mid) < 0) lo = mid; else hi = mid;
        }
        return (lo + hi) / 2.0;
    }

    public static SolarTermInfo GetSolarTerm(double jd)
    {
        double lon = GetSunPosition(jd).EclipticLonDeg;
        int idx = ((int)Math.Floor(lon / 15.0) % 24 + 24) % 24;
        double nextTarget = ((idx + 1) * 15.0) % 360.0;
        return new SolarTermInfo(
            SolarTerms[idx],
            SolarTerms[(idx + 1) % 24],
            SolarLongitudeCrossing(nextTarget, jd));
    }

    /// <summary>
    /// 指定された JST の日付が二十四節気の当日である場合のみ、その節気名を返す。当日でなければ null。
    /// </summary>
    public static string? GetSolarTermOnDate(int year, int month, int day)
    {
        double jdStart = JstMidnightJd(year, month, day);
        double jdEnd = jdStart + 1.0;
        double lonStart = GetSunPosition(jdStart).EclipticLonDeg;
        double lonEnd = GetSunPosition(jdEnd).EclipticLonDeg;

        int idx = ((int)Math.Floor(lonEnd / 15.0) % 24 + 24) % 24;
        double target = idx * 15.0;
        double dStart = Norm180(lonStart - target);
        double dEnd = Norm180(lonEnd - target);
        return dStart <= 0.0 && dEnd > 0.0 ? SolarTerms[idx] : null;
    }

    private static double? NewMoonNear(double jd)
    {
        static double Elong(double j) =>
            Norm180(GetMoonPosition(j).EclipticLonDeg - GetSunPosition(j).EclipticLonDeg);

        double lo = jd - 16.0, hi = jd + 16.0;
        double? best = null;
        double prevJ = lo, prevV = Elong(lo);
        for (double j = lo + 0.5; j <= hi; j += 0.5)
        {
            double v = Elong(j);
            if (prevV < 0 && v >= 0)
            {
                double a = prevJ, b = j;
                for (int iter = 0; iter < 50; iter++)
                {
                    double mid = (a + b) / 2.0;
                    if (Elong(mid) < 0) a = mid; else b = mid;
                }
                double nm = (a + b) / 2.0;
                if (best is null || Math.Abs(nm - jd) < Math.Abs(best.Value - jd))
                {
                    best = nm;
                }
            }
            prevJ = j;
            prevV = v;
        }
        return best;
    }

    private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);

    private static long JstDayNumber(double jd)
    {
        var jst = JdToDateTimeOffset(jd).ToOffset(JstOffset);
        return (long)Math.Floor(new DateTimeOffset(jst.Year, jst.Month, jst.Day, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds() / 86400.0);
    }

    private sealed class LunarMonth
    {
        public long StartDay { get; set; }
        public double StartJd { get; set; }
        public double NextJd { get; set; }
        public List<double> Chuki { get; } = new();
    }

    /// <summary>
    /// 天文計算による旧暦の概算（閏月対応）。
    /// 低精度の月位置を使うため、朔が深夜付近の日は前後 1 日ずれる可能性がある。
    /// </summary>
    public static LunisolarDate? GetLunisolarDate(double jd)
    {
        long today = JstDayNumber(jd);
        double? firstNm = NewMoonNear(jd - 400.0);
        if (firstNm is null) return null;

        var months = new List<LunarMonth>(18);
        double nm = firstNm.Value;
        for (int i = 0; i < 18; i++)
        {
            double? nextNm = NewMoonNear(nm + 29.53);
            if (nextNm is null) break;
            months.Add(new LunarMonth
            {
                StartDay = JstDayNumber(nm),
                StartJd = nm,
                NextJd = nextNm.Value,
            });
            nm = nextNm.Value;
        }

        foreach (var month in months)
        {
            double lon = GetSunPosition(month.StartJd).EclipticLonDeg;
            double target = (Math.Ceiling(lon / 30.0) * 30.0) % 360.0;
            double? crossing = SolarLongitudeCrossing(target, month.StartJd);
            if (crossing is not null)
            {
                long crossDay = JstDayNumber(crossing.Value);
                long nextDay = JstDayNumber(month.NextJd);
                if (crossDay >= month.StartDay && crossDay < nextDay)
                {
                    month.Chuki.Add(target);
                }
            }
        }

        int currentIdx = -1;
        for (int i = 0; i < months.Count; i++)
        {
            if (today >= months[i].StartDay && today < JstDayNumber(months[i].NextJd))
            {
                currentIdx = i;
            }
        }
        if (currentIdx < 0) return null;

        int anchorIdx = -1;
        for (int i = currentIdx; i >= 0; i--)
        {
            if (months[i].Chuki.Any(t => Math.Abs(t - 270.0) < 0.001))
            {
                anchorIdx = i;
                break;
            }
        }
        if (anchorIdx < 0) return null;

        int number = 11;
        bool leap = false;
        for (int i = anchorIdx + 1; i <= currentIdx; i++)
        {
            if (months[i].Chuki.Count == 0)
            {
                leap = true;
            }
            else
            {
                number = number % 12 + 1;
                leap = false;
            }
        }

        return new LunisolarDate(number, (int)(today - months[currentIdx].StartDay + 1), leap);
    }

    /// <summary>
    /// 指定された JST の日付の 00:00 に対するユリウス日を返す。
    /// </summary>
    public static double JstMidnightJd(int year, int month, int day)
    {
        var dto = new DateTimeOffset(year, month, day, 0, 0, 0, JstOffset);
        return JdFromDateTimeOffset(dto);
    }
}
