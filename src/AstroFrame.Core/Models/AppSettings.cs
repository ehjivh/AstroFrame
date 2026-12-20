using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstroFrame.Core.Models;

/// <summary>
/// SwitchBot 温湿度計の登録情報（トークン・シークレット等の認証情報はここには置かず PasswordVault に保存する）。
/// </summary>
public sealed class SwitchBotDeviceEntry
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = "気温";
}

/// <summary>
/// Google カレンダーの登録名（非公開 iCal URL はここには置かず PasswordVault に保存する）。
/// </summary>
public sealed class CalendarEntry
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = "カレンダー";
}

/// <summary>
/// アプリ全体の設定モデル。LocalState に JSON 保存される。
/// 認証情報（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）は含めない。
/// </summary>
public sealed class AppSettings
{
    public const string CurrentVersion = "0.1.0";
    public const string GitHubRepo = "ehjivh/Windows-Kindle-Astroframe";

    public string ProfileId { get; set; } = "home";
    public bool UseManualCoordinates { get; set; }
    public double? ManualLatitude { get; set; }
    public double? ManualLongitude { get; set; }

    public string Screen { get; set; } = "home";
    public string HomeContent { get; set; } = "photo"; // "photo" | "star" | "solar"
    public string Theme { get; set; } = "dark"; // "dark" | "light" | "auto"
    public string PowerMode { get; set; } = "auto"; // "mains" | "battery" | "auto"

    public bool StartFullScreen { get; set; }
    public bool IsFullScreen { get; set; }
    public bool Autostart { get; set; }

    public string? PhotoDirectory { get; set; }
    public int PhotoIntervalSeconds { get; set; } = 600;
    public bool PhotoPaused { get; set; }

    public bool AutoSwitch { get; set; } = true;
    public bool NightDim { get; set; } = true;
    public bool UltraLowPower { get; set; }

    /// <summary>画面の明るさ（1〜24、24が最も明るい。Windowsでは減光オーバーレイの不透明度で表現する）。</summary>
    public int Brightness { get; set; } = 24;
    public bool ClockAnalog { get; set; }

    public bool StarLabels { get; set; } = true;
    public bool StarLines { get; set; } = true;
    public bool StarSatellites { get; set; } = true;
    public bool StarAircraft { get; set; }

    public bool SwitchBotEnabled { get; set; }
    public string? SwitchBotHomeDeviceId { get; set; }
    public List<SwitchBotDeviceEntry> SwitchBotDevices { get; set; } = new();

    public bool GoogleCalendarEnabled { get; set; }
    public bool GoogleCalendarRecurring { get; set; } = true;
    public bool GoogleCalendarDots { get; set; } = true;
    public List<CalendarEntry> GoogleCalendars { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static AppSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }
        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            loaded.Normalize();
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Normalize()
    {
        Brightness = Math.Clamp(Brightness, 1, 24);
        PhotoIntervalSeconds = Math.Clamp(PhotoIntervalSeconds, 30, 7200);
        if (HomeContent is not ("photo" or "star" or "solar"))
        {
            HomeContent = "photo";
        }
        if (Theme is not ("dark" or "light" or "auto"))
        {
            Theme = "dark";
        }
        if (PowerMode is not ("mains" or "battery" or "auto"))
        {
            PowerMode = "auto";
        }
        if (Screen is not ("home" or "calendar" or "clock" or "astro" or "weather" or "starchart" or "settings"))
        {
            Screen = "home";
        }
        SwitchBotDevices ??= new();
        GoogleCalendars ??= new();
    }
}
