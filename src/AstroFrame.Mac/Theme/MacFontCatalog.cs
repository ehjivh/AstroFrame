using Avalonia.Media;

namespace AstroFrame.Mac.Theme;

/// <summary>
/// macOS 向けの日本語フォント候補一覧。
/// Core の AppSettings.FontFamily は Windows 向けフォント一覧で正規化されるため、
/// Mac 版では MacSettingsDocument.MacFontFamily に保存する。
/// </summary>
public static class MacFontCatalog
{
    public const string DefaultFontKey = "Hiragino Sans";

    public static IReadOnlyList<(string Key, string Label)> SupportedFonts { get; } = new[]
    {
        ("Hiragino Sans", "ヒラギノ角ゴシック（標準）"),
        ("Hiragino Mincho ProN", "ヒラギノ明朝 ProN"),
        ("Hiragino Maru Gothic ProN", "ヒラギノ丸ゴ ProN"),
        ("YuGothic", "游ゴシック"),
        ("YuMincho", "游明朝"),
        ("Toppan Bunkyu Gothic", "凸版文久ゴシック"),
        ("Toppan Bunkyu Mincho", "凸版文久明朝"),
        ("Klee", "クレー"),
        ("Tsukushi A Round Gothic", "筑紫A丸ゴシック"),
        ("Osaka", "Osaka"),
    };

    public static string NormalizeFontKey(string? raw)
    {
        if (!string.IsNullOrWhiteSpace(raw))
        {
            string trimmed = raw.Trim();
            foreach (var (key, _) in SupportedFonts)
            {
                if (string.Equals(key, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return key;
                }
            }
        }
        return DefaultFontKey;
    }

    public static FontFamily ResolveFontFamily(string? fontKey) =>
        OperatingSystem.IsMacOS() ? new FontFamily(NormalizeFontKey(fontKey)) : FontFamily.Default;
}
