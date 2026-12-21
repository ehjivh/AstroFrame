using System.Globalization;
using System.Text.Json;

namespace AstroFrame.Core.Weather;

public sealed record PopSlot(int Hour, int Probability);

public sealed record TempSlot(int Hour, int TemperatureC);

public sealed record HourlyWeatherPoint(int Hour, string TimeLabel, int? Pop, int? TempC);

public sealed class DayForecast
{
    public string Date { get; init; } = string.Empty;
    public string? WeatherCode { get; init; }
    public string? WeatherText { get; init; }
    public string? WindText { get; init; }
    public int? TempMin { get; set; }
    public int? TempMax { get; set; }
    public List<PopSlot> Pops { get; } = new();
    public List<TempSlot> Temps { get; } = new();
}

public sealed record WeeklyForecastDay(
    string Date,
    string? WeatherCode,
    int? Pop,
    string? Reliability,
    int? TempMin,
    int? TempMax);

public sealed record WeatherForecast(
    string? ReportDatetime,
    string? PublishingOffice,
    IReadOnlyList<DayForecast> Days,
    IReadOnlyList<WeeklyForecastDay> Weekly,
    IReadOnlyList<string>? AvailableTempAreas = null,
    string? SelectedTempArea = null);

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// 気象庁「防災気象情報と警戒レベルとの対応について」に基づく警戒レベル相当区分。
/// </summary>
public enum WarningAlertLevel
{
    Unknown = 0,
    Level2 = 2,
    Level3 = 3,
    Level4 = 4,
    Level5 = 5,
}

public sealed record WarningLevelStyle(
    WarningAlertLevel Level,
    RgbColor Background,
    RgbColor Foreground,
    RgbColor Border,
    string Label);

public sealed record WarningLevelGroup(
    WarningAlertLevel Level,
    WarningLevelStyle Style,
    IReadOnlyList<WeatherWarning> Warnings);

/// <summary>
/// 気象庁の防災気象情報・キキクル（CUD 推奨配色セット準拠）の警戒レベル別代表色。
/// 赤色表示モード（暗順応）でも安全情報としてそのまま使用する。
/// </summary>
public static class WarningLevelColors
{
    public static WarningLevelStyle Level5 { get; } = new(
        WarningAlertLevel.Level5,
        new RgbColor(0, 0, 0),
        new RgbColor(255, 255, 255),
        new RgbColor(212, 212, 212),
        "警戒レベル5相当");

    public static WarningLevelStyle Level4 { get; } = new(
        WarningAlertLevel.Level4,
        new RgbColor(170, 0, 170),
        new RgbColor(255, 255, 255),
        new RgbColor(128, 0, 128),
        "警戒レベル4相当");

    public static WarningLevelStyle Level3 { get; } = new(
        WarningAlertLevel.Level3,
        new RgbColor(255, 40, 0),
        new RgbColor(255, 255, 255),
        new RgbColor(204, 32, 0),
        "警戒レベル3相当");

    public static WarningLevelStyle Level2 { get; } = new(
        WarningAlertLevel.Level2,
        new RgbColor(250, 245, 0),
        new RgbColor(0, 0, 0),
        new RgbColor(200, 190, 0),
        "警戒レベル2相当");

    public static WarningLevelStyle Unknown { get; } = new(
        WarningAlertLevel.Unknown,
        new RgbColor(255, 40, 0),
        new RgbColor(255, 255, 255),
        new RgbColor(204, 32, 0),
        "警戒レベル不明");

    public static WarningLevelStyle GetStyle(WarningAlertLevel level) => level switch
    {
        WarningAlertLevel.Level5 => Level5,
        WarningAlertLevel.Level4 => Level4,
        WarningAlertLevel.Level3 => Level3,
        WarningAlertLevel.Level2 => Level2,
        _ => Unknown,
    };
}

public sealed record WeatherWarning(string Code, string Name)
{
    public WarningAlertLevel Level => JmaWeatherParser.GetWarningLevel(this);
}

public sealed record DateWeatherSummary(
    string Date,
    string? WeatherCode,
    string WeatherLabel,
    int? Pop,
    int? TempMin,
    int? TempMax);

public sealed record WeatherSnapshot(
    WeatherForecast? Forecast,
    IReadOnlyList<WeatherWarning> Warnings,
    DateTimeOffset? ForecastFetchedAt,
    DateTimeOffset? WarningFetchedAt,
    bool IsStale,
    string? ErrorMessage = null)
{
    public bool IsForecastOld(DateTimeOffset now, TimeSpan threshold) =>
        ForecastFetchedAt.HasValue && (now - ForecastFetchedAt.Value) >= threshold;
}

/// <summary>
/// 気象庁防災情報 JSON のパーサー。
/// 予報・警報（令和 8 年形式）を解釈し、値が欠損している場合はそのまま欠損として扱う（捏造しない）。
/// Kindle 版 astroframe_weather.lua の移植。
/// </summary>
public static class JmaWeatherParser
{
    public const int ForecastIntervalSeconds = 3600;
    public const int WarningIntervalSeconds = 1800;
    public static readonly TimeSpan OldDataThreshold = TimeSpan.FromHours(2);

    /// <summary>
    /// 気象庁予報 JSON の配信オフィスコードへ読み替える。
    /// 十勝地方（014030）は釧路・根室地方（014100）、奄美地方（460040）は鹿児島県（460100）の JSON に統合されている。
    /// </summary>
    public static string GetForecastOfficeCode(string officeCode) => officeCode switch
    {
        "014030" => "014100",
        "460040" => "460100",
        _ => officeCode,
    };

    public static string GetForecastUrl(string officeCode) =>
        $"https://www.jma.go.jp/bosai/forecast/data/forecast/{GetForecastOfficeCode(officeCode)}.json";

    public static string GetWarningUrl(string officeCode) =>
        $"https://www.jma.go.jp/bosai/warning/data/r8/{officeCode}.json";

    private static readonly Dictionary<string, string> WarningNames = new(StringComparer.Ordinal)
    {
        ["02"] = "暴風雪警報", ["03"] = "大雨警報", ["04"] = "洪水警報",
        ["05"] = "暴風警報", ["06"] = "大雪警報", ["07"] = "波浪警報",
        ["08"] = "高潮警報",
        ["10"] = "大雨注意報", ["12"] = "大雪注意報", ["13"] = "風雪注意報",
        ["14"] = "雷注意報", ["15"] = "強風注意報", ["16"] = "波浪注意報",
        ["17"] = "融雪注意報", ["18"] = "洪水注意報", ["19"] = "高潮注意報",
        ["20"] = "濃霧注意報", ["21"] = "乾燥注意報", ["22"] = "なだれ注意報",
        ["23"] = "低温注意報", ["24"] = "霜注意報", ["25"] = "着氷注意報",
        ["26"] = "着雪注意報",
        ["32"] = "暴風特別警報", ["33"] = "大雨特別警報",
        ["34"] = "高潮特別警報", ["35"] = "波浪特別警報",
        ["36"] = "暴風雪特別警報", ["37"] = "大雪特別警報",
    };

    private static readonly Dictionary<string, string> WeatherCodeLabels = new(StringComparer.Ordinal)
    {
        ["100"] = "晴れ", ["101"] = "晴れ時々くもり", ["102"] = "晴れ一時雨",
        ["103"] = "晴れ時々雨", ["104"] = "晴れ一時雪", ["105"] = "晴れ時々雪",
        ["110"] = "晴れ後時々くもり", ["111"] = "晴れ後くもり",
        ["112"] = "晴れ後一時雨", ["113"] = "晴れ後時々雨", ["114"] = "晴れ後雨",
        ["200"] = "くもり", ["201"] = "くもり時々晴れ", ["202"] = "くもり一時雨",
        ["203"] = "くもり時々雨", ["204"] = "くもり一時雪",
        ["205"] = "くもり時々雪", ["210"] = "くもり後時々晴れ",
        ["211"] = "くもり後晴れ", ["212"] = "くもり後一時雨",
        ["213"] = "くもり後時々雨", ["214"] = "くもり後雨",
        ["300"] = "雨", ["301"] = "雨時々晴れ", ["302"] = "雨時々止む",
        ["303"] = "雨時々雪", ["308"] = "雨で暴風を伴う",
        ["311"] = "雨後晴れ", ["313"] = "雨後くもり", ["314"] = "雨後時々雪",
        ["400"] = "雪", ["401"] = "雪時々晴れ", ["402"] = "雪時々止む",
        ["403"] = "雪時々雨", ["411"] = "雪後晴れ", ["413"] = "雪後くもり",
    };

    public static string GetCodeLabel(string? code)
    {
        if (string.IsNullOrEmpty(code)) return string.Empty;
        if (WeatherCodeLabels.TryGetValue(code, out var label)) return label;
        return code[0] switch
        {
            '1' => "晴れ",
            '2' => "くもり",
            '3' => "雨",
            '4' => "雪",
            _ => code,
        };
    }

    public static string GetWarningName(string code) =>
        WarningNames.TryGetValue(code, out var name) ? name : $"警報・注意報{code}";

    /// <summary>
    /// 警報・注意報の名称接尾辞（特別警報／危険警報／警報／注意報）を優先し、
    /// 判定できない場合は気象庁コード体系から警戒レベル相当区分を返す。
    /// 未知のコード・名称は安全側に倒すため Unknown として返す。
    /// </summary>
    public static WarningAlertLevel GetWarningLevel(WeatherWarning? warning) =>
        warning is null ? WarningAlertLevel.Unknown : GetWarningLevel(warning.Code, warning.Name);

    public static WarningAlertLevel GetWarningLevel(string? code, string? name = null)
    {
        string trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.EndsWith("特別警報", StringComparison.Ordinal)) return WarningAlertLevel.Level5;
        if (trimmedName.EndsWith("危険警報", StringComparison.Ordinal)) return WarningAlertLevel.Level4;
        if (trimmedName.EndsWith("警報", StringComparison.Ordinal)) return WarningAlertLevel.Level3;
        if (trimmedName.EndsWith("注意報", StringComparison.Ordinal)) return WarningAlertLevel.Level2;
        return GetWarningLevelByCode(code);
    }

    private static WarningAlertLevel GetWarningLevelByCode(string? code) => code?.Trim() switch
    {
        "32" or "33" or "34" or "35" or "36" or "37" => WarningAlertLevel.Level5,
        "02" or "03" or "04" or "05" or "06" or "07" or "08" => WarningAlertLevel.Level3,
        "10" or "12" or "13" or "14" or "15" or "16" or "17" or "18" or "19" or "20" or "21" or "22" or "23" or "24" or "25" or "26"
            => WarningAlertLevel.Level2,
        _ => WarningAlertLevel.Unknown,
    };

    private static int GetWarningLevelPriority(WarningAlertLevel level) => level switch
    {
        WarningAlertLevel.Level5 => 50,
        WarningAlertLevel.Level4 => 40,
        WarningAlertLevel.Level3 => 30,
        WarningAlertLevel.Unknown => 25,
        WarningAlertLevel.Level2 => 20,
        _ => 0,
    };

    /// <summary>
    /// 発表中の警報・注意報のうち最も高い警戒レベル相当区分を返す。
    /// 未知コードは注意報（レベル2）より優先して安全側（Unknown）とする。
    /// </summary>
    public static WarningAlertLevel? GetHighestWarningLevel(IEnumerable<WeatherWarning>? warnings)
    {
        if (warnings is null) return null;
        WarningAlertLevel? highest = null;
        int bestPriority = int.MinValue;
        foreach (var warning in warnings)
        {
            if (warning is null) continue;
            var level = GetWarningLevel(warning);
            int priority = GetWarningLevelPriority(level);
            if (!highest.HasValue || priority > bestPriority)
            {
                highest = level;
                bestPriority = priority;
            }
        }
        return highest;
    }

    /// <summary>
    /// 警報・注意報を警戒レベル相当区分ごとにまとめ、優先順位降順（5 → 4 → 3 → 不明 → 2）で返す。
    /// 各グループ内の並び順は元の列挙順を維持する。
    /// </summary>
    public static IReadOnlyList<WarningLevelGroup> GroupWarningsByLevel(IEnumerable<WeatherWarning>? warnings)
    {
        if (warnings is null) return Array.Empty<WarningLevelGroup>();
        var buckets = new Dictionary<WarningAlertLevel, List<WeatherWarning>>();
        foreach (var warning in warnings)
        {
            if (warning is null) continue;
            var level = GetWarningLevel(warning);
            if (!buckets.TryGetValue(level, out var list))
            {
                list = new List<WeatherWarning>();
                buckets[level] = list;
            }
            list.Add(warning);
        }
        if (buckets.Count == 0) return Array.Empty<WarningLevelGroup>();

        return buckets
            .OrderByDescending(kv => GetWarningLevelPriority(kv.Key))
            .Select(kv => new WarningLevelGroup(kv.Key, WarningLevelColors.GetStyle(kv.Key), kv.Value))
            .ToList();
    }

    public static string GetIconKind(string? code)
    {
        if (string.IsNullOrEmpty(code)) return "unknown";
        if (code is "201" or "210" or "211") return "partly_cloudy";
        return code[0] switch
        {
            '1' => code.Length >= 3 && code[2] is '1' or '0' && code != "100" ? "partly_cloudy" : "sunny",
            '2' => code.Length >= 3 && code[2] is '2' or '3' or '4' ? "cloudy_rain" : "cloudy",
            '3' => "rain",
            '4' => "snow",
            _ => "unknown",
        };
    }

    /// <summary>
    /// 指定日の天気を短期予報（Days）および週間予報（Weekly）から抽出する。
    /// データが無い日は null を返す。
    /// </summary>
    public static DateWeatherSummary? FindForecastForDate(WeatherForecast? forecast, DateOnly date)
    {
        if (forecast is null) return null;
        string dateStr = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        foreach (var day in forecast.Days)
        {
            if (string.Equals(day.Date, dateStr, StringComparison.Ordinal))
            {
                string label = !string.IsNullOrWhiteSpace(day.WeatherText)
                    ? day.WeatherText.Trim()
                    : GetCodeLabel(day.WeatherCode);
                int? maxPop = day.Pops.Count > 0 ? day.Pops.Max(p => p.Probability) : null;
                return new DateWeatherSummary(day.Date, day.WeatherCode, label, maxPop, day.TempMin, day.TempMax);
            }
        }

        foreach (var day in forecast.Weekly)
        {
            if (string.Equals(day.Date, dateStr, StringComparison.Ordinal))
            {
                return new DateWeatherSummary(
                    day.Date,
                    day.WeatherCode,
                    GetCodeLabel(day.WeatherCode),
                    day.Pop,
                    day.TempMin,
                    day.TempMax);
            }
        }

        return null;
    }

    /// <summary>
    /// 今日の降水確率・気温の時系列スロットを時刻昇順で統合して返す。
    /// データが無い場合は空リストを返す。
    /// </summary>
    public static IReadOnlyList<HourlyWeatherPoint> BuildTodayTimeline(DayForecast? day)
    {
        if (day is null) return Array.Empty<HourlyWeatherPoint>();
        var map = new SortedDictionary<int, (int? Pop, int? Temp)>();
        foreach (var p in day.Pops)
        {
            map.TryGetValue(p.Hour, out var cur);
            map[p.Hour] = (p.Probability, cur.Temp);
        }
        foreach (var t in day.Temps)
        {
            map.TryGetValue(t.Hour, out var cur);
            map[t.Hour] = (cur.Pop, t.TemperatureC);
        }
        if (map.Count == 0) return Array.Empty<HourlyWeatherPoint>();

        var result = new List<HourlyWeatherPoint>(map.Count);
        foreach (var (hour, vals) in map)
        {
            result.Add(new HourlyWeatherPoint(hour, $"{hour}時", vals.Pop, vals.Temp));
        }
        return result;
    }

    /// <summary>
    /// 予報 JSON 内の気温エリア名一覧（代表地点順・重複除去）を抽出する。
    /// 不正または空 JSON の場合は空配列を返す。
    /// </summary>
    public static IReadOnlyList<string> ExtractTempAreas(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            return ExtractTempAreasFromRoot(doc.RootElement);
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static IReadOnlyList<string> ExtractTempAreasFromRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void CollectFromTimeSeries(JsonElement timeSeries)
        {
            if (!timeSeries.TryGetProperty("areas", out var areas) || areas.ValueKind != JsonValueKind.Array)
            {
                return;
            }
            foreach (var area in areas.EnumerateArray())
            {
                if (!area.TryGetProperty("area", out var info)) continue;
                string? name = GetString(info, "name");
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                {
                    result.Add(name);
                }
            }
        }

        if (root[0].TryGetProperty("timeSeries", out var ts)
            && ts.ValueKind == JsonValueKind.Array
            && ts.GetArrayLength() > 2)
        {
            CollectFromTimeSeries(ts[2]);
        }

        if (result.Count == 0
            && root.GetArrayLength() > 1
            && root[1].TryGetProperty("timeSeries", out var wtsArr)
            && wtsArr.ValueKind == JsonValueKind.Array
            && wtsArr.GetArrayLength() > 1)
        {
            CollectFromTimeSeries(wtsArr[1]);
        }

        return result;
    }

    public static WeatherForecast? ParseForecast(string? json, string subareaCode, string tempAreaName, string? officeCode = null)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return null;

            var first = root[0];
            string? report = GetString(first, "reportDatetime");
            string? office = GetString(first, "publishingOffice");
            var days = new List<DayForecast>();
            var weekly = new List<WeeklyForecastDay>();
            var availableTempAreas = ExtractTempAreasFromRoot(root);
            string? selectedTempArea = null;

            if (first.TryGetProperty("timeSeries", out var ts) && ts.ValueKind == JsonValueKind.Array)
            {
                // timeSeries[0]: 天気・風
                if (ts.GetArrayLength() > 0)
                {
                    var weatherTs = ts[0];
                    var area = FindArea(weatherTs, subareaCode, null);
                    if (area.HasValue && weatherTs.TryGetProperty("timeDefines", out var tds))
                    {
                        for (int i = 0; i < tds.GetArrayLength(); i++)
                        {
                            string? iso = tds[i].GetString();
                            days.Add(new DayForecast
                            {
                                Date = DateOf(iso),
                                WeatherCode = GetArrayString(area.Value, "weatherCodes", i),
                                WeatherText = GetArrayString(area.Value, "weathers", i),
                                WindText = GetArrayString(area.Value, "winds", i),
                            });
                        }
                    }
                }

                // timeSeries[1]: 6時間ごとの降水確率
                if (ts.GetArrayLength() > 1)
                {
                    var popTs = ts[1];
                    var area = FindArea(popTs, subareaCode, null);
                    if (area.HasValue && popTs.TryGetProperty("timeDefines", out var tds))
                    {
                        for (int i = 0; i < tds.GetArrayLength(); i++)
                        {
                            string? iso = tds[i].GetString();
                            string date = DateOf(iso);
                            int hour = HourOf(iso);
                            int? pop = ParseNullableInt(GetArrayString(area.Value, "pops", i));
                            if (pop.HasValue)
                            {
                                foreach (var day in days)
                                {
                                    if (day.Date == date)
                                    {
                                        day.Pops.Add(new PopSlot(hour, pop.Value));
                                    }
                                }
                            }
                        }
                    }
                }

                // timeSeries[2]: 最低／最高気温
                if (ts.GetArrayLength() > 2)
                {
                    var tempTs = ts[2];
                    var area = FindArea(tempTs, null, tempAreaName);
                    if (area.HasValue && area.Value.TryGetProperty("area", out var tempAreaInfo))
                    {
                        selectedTempArea = GetString(tempAreaInfo, "name");
                    }
                    if (area.HasValue && tempTs.TryGetProperty("timeDefines", out var tds))
                    {
                        for (int i = 0; i < tds.GetArrayLength(); i++)
                        {
                            string? iso = tds[i].GetString();
                            string date = DateOf(iso);
                            int hour = HourOf(iso);
                            int? temp = ParseNullableInt(GetArrayString(area.Value, "temps", i));
                            if (temp.HasValue)
                            {
                                foreach (var day in days)
                                {
                                    if (day.Date == date)
                                    {
                                        day.Temps.Add(new TempSlot(hour, temp.Value));
                                        if (hour < 9) day.TempMin = temp.Value;
                                        else day.TempMax = temp.Value;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // 週間予報
            if (root.GetArrayLength() > 1 && root[1].TryGetProperty("timeSeries", out var wtsArr) && wtsArr.ValueKind == JsonValueKind.Array)
            {
                JsonElement? wts = wtsArr.GetArrayLength() > 0 ? wtsArr[0] : null;
                JsonElement? tts = wtsArr.GetArrayLength() > 1 ? wtsArr[1] : null;
                JsonElement? wArea = wts.HasValue ? FindWeeklyArea(wts.Value, subareaCode, officeCode) : null;
                JsonElement? tArea = tts.HasValue ? FindArea(tts.Value, null, selectedTempArea ?? tempAreaName) : null;
                if (selectedTempArea is null && tArea.HasValue && tArea.Value.TryGetProperty("area", out var wtAreaInfo))
                {
                    selectedTempArea = GetString(wtAreaInfo, "name");
                }

                if (wts.HasValue && wArea.HasValue && wts.Value.TryGetProperty("timeDefines", out var tds))
                {
                    for (int i = 0; i < tds.GetArrayLength(); i++)
                    {
                        string? iso = tds[i].GetString();
                        weekly.Add(new WeeklyForecastDay(
                            DateOf(iso),
                            GetArrayString(wArea.Value, "weatherCodes", i),
                            ParseNullableInt(GetArrayString(wArea.Value, "pops", i)),
                            GetArrayString(wArea.Value, "reliabilities", i),
                            tArea.HasValue ? ParseNullableInt(GetArrayString(tArea.Value, "tempsMin", i)) : null,
                            tArea.HasValue ? ParseNullableInt(GetArrayString(tArea.Value, "tempsMax", i)) : null));
                    }
                }
            }

            return new WeatherForecast(report, office, days, weekly, availableTempAreas, selectedTempArea);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 令和 8 年形式の警報 JSON（電文配列）を発表時刻順にマージし、指定市町村の有効な警報・注意報を返す。
    /// </summary>
    public static IReadOnlyList<WeatherWarning> ParseWarnings(string? json, string municipalityCode)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<WeatherWarning>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array) return Array.Empty<WeatherWarning>();

            var items = new List<(string ReportTime, JsonElement Element)>();
            foreach (var item in root.EnumerateArray())
            {
                items.Add((GetString(item, "reportDatetime") ?? string.Empty, item));
            }
            items.Sort((a, b) => string.CompareOrdinal(a.ReportTime, b.ReportTime));

            var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (_, item) in items)
            {
                if (!item.TryGetProperty("warning", out var warning)
                    || !warning.TryGetProperty("class20Items", out var areaItems)
                    || areaItems.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var areaItem in areaItems.EnumerateArray())
                {
                    if (GetString(areaItem, "areaCode") != municipalityCode) continue;
                    if (!areaItem.TryGetProperty("kinds", out var kinds) || kinds.ValueKind != JsonValueKind.Array) continue;

                    foreach (var kind in kinds.EnumerateArray())
                    {
                        string? status = GetString(kind, "status");
                        string? code = GetString(kind, "code");
                        if (status == "発表警報・注意報はなし")
                        {
                            active.Clear();
                        }
                        else if (!string.IsNullOrEmpty(code))
                        {
                            if (status == "解除") active.Remove(code);
                            else active.Add(code);
                        }
                    }
                }
            }

            return active
                .OrderBy(c => c, StringComparer.Ordinal)
                .Select(c => new WeatherWarning(c, GetWarningName(c)))
                .ToList();
        }
        catch
        {
            return Array.Empty<WeatherWarning>();
        }
    }

    private static string DateOf(string? iso) =>
        !string.IsNullOrEmpty(iso) && iso.Length >= 10 ? iso[..10] : string.Empty;

    private static int HourOf(string? iso) =>
        !string.IsNullOrEmpty(iso) && iso.Length >= 13
        && int.TryParse(iso.AsSpan(11, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)
            ? h
            : 0;

    private static string? GetString(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static string? GetArrayString(JsonElement el, string prop, int index)
    {
        if (!el.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array || index >= arr.GetArrayLength())
        {
            return null;
        }
        var item = arr[index];
        return item.ValueKind switch
        {
            JsonValueKind.String => item.GetString(),
            JsonValueKind.Number => item.GetRawText(),
            _ => null,
        };
    }

    private static int? ParseNullableInt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
    }

    private static JsonElement? FindWeeklyArea(JsonElement timeSeries, string? subareaCode, string? officeCode)
    {
        if (!timeSeries.TryGetProperty("areas", out var areas) || areas.ValueKind != JsonValueKind.Array || areas.GetArrayLength() == 0)
        {
            return null;
        }
        if (!string.IsNullOrEmpty(subareaCode))
        {
            foreach (var area in areas.EnumerateArray())
            {
                if (area.TryGetProperty("area", out var info) && GetString(info, "code") == subareaCode)
                {
                    return area;
                }
            }
        }
        if (!string.IsNullOrEmpty(officeCode))
        {
            foreach (var area in areas.EnumerateArray())
            {
                if (area.TryGetProperty("area", out var info) && GetString(info, "code") == officeCode)
                {
                    return area;
                }
            }
        }
        return areas[0];
    }

    private static JsonElement? FindArea(JsonElement timeSeries, string? code, string? name)
    {
        if (!timeSeries.TryGetProperty("areas", out var areas) || areas.ValueKind != JsonValueKind.Array || areas.GetArrayLength() == 0)
        {
            return null;
        }
        foreach (var area in areas.EnumerateArray())
        {
            if (!area.TryGetProperty("area", out var info)) continue;
            if (!string.IsNullOrEmpty(code) && GetString(info, "code") == code) return area;
            if (!string.IsNullOrEmpty(name) && GetString(info, "name") == name) return area;
        }
        return areas[0];
    }
}
