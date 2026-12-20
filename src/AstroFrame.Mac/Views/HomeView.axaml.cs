using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Mac.Services;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Views;

public partial class HomeView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;

    public HomeView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        var palette = _state.GetPalette();

        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var lineBrush = new SolidColorBrush(palette.Line);
        var bgBrush = new SolidColorBrush(palette.Background);

        LeftPaneBorder.Background = bgBrush;
        LeftPaneBorder.BorderBrush = lineBrush;
        MoonDivider.Background = lineBrush;
        SunDivider.Background = lineBrush;
        WeatherDivider.Background = lineBrush;

        ClockText.Foreground = fgBrush;
        DateLocationText.Foreground = subBrush;
        MoonPhaseText.Foreground = fgBrush;
        MoonIllumText.Foreground = subBrush;
        MoonTimesText.Foreground = subBrush;
        SunTimesText.Foreground = fgBrush;
        TwilightText.Foreground = subBrush;
        WeatherNoteTitleText.Foreground = subBrush;
        LocationAreaText.Foreground = new SolidColorBrush(palette.Faint);

        ClockText.Text = ScheduleLogic.FormatTime(now);
        DateLocationText.Text = $"{ScheduleLogic.FormatDateJa(now)}　{profile.Label}";

        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);
        var phase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);

        MoonCanvas.Update(phase.Illumination, phase.IsWaxing, palette);
        MoonPhaseText.Text = $"{phase.PhaseNameJa}　月齢 {phase.AgeDays:F1}";
        MoonIllumText.Text = $"輝面比 {phase.Illumination * 100.0:F0}%";
        MoonTimesText.Text = $"月の出 {FmtJd(moonEv.MoonriseJd, now.Offset)} ／ 月の入 {FmtJd(moonEv.MoonsetJd, now.Offset)}";

        SunTimesText.Text = $"日の出 {FmtJd(sunEv.SunriseJd, now.Offset)} ／ 日の入 {FmtJd(sunEv.SunsetJd, now.Offset)}";
        TwilightText.Text = $"天文薄明 {FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} 〜 {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}";
        LocationAreaText.Text = $"予報区: {profile.AreaLabel}（{profile.Municipality}）";

        HomeStarChart.Update(profile, now, _state.Settings.GetStarChartOptions(), palette, compact: true);
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
