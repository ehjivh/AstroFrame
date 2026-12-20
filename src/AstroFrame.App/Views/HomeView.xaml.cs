using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AstroFrame.App.Views;

public sealed partial class HomeView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private string? _lastPhotoPath;
    private MoonPhaseInfo? _currentMoonPhase;

    public HomeView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        var palette = ThemePalette.Get(_state.IsDarkTheme);

        LeftPane.Background = new SolidColorBrush(palette.Surface);
        LeftPane.BorderBrush = new SolidColorBrush(palette.Line);

        ClockText.Text = ScheduleLogic.FormatTime(now);
        DateLocationText.Text = $"{ScheduleLogic.FormatDateJa(now)}　{profile.Label}";

        // 月・太陽
        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);
        _currentMoonPhase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);

        MoonPhaseText.Text = $"{_currentMoonPhase.PhaseNameJa}　月齢 {_currentMoonPhase.AgeDays:F1}（{_currentMoonPhase.Illumination * 100:F0}%）";
        MoonTimesText.Text = $"月の出 {FmtJd(moonEv.MoonriseJd, now.Offset)} ／ 月の入 {FmtJd(moonEv.MoonsetJd, now.Offset)}";
        SunTimesText.Text = $"日の出 {FmtJd(sunEv.SunriseJd, now.Offset)} ／ 日の入 {FmtJd(sunEv.SunsetJd, now.Offset)}";
        TwilightText.Text = $"天文薄明 {FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} 〜 {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}";
        MoonCanvas.Invalidate();

        // 警報・天気
        var weather = _state.Weather;
        if (weather is not null && weather.Warnings.Count > 0)
        {
            WarningBanner.Visibility = Visibility.Visible;
            WarningText.Text = $"{profile.Municipality}: {string.Join("・", weather.Warnings.Select(w => w.Name))}";
        }
        else
        {
            WarningBanner.Visibility = Visibility.Collapsed;
        }

        if (weather?.Forecast is { Days.Count: > 0 } fc)
        {
            var today = fc.Days[0];
            string label = JmaWeatherParser.GetCodeLabel(today.WeatherCode);
            string temps = $"最低 {(today.TempMin.HasValue ? $"{today.TempMin}℃" : "—")} ／ 最高 {(today.TempMax.HasValue ? $"{today.TempMax}℃" : "—")}";
            string pop = today.Pops.Count > 0
                ? $"降水確率 {string.Join(" / ", today.Pops.Select(p => $"{p.Hour}時:{p.Probability}%"))}"
                : "降水確率 —";
            WeatherSummaryText.Text = $"今日: {(string.IsNullOrEmpty(label) ? today.WeatherText : label)}";
            WeatherDetailText.Text = $"{temps}\n{pop}（出典: 気象庁）";

            if (weather.IsStale || weather.IsForecastOld(DateTimeOffset.UtcNow, JmaWeatherParser.OldDataThreshold))
            {
                string fetched = weather.ForecastFetchedAt.HasValue
                    ? weather.ForecastFetchedAt.Value.ToOffset(now.Offset).ToString("MM/dd HH:mm")
                    : "不明";
                WeatherOldNoteText.Text = weather.IsStale
                    ? $"※取得失敗のため前回値を表示（取得 {fetched}）"
                    : $"※天気データが2時間以上古いです（取得 {fetched}）";
                WeatherOldNoteText.Visibility = Visibility.Visible;
            }
            else
            {
                WeatherOldNoteText.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            WeatherSummaryText.Text = "天気データ未取得";
            WeatherDetailText.Text = "気象庁から取得できていません。";
            WeatherOldNoteText.Visibility = Visibility.Collapsed;
        }

        // SwitchBot
        string sb = _state.GetHomeSwitchBotSummary();
        if (!string.IsNullOrEmpty(sb))
        {
            SwitchBotBox.Visibility = Visibility.Visible;
            SwitchBotText.Text = $"室内: {sb}";
        }
        else
        {
            SwitchBotBox.Visibility = Visibility.Collapsed;
        }

        // 電源・状態メッセージ
        string modeText = _state.Settings.UltraLowPower ? "超省電力" : _state.IsEffectiveBatteryMode() ? "電池モード" : "常時給電";
        PowerStatusText.Text = $"{_state.PowerStatus.FormatJa()}　[{modeText}]";
        if (!string.IsNullOrEmpty(_state.StatusMessage))
        {
            StatusNoteText.Text = _state.StatusMessage;
            StatusNoteText.Visibility = Visibility.Visible;
        }
        else
        {
            StatusNoteText.Visibility = Visibility.Collapsed;
        }

        // 左ペイン切替
        UpdateLeftPane();
    }

    private void UpdateLeftPane()
    {
        string content = _state.Settings.HomeContent;
        bool usePhoto = content == "photo" && _state.Photos.PhotoCount > 0;
        if (usePhoto)
        {
            PhotoImage.Visibility = Visibility.Visible;
            LeftCanvas.Visibility = Visibility.Collapsed;
            PausePhotoBtn.Visibility = Visibility.Visible;
            PausePhotoBtn.Content = _state.Settings.PhotoPaused ? "再開" : "一時停止";
            LeftNoteText.Text = _state.Settings.PhotoPaused ? "送り停止中" : "クリックで次の写真";
            LoadPhoto(_state.Photos.CurrentPath);
        }
        else
        {
            PhotoImage.Visibility = Visibility.Collapsed;
            LeftCanvas.Visibility = Visibility.Visible;
            PausePhotoBtn.Visibility = Visibility.Collapsed;
            LeftNoteText.Text = content == "photo" ? "写真フォルダが空のため星図を表示中" : string.Empty;
            LeftCanvas.Invalidate();
        }
    }

    private void LoadPhoto(string? path)
    {
        if (string.IsNullOrEmpty(path) || path == _lastPhotoPath) return;
        try
        {
            var bmp = new BitmapImage(new Uri(path));
            PhotoImage.Source = bmp;
            _lastPhotoPath = path;
        }
        catch
        {
            PhotoImage.Source = null;
            LeftNoteText.Text = "写真の読み込みに失敗しました";
        }
    }

    private void OnPhotoTapped(object sender, TappedRoutedEventArgs e)
    {
        _state.AdvancePhoto();
    }

    private void OnPausePhotoClick(object sender, RoutedEventArgs e)
    {
        _state.TogglePhotoPause();
    }

    private void OnMoonCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var palette = ThemePalette.Get(_state.IsDarkTheme);
        var phase = _currentMoonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        MoonRenderer.Draw(args.DrawingSession, 30f, 30f, 24f, phase.Illumination, phase.IsWaxing, palette);
    }

    private void OnLeftCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var palette = ThemePalette.Get(_state.IsDarkTheme);
        var now = DateTimeOffset.Now;
        float w = (float)sender.ActualWidth;
        float h = (float)sender.ActualHeight;
        if (_state.Settings.HomeContent == "solar")
        {
            StarChartRenderer.DrawSolarSystem(args.DrawingSession, w, h, now, _state.Settings.StarLabels, embedded: true, palette);
        }
        else
        {
            StarChartRenderer.DrawCurrentSky(
                args.DrawingSession, w, h, _state.CurrentProfile, now,
                _state.Settings.StarLabels, _state.Settings.StarLines,
                _state.NextIssPass, _state.SatelliteEntries, _state.Settings.StarSatellites,
                _state.AircraftList, _state.Settings.StarAircraft, _state.AircraftFetchedAt, _state.AircraftIsStale,
                palette);
        }
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
