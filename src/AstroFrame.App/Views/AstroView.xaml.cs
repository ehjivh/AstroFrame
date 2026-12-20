using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AstroFrame.App.Views;

public sealed partial class AstroView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _page = 1;
    private string _seasonKey = ObservingCheatSheet.SeasonKeyForMonth(DateTimeOffset.Now.Month);
    private MoonPhaseInfo? _moonPhase;

    public AstroView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        HeaderText.Text = $"{ScheduleLogic.FormatDateJa(now)}　天文情報（{profile.Label}）";

        Page1Panel.Visibility = _page == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2Panel.Visibility = _page == 2 ? Visibility.Visible : Visibility.Collapsed;

        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);

        // 月
        _moonPhase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonPos = AstronomyCalculator.GetMoonPosition(jdNow);
        var moonH = AstronomyCalculator.EquatorialToHorizontal(moonPos.RaDeg, moonPos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        MoonSummaryText.Text = string.Join("\n", new[]
        {
            $"月相: {_moonPhase.PhaseNameJa}　月齢 {_moonPhase.AgeDays:F1}　輝面比 {_moonPhase.Illumination * 100:F0}%",
            $"現在: 高度 {moonH.AltitudeDeg:F1}° ／ 方位 {moonH.AzimuthDeg:F0}°（{AstronomyCalculator.AzimuthNameJa(moonH.AzimuthDeg)}）",
            $"出 {FmtJd(moonEv.MoonriseJd, now.Offset)} ／ 南中 {FmtJd(moonEv.Transit.Jd, now.Offset)}（{moonEv.Transit.AltitudeDeg:F0}°）／ 入 {FmtJd(moonEv.MoonsetJd, now.Offset)}",
        });
        MoonCanvas.Invalidate();

        // 太陽・暦
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);
        var term = AstronomyCalculator.GetSolarTerm(jdNow);
        var kyureki = AstronomyCalculator.GetLunisolarDate(jdNow);
        string nextTermDate = term.NextJd.HasValue
            ? AstronomyCalculator.JdToDateTimeOffset(term.NextJd.Value).ToOffset(now.Offset).ToString("MM/dd")
            : "—";
        SunCalendarText.Text = string.Join("\n", new[]
        {
            $"日の出 {FmtJd(sunEv.SunriseJd, now.Offset)} ／ 南中 {FmtJd(sunEv.Transit.Jd, now.Offset)} ／ 日の入 {FmtJd(sunEv.SunsetJd, now.Offset)}",
            $"市民薄明: {FmtJd(sunEv.CivilDawnJd, now.Offset)} 〜 {FmtJd(sunEv.CivilDuskJd, now.Offset)}",
            $"航海薄明: {FmtJd(sunEv.NauticalDawnJd, now.Offset)} 〜 {FmtJd(sunEv.NauticalDuskJd, now.Offset)}",
            $"天文薄明: {FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} 〜 {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}",
            $"二十四節気: {term.Current}（次: {term.NextName} {nextTermDate}）",
            $"旧暦: {(kyureki is not null ? kyureki.FormatJa() : "不明")}（天文計算による概算・閏月対応）",
        });

        // 惑星7天体
        var pLines = new List<string> { "天体      等級     高度     方位" };
        foreach (var key in AstronomyCalculator.PlanetKeys)
        {
            var pos = AstronomyCalculator.GetPlanetPosition(key, jdNow);
            var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
            string state = h.AltitudeDeg >= 0 ? "○" : " ";
            pLines.Add($"{state} {pos.NameJa,-5}  {pos.Magnitude,5:F1}等  {h.AltitudeDeg,5:F1}°  {AstronomyCalculator.AzimuthNameJa(h.AzimuthDeg)}（{h.AzimuthDeg:F0}°）");
        }
        PlanetsTableText.Text = string.Join("\n", pLines);

        // 流星群
        var activeShowers = MeteorShowers.GetActiveShowers(now.Month, now.Day);
        if (activeShowers.Count == 0)
        {
            MeteorShowersText.Text = "本日、出現期間中の主な流星群はありません。";
        }
        else
        {
            MeteorShowersText.Text = string.Join("\n", activeShowers.Select(s =>
            {
                string peakTag = s.NearPeak ? "【極大期】" : string.Empty;
                return $"・{s.Name}{peakTag}\n　期間 {s.PeriodText} ／ 極大 {s.PeakText} ／ ZHR {s.Zhr} ／ 予想 {s.ExpectedHourlyJapan}個/時";
            }));
        }

        // ISS 次回可視通過
        var pass = _state.NextIssPass;
        if (pass is null)
        {
            IssPassText.Text = "36時間以内に最大高度10°以上の可視通過は見つからないか、TLE 未取得です。";
        }
        else
        {
            IssPassText.Text = $"開始: {pass.StartTime:MM/dd HH:mm}\n終了: {pass.EndTime:HH:mm}\n最大高度: {pass.MaxAltitudeDeg:F0}°\n経路は「星図 → 今の空」に重ねて表示します。";
        }

        // チートシート
        var season = ObservingCheatSheet.Seasons.First(s => s.Key == _seasonKey);
        SeasonTitleText.Text = $"{season.Label}の観望天体（距離は光年の概算）";
        CheatSheetText.Text = string.Join("\n", season.Items.Select(i => $"・{i.Name}（{i.Kind}・{i.DistanceLightYears}光年）— {i.Note}"));
    }

    private void OnMoonCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var palette = ThemePalette.Get(_state.IsDarkTheme);
        var phase = _moonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        MoonRenderer.Draw(args.DrawingSession, 40f, 40f, 34f, phase.Illumination, phase.IsWaxing, palette);
    }

    private void OnPage1Click(object sender, RoutedEventArgs e)
    {
        _page = 1;
        Refresh();
    }

    private void OnPage2Click(object sender, RoutedEventArgs e)
    {
        _page = 2;
        Refresh();
    }

    private void OnSeasonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string key)
        {
            _seasonKey = key;
            Refresh();
        }
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
