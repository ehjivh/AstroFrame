using System.Text.Json;
using System.Text.Json.Serialization;
using AstroFrame.Core.Models;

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
/// AppSettings を内包しつつウィンドウ配置を保持する。
/// </summary>
public sealed class MacSettingsDocument
{
    public AppSettings Settings { get; set; } = new();
    public MacWindowPlacement Window { get; set; } = new();
}

/// <summary>
/// ~/Library/Application Support/AstroFrame/settings-mac.json への保存・読み込みを担当する。
/// 認証情報は含めない。
/// </summary>
public sealed class MacSettingsStore
{
    public const string FileName = "settings-mac.json";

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

    public MacSettingsDocument Load()
    {
        var fallback = new MacSettingsDocument();
        fallback.Settings.Normalize();
        fallback.Window.Normalize();

        try
        {
            if (!File.Exists(FilePath))
            {
                return fallback;
            }
            string json = File.ReadAllText(FilePath);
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
            return loaded;
        }
        catch
        {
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

            Directory.CreateDirectory(DirectoryPath);
            string json = JsonSerializer.Serialize(document, JsonOptions);
            File.WriteAllText(FilePath, json);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
