using AstroFrame.Core.Weather;

namespace AstroFrame.Core.Models;

/// <summary>
/// 現在選択中の地点に対する気象庁マッピングの手動上書き状態。
/// </summary>
public sealed record LocationMappingFlags(
    bool IsPreset,
    bool HasLegacyPresetOverride,
    bool IsManualForecastArea,
    bool IsManualWarningMunicipality,
    bool IsManualTempArea)
{
    public bool HasAnyManualOverride =>
        IsManualForecastArea || IsManualWarningMunicipality || IsManualTempArea || HasLegacyPresetOverride;
}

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
    /// ベースプロファイルに気象庁カタログの予報区・市区町村・気温対象地点を適用する。
    /// </summary>
    public static LocationProfile ApplyWeatherArea(
        LocationProfile baseProfile,
        string? class10Code,
        string? municipalityCode = null,
        string? tempAreaName = null)
    {
        var catalog = JmaAreaCatalog.Default;
        var area = catalog.FindClass10(class10Code);
        if (area is not null)
        {
            string resolvedMunCode = area.DefaultMunicipalityCode;
            string resolvedMunName = area.DefaultMunicipalityName;

            var explicitMun = catalog.FindMunicipality(municipalityCode);
            if (explicitMun is not null && string.Equals(explicitMun.OfficeCode, area.OfficeCode, StringComparison.Ordinal))
            {
                resolvedMunCode = explicitMun.Code;
                resolvedMunName = explicitMun.Name;
            }
            else if (string.Equals(baseProfile.JmaSubarea, area.Code, StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(baseProfile.MunicipalityCode))
            {
                resolvedMunCode = baseProfile.MunicipalityCode;
                resolvedMunName = baseProfile.Municipality;
            }

            string resolvedTempArea;
            if (!string.IsNullOrWhiteSpace(tempAreaName))
            {
                resolvedTempArea = tempAreaName.Trim();
            }
            else if (string.Equals(baseProfile.JmaSubarea, area.Code, StringComparison.Ordinal))
            {
                resolvedTempArea = baseProfile.JmaTempArea;
            }
            else
            {
                resolvedTempArea = FindDefaultTempAreaForSubarea(area.Code) ?? string.Empty;
            }

            return baseProfile with
            {
                JmaOffice = area.OfficeCode,
                JmaSubarea = area.Code,
                JmaTempArea = resolvedTempArea,
                Municipality = resolvedMunName,
                MunicipalityCode = resolvedMunCode,
                AreaLabel = area.AreaLabel,
                WeeklyLabel = area.WeeklyLabel,
            };
        }

        string nextMunCode = baseProfile.MunicipalityCode;
        string nextMunName = baseProfile.Municipality;
        var mun = catalog.FindMunicipality(municipalityCode);
        if (mun is not null && string.Equals(mun.OfficeCode, baseProfile.JmaOffice, StringComparison.Ordinal))
        {
            nextMunCode = mun.Code;
            nextMunName = mun.Name;
        }

        string nextTempArea = !string.IsNullOrWhiteSpace(tempAreaName)
            ? tempAreaName.Trim()
            : baseProfile.JmaTempArea;

        return baseProfile with
        {
            Municipality = nextMunName,
            MunicipalityCode = nextMunCode,
            JmaTempArea = nextTempArea,
        };
    }

    /// <summary>
    /// 気象庁 class10 予報区コードから LocationProfile を直接生成する。
    /// </summary>
    public static LocationProfile FromClass10(
        string id,
        string label,
        double latitude,
        double longitude,
        string class10Code,
        string? municipalityCode = null,
        string? tempAreaName = null)
    {
        var catalog = JmaAreaCatalog.Default;
        var area = catalog.FindClass10(class10Code)
            ?? throw new ArgumentException($"未知の気象庁 class10 予報区コードです: {class10Code}", nameof(class10Code));

        string munCode = area.DefaultMunicipalityCode;
        string munName = area.DefaultMunicipalityName;
        var explicitMun = catalog.FindMunicipality(municipalityCode);
        if (explicitMun is not null && string.Equals(explicitMun.OfficeCode, area.OfficeCode, StringComparison.Ordinal))
        {
            munCode = explicitMun.Code;
            munName = explicitMun.Name;
        }

        string resolvedTempArea = !string.IsNullOrWhiteSpace(tempAreaName)
            ? tempAreaName.Trim()
            : FindDefaultTempAreaForSubarea(area.Code) ?? string.Empty;

        return new LocationProfile(
            Id: id,
            Label: label,
            Latitude: latitude,
            Longitude: longitude,
            JmaOffice: area.OfficeCode,
            JmaSubarea: area.Code,
            JmaTempArea: resolvedTempArea,
            Municipality: munName,
            MunicipalityCode: munCode,
            AreaLabel: area.AreaLabel,
            WeeklyLabel: area.WeeklyLabel);
    }

    private static string? FindDefaultTempAreaForSubarea(string class10Code)
    {
        foreach (var p in Defaults)
        {
            if (string.Equals(p.JmaSubarea, class10Code, StringComparison.Ordinal))
            {
                return p.JmaTempArea;
            }
        }
        return null;
    }

    /// <summary>
    /// カスタム地点を LocationProfile へ変換する。
    /// WeatherPresetId が未指定または未知の場合は最寄りの既定プリセットの予報区を流用する。
    /// JmaClass10Code / MunicipalityCode / JmaTempArea が指定されている場合はそれを適用する。
    /// </summary>
    public static LocationProfile ToProfile(CustomLocationEntry custom)
    {
        var basePreset = IsPresetId(custom.WeatherPresetId)
            ? GetById(custom.WeatherPresetId)
            : FindNearestPreset(custom.Latitude, custom.Longitude);
        var profile = basePreset with
        {
            Id = custom.Id,
            Label = custom.Label,
            Latitude = custom.Latitude,
            Longitude = custom.Longitude,
        };
        if (!string.IsNullOrWhiteSpace(custom.JmaClass10Code)
            || !string.IsNullOrWhiteSpace(custom.MunicipalityCode)
            || !string.IsNullOrWhiteSpace(custom.JmaTempArea))
        {
            profile = ApplyWeatherArea(profile, custom.JmaClass10Code, custom.MunicipalityCode, custom.JmaTempArea);
        }
        return profile;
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
    /// 現在の設定（プリセットまたはカスタム地点、および予報区上書き）から LocationProfile を解決する。
    /// </summary>
    public static LocationProfile Resolve(AppSettings settings)
    {
        var all = GetAll(settings);
        LocationProfile? matched = null;
        if (!string.IsNullOrEmpty(settings.ProfileId))
        {
            foreach (var p in all)
            {
                if (string.Equals(p.Id, settings.ProfileId, StringComparison.OrdinalIgnoreCase))
                {
                    matched = p;
                    break;
                }
            }
        }
        matched ??= Defaults[0];

        if (IsPresetId(matched.Id)
            && settings.WeatherAreaOverrides is not null
            && settings.WeatherAreaOverrides.TryGetValue(matched.Id, out var ov)
            && ov is not null)
        {
            matched = ApplyWeatherArea(matched, ov.JmaClass10Code, ov.MunicipalityCode, ov.JmaTempArea);
        }
        return matched;
    }

    /// <summary>
    /// 現在の設定における選択中地点のマッピング手動上書きフラグを返す。
    /// </summary>
    public static LocationMappingFlags GetMappingFlags(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (IsPresetId(settings.ProfileId))
        {
            WeatherAreaOverride? ov = null;
            bool hasOverride = settings.WeatherAreaOverrides is not null
                && settings.WeatherAreaOverrides.TryGetValue(settings.ProfileId, out ov)
                && ov is not null;
            return new LocationMappingFlags(
                IsPreset: true,
                HasLegacyPresetOverride: hasOverride,
                IsManualForecastArea: ov?.IsManualForecastArea ?? false,
                IsManualWarningMunicipality: ov?.IsManualWarningMunicipality ?? false,
                IsManualTempArea: ov?.IsManualTempArea ?? false);
        }

        var custom = settings.CustomLocations?.FirstOrDefault(c =>
            c is not null && string.Equals(c.Id, settings.ProfileId, StringComparison.OrdinalIgnoreCase));
        return new LocationMappingFlags(
            IsPreset: false,
            HasLegacyPresetOverride: false,
            IsManualForecastArea: custom?.IsManualForecastArea ?? false,
            IsManualWarningMunicipality: custom?.IsManualWarningMunicipality ?? false,
            IsManualTempArea: custom?.IsManualTempArea ?? false);
    }

    /// <summary>
    /// カスタム地点の座標（および任意の名称）を更新する。
    /// IsManual* フラグが true の項目は保持し、false の項目のみ最寄りプリセット基準で自動再マッピングする。
    /// </summary>
    public static LocationProfile UpdateCustomLocationCoordinates(
        CustomLocationEntry entry,
        double latitude,
        double longitude,
        string? label = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        entry.Latitude = latitude;
        entry.Longitude = longitude;
        if (!string.IsNullOrWhiteSpace(label))
        {
            entry.Label = label.Trim();
        }

        var nearest = FindNearestPreset(latitude, longitude);
        var catalog = JmaAreaCatalog.Default;

        string targetOffice;
        if (entry.IsManualForecastArea)
        {
            var manualArea = catalog.FindClass10(entry.JmaClass10Code);
            if (manualArea is not null)
            {
                entry.WeatherPresetId = null;
                entry.JmaClass10Code = manualArea.Code;
                targetOffice = manualArea.OfficeCode;
            }
            else
            {
                entry.WeatherPresetId = null;
                entry.JmaClass10Code = null;
                entry.IsManualForecastArea = false;
                targetOffice = nearest.JmaOffice;
            }
        }
        else
        {
            entry.WeatherPresetId = null;
            entry.JmaClass10Code = null;
            entry.IsManualForecastArea = false;
            targetOffice = nearest.JmaOffice;
        }

        if (entry.IsManualWarningMunicipality)
        {
            var mun = catalog.FindMunicipality(entry.MunicipalityCode);
            if (mun is not null && string.Equals(mun.OfficeCode, targetOffice, StringComparison.Ordinal))
            {
                entry.MunicipalityCode = mun.Code;
                entry.IsManualWarningMunicipality = true;
            }
            else
            {
                entry.MunicipalityCode = null;
                entry.IsManualWarningMunicipality = false;
            }
        }
        else
        {
            entry.MunicipalityCode = null;
            entry.IsManualWarningMunicipality = false;
        }

        if (entry.IsManualTempArea && !string.IsNullOrWhiteSpace(entry.JmaTempArea))
        {
            entry.JmaTempArea = entry.JmaTempArea.Trim();
            entry.IsManualTempArea = true;
        }
        else
        {
            entry.JmaTempArea = null;
            entry.IsManualTempArea = false;
        }

        return ToProfile(entry);
    }

    /// <summary>
    /// カスタム地点に手動で天気予報区（class10）を適用し、IsManualForecastArea を立てる。
    /// 警報市区町村・気温対象地点は手動フラグが立っており互換性がある場合のみ保持する。
    /// </summary>
    public static bool ApplyManualForecastArea(CustomLocationEntry entry, string class10Code)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var catalog = JmaAreaCatalog.Default;
        var area = catalog.FindClass10(class10Code);
        if (area is null)
        {
            return false;
        }

        string previousOffice = ToProfile(entry).JmaOffice;
        bool officeChanged = !string.Equals(previousOffice, area.OfficeCode, StringComparison.Ordinal);

        entry.WeatherPresetId = null;
        entry.JmaClass10Code = area.Code;
        entry.IsManualForecastArea = true;

        if (!entry.IsManualWarningMunicipality)
        {
            entry.MunicipalityCode = null;
        }
        else
        {
            var mun = catalog.FindMunicipality(entry.MunicipalityCode);
            if (mun is null || !string.Equals(mun.OfficeCode, area.OfficeCode, StringComparison.Ordinal))
            {
                entry.MunicipalityCode = null;
                entry.IsManualWarningMunicipality = false;
            }
        }

        if (!entry.IsManualTempArea)
        {
            entry.JmaTempArea = null;
        }
        else if (officeChanged)
        {
            entry.JmaTempArea = null;
            entry.IsManualTempArea = false;
        }

        return true;
    }

    /// <summary>
    /// カスタム地点に手動で警報・注意報市区町村を適用し、IsManualWarningMunicipality を立てる（空で解除）。
    /// </summary>
    public static bool ApplyManualWarningMunicipality(CustomLocationEntry entry, string? municipalityCode)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(municipalityCode))
        {
            entry.MunicipalityCode = null;
            entry.IsManualWarningMunicipality = false;
            return true;
        }

        var mun = JmaAreaCatalog.Default.FindMunicipality(municipalityCode);
        if (mun is null)
        {
            return false;
        }

        string targetOffice = ToProfile(entry).JmaOffice;
        if (!string.Equals(mun.OfficeCode, targetOffice, StringComparison.Ordinal))
        {
            return false;
        }

        entry.MunicipalityCode = mun.Code;
        entry.IsManualWarningMunicipality = true;
        return true;
    }

    /// <summary>
    /// カスタム地点に手動で気温対象地点を適用し、IsManualTempArea を立てる（空で解除）。
    /// </summary>
    public static void ApplyManualTempArea(CustomLocationEntry entry, string? tempAreaName)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(tempAreaName))
        {
            entry.JmaTempArea = null;
            entry.IsManualTempArea = false;
        }
        else
        {
            entry.JmaTempArea = tempAreaName.Trim();
            entry.IsManualTempArea = true;
        }
    }

    /// <summary>
    /// カスタム地点の気象庁マッピングを自動判定（座標から最寄りプリセット流用）へ戻し、全手動フラグを下ろす。
    /// </summary>
    public static LocationProfile ResetAutoWeatherMapping(CustomLocationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        entry.WeatherPresetId = null;
        entry.JmaClass10Code = null;
        entry.MunicipalityCode = null;
        entry.JmaTempArea = null;
        entry.IsManualForecastArea = false;
        entry.IsManualWarningMunicipality = false;
        entry.IsManualTempArea = false;

        return ToProfile(entry);
    }

    /// <summary>
    /// 既定プリセットをカスタム地点として複製して settings.CustomLocations へ追加する。
    /// 元のプリセットは変更せず、旧 WeatherAreaOverrides があれば値と手動フラグを引き継ぐ。
    /// </summary>
    public static CustomLocationEntry DuplicatePresetAsCustom(AppSettings settings, string presetId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!IsPresetId(presetId))
        {
            throw new ArgumentException($"既定プリセット ID ではありません: {presetId}", nameof(presetId));
        }

        var preset = GetById(presetId);
        settings.CustomLocations ??= new List<CustomLocationEntry>();

        string baseId = $"custom_{preset.Id}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        string id = baseId;
        int idSeq = 2;
        while (settings.CustomLocations.Any(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))
            || IsPresetId(id))
        {
            id = $"{baseId}_{idSeq++}";
        }

        string baseLabel = $"{preset.Label}（カスタム）";
        string label = baseLabel;
        int labelSeq = 2;
        while (settings.CustomLocations.Any(c => string.Equals(c.Label, label, StringComparison.OrdinalIgnoreCase)))
        {
            label = $"{preset.Label}（カスタム {labelSeq++}）";
        }

        var entry = new CustomLocationEntry
        {
            Id = id,
            Label = label,
            Latitude = preset.Latitude,
            Longitude = preset.Longitude,
            WeatherPresetId = null,
        };

        if (settings.WeatherAreaOverrides is not null
            && settings.WeatherAreaOverrides.TryGetValue(preset.Id, out var ov)
            && ov is not null)
        {
            entry.JmaClass10Code = ov.JmaClass10Code;
            entry.MunicipalityCode = ov.MunicipalityCode;
            entry.JmaTempArea = ov.JmaTempArea;
            entry.IsManualForecastArea = ov.IsManualForecastArea || !string.IsNullOrWhiteSpace(ov.JmaClass10Code);
            entry.IsManualWarningMunicipality = ov.IsManualWarningMunicipality || !string.IsNullOrWhiteSpace(ov.MunicipalityCode);
            entry.IsManualTempArea = ov.IsManualTempArea || !string.IsNullOrWhiteSpace(ov.JmaTempArea);
        }

        settings.CustomLocations.Add(entry);
        return entry;
    }
}
