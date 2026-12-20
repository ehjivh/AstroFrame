using System.Globalization;
using System.Text.RegularExpressions;

namespace AstroFrame.Core.Calendar;

public sealed class IcalEvent
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Location { get; set; }
    public string? CalendarLabel { get; set; }
    public long StartEpoch { get; set; }
    public long? FinishEpoch { get; set; }
    public bool AllDay { get; set; }
    public string? RRule { get; set; }
    public HashSet<long> ExDates { get; } = new();
}

public sealed record CalendarOccurrence(
    string Title,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    bool AllDay,
    string? CalendarLabel,
    string? Description,
    string? Location);

/// <summary>
/// Google カレンダー非公開 iCal（ICS）のパーサー。
/// 繰り返し予定（RRULE: DAILY / WEEKLY / MONTHLY / YEARLY, INTERVAL, COUNT, UNTIL, BYDAY）と EXDATE に対応。
/// Kindle 版 astroframe_gcal.lua の移植。
/// </summary>
public static class IcalParser
{
    public const int FetchIntervalSeconds = 3600;
    private const long JstSeconds = 9 * 3600;
    private static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);

    /// <summary>
    /// Google カレンダーの非公開 iCal URL または公開カレンダー ID を取得用 URL へ正規化する。
    /// 無効な入力は null を返す。
    /// </summary>
    public static string? NormalizeCalendarSourceToUrl(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        string trimmed = input.Trim();
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return Uri.TryCreate(trimmed, UriKind.Absolute, out _) ? trimmed : null;
        }
        if (!trimmed.Contains(' ') && !trimmed.Contains('\t') && trimmed.Contains('@'))
        {
            return $"https://calendar.google.com/calendar/ical/{Uri.EscapeDataString(trimmed)}/public/basic.ics";
        }
        return null;
    }

    /// <summary>
    /// キャッシュファイル名に安全に使えるキー文字列へ正規化する。
    /// </summary>
    public static string SanitizeCacheKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "default";
        string sanitized = Regex.Replace(key.Trim(), @"[^A-Za-z0-9_-]", "_");
        return string.IsNullOrEmpty(sanitized) ? "default" : sanitized;
    }

    private static readonly Dictionary<string, int> WeekdayMap = new(StringComparer.Ordinal)
    {
        ["SU"] = 0, ["MO"] = 1, ["TU"] = 2, ["WE"] = 3, ["TH"] = 4, ["FR"] = 5, ["SA"] = 6,
    };

    public static IReadOnlyList<IcalEvent> Parse(string? ics, string? calendarLabel = null)
    {
        if (string.IsNullOrWhiteSpace(ics)) return Array.Empty<IcalEvent>();

        // 折り返し行の展開
        string unfolded = Regex.Replace(ics, @"\r?\n[ \t]", string.Empty);
        var events = new List<IcalEvent>();
        IcalEvent? current = null;
        bool hasStart = false;

        foreach (var rawLine in unfolded.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
        {
            if (rawLine == "BEGIN:VEVENT")
            {
                current = new IcalEvent { CalendarLabel = calendarLabel };
                hasStart = false;
            }
            else if (rawLine == "END:VEVENT")
            {
                if (current is not null && hasStart)
                {
                    events.Add(current);
                }
                current = null;
            }
            else if (current is not null && !string.IsNullOrEmpty(rawLine))
            {
                int colon = rawLine.IndexOf(':');
                if (colon <= 0) continue;
                string head = rawLine[..colon];
                string value = rawLine[(colon + 1)..];
                int semi = head.IndexOf(';');
                string name = semi >= 0 ? head[..semi] : head;

                switch (name)
                {
                    case "SUMMARY":
                        current.Title = Unescape(value);
                        break;
                    case "DESCRIPTION":
                        current.Description = Unescape(value);
                        break;
                    case "LOCATION":
                        current.Location = Unescape(value);
                        break;
                    case "DTSTART":
                        var startParsed = ParseDateTime(value);
                        if (startParsed.HasValue)
                        {
                            current.StartEpoch = startParsed.Value.Epoch;
                            current.AllDay = startParsed.Value.AllDay;
                            hasStart = true;
                        }
                        break;
                    case "DTEND":
                        var endParsed = ParseDateTime(value);
                        if (endParsed.HasValue)
                        {
                            current.FinishEpoch = endParsed.Value.Epoch;
                        }
                        break;
                    case "RRULE":
                        current.RRule = value;
                        break;
                    case "EXDATE":
                        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
                        {
                            var ex = ParseDateTime(part.Trim());
                            if (ex.HasValue)
                            {
                                current.ExDates.Add(ex.Value.Epoch);
                            }
                        }
                        break;
                }
            }
        }

        return events;
    }

    public static IReadOnlyList<CalendarOccurrence> GetEventsOnDay(
        IEnumerable<IcalEvent> events,
        DateOnly date,
        bool showRecurring)
    {
        var dayStart = new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, JstOffset);
        long from = dayStart.ToUnixTimeSeconds();
        long to = from + 86400;

        var result = new List<CalendarOccurrence>();
        foreach (var ev in events)
        {
            long dur = (ev.FinishEpoch ?? ev.StartEpoch) - ev.StartEpoch;
            foreach (long t in ExpandOccurrences(ev, from - Math.Max(dur, 0), to, showRecurring))
            {
                if (t < to && t + Math.Max(dur, 1) > from)
                {
                    result.Add(new CalendarOccurrence(
                        string.IsNullOrWhiteSpace(ev.Title) ? "（無題）" : ev.Title,
                        DateTimeOffset.FromUnixTimeSeconds(t).ToOffset(JstOffset),
                        DateTimeOffset.FromUnixTimeSeconds(t + dur).ToOffset(JstOffset),
                        ev.AllDay,
                        ev.CalendarLabel,
                        ev.Description,
                        ev.Location));
                }
            }
        }

        result.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
        return result;
    }

    public static HashSet<DateOnly> GetDaysWithEvents(
        IEnumerable<IcalEvent> events,
        int year,
        int month,
        bool showRecurring)
    {
        var monthStart = new DateTimeOffset(year, month, 1, 0, 0, 0, JstOffset);
        int daysInMonth = DateTime.DaysInMonth(year, month);
        long from = monthStart.ToUnixTimeSeconds();
        long to = monthStart.AddDays(daysInMonth).ToUnixTimeSeconds();

        var set = new HashSet<DateOnly>();
        foreach (var ev in events)
        {
            long dur = (ev.FinishEpoch ?? ev.StartEpoch) - ev.StartEpoch;
            foreach (long t in ExpandOccurrences(ev, from, to, showRecurring))
            {
                long d0 = FloorDiv(t + JstSeconds, 86400);
                long d1 = FloorDiv(t + Math.Max(dur, 1) - 1 + JstSeconds, 86400);
                for (long d = d0; d <= d1; d++)
                {
                    var dt = DateTimeOffset.FromUnixTimeSeconds(d * 86400).ToOffset(TimeSpan.Zero);
                    if (dt.Year == year && dt.Month == month)
                    {
                        set.Add(new DateOnly(dt.Year, dt.Month, dt.Day));
                    }
                }
            }
        }
        return set;
    }

    private static List<long> ExpandOccurrences(IcalEvent ev, long from, long to, bool showRecurring)
    {
        var result = new List<long>();
        if (string.IsNullOrWhiteSpace(ev.RRule))
        {
            if (ev.StartEpoch >= from && ev.StartEpoch < to)
            {
                result.Add(ev.StartEpoch);
            }
            return result;
        }
        if (!showRecurring) return result;

        var rule = ParseRRule(ev.RRule);
        long dur = (ev.FinishEpoch ?? ev.StartEpoch) - ev.StartEpoch;
        int count = 0;

        bool Emit(long t)
        {
            count++;
            if (rule.Count.HasValue && count > rule.Count.Value) return false;
            if (rule.Until.HasValue && t > rule.Until.Value) return false;
            if (t >= to) return false;
            if (t + Math.Max(dur, 1) > from && !ev.ExDates.Contains(t))
            {
                result.Add(t);
            }
            return true;
        }

        long startDay = FloorDiv(ev.StartEpoch + JstSeconds, 86400);
        long tod = ev.StartEpoch + JstSeconds - startDay * 86400;

        switch (rule.Freq)
        {
            case "DAILY":
                for (long day = startDay; day * 86400 - JstSeconds < to; day += rule.Interval)
                {
                    if (!Emit(day * 86400 + tod - JstSeconds)) break;
                    if (result.Count > 2000) break;
                }
                break;

            case "WEEKLY":
                var days = new List<int>();
                if (!string.IsNullOrEmpty(rule.ByDay))
                {
                    foreach (Match match in Regex.Matches(rule.ByDay, "[A-Z]{2}"))
                    {
                        if (WeekdayMap.TryGetValue(match.Value, out int wd)) days.Add(wd);
                    }
                }
                if (days.Count == 0)
                {
                    days.Add((int)(((startDay + 4) % 7 + 7) % 7));
                }
                days.Sort();
                long week = startDay - (((startDay + 4) % 7 + 7) % 7);
                for (int guard = 0; guard < 600; guard++)
                {
                    bool stop = false;
                    foreach (int wd in days)
                    {
                        long t = (week + wd) * 86400 + tod - JstSeconds;
                        if (t >= ev.StartEpoch)
                        {
                            if (!Emit(t))
                            {
                                stop = true;
                                break;
                            }
                        }
                    }
                    if (stop || week * 86400 - JstSeconds >= to) break;
                    week += 7L * rule.Interval;
                }
                break;

            case "MONTHLY":
            case "YEARLY":
                var startDate = DateTimeOffset.FromUnixTimeSeconds(startDay * 86400).ToOffset(TimeSpan.Zero);
                int y = startDate.Year, m = startDate.Month, d = startDate.Day;
                for (int guard = 0; guard < 600; guard++)
                {
                    int maxDay = DateTime.DaysInMonth(y, m);
                    if (d <= maxDay)
                    {
                        long dayEpoch = new DateTimeOffset(y, m, d, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
                        long t = dayEpoch + tod - JstSeconds;
                        if (!Emit(t)) break;
                    }
                    if (rule.Freq == "MONTHLY")
                    {
                        m += rule.Interval;
                        y += (m - 1) / 12;
                        m = (m - 1) % 12 + 1;
                    }
                    else
                    {
                        y += rule.Interval;
                    }
                }
                break;
        }

        return result;
    }

    private sealed class RRuleSpec
    {
        public string Freq { get; set; } = string.Empty;
        public int Interval { get; set; } = 1;
        public int? Count { get; set; }
        public long? Until { get; set; }
        public string? ByDay { get; set; }
    }

    private static RRuleSpec ParseRRule(string text)
    {
        var spec = new RRuleSpec();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string k = part[..eq].Trim();
            string v = part[(eq + 1)..].Trim();
            switch (k)
            {
                case "FREQ": spec.Freq = v; break;
                case "INTERVAL":
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv) && iv > 0)
                        spec.Interval = iv;
                    break;
                case "COUNT":
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt))
                        spec.Count = cnt;
                    break;
                case "UNTIL":
                    spec.Until = ParseDateTime(v)?.Epoch;
                    break;
                case "BYDAY": spec.ByDay = v; break;
            }
        }
        return spec;
    }

    private static (long Epoch, bool AllDay)? ParseDateTime(string value)
    {
        var dateOnly = Regex.Match(value, @"^(\d{4})(\d{2})(\d{2})$");
        if (dateOnly.Success)
        {
            int y = int.Parse(dateOnly.Groups[1].Value, CultureInfo.InvariantCulture);
            int mo = int.Parse(dateOnly.Groups[2].Value, CultureInfo.InvariantCulture);
            int d = int.Parse(dateOnly.Groups[3].Value, CultureInfo.InvariantCulture);
            return (new DateTimeOffset(y, mo, d, 0, 0, 0, JstOffset).ToUnixTimeSeconds(), true);
        }

        var dt = Regex.Match(value, @"^(\d{4})(\d{2})(\d{2})T(\d{2})(\d{2})(\d{2})(Z?)$");
        if (!dt.Success) return null;

        int yy = int.Parse(dt.Groups[1].Value, CultureInfo.InvariantCulture);
        int mm = int.Parse(dt.Groups[2].Value, CultureInfo.InvariantCulture);
        int dd = int.Parse(dt.Groups[3].Value, CultureInfo.InvariantCulture);
        int hh = int.Parse(dt.Groups[4].Value, CultureInfo.InvariantCulture);
        int mi = int.Parse(dt.Groups[5].Value, CultureInfo.InvariantCulture);
        int ss = int.Parse(dt.Groups[6].Value, CultureInfo.InvariantCulture);
        bool isUtc = dt.Groups[7].Value == "Z";
        var offset = isUtc ? TimeSpan.Zero : JstOffset;
        return (new DateTimeOffset(yy, mm, dd, hh, mi, ss, offset).ToUnixTimeSeconds(), false);
    }

    private static string Unescape(string text) =>
        text.Replace(@"\n", "\n")
            .Replace(@"\,", ",")
            .Replace(@"\;", ";")
            .Replace(@"\\", @"\");

    private static long FloorDiv(long a, long b)
    {
        long q = a / b;
        long r = a % b;
        if (r != 0 && ((r < 0) != (b < 0))) q--;
        return q;
    }
}
