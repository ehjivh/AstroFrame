using System.Reflection;
using System.Xml.Linq;

namespace AstroFrame.Mac.Services;

/// <summary>
/// LaunchAgent（~/Library/LaunchAgents/com.github.ehjivh.astroframe.plist）で
/// macOS ログイン時起動を管理する。
/// </summary>
public sealed class MacAutostartService
{
    public const string Label = "com.github.ehjivh.astroframe";

    public string PlistPath { get; }

    public MacAutostartService()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        PlistPath = Path.Combine(home, "Library", "LaunchAgents", $"{Label}.plist");
    }

    public bool IsEnabled() => OperatingSystem.IsMacOS() && File.Exists(PlistPath);

    public (bool Success, bool IsEnabled, string Message) SetEnabled(bool enable)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return (false, false, "ログイン時起動（LaunchAgent）は macOS でのみ利用できます。");
        }

        if (!enable)
        {
            try
            {
                if (File.Exists(PlistPath))
                {
                    File.Delete(PlistPath);
                }
                return (true, false, "ログイン時起動を解除しました（LaunchAgent plist を削除）。");
            }
            catch (Exception ex)
            {
                return (false, IsEnabled(), $"LaunchAgent plist の削除に失敗しました: {ex.Message}");
            }
        }

        var (args, resolveError) = ResolveProgramArguments();
        if (args is null || args.Count == 0)
        {
            return (false, IsEnabled(), resolveError ?? "アプリの実行パスを解決できませんでした。");
        }

        try
        {
            string? dir = Path.GetDirectoryName(PlistPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string plistXml = BuildPlistXml(args);
            string tmp = $"{PlistPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tmp, plistXml);
            File.Move(tmp, PlistPath, overwrite: true);

            return (true, true, $"ログイン時起動を登録しました（{PlistPath}）。");
        }
        catch (Exception ex)
        {
            return (false, IsEnabled(), $"LaunchAgent plist の作成に失敗しました: {ex.Message}");
        }
    }

    /// <summary>
    /// 実行ファイルパスを解決する。dotnet run 等でホストが dotnet の場合はエントリアセンブリ DLL を引数に加える。
    /// </summary>
    public static (IReadOnlyList<string>? Arguments, string? Error) ResolveProgramArguments()
    {
        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
        {
            return (null, "実行ファイルパス（Environment.ProcessPath）を取得できませんでした。");
        }

        string hostName = Path.GetFileNameWithoutExtension(processPath);
        if (string.Equals(hostName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            string? entryLocation = Assembly.GetEntryAssembly()?.Location;
            if (!string.IsNullOrWhiteSpace(entryLocation)
                && entryLocation.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                && File.Exists(entryLocation))
            {
                return (new[] { processPath, entryLocation }, null);
            }
            return (null, "dotnet ホスト経由で実行されていますが、エントリ DLL のパスを特定できませんでした。.app バンドルまたは実行バイナリから起動して設定してください。");
        }

        return (new[] { processPath }, null);
    }

    private static string BuildPlistXml(IReadOnlyList<string> programArguments)
    {
        var argsArray = new XElement(
            "array",
            programArguments.Select(a => new XElement("string", a)));

        var dict = new XElement(
            "dict",
            new XElement("key", "Label"),
            new XElement("string", Label),
            new XElement("key", "ProgramArguments"),
            argsArray,
            new XElement("key", "RunAtLoad"),
            new XElement("true"),
            new XElement("key", "KeepAlive"),
            new XElement("false"));

        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XDocumentType(
                "plist",
                "-//Apple//DTD PLIST 1.0//EN",
                "http://www.apple.com/DTDs/PropertyList-1.0.dtd",
                null),
            new XElement("plist", new XAttribute("version", "1.0"), dict));

        return doc.Declaration + Environment.NewLine + doc.ToString();
    }
}
