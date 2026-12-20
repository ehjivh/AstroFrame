using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstroFrame.Core.Models;

/// <summary>
/// SwitchBot 温湿度計の登録情報（トークン・シークレット等の認証情報はここには置かずこのPCの安全な領域へ保存する）。
/// </summary>
public sealed class SwitchBotDeviceEntry
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = "気温";
}

/// <summary>
/// Google カレンダーの登録名（非公開 iCal URL はここには置かずこのPCの安全な領域へ保存する）。
/// </summary>
public sealed class CalendarEntry
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = "カレンダー";
}

/// <summary>
/// 利用者が追加したカスタム地点。
/// WeatherPresetId が未指定のときは緯度・経度から最も近い既定プリセットの予報区を流用する。
/// </summary>
public sealed class CustomLocationEntry
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    /// <summary>天気取得に流用するプリセット ID。null/空文字のときは緯度・経度から最寄りプリセットを自動選択する。</summary>
    public string? WeatherPresetId { get; set; }
}

/// <summary>
/// 星図（今の空・黄道図・太陽系・ホーム埋め込み星図）の表示レイヤー設定。
/// </summary>
public sealed record StarChartDisplayOptions(
    bool ShowLines,
    bool ShowConstellationNames,
    bool ShowStarNames,
    bool ShowPlanets,
    bool ShowPlanetNames,
    bool ShowSatellites,
    bool ShowSatelliteNames,
    bool ShowAircraft,
    bool ShowAircraftNames,
    bool ShowIss,
    bool ShowGrid,
    bool ShowEcliptic);

/// <summary>
/// アプリ全体の設定モデル。LocalState に JSON 保存される。
/// 認証情報（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）は含めない。
/// </summary>
public sealed class AppSettings
{
    public const string CurrentVersion = "0.1.0";
    public const string GitHubRepo = "ehjivh/Windows-Astroframe";
    public const string DefaultFontFamily = "Yu Gothic UI";

    public const int DefaultRefreshIntervalMinutes = 15;
    public const int MaxRefreshIntervalMinutes = 1440;
    public const int MinWeatherRefreshIntervalMinutes = 5;
    public const int MinSatelliteRefreshIntervalMinutes = 15;
    public const int MinAircraftRefreshIntervalMinutes = 2;
    public const int MinSwitchBotRefreshIntervalMinutes = 5;
    public const int MinCalendarRefreshIntervalMinutes = 5;

    public static IReadOnlyList<(string Key, string Label)> SupportedFonts { get; } = new[]
    {
        ("Yu Gothic UI", "游ゴシック UI（標準）"),
        ("Meiryo UI", "メイリオ UI"),
        ("Meiryo", "メイリオ"),
        ("Yu Mincho", "游明朝"),
        ("BIZ UDPGothic", "BIZ UDPゴシック"),
        ("BIZ UDPMincho", "BIZ UDP明朝"),
        ("UD Digi Kyokasho N-R", "UD デジタル 教科書体 N-R"),
        ("MS UI Gothic", "MS UI Gothic"),
        ("MS PMincho", "MS P明朝"),
    };

    public string ProfileId { get; set; } = "wakayama";
    public List<CustomLocationEntry> CustomLocations { get; set; } = new();

    // 旧 settings.json 移行用（読み込み互換のみ維持し、保存時は書き出さない）
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseManualCoordinates { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ManualLatitude { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ManualLongitude { get; set; }

    public string Screen { get; set; } = "home";
    public string HomeContent { get; set; } = "photo"; // "photo" | "star" | "solar"
    public string Theme { get; set; } = "auto"; // "dark" | "light" | "auto" | "system"
    public bool RedMode { get; set; }

    public bool StartFullScreen { get; set; }
    public bool IsFullScreen { get; set; }
    public bool Autostart { get; set; }

    public string? PhotoDirectory { get; set; }
    public int PhotoIntervalSeconds { get; set; } = 600;
    public bool PhotoPaused { get; set; }

    public string FontFamily { get; set; } = DefaultFontFamily;
    public bool ShowExportButtons { get; set; } = true;
    public string ExportFormat { get; set; } = "png"; // "png" | "pdf"

    public bool AutoSwitch { get; set; } = false;
    public bool ClockAnalog { get; set; }

    // 旧 settings.json 移行用（読み込み互換のみ維持し、保存時は書き出さない）
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StarLabels { get; set; }

    public bool StarLines { get; set; } = true;
    public bool StarConstellationNames { get; set; } = true;
    public bool StarNames { get; set; } = true;
    public bool StarShowPlanets { get; set; } = true;
    public bool StarPlanetNames { get; set; } = true;
    public bool StarSatellites { get; set; } = true;
    public bool StarSatelliteNames { get; set; } = true;
    public bool StarAircraft { get; set; }
    public bool StarAircraftNames { get; set; } = true;
    public bool StarShowIss { get; set; } = true;
    public bool StarShowGrid { get; set; } = true;
    public bool StarShowEcliptic { get; set; } = true;

    public StarChartDisplayOptions GetStarChartOptions() => new(
        ShowLines: StarLines,
        ShowConstellationNames: StarConstellationNames,
        ShowStarNames: StarNames,
        ShowPlanets: StarShowPlanets,
        ShowPlanetNames: StarPlanetNames,
        ShowSatellites: StarSatellites,
        ShowSatelliteNames: StarSatelliteNames,
        ShowAircraft: StarAircraft,
        ShowAircraftNames: StarAircraftNames,
        ShowIss: StarShowIss,
        ShowGrid: StarShowGrid,
        ShowEcliptic: StarShowEcliptic);

    public bool SwitchBotEnabled { get; set; }
    public string? SwitchBotHomeDeviceId { get; set; }
    public List<SwitchBotDeviceEntry> SwitchBotDevices { get; set; } = new();

    public bool GoogleCalendarEnabled { get; set; }
    public bool GoogleCalendarRecurring { get; set; } = true;
    public bool GoogleCalendarDots { get; set; } = true;
    public List<CalendarEntry> GoogleCalendars { get; set; } = new();

    public int WeatherRefreshIntervalMinutes { get; set; } = DefaultRefreshIntervalMinutes;
    public int SatelliteRefreshIntervalMinutes { get; set; } = DefaultRefreshIntervalMinutes;
    public int AircraftRefreshIntervalMinutes { get; set; } = DefaultRefreshIntervalMinutes;
    public int SwitchBotRefreshIntervalMinutes { get; set; } = DefaultRefreshIntervalMinutes;
    public int CalendarRefreshIntervalMinutes { get; set; } = DefaultRefreshIntervalMinutes;

    public static int NormalizeRefreshInterval(int value, int minMinutes)
    {
        if (value <= 0) return DefaultRefreshIntervalMinutes;
        return Math.Clamp(value, minMinutes, MaxRefreshIntervalMinutes);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// 別の AppSettings の内容をディープコピーして反映し、正規化する。
    /// </summary>
    public void CopyFrom(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);

        ProfileId = source.ProfileId;
        CustomLocations = (source.CustomLocations ?? new List<CustomLocationEntry>())
            .Where(c => c is not null)
            .Select(c => new CustomLocationEntry
            {
                Id = c.Id,
                Label = c.Label,
                Latitude = c.Latitude,
                Longitude = c.Longitude,
                WeatherPresetId = c.WeatherPresetId,
            })
            .ToList();

        UseManualCoordinates = source.UseManualCoordinates;
        ManualLatitude = source.ManualLatitude;
        ManualLongitude = source.ManualLongitude;

        Screen = source.Screen;
        HomeContent = source.HomeContent;
        Theme = source.Theme;
        RedMode = source.RedMode;

        StartFullScreen = source.StartFullScreen;
        IsFullScreen = source.IsFullScreen;
        Autostart = source.Autostart;

        PhotoDirectory = source.PhotoDirectory;
        PhotoIntervalSeconds = source.PhotoIntervalSeconds;
        PhotoPaused = source.PhotoPaused;

        FontFamily = source.FontFamily;
        ShowExportButtons = source.ShowExportButtons;
        ExportFormat = source.ExportFormat;

        AutoSwitch = source.AutoSwitch;
        ClockAnalog = source.ClockAnalog;
        StarLabels = source.StarLabels;

        StarLines = source.StarLines;
        StarConstellationNames = source.StarConstellationNames;
        StarNames = source.StarNames;
        StarShowPlanets = source.StarShowPlanets;
        StarPlanetNames = source.StarPlanetNames;
        StarSatellites = source.StarSatellites;
        StarSatelliteNames = source.StarSatelliteNames;
        StarAircraft = source.StarAircraft;
        StarAircraftNames = source.StarAircraftNames;
        StarShowIss = source.StarShowIss;
        StarShowGrid = source.StarShowGrid;
        StarShowEcliptic = source.StarShowEcliptic;

        SwitchBotEnabled = source.SwitchBotEnabled;
        SwitchBotHomeDeviceId = source.SwitchBotHomeDeviceId;
        SwitchBotDevices = (source.SwitchBotDevices ?? new List<SwitchBotDeviceEntry>())
            .Where(d => d is not null)
            .Select(d => new SwitchBotDeviceEntry
            {
                Id = d.Id,
                Label = d.Label,
            })
            .ToList();

        GoogleCalendarEnabled = source.GoogleCalendarEnabled;
        GoogleCalendarRecurring = source.GoogleCalendarRecurring;
        GoogleCalendarDots = source.GoogleCalendarDots;
        GoogleCalendars = (source.GoogleCalendars ?? new List<CalendarEntry>())
            .Where(c => c is not null)
            .Select(c => new CalendarEntry
            {
                Key = c.Key,
                Label = c.Label,
            })
            .ToList();

        WeatherRefreshIntervalMinutes = source.WeatherRefreshIntervalMinutes;
        SatelliteRefreshIntervalMinutes = source.SatelliteRefreshIntervalMinutes;
        AircraftRefreshIntervalMinutes = source.AircraftRefreshIntervalMinutes;
        SwitchBotRefreshIntervalMinutes = source.SwitchBotRefreshIntervalMinutes;
        CalendarRefreshIntervalMinutes = source.CalendarRefreshIntervalMinutes;

        Normalize();
    }

    public static AppSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }
        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            if (loaded.StarLabels.HasValue)
            {
                bool legacyLabels = loaded.StarLabels.Value;
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (!HasPropertyIgnoreCase(root, "starConstellationNames")) loaded.StarConstellationNames = legacyLabels;
                    if (!HasPropertyIgnoreCase(root, "starNames")) loaded.StarNames = legacyLabels;
                    if (!HasPropertyIgnoreCase(root, "starPlanetNames")) loaded.StarPlanetNames = legacyLabels;
                    if (!HasPropertyIgnoreCase(root, "starSatelliteNames")) loaded.StarSatelliteNames = legacyLabels;
                    if (!HasPropertyIgnoreCase(root, "starAircraftNames")) loaded.StarAircraftNames = legacyLabels;
                }
                loaded.StarLabels = null;
            }
            loaded.Normalize();
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static bool HasPropertyIgnoreCase(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public void Normalize()
    {
        CustomLocations ??= new();
        SwitchBotDevices ??= new();
        GoogleCalendars ??= new();

        // 旧プリセット ID（home / work）を wakayama へ移行
        bool isLegacyWakayama = string.IsNullOrWhiteSpace(ProfileId)
            || string.Equals(ProfileId, "home", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ProfileId, "work", StringComparison.OrdinalIgnoreCase);
        if (isLegacyWakayama)
        {
            ProfileId = "wakayama";
        }

        // 旧手動座標設定をカスタム地点へ移行
        if (UseManualCoordinates
            && ManualLatitude is >= -90 and <= 90
            && ManualLongitude is >= -180 and <= 180)
        {
            double lat = ManualLatitude.Value;
            double lon = ManualLongitude.Value;
            var basePreset = LocationProfile.GetById(ProfileId);
            var existing = CustomLocations.FirstOrDefault(c =>
                Math.Abs(c.Latitude - lat) < 1e-6 && Math.Abs(c.Longitude - lon) < 1e-6);
            if (existing is null)
            {
                string migratedId = "custom_migrated";
                int suffix = 1;
                while (CustomLocations.Any(c => string.Equals(c.Id, migratedId, StringComparison.OrdinalIgnoreCase)))
                {
                    suffix++;
                    migratedId = $"custom_migrated_{suffix}";
                }
                existing = new CustomLocationEntry
                {
                    Id = migratedId,
                    Label = $"{basePreset.Label}（手動座標）",
                    Latitude = lat,
                    Longitude = lon,
                    WeatherPresetId = basePreset.Id,
                };
                CustomLocations.Add(existing);
            }
            ProfileId = existing.Id;
        }
        UseManualCoordinates = false;
        ManualLatitude = null;
        ManualLongitude = null;

        // 無効なカスタム地点を除外し、ID の重複・欠落を整える
        var cleaned = new List<CustomLocationEntry>();
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in LocationProfile.Defaults)
        {
            usedIds.Add(p.Id);
        }
        int autoSeq = 1;
        foreach (var entry in CustomLocations)
        {
            if (entry is null) continue;
            string label = entry.Label?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(label)) continue;
            if (double.IsNaN(entry.Latitude) || double.IsInfinity(entry.Latitude) || entry.Latitude is < -90 or > 90) continue;
            if (double.IsNaN(entry.Longitude) || double.IsInfinity(entry.Longitude) || entry.Longitude is < -180 or > 180) continue;

            string id = entry.Id?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id) || usedIds.Contains(id))
            {
                do
                {
                    id = $"custom_{autoSeq++}";
                }
                while (usedIds.Contains(id));
            }
            usedIds.Add(id);

            string? weatherPreset = string.IsNullOrWhiteSpace(entry.WeatherPresetId)
                ? null
                : LocationProfile.IsPresetId(entry.WeatherPresetId) ? entry.WeatherPresetId.Trim() : null;

            cleaned.Add(new CustomLocationEntry
            {
                Id = id,
                Label = label,
                Latitude = entry.Latitude,
                Longitude = entry.Longitude,
                WeatherPresetId = weatherPreset,
            });
        }
        CustomLocations = cleaned;

        // 選択中地点が既定プリセットにもカスタム地点にも無ければ和歌山県へ戻す
        if (!LocationProfile.IsPresetId(ProfileId)
            && !CustomLocations.Any(c => string.Equals(c.Id, ProfileId, StringComparison.OrdinalIgnoreCase)))
        {
            ProfileId = "wakayama";
        }

        PhotoIntervalSeconds = Math.Clamp(PhotoIntervalSeconds, 30, 7200);
        if (HomeContent is not ("photo" or "star" or "solar"))
        {
            HomeContent = "photo";
        }
        if (Theme is not ("dark" or "light" or "auto" or "system"))
        {
            Theme = "auto";
        }
        if (Screen is not ("home" or "calendar" or "clock" or "astro" or "weather" or "starchart" or "settings"))
        {
            Screen = "home";
        }

        string? matchedFont = null;
        if (!string.IsNullOrWhiteSpace(FontFamily))
        {
            foreach (var f in SupportedFonts)
            {
                if (string.Equals(f.Key, FontFamily.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    matchedFont = f.Key;
                    break;
                }
            }
        }
        FontFamily = matchedFont ?? DefaultFontFamily;

        ExportFormat = string.Equals(ExportFormat?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase)
            ? "pdf"
            : "png";

        StarLabels = null;

        // Google カレンダー一覧を整理（null・空キー・重複キーを除去）
        var cleanedCals = new List<CalendarEntry>();
        var usedCalKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cal in GoogleCalendars)
        {
            if (cal is null) continue;
            string key = cal.Key?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(key) || !usedCalKeys.Add(key)) continue;
            string label = string.IsNullOrWhiteSpace(cal.Label) ? "カレンダー" : cal.Label.Trim();
            cleanedCals.Add(new CalendarEntry { Key = key, Label = label });
        }
        GoogleCalendars = cleanedCals;

        WeatherRefreshIntervalMinutes = NormalizeRefreshInterval(WeatherRefreshIntervalMinutes, MinWeatherRefreshIntervalMinutes);
        SatelliteRefreshIntervalMinutes = NormalizeRefreshInterval(SatelliteRefreshIntervalMinutes, MinSatelliteRefreshIntervalMinutes);
        AircraftRefreshIntervalMinutes = NormalizeRefreshInterval(AircraftRefreshIntervalMinutes, MinAircraftRefreshIntervalMinutes);
        SwitchBotRefreshIntervalMinutes = NormalizeRefreshInterval(SwitchBotRefreshIntervalMinutes, MinSwitchBotRefreshIntervalMinutes);
        CalendarRefreshIntervalMinutes = NormalizeRefreshInterval(CalendarRefreshIntervalMinutes, MinCalendarRefreshIntervalMinutes);
    }
}
