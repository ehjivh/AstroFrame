using System.Text.RegularExpressions;
using AstroFrame.Core.Models;

namespace AstroFrame.Core.Logic;

public sealed record ReleaseInfo(string Tag, string Url);

/// <summary>
/// 画面遷移・自動切替・祝日計算・プレイリスト・バージョン比較などの純粋ロジック。
/// Kindle 版 astroframe_logic.lua の移植。
/// </summary>
public static class ScheduleLogic
{
    public static IReadOnlyList<string> CycleScreens { get; } = new[]
    {
        "home", "calendar", "clock", "astro", "weather", "starchart",
    };

    public static IReadOnlyList<string> AllScreens { get; } = new[]
    {
        "home", "calendar", "clock", "astro", "weather", "starchart", "settings",
    };

    private static readonly string[] WeekdaysJa = { "日", "月", "火", "水", "木", "金", "土" };

    public static string GetScreenLabel(string id) => id switch
    {
        "home" => "ホーム",
        "calendar" => "カレンダー",
        "clock" => "時計",
        "astro" => "天文",
        "weather" => "天気",
        "starchart" => "星図",
        "settings" => "設定",
        _ => "ホーム",
    };

    public static string GetWeekdayJa(DayOfWeek dow) => WeekdaysJa[(int)dow];

    public static string FormatTime(DateTimeOffset dt) => dt.ToString("HH:mm");

    public static string FormatDateJa(DateTimeOffset dt) =>
        $"{dt.Year}年{dt.Month}月{dt.Day}日（{WeekdaysJa[(int)dt.DayOfWeek]}）";

    public static string FormatDateJa(DateOnly d) =>
        $"{d.Year}年{d.Month}月{d.Day}日（{WeekdaysJa[(int)d.DayOfWeek]}）";

    /// <summary>
    /// 時計画面の 2 段表示用テキスト（1段目: 日付と（曜日）、2段目: 地点と月齢）を返す。
    /// </summary>
    public static (string DateLine, string DetailLine) FormatClockFooter(
        DateTimeOffset dt, string locationLabel, double moonAgeDays, string phaseNameJa) =>
        (FormatDateJa(dt), $"{locationLabel}　月齢 {moonAgeDays:F1}（{phaseNameJa}）");

    public static double SecondsToNextMinute(DateTimeOffset dt)
    {
        double s = dt.Second + dt.Millisecond / 1000.0;
        return Math.Max(0.2, 60.0 - s + 0.2);
    }

    public static string CycleScreen(string current, int dir)
    {
        int n = CycleScreens.Count;
        for (int i = 0; i < n; i++)
        {
            if (CycleScreens[i] == current)
            {
                int j = ((i + dir) % n + n) % n;
                return CycleScreens[j];
            }
        }
        return CycleScreens[0];
    }

    /// <summary>
    /// 時間帯による既定画面を返す。
    /// 6〜9時: 天気、9〜17時: ホーム、17時〜天文薄明終了: ホーム、
    /// 天文薄明終了〜23時: 星図、23〜6時: 時計。
    /// </summary>
    public static string GetAutoScreen(int hour, DateTimeOffset now, DateTimeOffset? astronomicalDusk)
    {
        if (hour is >= 6 and < 9)
        {
            return "weather";
        }
        if (hour is >= 9 and < 17)
        {
            return "home";
        }
        if (hour is >= 17 and < 23)
        {
            if (astronomicalDusk.HasValue && now < astronomicalDusk.Value)
            {
                return "home";
            }
            return "starchart";
        }
        return "clock";
    }

    /// <summary>
    /// 前回の警報コード集合と比べて新規発表された警報コードがあるか判定する。
    /// </summary>
    public static bool HasNewWarning(IEnumerable<string> previousCodes, IEnumerable<string> currentCodes)
    {
        var prev = new HashSet<string>(previousCodes, StringComparer.Ordinal);
        foreach (var code in currentCodes)
        {
            if (!prev.Contains(code))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 地点切替時に天気キャッシュ状態をクリアすべきか判定する。
    /// </summary>
    public static bool ShouldResetWeatherState(LocationProfile previous, LocationProfile next) =>
        !string.Equals(previous.JmaOffice, next.JmaOffice, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(previous.JmaSubarea, next.JmaSubarea, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(previous.JmaTempArea, next.JmaTempArea, StringComparison.Ordinal)
        || !string.Equals(previous.MunicipalityCode, next.MunicipalityCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 地点切替時に既知警報ベースラインをリセットすべきか判定する。
    /// </summary>
    public static bool ShouldResetWarningBaseline(LocationProfile previous, LocationProfile next) =>
        !string.Equals(previous.MunicipalityCode, next.MunicipalityCode, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(previous.JmaOffice, next.JmaOffice, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ドット区切りバージョン文字列（"0.1.0", "v0.2.0" など）を比較する。
    /// a &gt; b で 1、a &lt; b で -1、等しいとき 0。
    /// </summary>
    public static int CompareVersions(string? a, string? b)
    {
        static int[] Parts(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return Array.Empty<int>();
            var trimmed = v.Trim().TrimStart('v', 'V');
            var matches = Regex.Matches(trimmed, @"\d+");
            var list = new int[matches.Count];
            for (int i = 0; i < matches.Count; i++)
            {
                list[i] = int.TryParse(matches[i].Value, out int n) ? n : 0;
            }
            return list;
        }

        var pa = Parts(a);
        var pb = Parts(b);
        int max = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < max; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x > y ? 1 : -1;
        }
        return 0;
    }

    /// <summary>
    /// GitHub Releases latest JSON からタグとダウンロード URL を取り出す。
    /// .msix アセットを優先し、無ければリリースページの URL（html_url）または zipball_url を使う。
    /// </summary>
    public static ReleaseInfo? ParseReleaseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("tag_name", out var tagEl)) return null;
            string? tag = tagEl.GetString();
            if (string.IsNullOrWhiteSpace(tag)) return null;

            string? url = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    string? dl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                    if (name is not null && name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dl))
                    {
                        url = dl;
                        break;
                    }
                }
            }
            url ??= root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() : null;
            url ??= root.TryGetProperty("zipball_url", out var zipEl) ? zipEl.GetString() : null;
            return string.IsNullOrEmpty(url) ? null : new ReleaseInfo(tag, url);
        }
        catch
        {
            return null;
        }
    }

    private static int NthMonday(int year, int month, int n)
    {
        var first = new DateOnly(year, month, 1);
        int dow = (int)first.DayOfWeek; // 日=0, 月=1
        int firstMonday = 1 + ((1 - dow + 7) % 7);
        return firstMonday + (n - 1) * 7;
    }

    private static int EquinoxDay(int year, bool spring)
    {
        double b = spring ? 20.8431 : 23.2488;
        return (int)Math.Floor(b + 0.242194 * (year - 1980) - Math.Floor((year - 1980) / 4.0));
    }

    /// <summary>
    /// 日本の祝日（振替休日・国民の休日を含む）を返す。春分・秋分の近似式は 1980〜2099 年対応。
    /// </summary>
    public static Dictionary<int, string> GetJapaneseHolidaysInMonth(int year, int month)
    {
        var result = new Dictionary<int, string>();
        switch (month)
        {
            case 1:
                result[1] = "元日";
                result[NthMonday(year, 1, 2)] = "成人の日";
                break;
            case 2:
                result[11] = "建国記念の日";
                result[23] = "天皇誕生日";
                break;
            case 3:
                result[EquinoxDay(year, true)] = "春分の日";
                break;
            case 4:
                result[29] = "昭和の日";
                break;
            case 5:
                result[3] = "憲法記念日";
                result[4] = "みどりの日";
                result[5] = "こどもの日";
                break;
            case 7:
                result[NthMonday(year, 7, 3)] = "海の日";
                break;
            case 8:
                result[11] = "山の日";
                break;
            case 9:
                result[NthMonday(year, 9, 3)] = "敬老の日";
                result[EquinoxDay(year, false)] = "秋分の日";
                break;
            case 10:
                result[NthMonday(year, 10, 2)] = "スポーツの日";
                break;
            case 11:
                result[3] = "文化の日";
                result[23] = "勤労感謝の日";
                break;
        }

        int daysInMonth = DateTime.DaysInMonth(year, month);
        var substitutes = new Dictionary<int, string>();
        foreach (int day in result.Keys)
        {
            if (new DateOnly(year, month, day).DayOfWeek == DayOfWeek.Sunday)
            {
                int d = day + 1;
                while (d <= daysInMonth && result.ContainsKey(d)) d++;
                if (d <= daysInMonth) substitutes[d] = "振替休日";
            }
        }
        foreach (var (d, name) in substitutes)
        {
            result.TryAdd(d, name);
        }

        for (int day = 2; day <= daysInMonth - 1; day++)
        {
            if (!result.ContainsKey(day) && result.ContainsKey(day - 1) && result.ContainsKey(day + 1))
            {
                if (new DateOnly(year, month, day).DayOfWeek != DayOfWeek.Sunday)
                {
                    result[day] = "国民の休日";
                }
            }
        }

        return result;
    }

    public static List<T> Shuffled<T>(IReadOnlyList<T> items, Func<int, int>? randomNext = null)
    {
        var list = items.ToList();
        var rng = randomNext ?? Random.Shared.Next;
        for (int i = list.Count - 1; i >= 1; i--)
        {
            int j = rng(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}

/// <summary>
/// 直前の写真をシャッフル境界で連続表示しないプレイリスト。
/// </summary>
public sealed class PhotoPlaylist
{
    private readonly Func<int, int>? _randomNext;
    private List<string> _items = new();
    private List<string> _order = new();
    private int _pos = -1;

    public string? Current { get; private set; }
    public int Count => _items.Count;

    public PhotoPlaylist(IEnumerable<string>? items = null, Func<int, int>? randomNext = null)
    {
        _randomNext = randomNext;
        SetItems(items ?? Array.Empty<string>());
    }

    public void SetItems(IEnumerable<string> items)
    {
        _items = items.ToList();
        Current = null;
        Reshuffle();
    }

    public string? Next()
    {
        if (_items.Count == 0)
        {
            Current = null;
            return null;
        }
        _pos++;
        if (_pos >= _order.Count)
        {
            Reshuffle();
            _pos = 0;
        }
        Current = _order[_pos];
        return Current;
    }

    private void Reshuffle()
    {
        _order = ScheduleLogic.Shuffled(_items, _randomNext);
        if (_order.Count > 1 && Current is not null && _order[0] == Current)
        {
            (_order[0], _order[1]) = (_order[1], _order[0]);
        }
        _pos = -1;
    }
}
