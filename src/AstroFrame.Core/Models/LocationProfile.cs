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
            "home", "海南市", 34.17, 135.21,
            "300000", "300010", "和歌山",
            "海南市", "3020200", "和歌山県北部", "和歌山県"),
        new LocationProfile(
            "work", "紀美野町", 34.144546, 135.406136,
            "300000", "300010", "和歌山",
            "紀美野町", "3030400", "和歌山県北部", "和歌山県"),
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
    /// 手動緯度・経度が指定されている場合に座標のみ差し替えたプロファイルを返す。
    /// 天気エリアは選択中のベース地点のものをそのまま使用する。
    /// </summary>
    public static LocationProfile Resolve(AppSettings settings)
    {
        var baseProfile = GetById(settings.ProfileId);
        if (settings.UseManualCoordinates
            && settings.ManualLatitude is >= -90 and <= 90
            && settings.ManualLongitude is >= -180 and <= 180)
        {
            return baseProfile with
            {
                Label = $"{baseProfile.Label}（手動座標）",
                Latitude = settings.ManualLatitude.Value,
                Longitude = settings.ManualLongitude.Value,
            };
        }
        return baseProfile;
    }
}
