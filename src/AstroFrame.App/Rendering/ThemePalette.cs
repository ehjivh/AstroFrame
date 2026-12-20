using Windows.UI;

namespace AstroFrame.App.Rendering;

/// <summary>
/// ダーク／ライト両モードの配色定義。
/// </summary>
public sealed record ThemePalette(
    Color Background,
    Color Surface,
    Color Foreground,
    Color Subtext,
    Color Line,
    Color Faint,
    Color Accent,
    Color WarningBg,
    Color WarningFg,
    Color MoonLit,
    Color MoonDark)
{
    public static ThemePalette Dark { get; } = new(
        Background: Color.FromArgb(255, 13, 17, 23),
        Surface: Color.FromArgb(255, 22, 27, 34),
        Foreground: Color.FromArgb(255, 235, 240, 247),
        Subtext: Color.FromArgb(255, 155, 165, 180),
        Line: Color.FromArgb(255, 65, 76, 92),
        Faint: Color.FromArgb(255, 100, 118, 145),
        Accent: Color.FromArgb(255, 110, 175, 255),
        WarningBg: Color.FromArgb(255, 130, 32, 32),
        WarningFg: Color.FromArgb(255, 255, 238, 220),
        MoonLit: Color.FromArgb(255, 245, 236, 198),
        MoonDark: Color.FromArgb(255, 28, 34, 44));

    public static ThemePalette Light { get; } = new(
        Background: Color.FromArgb(255, 246, 247, 249),
        Surface: Color.FromArgb(255, 255, 255, 255),
        Foreground: Color.FromArgb(255, 22, 28, 36),
        Subtext: Color.FromArgb(255, 92, 102, 116),
        Line: Color.FromArgb(255, 198, 205, 214),
        Faint: Color.FromArgb(255, 145, 158, 175),
        Accent: Color.FromArgb(255, 28, 92, 190),
        WarningBg: Color.FromArgb(255, 200, 42, 42),
        WarningFg: Color.FromArgb(255, 255, 255, 255),
        MoonLit: Color.FromArgb(255, 238, 220, 150),
        MoonDark: Color.FromArgb(255, 42, 48, 58));

    public static ThemePalette Get(bool isDark) => isDark ? Dark : Light;
}
