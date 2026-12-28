using System.Text.Json;
using System.Text.Json.Serialization;
using AstroFrame.Core.Models;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Services;

/// <summary>
/// ウィンドウのサイズ・位置の保存モデル。
/// </summary>
public sealed class MacWindowPlacement
{
    public const double DefaultWidth = 1280;
    public const double DefaultHeight = 800;
    public const double MinWidth = 900;
    public const double MinHeight = 600;

    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    public int? X { get; set; }
    public int? Y { get; set; }

    public void Normalize()
    {
        if (double.IsNaN(Width) || double.IsInfinity(Width) || Width < MinWidth)
        {
            Width = DefaultWidth;
        }
        if (double.IsNaN(Height) || double.IsInfinity(Height) || Height < MinHeight)
        {
            Height = DefaultHeight;
        }
        Width = Math.Max(MinWidth, Width);
        Height = Math.Max(MinHeight, Height);
    }
}

/// <summary>
/// Mac 版設定ファイルのルート構造（settings-mac.json）。
/// AppSettings を内包しつつウィンドウ配置・macOS フォント名・Mac 固有設定を保持する。
/// </summary>
public sealed class MacSettingsDocument
{
    public AppSettings Settings { get; set; } = new();
    public MacWindowPlacement Window { get; set; } = new();
    public string? MacFontFamily { get; set; } = MacFontCatalog.DefaultFontKey;
    public bool ClockShowSeconds { get; set; } = true;
    public bool PreventSleep { get; set; }
    public bool CheckUpdatesOnStartup { get; set; }
}

/// <summary>
/// ~/Library/Application Support/AstroFrame/ 配下の設定・キャッシュ・ログ保存を担当する。
/// 認証情報は含めない。
/// </summary>
public sealed class MacSettingsStore
{
    public const string FileName = "settings-mac.json";
    public const string LogFileName = "astroframe.log";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string DirectoryPath { get; }
    public string FilePath { get; }

    public MacSettingsStore()
    {
        if (OperatingSystem.IsMacOS())
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            DirectoryPath = Path.Combine(home, "Library", "Application Support", "AstroFrame");
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            DirectoryPath = Path.Combine(appData, "AstroFrame");
        }
        FilePath = Path.Combine(DirectoryPath, FileName);
    }

    public string GetPath(string fileName) => Path.Combine(DirectoryPath, fileName);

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
            Directory.CreateDirectory(DirectoryPath);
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

    public bool DeleteFile(string fileName)
    {
        try
        {
            string path = GetPath(fileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void AppendLog(string message)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            string path = GetPath(LogFileName);
            string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
            File.AppendAllText(path, line);
        }
        catch
        {
            // ログ書き込み失敗でアプリを落とさない
        }
    }

    public MacSettingsDocument Load()
    {
        var fallback = new MacSettingsDocument();
        fallback.Settings.CalendarRefreshIntervalMinutes = 60;
        fallback.Settings.Normalize();
        fallback.Window.Normalize();
        fallback.MacFontFamily = MacFontCatalog.NormalizeFontKey(fallback.MacFontFamily);

        try
        {
            string sourcePath = File.Exists(FilePath) ? FilePath : FilePath + ".bak";
            if (!File.Exists(sourcePath))
            {
                return fallback;
            }
            string json = File.ReadAllText(sourcePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return fallback;
            }
            var loaded = JsonSerializer.Deserialize<MacSettingsDocument>(json, JsonOptions);
            if (loaded is null)
            {
                return fallback;
            }
            loaded.Settings ??= new AppSettings();
            loaded.Window ??= new MacWindowPlacement();
            loaded.Settings.Normalize();
            loaded.Window.Normalize();
            loaded.MacFontFamily = MacFontCatalog.NormalizeFontKey(loaded.MacFontFamily);
            return loaded;
        }
        catch
        {
            // 本体が壊れている場合は直前のバックアップから復旧を試みる。
            try
            {
                string backup = FilePath + ".bak";
                if (File.Exists(backup))
                {
                    var loaded = JsonSerializer.Deserialize<MacSettingsDocument>(File.ReadAllText(backup), JsonOptions);
                    if (loaded is not null)
                    {
                        loaded.Settings ??= new AppSettings();
                        loaded.Window ??= new MacWindowPlacement();
                        loaded.Settings.Normalize();
                        loaded.Window.Normalize();
                        loaded.MacFontFamily = MacFontCatalog.NormalizeFontKey(loaded.MacFontFamily);
                        return loaded;
                    }
                }
            }
            catch
            {
                // バックアップも読めない場合は既定値へ
            }
            return fallback;
        }
    }

    public bool Save(MacSettingsDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            document.Settings ??= new AppSettings();
            document.Window ??= new MacWindowPlacement();
            document.Settings.Normalize();
            document.Window.Normalize();
            document.MacFontFamily = MacFontCatalog.NormalizeFontKey(document.MacFontFamily);

            string json = JsonSerializer.Serialize(document, JsonOptions);
            return WriteText(FileName, json);
        }
        catch
        {
            return false;
        }
    }
}
