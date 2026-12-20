using Windows.ApplicationModel;

namespace AstroFrame.App.Services;

/// <summary>
/// 実行時が MSIX パッケージ環境かどうかを 1 箇所で判定する。
/// </summary>
public static class AppRuntimeEnvironment
{
    private static readonly Lazy<bool> PackagedLazy = new(DetectIsPackaged);

    public static bool IsPackaged => PackagedLazy.Value;

    private static bool DetectIsPackaged()
    {
        try
        {
            _ = Package.Current.Id;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
