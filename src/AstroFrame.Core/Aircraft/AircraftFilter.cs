using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AstroFrame.Core.Aircraft;

public sealed record AircraftMeta(
    string? TypeCode,
    string? Origin,
    string? Destination,
    string? Registration = null,
    string? DestinationIata = null);

public sealed class AircraftInfo
{
    public string? Hex { get; init; }
    public string? Callsign { get; init; }
    public string? Registration { get; init; }
    public string? TypeCode { get; init; }
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public double AltitudeFt { get; init; }
    public double? TrackDeg { get; init; }
    public double ElevationDeg { get; init; }
    public double AzimuthDeg { get; init; }
    public double DistanceKm { get; init; }
    public AircraftMeta? Meta { get; set; }
}

public sealed record AircraftCacheEntry(
    long FetchedAtUnix,
    string Status,
    string? TypeCode,
    string? Origin,
    string? Destination,
    string? DestinationIata = null);

/// <summary>
/// 航空機レイヤー（adsb.fi / adsbdb.com）のフィルタとキャッシュ管理。
/// 半径 50NM、仰角 15° 以上、最大 5 機。Kindle 版 astroframe_aircraft.lua の移植。
/// </summary>
public static class AircraftFilter
{
    public const int RadiusNm = 50;
    public const double MinElevationDeg = 15.0;
    public const int MaxCount = 5;
    public const int PollIntervalSeconds = 120;
    public const int AdsbdbMaxPerFetch = 2;
    public const long TypeTtlSeconds = 30L * 86400;
    public const long RouteTtlSeconds = 12L * 3600;
    public const long NegativeTtlSeconds = 24L * 3600;
    public const long StaleMaxAgeSeconds = 600; // 10分以内の前回値のみ表示

    private const double EarthRadiusKm = 6371.0;
    private const double FtToM = 0.3048;

    public static string? CleanCallsign(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        string cleaned = Regex.Replace(raw, @"[@\s]", string.Empty);
        return cleaned.Length == 0 ? null : cleaned;
    }

    public static string BuildAdsbFiUrl(double latDeg, double lonDeg)
    {
        double lat = Math.Round(latDeg, 3, MidpointRounding.AwayFromZero);
        double lon = Math.Round(lonDeg, 3, MidpointRounding.AwayFromZero);
        return FormattableString.Invariant($"https://opendata.adsb.fi/api/v3/lat/{lat:F3}/lon/{lon:F3}/dist/{RadiusNm}");
    }

    public static string? BuildAdsbdbUrl(string? hex, string? callsign)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        string url = $"https://api.adsbdb.com/v0/aircraft/{Uri.EscapeDataString(hex)}";
        if (!string.IsNullOrWhiteSpace(callsign))
        {
            url += $"?callsign={Uri.EscapeDataString(callsign)}";
        }
        return url;
    }

    public static (double ElevationDeg, double AzimuthDeg, double DistanceKm) ComputeAltAz(
        double acLatDeg, double acLonDeg, double altFt, double obsLatDeg, double obsLonDeg)
    {
        double phi1 = obsLatDeg * Math.PI / 180.0;
        double phi2 = acLatDeg * Math.PI / 180.0;
        double dphi = (acLatDeg - obsLatDeg) * Math.PI / 180.0;
        double dlmb = (acLonDeg - obsLonDeg) * Math.PI / 180.0;

        double a = Math.Pow(Math.Sin(dphi / 2.0), 2)
            + Math.Cos(phi1) * Math.Cos(phi2) * Math.Pow(Math.Sin(dlmb / 2.0), 2);
        double distKm = 2.0 * EarthRadiusKm * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));

        double y = Math.Sin(dlmb) * Math.Cos(phi2);
        double x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(dlmb);
        double az = (Math.Atan2(y, x) * 180.0 / Math.PI % 360.0 + 360.0) % 360.0;

        double heightM = altFt * FtToM - Math.Pow(distKm * 1000.0, 2) / (2.0 * EarthRadiusKm * 1000.0);
        double elev = distKm < 0.001
            ? (heightM >= 0 ? 90.0 : -90.0)
            : Math.Atan2(heightM, distKm * 1000.0) * 180.0 / Math.PI;
        return (elev, az, distKm);
    }

    public static IReadOnlyList<AircraftInfo> ParseAdsbFiResponse(
        string? json,
        double obsLatDeg,
        double obsLonDeg,
        double minElevationDeg = MinElevationDeg,
        int maxCount = MaxCount)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<AircraftInfo>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("ac", out var acArr) || acArr.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<AircraftInfo>();
            }

            var list = new List<AircraftInfo>();
            foreach (var raw in acArr.EnumerateArray())
            {
                if (raw.ValueKind != JsonValueKind.Object) continue;
                if (raw.TryGetProperty("alt_baro", out var baroEl) && baroEl.ValueKind == JsonValueKind.String
                    && baroEl.GetString() == "ground")
                {
                    continue;
                }

                double? lat = GetNullableDouble(raw, "lat");
                double? lon = GetNullableDouble(raw, "lon");
                double? altFt = GetNullableDouble(raw, "alt_baro") ?? GetNullableDouble(raw, "alt_geom");
                if (!lat.HasValue || !lon.HasValue || !altFt.HasValue) continue;

                var (elev, az, distKm) = ComputeAltAz(lat.Value, lon.Value, altFt.Value, obsLatDeg, obsLonDeg);
                if (elev < minElevationDeg) continue;

                list.Add(new AircraftInfo
                {
                    Hex = TrimOrNull(GetString(raw, "hex")),
                    Callsign = CleanCallsign(GetString(raw, "flight")),
                    Registration = TrimOrNull(GetString(raw, "r")),
                    TypeCode = TrimOrNull(GetString(raw, "t")),
                    Latitude = lat.Value,
                    Longitude = lon.Value,
                    AltitudeFt = altFt.Value,
                    TrackDeg = GetNullableDouble(raw, "track")
                        ?? GetNullableDouble(raw, "true_heading")
                        ?? GetNullableDouble(raw, "mag_heading"),
                    ElevationDeg = elev,
                    AzimuthDeg = az,
                    DistanceKm = distKm,
                });
            }

            list.Sort((a, b) => b.ElevationDeg.CompareTo(a.ElevationDeg));
            if (list.Count > maxCount) list.RemoveRange(maxCount, list.Count - maxCount);
            return list;
        }
        catch
        {
            return Array.Empty<AircraftInfo>();
        }
    }

    public static AircraftMeta? ParseAdsbdbResponse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("response", out var resp) || resp.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? typeCode = null, reg = null, origin = null, dest = null, destIata = null;
            if (resp.TryGetProperty("aircraft", out var ac) && ac.ValueKind == JsonValueKind.Object)
            {
                typeCode = TrimOrNull(GetString(ac, "icao_type")) ?? TrimOrNull(GetString(ac, "type"));
                reg = TrimOrNull(GetString(ac, "registration"));
            }
            if (resp.TryGetProperty("flightroute", out var route) && route.ValueKind == JsonValueKind.Object)
            {
                origin = AirportCode(route, "origin");
                dest = AirportCode(route, "destination");
                destIata = AirportIataCode(route, "destination");
            }

            if (typeCode is null && origin is null && dest is null && destIata is null) return null;
            return new AircraftMeta(typeCode, origin, dest, reg, destIata);
        }
        catch
        {
            return null;
        }
    }

    public static string FormatLabel(AircraftInfo ac)
    {
        var meta = ac.Meta;
        string name = ac.Callsign ?? ac.Hex ?? "?";
        if (!string.IsNullOrWhiteSpace(meta?.DestinationIata))
        {
            return $"{name} →{meta.DestinationIata}";
        }

        string? route = meta is { Origin: not null, Destination: not null }
            ? $"{meta.Origin}→{meta.Destination}"
            : null;
        string? typeCode = meta?.TypeCode ?? ac.TypeCode;

        if (meta is not null && typeCode is not null && route is not null)
        {
            return $"{typeCode} {route}";
        }
        if (route is not null) return $"{name} {route}";
        if (meta is not null && typeCode is not null) return $"{name} {typeCode}";
        return name;
    }

    public static string? BuildCacheKey(AircraftInfo ac) =>
        string.IsNullOrEmpty(ac.Hex) ? null : $"{ac.Hex.ToLowerInvariant()}|{ac.Callsign ?? string.Empty}";

    public static Dictionary<string, AircraftCacheEntry> ParseCache(string? text)
    {
        var cache = new Dictionary<string, AircraftCacheEntry>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return cache;
        foreach (var line in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length < 6) continue;
            if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ts)) continue;
            cache[parts[0]] = new AircraftCacheEntry(
                ts,
                parts[2],
                parts[3].Length > 0 ? parts[3] : null,
                parts[4].Length > 0 ? parts[4] : null,
                parts[5].Length > 0 ? parts[5] : null,
                parts.Length >= 7 && parts[6].Length > 0 ? parts[6] : null);
        }
        return cache;
    }

    public static string SerializeCache(IReadOnlyDictionary<string, AircraftCacheEntry> cache)
    {
        if (cache.Count == 0) return string.Empty;
        var sb = new StringBuilder();
        foreach (var key in cache.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var e = cache[key];
            sb.Append(key).Append('\t')
                .Append(e.FetchedAtUnix.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(e.Status).Append('\t')
                .Append(e.TypeCode ?? string.Empty).Append('\t')
                .Append(e.Origin ?? string.Empty).Append('\t')
                .Append(e.Destination ?? string.Empty).Append('\t')
                .Append(e.DestinationIata ?? string.Empty).Append('\n');
        }
        return sb.ToString();
    }

    public static (AircraftMeta? Meta, bool NeedsRefresh) LookupCache(
        IReadOnlyDictionary<string, AircraftCacheEntry> cache,
        string? key,
        long nowUnix)
    {
        if (key is null || !cache.TryGetValue(key, out var e))
        {
            return (null, true);
        }
        long age = nowUnix - e.FetchedAtUnix;
        if (e.Status == "404")
        {
            return (null, age >= NegativeTtlSeconds);
        }
        if (age >= TypeTtlSeconds)
        {
            return (null, true);
        }
        bool routeFresh = age < RouteTtlSeconds;
        var meta = new AircraftMeta(
            e.TypeCode,
            routeFresh ? e.Origin : null,
            routeFresh ? e.Destination : null,
            null,
            routeFresh ? e.DestinationIata : null);
        if (meta.TypeCode is null && meta.Origin is null && meta.Destination is null && meta.DestinationIata is null)
        {
            return (null, !routeFresh);
        }
        return (meta, !routeFresh);
    }

    public static void StoreCache(
        Dictionary<string, AircraftCacheEntry> cache,
        string? key,
        AircraftMeta? meta,
        string status,
        long nowUnix)
    {
        if (key is null) return;
        cache[key] = new AircraftCacheEntry(
            nowUnix,
            status,
            meta?.TypeCode,
            meta?.Origin,
            meta?.Destination,
            meta?.DestinationIata);
    }

    private static string? AirportCode(JsonElement route, string prop)
    {
        if (!route.TryGetProperty(prop, out var ap) || ap.ValueKind != JsonValueKind.Object) return null;
        return TrimOrNull(GetString(ap, "icao_code")) ?? TrimOrNull(GetString(ap, "iata_code"));
    }

    private static string? AirportIataCode(JsonElement route, string prop)
    {
        if (!route.TryGetProperty(prop, out var ap) || ap.ValueKind != JsonValueKind.Object) return null;
        string? iata = TrimOrNull(GetString(ap, "iata_code"));
        if (iata is null || iata.Length != 3) return null;
        foreach (char c in iata)
        {
            if (c is not ((>= 'A' and <= 'Z') or (>= 'a' and <= 'z'))) return null;
        }
        return iata.ToUpperInvariant();
    }

    private static string? GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? TrimOrNull(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return s.Trim();
    }

    private static double? GetNullableDouble(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return d;
        if (v.ValueKind == JsonValueKind.String
            && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ds))
        {
            return ds;
        }
        return null;
    }
}
