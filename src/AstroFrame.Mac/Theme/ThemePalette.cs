using Avalonia.Media;

namespace AstroFrame.Mac.Theme;

/// <summary>
/// ダーク／ライト／赤色表示モードの配色定義。
/// Windows 版（AstroFrame.App.Rendering.ThemePalette）と同一の RGB 値を使用する。
/// </summary>
public sealed record ThemePalette(
    bool IsRedMode,
    Color Background,
    Color Surface,
    Color Foreground,
    Color Subtext,
    Color Line,
    Color Faint,
    Color Accent,
    Color WarningBg,
    Color WarningFg,
    Color StaleBg,
    Color StaleFg,
    Color MoonLit,
    Color MoonDark,
    Color SunColor,
    Color PlanetColor,
    Color SatelliteColor,
    Color AircraftColor,
    Color HolidayColor,
    Color SaturdayColor)
{
    public static FontFamily DefaultFontFamily { get; } =
        OperatingSystem.IsMacOS() ? new FontFamily("Hiragino Sans") : FontFamily.Default;

    public static ThemePalette Dark { get; } = new(
        IsRedMode: false,
        Background: Color.FromArgb(255, 13, 17, 23),
        Surface: Color.FromArgb(255, 22, 27, 34),
        Foreground: Color.FromArgb(255, 235, 240, 247),
        Subtext: Color.FromArgb(255, 155, 165, 180),
        Line: Color.FromArgb(255, 65, 76, 92),
        Faint: Color.FromArgb(255, 100, 118, 145),
        Accent: Color.FromArgb(255, 110, 175, 255),
        WarningBg: Color.FromArgb(255, 130, 32, 32),
        WarningFg: Color.FromArgb(255, 255, 238, 220),
        StaleBg: Color.FromArgb(255, 120, 53, 15),
        StaleFg: Color.FromArgb(255, 254, 243, 199),
        MoonLit: Color.FromArgb(255, 245, 236, 198),
        MoonDark: Color.FromArgb(255, 28, 34, 44),
        SunColor: Color.FromArgb(255, 250, 195, 72),
        PlanetColor: Color.FromArgb(255, 255, 210, 130),
        SatelliteColor: Color.FromArgb(255, 130, 230, 190),
        AircraftColor: Color.FromArgb(255, 255, 165, 120),
        HolidayColor: Color.FromArgb(255, 248, 113, 113),
        SaturdayColor: Color.FromArgb(255, 96, 165, 250));

    public static ThemePalette Light { get; } = new(
        IsRedMode: false,
        Background: Color.FromArgb(255, 255, 255, 255),
        Surface: Color.FromArgb(255, 246, 247, 249),
        Foreground: Color.FromArgb(255, 18, 22, 28),
        Subtext: Color.FromArgb(255, 90, 100, 112),
        Line: Color.FromArgb(255, 198, 205, 214),
        Faint: Color.FromArgb(255, 140, 150, 164),
        Accent: Color.FromArgb(255, 28, 92, 190),
        WarningBg: Color.FromArgb(255, 200, 42, 42),
        WarningFg: Color.FromArgb(255, 255, 255, 255),
        StaleBg: Color.FromArgb(255, 254, 243, 199),
        StaleFg: Color.FromArgb(255, 120, 53, 15),
        MoonLit: Color.FromArgb(255, 238, 220, 150),
        MoonDark: Color.FromArgb(255, 42, 48, 58),
        SunColor: Color.FromArgb(255, 217, 138, 22),
        PlanetColor: Color.FromArgb(255, 178, 102, 20),
        SatelliteColor: Color.FromArgb(255, 16, 128, 96),
        AircraftColor: Color.FromArgb(255, 196, 78, 32),
        HolidayColor: Color.FromArgb(255, 200, 48, 48),
        SaturdayColor: Color.FromArgb(255, 36, 98, 198));

    public static ThemePalette Red { get; } = new(
        IsRedMode: true,
        Background: Color.FromArgb(255, 10, 0, 0),
        Surface: Color.FromArgb(255, 22, 3, 3),
        Foreground: Color.FromArgb(255, 235, 72, 58),
        Subtext: Color.FromArgb(255, 168, 46, 38),
        Line: Color.FromArgb(255, 88, 20, 18),
        Faint: Color.FromArgb(255, 120, 32, 28),
        Accent: Color.FromArgb(255, 255, 96, 76),
        WarningBg: Color.FromArgb(255, 95, 12, 10),
        WarningFg: Color.FromArgb(255, 255, 130, 110),
        StaleBg: Color.FromArgb(255, 58, 10, 8),
        StaleFg: Color.FromArgb(255, 235, 96, 80),
        MoonLit: Color.FromArgb(255, 220, 62, 48),
        MoonDark: Color.FromArgb(255, 28, 4, 4),
        SunColor: Color.FromArgb(255, 240, 82, 64),
        PlanetColor: Color.FromArgb(255, 245, 92, 74),
        SatelliteColor: Color.FromArgb(255, 210, 66, 52),
        AircraftColor: Color.FromArgb(255, 255, 108, 86),
        HolidayColor: Color.FromArgb(255, 255, 110, 92),
        SaturdayColor: Color.FromArgb(255, 198, 56, 46));

    public static ThemePalette Get(bool isDark, bool isRedMode = false) =>
        isRedMode ? Red : (isDark ? Dark : Light);
}
