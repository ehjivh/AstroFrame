namespace AstroFrame.Core.Astronomy;

public sealed record MeteorShowerDefinition(
    string Name,
    int FromMonth, int FromDay,
    int ToMonth, int ToDay,
    int PeakMonth, int PeakDay,
    int Zhr,
    int ExpectedHourlyJapan);

public sealed record ActiveMeteorShower(
    string Name,
    int FromMonth, int FromDay,
    int ToMonth, int ToDay,
    int PeakMonth, int PeakDay,
    int Zhr,
    int ExpectedHourlyJapan,
    bool NearPeak)
{
    public string PeriodText => $"{FromMonth}/{FromDay}〜{ToMonth}/{ToDay}";
    public string PeakText => $"{PeakMonth}/{PeakDay}";
}

/// <summary>
/// 主な流星群11群（国立天文台「主な流星群」／IMO データに基づく）。
/// </summary>
public static class MeteorShowers
{
    private static readonly int[] MonthCumDays = { 0, 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 };

    public static IReadOnlyList<MeteorShowerDefinition> All { get; } = new[]
    {
        new MeteorShowerDefinition("しぶんぎ座流星群", 12, 28, 1, 12, 1, 4, 80, 30),
        new MeteorShowerDefinition("4月こと座流星群", 4, 14, 4, 30, 4, 22, 18, 10),
        new MeteorShowerDefinition("みずがめ座η流星群", 4, 19, 5, 28, 5, 6, 50, 5),
        new MeteorShowerDefinition("みずがめ座δ南流星群", 7, 12, 8, 23, 7, 31, 25, 5),
        new MeteorShowerDefinition("ペルセウス座流星群", 7, 17, 8, 24, 8, 13, 100, 40),
        new MeteorShowerDefinition("10月りゅう座流星群", 10, 6, 10, 10, 10, 9, 5, 2),
        new MeteorShowerDefinition("オリオン座流星群", 10, 2, 11, 7, 10, 21, 20, 10),
        new MeteorShowerDefinition("おうし座南流星群", 9, 20, 11, 20, 11, 5, 7, 3),
        new MeteorShowerDefinition("おうし座北流星群", 10, 20, 12, 10, 11, 12, 5, 2),
        new MeteorShowerDefinition("しし座流星群", 11, 6, 11, 30, 11, 18, 10, 4),
        new MeteorShowerDefinition("ふたご座流星群", 12, 4, 12, 20, 12, 14, 150, 60),
    };

    private static int DayNumber(int month, int day)
    {
        int m = Math.Clamp(month, 1, 12);
        return MonthCumDays[m] + day;
    }

    /// <summary>
    /// 指定した月・日に出現期間中の流星群を返す。極大の前後2日以内は NearPeak = true。
    /// </summary>
    public static IReadOnlyList<ActiveMeteorShower> GetActiveShowers(int month, int day)
    {
        int today = DayNumber(month, day);
        var active = new List<ActiveMeteorShower>();
        foreach (var s in All)
        {
            int from = DayNumber(s.FromMonth, s.FromDay);
            int to = DayNumber(s.ToMonth, s.ToDay);
            bool inside = from <= to
                ? today >= from && today <= to
                : today >= from || today <= to;

            if (inside)
            {
                int peak = DayNumber(s.PeakMonth, s.PeakDay);
                int diff = Math.Abs(today - peak);
                diff = Math.Min(diff, 365 - diff);
                active.Add(new ActiveMeteorShower(
                    s.Name,
                    s.FromMonth, s.FromDay,
                    s.ToMonth, s.ToDay,
                    s.PeakMonth, s.PeakDay,
                    s.Zhr, s.ExpectedHourlyJapan,
                    diff <= 2));
            }
        }
        return active;
    }
}
