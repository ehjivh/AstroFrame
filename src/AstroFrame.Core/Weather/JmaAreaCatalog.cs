using System.Reflection;
using System.Text.Json;

namespace AstroFrame.Core.Weather;

public sealed record JmaCenter(
    string Code,
    string Name,
    string EnName,
    string OfficeName,
    IReadOnlyList<string> ChildOfficeCodes);

public sealed record JmaOffice(
    string Code,
    string Name,
    string EnName,
    string OfficeName,
    string CenterCode,
    string CenterName,
    IReadOnlyList<string> ChildClass10Codes);

public sealed record JmaClass10Area(
    string Code,
    string Name,
    string EnName,
    string OfficeCode,
    string OfficeName,
    string OfficeWeatherStation,
    string CenterCode,
    string CenterName,
    string AreaLabel,
    string WeeklyLabel,
    string DefaultMunicipalityCode,
    string DefaultMunicipalityName,
    IReadOnlyList<string> MunicipalityCodes);

public sealed record JmaMunicipality(
    string Code,
    string Name,
    string EnName,
    string Kana,
    string Class15Code,
    string Class15Name,
    string Class10Code,
    string OfficeCode);

/// <summary>
/// 埋め込みリソース Data/jma-area.json を読み込むオフライン気象庁予報区カタログ。
/// 出典: 気象庁（公共データ利用規約（第1.0版））
/// URL: https://www.jma.go.jp/bosai/common/const/area.json
/// 取得日: 2026-12-20（centers 11 / offices 58 / class10s 142 / class15s 375 / class20s 1805）
/// </summary>
public sealed class JmaAreaCatalog
{
    public const string SourceName = "気象庁";
    public const string SourceLicense = "公共データ利用規約（第1.0版）";
    public const string SourceUrl = "https://www.jma.go.jp/bosai/common/const/area.json";
    public const string FetchedDate = "2026-12-20";
    private const string EmbeddedResourceName = "AstroFrame.Core.Data.jma-area.json";

    private static readonly Lazy<JmaAreaCatalog> DefaultInstance = new(LoadEmbedded);
    public static JmaAreaCatalog Default => DefaultInstance.Value;

    public IReadOnlyList<JmaCenter> Centers { get; }
    public IReadOnlyList<JmaOffice> Offices { get; }
    public IReadOnlyList<JmaClass10Area> Class10Areas { get; }
    public IReadOnlyList<JmaMunicipality> Municipalities { get; }

    private readonly Dictionary<string, JmaCenter> _centersByCode;
    private readonly Dictionary<string, JmaOffice> _officesByCode;
    private readonly Dictionary<string, JmaClass10Area> _class10ByCode;
    private readonly Dictionary<string, JmaMunicipality> _municipalitiesByCode;
    private readonly Dictionary<string, IReadOnlyList<JmaClass10Area>> _class10ByOffice;
    private readonly Dictionary<string, IReadOnlyList<JmaMunicipality>> _municipalitiesByClass10;
    private readonly Dictionary<string, IReadOnlyList<JmaMunicipality>> _municipalitiesByOffice;
    private readonly Dictionary<string, string> _class10MunicipalitySearchText;

    private JmaAreaCatalog(
        IReadOnlyList<JmaCenter> centers,
        IReadOnlyList<JmaOffice> offices,
        IReadOnlyList<JmaClass10Area> class10Areas,
        IReadOnlyList<JmaMunicipality> municipalities)
    {
        Centers = centers;
        Offices = offices;
        Class10Areas = class10Areas;
        Municipalities = municipalities;

        _centersByCode = centers.ToDictionary(c => c.Code, StringComparer.Ordinal);
        _officesByCode = offices.ToDictionary(o => o.Code, StringComparer.Ordinal);
        _class10ByCode = class10Areas.ToDictionary(a => a.Code, StringComparer.Ordinal);
        _municipalitiesByCode = municipalities.ToDictionary(m => m.Code, StringComparer.Ordinal);

        _class10ByOffice = class10Areas
            .GroupBy(a => a.OfficeCode, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<JmaClass10Area>)g.ToList(),
                StringComparer.Ordinal);

        _municipalitiesByClass10 = municipalities
            .GroupBy(m => m.Class10Code, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<JmaMunicipality>)g.OrderBy(m => m.Code, StringComparer.Ordinal).ToList(),
                StringComparer.Ordinal);

        _municipalitiesByOffice = municipalities
            .GroupBy(m => m.OfficeCode, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<JmaMunicipality>)g.OrderBy(m => m.Code, StringComparer.Ordinal).ToList(),
                StringComparer.Ordinal);

        _class10MunicipalitySearchText = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var area in class10Areas)
        {
            if (_municipalitiesByClass10.TryGetValue(area.Code, out var muns))
            {
                _class10MunicipalitySearchText[area.Code] = string.Join(
                    " ",
                    muns.Select(m => $"{m.Name} {m.Kana} {m.EnName}"));
            }
            else
            {
                _class10MunicipalitySearchText[area.Code] = string.Empty;
            }
        }
    }

    public static JmaAreaCatalog LoadEmbedded()
    {
        var asm = typeof(JmaAreaCatalog).GetTypeInfo().Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソース {EmbeddedResourceName} が見つかりません。");
        return LoadFromStream(stream);
    }

    public static JmaAreaCatalog LoadFromStream(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        return BuildFromDocument(doc.RootElement);
    }

    public static JmaAreaCatalog LoadFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return BuildFromDocument(doc.RootElement);
    }

    private static JmaAreaCatalog BuildFromDocument(JsonElement root)
    {
        var centers = new List<JmaCenter>();
        var centerMap = new Dictionary<string, JmaCenter>(StringComparer.Ordinal);
        if (root.TryGetProperty("centers", out var centersEl) && centersEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in centersEl.EnumerateObject())
            {
                var el = prop.Value;
                var center = new JmaCenter(
                    prop.Name,
                    GetString(el, "name"),
                    GetString(el, "enName"),
                    GetString(el, "officeName"),
                    GetStringArray(el, "children"));
                centers.Add(center);
                centerMap[center.Code] = center;
            }
        }

        var offices = new List<JmaOffice>();
        var officeMap = new Dictionary<string, JmaOffice>(StringComparer.Ordinal);
        if (root.TryGetProperty("offices", out var officesEl) && officesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in officesEl.EnumerateObject())
            {
                var el = prop.Value;
                string centerCode = GetString(el, "parent");
                string centerName = centerMap.TryGetValue(centerCode, out var c) ? c.Name : string.Empty;
                var office = new JmaOffice(
                    prop.Name,
                    GetString(el, "name"),
                    GetString(el, "enName"),
                    GetString(el, "officeName"),
                    centerCode,
                    centerName,
                    GetStringArray(el, "children"));
                offices.Add(office);
                officeMap[office.Code] = office;
            }
        }

        var rawClass10 = new Dictionary<string, (string Name, string EnName, string Parent, List<string> Children)>(StringComparer.Ordinal);
        if (root.TryGetProperty("class10s", out var c10El) && c10El.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in c10El.EnumerateObject())
            {
                var el = prop.Value;
                rawClass10[prop.Name] = (
                    GetString(el, "name"),
                    GetString(el, "enName"),
                    GetString(el, "parent"),
                    GetStringArray(el, "children"));
            }
        }

        var rawClass15 = new Dictionary<string, (string Name, string Parent, List<string> Children)>(StringComparer.Ordinal);
        if (root.TryGetProperty("class15s", out var c15El) && c15El.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in c15El.EnumerateObject())
            {
                var el = prop.Value;
                rawClass15[prop.Name] = (
                    GetString(el, "name"),
                    GetString(el, "parent"),
                    GetStringArray(el, "children"));
            }
        }

        var rawClass20 = new Dictionary<string, (string Name, string EnName, string Kana, string Parent)>(StringComparer.Ordinal);
        if (root.TryGetProperty("class20s", out var c20El) && c20El.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in c20El.EnumerateObject())
            {
                var el = prop.Value;
                rawClass20[prop.Name] = (
                    GetString(el, "name"),
                    GetString(el, "enName"),
                    GetString(el, "kana"),
                    GetString(el, "parent"));
            }
        }

        var municipalities = new List<JmaMunicipality>(rawClass20.Count);
        var municipalityNameMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (mCode, m) in rawClass20.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            string c15Code = m.Parent;
            string c15Name = string.Empty;
            string c10Code = string.Empty;
            string officeCode = string.Empty;
            if (rawClass15.TryGetValue(c15Code, out var c15))
            {
                c15Name = c15.Name;
                c10Code = c15.Parent;
                if (rawClass10.TryGetValue(c10Code, out var c10))
                {
                    officeCode = c10.Parent;
                }
            }
            municipalities.Add(new JmaMunicipality(
                mCode,
                m.Name,
                m.EnName,
                m.Kana,
                c15Code,
                c15Name,
                c10Code,
                officeCode));
            municipalityNameMap[mCode] = m.Name;
        }

        var class10Areas = new List<JmaClass10Area>(rawClass10.Count);
        var addedClass10 = new HashSet<string>(StringComparer.Ordinal);

        void AddClass10(string code, JmaOffice? office)
        {
            if (!addedClass10.Add(code)) return;
            if (!rawClass10.TryGetValue(code, out var c10)) return;

            var resolvedOffice = office ?? (officeMap.TryGetValue(c10.Parent, out var o) ? o : null);
            string officeCode = resolvedOffice?.Code ?? c10.Parent;
            string officeName = resolvedOffice?.Name ?? string.Empty;
            string officeStation = resolvedOffice?.OfficeName ?? string.Empty;
            string centerCode = resolvedOffice?.CenterCode ?? string.Empty;
            string centerName = resolvedOffice?.CenterName ?? string.Empty;

            var munCodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c15Code in c10.Children)
            {
                if (!rawClass15.TryGetValue(c15Code, out var c15)) continue;
                foreach (var mCode in c15.Children)
                {
                    if (rawClass20.ContainsKey(mCode))
                    {
                        munCodes.Add(mCode);
                    }
                }
            }
            var sortedMunCodes = munCodes.OrderBy(x => x, StringComparer.Ordinal).ToList();
            string defaultMunCode = sortedMunCodes.Count > 0 ? sortedMunCodes[0] : string.Empty;
            string defaultMunName = !string.IsNullOrEmpty(defaultMunCode) && municipalityNameMap.TryGetValue(defaultMunCode, out var mn)
                ? mn
                : string.Empty;

            class10Areas.Add(new JmaClass10Area(
                code,
                c10.Name,
                c10.EnName,
                officeCode,
                officeName,
                officeStation,
                centerCode,
                centerName,
                BuildAreaLabel(officeName, c10.Name),
                officeName,
                defaultMunCode,
                defaultMunName,
                sortedMunCodes));
        }

        // 各 office の children 順に並べて北から南の自然な一覧順とする
        foreach (var office in offices)
        {
            foreach (var c10Code in office.ChildClass10Codes)
            {
                AddClass10(c10Code, office);
            }
        }
        // 万一 office.children から漏れた class10 があれば末尾へ追加
        foreach (var code in rawClass10.Keys.OrderBy(x => x, StringComparer.Ordinal))
        {
            AddClass10(code, null);
        }

        return new JmaAreaCatalog(centers, offices, class10Areas, municipalities);
    }

    public static string BuildAreaLabel(string officeName, string class10Name)
    {
        if (string.Equals(class10Name, officeName, StringComparison.Ordinal))
        {
            return class10Name;
        }
        if (string.Equals(officeName, "沖縄本島地方", StringComparison.Ordinal)
            && class10Name.StartsWith("本島", StringComparison.Ordinal))
        {
            return "沖縄" + class10Name;
        }
        if (class10Name.EndsWith("地方", StringComparison.Ordinal)
            || class10Name.Contains("諸島", StringComparison.Ordinal)
            || string.Equals(class10Name, "久米島", StringComparison.Ordinal))
        {
            return class10Name;
        }
        int parenIdx = officeName.IndexOf('（');
        string pref = parenIdx >= 0 ? officeName[..parenIdx] : officeName;
        if (pref.EndsWith("都", StringComparison.Ordinal)
            || pref.EndsWith("道", StringComparison.Ordinal)
            || pref.EndsWith("府", StringComparison.Ordinal)
            || pref.EndsWith("県", StringComparison.Ordinal))
        {
            return pref + class10Name;
        }
        return string.IsNullOrEmpty(officeName) ? class10Name : $"{officeName} {class10Name}";
    }

    public static string FormatClass10Display(JmaClass10Area area) =>
        string.Equals(area.OfficeName, area.AreaLabel, StringComparison.Ordinal)
            ? $"{area.AreaLabel}（{area.CenterName}）"
            : $"{area.AreaLabel}（{area.OfficeName} / {area.CenterName}）";

    public JmaCenter? FindCenter(string? code) =>
        !string.IsNullOrWhiteSpace(code) && _centersByCode.TryGetValue(code.Trim(), out var c) ? c : null;

    public JmaOffice? FindOffice(string? code) =>
        !string.IsNullOrWhiteSpace(code) && _officesByCode.TryGetValue(code.Trim(), out var o) ? o : null;

    public JmaClass10Area? FindClass10(string? code) =>
        !string.IsNullOrWhiteSpace(code) && _class10ByCode.TryGetValue(code.Trim(), out var a) ? a : null;

    public JmaMunicipality? FindMunicipality(string? code) =>
        !string.IsNullOrWhiteSpace(code) && _municipalitiesByCode.TryGetValue(code.Trim(), out var m) ? m : null;

    public IReadOnlyList<JmaClass10Area> GetClass10AreasForOffice(string? officeCode) =>
        !string.IsNullOrWhiteSpace(officeCode) && _class10ByOffice.TryGetValue(officeCode.Trim(), out var list)
            ? list
            : Array.Empty<JmaClass10Area>();

    public IReadOnlyList<JmaMunicipality> GetMunicipalitiesForClass10(string? class10Code) =>
        !string.IsNullOrWhiteSpace(class10Code) && _municipalitiesByClass10.TryGetValue(class10Code.Trim(), out var list)
            ? list
            : Array.Empty<JmaMunicipality>();

    public IReadOnlyList<JmaMunicipality> GetMunicipalitiesForOffice(string? officeCode) =>
        !string.IsNullOrWhiteSpace(officeCode) && _municipalitiesByOffice.TryGetValue(officeCode.Trim(), out var list)
            ? list
            : Array.Empty<JmaMunicipality>();

    public IReadOnlyList<JmaClass10Area> SearchClass10(string? query)
    {
        var tokens = SplitQueryTokens(query);
        if (tokens.Length == 0)
        {
            return Class10Areas;
        }

        var matches = new List<(JmaClass10Area Area, int MaxRank, int TotalRank, int Index)>();
        for (int i = 0; i < Class10Areas.Count; i++)
        {
            var area = Class10Areas[i];
            int maxRank = 0;
            int totalRank = 0;
            bool allMatched = true;

            foreach (var token in tokens)
            {
                int rank = GetClass10TokenRank(area, token);
                if (rank < 0)
                {
                    allMatched = false;
                    break;
                }
                if (rank > maxRank) maxRank = rank;
                totalRank += rank;
            }

            if (allMatched)
            {
                matches.Add((area, maxRank, totalRank, i));
            }
        }

        matches.Sort((a, b) =>
        {
            int cmp = a.TotalRank.CompareTo(b.TotalRank);
            if (cmp != 0) return cmp;
            cmp = a.MaxRank.CompareTo(b.MaxRank);
            if (cmp != 0) return cmp;
            return a.Index.CompareTo(b.Index);
        });

        var result = new List<JmaClass10Area>(matches.Count);
        foreach (var item in matches)
        {
            result.Add(item.Area);
        }
        return result;
    }

    private int GetClass10TokenRank(JmaClass10Area area, string token)
    {
        if (area.AreaLabel.StartsWith(token, StringComparison.OrdinalIgnoreCase)
            || area.Name.StartsWith(token, StringComparison.OrdinalIgnoreCase)
            || area.OfficeName.StartsWith(token, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        if (area.AreaLabel.Contains(token, StringComparison.OrdinalIgnoreCase)
            || area.Name.Contains(token, StringComparison.OrdinalIgnoreCase)
            || area.OfficeName.Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        var office = FindOffice(area.OfficeCode);
        var center = FindCenter(area.CenterCode);
        if (area.OfficeWeatherStation.Contains(token, StringComparison.OrdinalIgnoreCase)
            || area.EnName.Contains(token, StringComparison.OrdinalIgnoreCase)
            || (office is not null && office.EnName.Contains(token, StringComparison.OrdinalIgnoreCase))
            || area.Code.Contains(token, StringComparison.OrdinalIgnoreCase)
            || area.OfficeCode.Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }
        if (area.CenterName.Contains(token, StringComparison.OrdinalIgnoreCase)
            || (center is not null && center.EnName.Contains(token, StringComparison.OrdinalIgnoreCase)))
        {
            return 3;
        }
        if (_class10MunicipalitySearchText.TryGetValue(area.Code, out var munText)
            && munText.Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            return 4;
        }
        return -1;
    }

    public IReadOnlyList<JmaMunicipality> SearchMunicipalities(string? query, string? class10Code = null)
    {
        bool scoped = !string.IsNullOrWhiteSpace(class10Code);
        IReadOnlyList<JmaMunicipality> source = scoped
            ? GetMunicipalitiesForClass10(class10Code)
            : Municipalities;

        var tokens = SplitQueryTokens(query);
        if (tokens.Length == 0)
        {
            return source;
        }

        var matches = new List<(JmaMunicipality Municipality, int MaxRank, int TotalRank, int Index)>();
        for (int i = 0; i < source.Count; i++)
        {
            var m = source[i];
            int maxRank = 0;
            int totalRank = 0;
            bool allMatched = true;

            foreach (var token in tokens)
            {
                int rank = GetMunicipalityTokenRank(m, token, includeParent: !scoped);
                if (rank < 0)
                {
                    allMatched = false;
                    break;
                }
                if (rank > maxRank) maxRank = rank;
                totalRank += rank;
            }

            if (allMatched)
            {
                matches.Add((m, maxRank, totalRank, i));
            }
        }

        matches.Sort((a, b) =>
        {
            int cmp = a.TotalRank.CompareTo(b.TotalRank);
            if (cmp != 0) return cmp;
            cmp = a.MaxRank.CompareTo(b.MaxRank);
            if (cmp != 0) return cmp;
            return a.Index.CompareTo(b.Index);
        });

        var result = new List<JmaMunicipality>(matches.Count);
        foreach (var item in matches)
        {
            result.Add(item.Municipality);
        }
        return result;
    }

    private int GetMunicipalityTokenRank(JmaMunicipality m, string token, bool includeParent)
    {
        if (m.Name.StartsWith(token, StringComparison.OrdinalIgnoreCase)
            || m.Kana.StartsWith(token, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        if (m.Name.Contains(token, StringComparison.OrdinalIgnoreCase)
            || m.Kana.Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }
        if (m.EnName.Contains(token, StringComparison.OrdinalIgnoreCase)
            || m.Code.Contains(token, StringComparison.OrdinalIgnoreCase)
            || m.Class15Name.Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }
        if (includeParent)
        {
            var area = FindClass10(m.Class10Code);
            if (area is not null
                && (area.AreaLabel.Contains(token, StringComparison.OrdinalIgnoreCase)
                    || area.OfficeName.Contains(token, StringComparison.OrdinalIgnoreCase)))
            {
                return 3;
            }
        }
        return -1;
    }

    private static string[] SplitQueryTokens(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<string>();
        }
        return query.Split(new[] { ' ', '　', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string GetString(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? string.Empty
            : string.Empty;

    private static List<string> GetStringArray(JsonElement el, string prop)
    {
        var list = new List<string>();
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return list;
        }
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                string? s = item.GetString();
                if (!string.IsNullOrEmpty(s))
                {
                    list.Add(s);
                }
            }
        }
        return list;
    }
}
