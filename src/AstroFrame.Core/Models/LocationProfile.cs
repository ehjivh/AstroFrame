namespace AstroFrame.Core.Models;

/// <summary>
/// 地点プロファイル。座標は市町村水準の概略値のみとし、正確な自宅座標は置かない。
/// 気象庁コード（office / subarea / class20s）は 2026-12-16 確認済みの値。
/// </summary>
public sealed record LocationProfile(
    string Id,
    string Label,
    double Latitude,
    double Longitude,
    string JmaOffice,
    string JmaSubarea,
    string JmaTempArea,
    string Municipality,
    string MunicipalityCode,
    string AreaLabel,
    string WeeklyLabel)
{
    public static IReadOnlyList<LocationProfile> Defaults { get; } = new[]
    {
        new LocationProfile(
            "wakayama", "和歌山県", 34.23, 135.17,
            "300000", "300010", "和歌山",
            "和歌山市", "3020100", "和歌山県北部", "和歌山県"),
        new LocationProfile(
            "sapporo", "札幌", 43.06, 141.35,
            "016000", "016010", "札幌",
            "札幌市", "0110000", "石狩地方", "石狩・空知・後志地方"),
        new LocationProfile(
            "sendai", "仙台", 38.27, 140.87,
            "040000", "040010", "仙台",
            "仙台市東部", "0410001", "宮城県東部", "宮城県"),
        new LocationProfile(
            "tokyo", "東京", 35.68, 139.69,
            "130000", "130010", "東京",
            "千代田区", "1310100", "東京地方", "東京都"),
        new LocationProfile(
            "nagoya", "名古屋", 35.18, 136.91,
            "230000", "230010", "名古屋",
            "名古屋市", "2310000", "愛知県西部", "愛知県"),
        new LocationProfile(
            "osaka", "大阪", 34.69, 135.50,
            "270000", "270000", "大阪",
            "大阪市", "2710000", "大阪府", "大阪府"),
        new LocationProfile(
            "hiroshima", "広島", 34.39, 132.46,
            "340000", "340010", "広島",
            "広島市中区", "3410100", "広島県南部", "広島県"),
        new LocationProfile(
            "fukuoka", "福岡", 33.59, 130.40,
            "400000", "400010", "福岡",
            "福岡市", "4013000", "福岡地方", "福岡県"),
        new LocationProfile(
            "naha", "那覇", 26.21, 127.68,
            "471000", "471010", "那覇",
            "那覇市", "4720100", "沖縄本島中南部", "沖縄本島地方"),
    };

    public static bool IsPresetId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        foreach (var p in Defaults)
        {
            if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static LocationProfile GetById(string? id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            foreach (var p in Defaults)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
        }
        return Defaults[0];
    }

    /// <summary>
    /// 緯度・経度から大円距離（Haversine 近似）で最も近い既定プリセットを返す。
    /// </summary>
    public static LocationProfile FindNearestPreset(double latitude, double longitude)
    {
        const double degToRad = Math.PI / 180.0;
        double lat1 = latitude * degToRad;
        double lon1 = longitude * degToRad;

        LocationProfile best = Defaults[0];
        double bestDist = double.MaxValue;
        foreach (var p in Defaults)
        {
            double lat2 = p.Latitude * degToRad;
            double lon2 = p.Longitude * degToRad;
            double dLat = lat2 - lat1;
            double dLon = lon2 - lon1;
            double sinLat = Math.Sin(dLat / 2.0);
            double sinLon = Math.Sin(dLon / 2.0);
            double a = sinLat * sinLat + Math.Cos(lat1) * Math.Cos(lat2) * sinLon * sinLon;
            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
            if (c < bestDist)
            {
                bestDist = c;
                best = p;
            }
        }
        return best;
    }

    /// <summary>
    /// カスタム地点を LocationProfile へ変換する。
    /// WeatherPresetId が未指定または未知の場合は最寄りの既定プリセットの予報区を流用する。
    /// </summary>
    public static LocationProfile ToProfile(CustomLocationEntry custom)
    {
        var basePreset = IsPresetId(custom.WeatherPresetId)
            ? GetById(custom.WeatherPresetId)
            : FindNearestPreset(custom.Latitude, custom.Longitude);
        return basePreset with
        {
            Id = custom.Id,
            Label = custom.Label,
            Latitude = custom.Latitude,
            Longitude = custom.Longitude,
        };
    }

    public static IReadOnlyList<LocationProfile> GetAll(AppSettings settings)
    {
        var list = new List<LocationProfile>(Defaults.Count + (settings.CustomLocations?.Count ?? 0));
        list.AddRange(Defaults);
        if (settings.CustomLocations is not null)
        {
            foreach (var c in settings.CustomLocations)
            {
                if (c is null || string.IsNullOrWhiteSpace(c.Label)) continue;
                if (c.Latitude is < -90 or > 90 || c.Longitude is < -180 or > 180) continue;
                list.Add(ToProfile(c));
            }
        }
        return list;
    }

    public static string NextId(string? id)
    {
        for (int i = 0; i < Defaults.Count; i++)
        {
            if (string.Equals(Defaults[i].Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return Defaults[(i + 1) % Defaults.Count].Id;
            }
        }
        return Defaults[0].Id;
    }

    public static string PrevId(string? id)
    {
        for (int i = 0; i < Defaults.Count; i++)
        {
            if (string.Equals(Defaults[i].Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return Defaults[(i - 1 + Defaults.Count) % Defaults.Count].Id;
            }
        }
        return Defaults[0].Id;
    }

    /// <summary>
    /// 現在の設定（プリセットまたはカスタム地点）から LocationProfile を解決する。
    /// </summary>
    public static LocationProfile Resolve(AppSettings settings)
    {
        var all = GetAll(settings);
        if (!string.IsNullOrEmpty(settings.ProfileId))
        {
            foreach (var p in all)
            {
                if (string.Equals(p.Id, settings.ProfileId, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
        }
        return Defaults[0];
    }
}
