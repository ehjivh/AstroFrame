using AstroFrame.Core.Logic;

namespace AstroFrame.Mac.Services;

/// <summary>
/// ローカル写真フォルダの走査とシャッフル再生を管理する。外部送信およびアプリ内コピーは行わない。
/// </summary>
public sealed class MacPhotoService
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp",
    };

    private readonly PhotoPlaylist _playlist = new();

    public string? LoadedDirectory { get; private set; }
    public int PhotoCount => _playlist.Count;
    public string? CurrentPath => _playlist.Current;

    public bool IsDirectoryMissing =>
        !string.IsNullOrWhiteSpace(LoadedDirectory) && !Directory.Exists(LoadedDirectory);

    public void Reload(string? directory)
    {
        LoadedDirectory = string.IsNullOrWhiteSpace(directory) ? null : directory.Trim();
        var files = Scan(LoadedDirectory);
        _playlist.SetItems(files);
        if (files.Count > 0)
        {
            _playlist.Next();
        }
    }

    public string? Next(string? directory)
    {
        string? normalized = string.IsNullOrWhiteSpace(directory) ? null : directory.Trim();
        if (!string.Equals(LoadedDirectory, normalized, StringComparison.Ordinal))
        {
            Reload(normalized);
            return _playlist.Current;
        }
        return _playlist.Next();
    }

    public static IReadOnlyList<string> Scan(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return Array.Empty<string>();
        }
        try
        {
            return Directory.EnumerateFiles(directory)
                .Where(path => Extensions.Contains(Path.GetExtension(path)))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
