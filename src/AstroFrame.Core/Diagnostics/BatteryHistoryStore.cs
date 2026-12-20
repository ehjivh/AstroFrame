using System.Globalization;
using System.Text;

namespace AstroFrame.Core.Diagnostics;

public sealed record BatterySample(long TimestampUnix, int Percent, bool IsCharging, bool UltraLowPower);

/// <summary>
/// 5 分間隔の電池履歴（7 日保持）と放電速度（%/時）計算。
/// </summary>
public static class BatteryHistoryStore
{
    public const int SampleIntervalSeconds = 300; // 5分
    public const long RetentionSeconds = 7L * 86400; // 7日

    public static IReadOnlyList<BatterySample> ParseCsv(string? text)
    {
        var list = new List<BatterySample>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (var line in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',');
            if (parts.Length < 4) continue;
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ts)) continue;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct)) continue;
            bool charging = parts[2] == "1";
            bool ulp = parts[3] == "1";
            list.Add(new BatterySample(ts, Math.Clamp(pct, 0, 100), charging, ulp));
        }
        return list;
    }

    public static string FormatCsv(IEnumerable<BatterySample> samples, long nowUnix)
    {
        long cutoff = nowUnix - RetentionSeconds;
        var sb = new StringBuilder();
        foreach (var s in samples.Where(s => s.TimestampUnix >= cutoff).OrderBy(s => s.TimestampUnix))
        {
            sb.Append(s.TimestampUnix.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Math.Clamp(s.Percent, 0, 100).ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(s.IsCharging ? '1' : '0').Append(',')
                .Append(s.UltraLowPower ? '1' : '0').Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// 直近の連続放電区間から放電速度（%/時）を計算する。充電中やデータ不足の場合は null。
    /// </summary>
    public static double? CalculateDrainRatePercentPerHour(IReadOnlyList<BatterySample> samples)
    {
        if (samples.Count < 2) return null;
        var ordered = samples.OrderBy(s => s.TimestampUnix).ToList();
        var last = ordered[^1];
        if (last.IsCharging) return null;

        var first = last;
        for (int i = ordered.Count - 2; i >= 0; i--)
        {
            var cur = ordered[i];
            if (cur.IsCharging) break;
            if (cur.Percent < first.Percent) break;
            first = cur;
        }

        double hours = (last.TimestampUnix - first.TimestampUnix) / 3600.0;
        if (hours < 0.25) return null;
        double drop = first.Percent - last.Percent;
        return drop >= 0 ? drop / hours : null;
    }
}
