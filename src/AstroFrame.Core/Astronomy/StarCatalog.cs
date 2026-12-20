using System.Reflection;
using System.Text.Json;

namespace AstroFrame.Core.Astronomy;

public readonly record struct CatalogStar(double RaDeg, double DecDeg, double Mag, int Hip);

public readonly record struct ConstellationSegment(string Constellation, int StartIndex, int EndIndex);

public readonly record struct BrightStarLabel(int StarIndex, string NameJa, double Mag);

/// <summary>
/// 埋め込みリソース Data/stardata.json（日本式星座線・藤井結び）を読み込むカタログ。
/// 出典: Astro_Commons（CC BY 4.0）および HYG Database v4.1（CC BY-SA 4.0）。
/// </summary>
public sealed class StarCatalog
{
    public IReadOnlyList<CatalogStar> Stars { get; }
    public IReadOnlyList<ConstellationSegment> Segments { get; }
    public IReadOnlyDictionary<string, string> ConstellationNames { get; }
    public IReadOnlyList<BrightStarLabel> BrightStars { get; }

    private static readonly Lazy<StarCatalog> DefaultInstance = new(LoadEmbedded);
    public static StarCatalog Default => DefaultInstance.Value;

    private StarCatalog(
        IReadOnlyList<CatalogStar> stars,
        IReadOnlyList<ConstellationSegment> segments,
        IReadOnlyDictionary<string, string> constellationNames,
        IReadOnlyList<BrightStarLabel> brightStars)
    {
        Stars = stars;
        Segments = segments;
        ConstellationNames = constellationNames;
        BrightStars = brightStars;
    }

    public static StarCatalog LoadEmbedded()
    {
        var asm = typeof(StarCatalog).GetTypeInfo().Assembly;
        const string resourceName = "AstroFrame.Core.Data.stardata.json";
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"埋め込みリソース {resourceName} が見つかりません。");
        return LoadFromStream(stream);
    }

    public static StarCatalog LoadFromStream(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        var stars = new List<CatalogStar>();
        foreach (var el in root.GetProperty("stars").EnumerateArray())
        {
            stars.Add(new CatalogStar(
                el.GetProperty("ra").GetDouble(),
                el.GetProperty("dec").GetDouble(),
                el.GetProperty("mag").GetDouble(),
                el.TryGetProperty("hip", out var hip) ? hip.GetInt32() : 0));
        }

        var segments = new List<ConstellationSegment>();
        foreach (var el in root.GetProperty("segments").EnumerateArray())
        {
            segments.Add(new ConstellationSegment(
                el[0].GetString() ?? string.Empty,
                el[1].GetInt32(),
                el[2].GetInt32()));
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in root.GetProperty("constellation_names").EnumerateObject())
        {
            names[prop.Name] = prop.Value.GetString() ?? prop.Name;
        }

        var bright = new List<BrightStarLabel>();
        foreach (var el in root.GetProperty("bright").EnumerateArray())
        {
            bright.Add(new BrightStarLabel(
                el[0].GetInt32(),
                el[1].GetString() ?? string.Empty,
                el[2].GetDouble()));
        }

        return new StarCatalog(stars, segments, names, bright);
    }

    /// <summary>
    /// 高度・方位を「天頂中心・地平線外周・北上・東左」の円盤座標へ投影する。
    /// </summary>
    public static (double X, double Y) ProjectAltAz(double altitudeDeg, double azimuthDeg, double cx, double cy, double radius)
    {
        double r = (90.0 - Math.Max(altitudeDeg, 0.0)) / 90.0 * radius;
        double azRad = azimuthDeg * Math.PI / 180.0;
        return (cx - r * Math.Sin(azRad), cy - r * Math.Cos(azRad));
    }
}
