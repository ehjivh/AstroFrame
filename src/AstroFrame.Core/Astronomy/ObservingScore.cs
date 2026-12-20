namespace AstroFrame.Core.Astronomy;

public sealed record ObservingStep(
    DateTimeOffset Time,
    double Score,
    double SunAltitudeDeg,
    double MoonAltitudeDeg,
    double MoonIllumination);

public sealed record ObservingWindow(
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    DateTimeOffset BestTime,
    double BestScore,
    double MoonIlluminationAtBest,
    double MoonAltitudeAtBest,
    double MoonAltitudeAtStart,
    IReadOnlyList<ObservingStep> Hourly);

/// <summary>
/// 暗さ（太陽高度）と月明かり（月の高度×輝面比）からおすすめ観望時間を採点する。
/// 天気は採点に含めない。Kindle 版 main.lua _best_window の移植。
/// </summary>
public static class ObservingScore
{
    public static ObservingWindow CalculateBestWindow(double latDeg, double lonDeg, int year, int month, int day)
    {
        var jst = TimeSpan.FromHours(9);
        var start = new DateTimeOffset(year, month, day, 17, 0, 0, jst);
        var sunFn = AstronomyCalculator.SunAltitudeFn(latDeg, lonDeg);
        var moonFn = AstronomyCalculator.MoonAltitudeFn(latDeg, lonDeg);

        var steps = new List<ObservingStep>(91);
        for (int i = 0; i <= 90; i++)
        {
            var time = start.AddMinutes(i * 10);
            double jd = AstronomyCalculator.JdFromDateTimeOffset(time);
            double sunAlt = sunFn(jd);
            double moonAlt = moonFn(jd);
            double illum = AstronomyCalculator.GetMoonPhase(jd).Illumination;

            double dark = sunAlt switch
            {
                < -18 => 3.0,
                < -15 => 2.5,
                < -12 => 2.0,
                < -9 => 1.2,
                < -6 => 0.5,
                _ => 0.0,
            };

            double moonlight = 0.0;
            if (moonAlt > 0)
            {
                moonlight = illum * (0.4 + 0.6 * moonAlt / 90.0) * 2.2;
            }

            steps.Add(new ObservingStep(time, dark - moonlight, sunAlt, moonAlt, illum));
        }

        int bestIdx = 0;
        double bestScore = double.NegativeInfinity;
        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i].Score > bestScore)
            {
                bestScore = steps[i].Score;
                bestIdx = i;
            }
        }

        int lo = bestIdx;
        while (lo > 0 && steps[lo - 1].Score >= bestScore - 0.3) lo--;
        int hi = bestIdx;
        while (hi < steps.Count - 1 && steps[hi + 1].Score >= bestScore - 0.3) hi++;

        var hourly = new List<ObservingStep>(16);
        for (int h = 0; h <= 15; h++)
        {
            int idx = h * 6;
            if (idx < steps.Count)
            {
                hourly.Add(steps[idx]);
            }
        }

        return new ObservingWindow(
            steps[lo].Time,
            steps[hi].Time.AddMinutes(10),
            steps[bestIdx].Time,
            bestScore,
            steps[bestIdx].MoonIllumination,
            steps[bestIdx].MoonAltitudeDeg,
            steps[lo].MoonAltitudeDeg,
            hourly);
    }

    public static string ScoreLabel(double score) => score switch
    {
        >= 2.6 => "とても良い",
        >= 1.8 => "良い",
        >= 0.8 => "まずまず",
        >= 0.1 => "月明かり注意",
        _ => "不向き",
    };
}
