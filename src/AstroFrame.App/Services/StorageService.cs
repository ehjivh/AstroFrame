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
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch
        {
            return null;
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
