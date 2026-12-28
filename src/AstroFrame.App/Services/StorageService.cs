using Windows.Storage;

namespace AstroFrame.App.Services;

/// <summary>
/// アプリ更新や再インストールで消えにくいデータ領域（LocalState）への読み書きを担当する。
/// 非パッケージ実行時は %LocalAppData%\AstroFrameWindows へフォールバックする。
/// </summary>
public sealed class StorageService
{
    public static StorageService Instance { get; } = new();

    public string DataDirectory { get; }

    private StorageService()
    {
        string dir;
        if (AppRuntimeEnvironment.IsPackaged)
        {
            try
            {
                dir = ApplicationData.Current.LocalFolder.Path;
            }
            catch
            {
                dir = GetFallbackDataDirectory();
            }
        }
        else
        {
            dir = GetFallbackDataDirectory();
        }
        DataDirectory = dir;
        Directory.CreateDirectory(DataDirectory);
    }

    private static string GetFallbackDataDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AstroFrameWindows");

    public string GetPath(string fileName) => Path.Combine(DataDirectory, fileName);

    public string? ReadText(string fileName)
    {
        try
        {
            string path = GetPath(fileName);
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }
            // 更新・配布形態の切替（MSIX LocalState ⇔ exe %LocalAppData%）で
            // 保存先が変わった場合は、旧保存先から引き継ぐ。
            string alternate = Path.Combine(GetAlternateDataDirectory(), fileName);
            if (!string.Equals(alternate, path, StringComparison.OrdinalIgnoreCase) && File.Exists(alternate))
            {
                string content = File.ReadAllText(alternate);
                WriteText(fileName, content);
                return content;
            }
            // 本体が欠けた場合は直前のバックアップから復旧する。
            string backup = path + ".bak";
            return File.Exists(backup) ? File.ReadAllText(backup) : null;
        }
        catch
        {
            return null;
        }
    }

    private string GetAlternateDataDirectory()
    {
        // 現在がパッケージ版（LocalState）なら exe 版の保存先、その逆も同様。
        string fallback = GetFallbackDataDirectory();
        if (!string.Equals(DataDirectory, fallback, StringComparison.OrdinalIgnoreCase))
        {
            return fallback;
        }
        try
        {
            return ApplicationData.Current.LocalFolder.Path;
        }
        catch
        {
            return fallback;
        }
    }

    public bool WriteText(string fileName, string content)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            string path = GetPath(fileName);
            string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tmp, content);
            if (File.Exists(path))
            {
                File.Copy(path, path + ".bak", overwrite: true);
            }
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void DeleteFile(string fileName)
    {
        try
        {
            string path = GetPath(fileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 削除失敗でアプリを落とさない
        }
    }

    public DateTimeOffset? GetLastWriteTime(string fileName)
    {
        try
        {
            string path = GetPath(fileName);
            return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null;
        }
        catch
        {
            return null;
        }
    }

    public void AppendLog(string message)
    {
        try
        {
            string path = GetPath("astroframe.log");
            string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
            File.AppendAllText(path, line);
        }
        catch
        {
            // ログ書き込み失敗でアプリを落とさない
        }
    }
}
