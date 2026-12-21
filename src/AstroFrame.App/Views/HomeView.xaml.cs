using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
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
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var lineBrush = new SolidColorBrush(palette.Line);
        var staleFgBrush = new SolidColorBrush(palette.StaleFg);

        LeftPane.Background = null;
        LeftPane.BorderBrush = null;
        MoonDivider.Background = lineBrush;
        SunDivider.Background = lineBrush;
        WeatherDivider.Background = lineBrush;
        SwitchBotBox.BorderBrush = lineBrush;
        StatusNoteBox.BorderBrush = lineBrush;

        ClockText.Foreground = fgBrush;
        DateLocationText.Foreground = subBrush;
        MoonPhaseText.Foreground = fgBrush;
        MoonTimesText.Foreground = subBrush;
        SunTimesText.Foreground = fgBrush;
        TwilightText.Foreground = subBrush;
        WeatherSummaryText.Foreground = fgBrush;
        WeatherDetailText.Foreground = subBrush;
        SwitchBotText.Foreground = fgBrush;
        WeatherOldNoteText.Foreground = staleFgBrush;
        StatusNoteText.Foreground = staleFgBrush;
        LeftNoteText.Foreground = subBrush;

        if (_state.IsRedMode)
        {
            PausePhotoBtn.Foreground = fgBrush;
            PausePhotoBtn.Background = new SolidColorBrush(palette.Surface);
            PausePhotoBtn.BorderBrush = lineBrush;
        }
        else
        {
            PausePhotoBtn.ClearValue(ForegroundProperty);
            PausePhotoBtn.ClearValue(BackgroundProperty);
            PausePhotoBtn.ClearValue(BorderBrushProperty);
        }

        ClockText.Text = ScheduleLogic.FormatTime(now);
        DateLocationText.Text = ScheduleLogic.FormatDateJa(now);

        // 月・太陽
        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);
        _currentMoonPhase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);

        MoonPhaseText.Text = $"月齢 {_currentMoonPhase.AgeDays:F1}　{_currentMoonPhase.PhaseNameJa}";
        MoonTimesText.Text = $"月の出 {FmtJd(moonEv.MoonriseJd, now.Offset)}　月の入 {FmtJd(moonEv.MoonsetJd, now.Offset)}";
        SunTimesText.Text = $"日の出 {FmtJd(sunEv.SunriseJd, now.Offset)}　日の入 {FmtJd(sunEv.SunsetJd, now.Offset)}";
        TwilightText.Text = $"天文薄明 {FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} / {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}";
        MoonCanvas.Invalidate();

        // 警報・天気
        var weather = _state.Weather;
        UpdateWarningBanner(profile.Municipality, weather?.Warnings);

        if (weather?.Forecast is { Days.Count: > 0 } fc)
        {
            var today = fc.Days[0];
            string label = JmaWeatherParser.GetCodeLabel(today.WeatherCode);
            string temps = $"最低 {(today.TempMin.HasValue ? $"{today.TempMin}℃" : "—")} ／ 最高 {(today.TempMax.HasValue ? $"{today.TempMax}℃" : "—")}";
            string pop = today.Pops.Count > 0
                ? $"降水確率 {string.Join(" / ", today.Pops.Select(p => $"{p.Hour}時:{p.Probability}%"))}"
                : "降水確率 —";
            WeatherSummaryText.Text = $"今日: {(string.IsNullOrEmpty(label) ? today.WeatherText : label)}";
            WeatherDetailText.Text = $"{temps}\n{pop}";

            var oldThreshold = _state.WeatherOldDataThreshold;
            if (weather.IsStale || weather.IsForecastOld(DateTimeOffset.UtcNow, oldThreshold))
            {
                string fetched = weather.ForecastFetchedAt.HasValue
                    ? weather.ForecastFetchedAt.Value.ToOffset(now.Offset).ToString("MM/dd HH:mm")
                    : "不明";
                string thresholdText = oldThreshold.TotalMinutes >= 60 && oldThreshold.TotalMinutes % 60 == 0
                    ? $"{(int)oldThreshold.TotalHours}時間"
                    : $"{(int)Math.Round(oldThreshold.TotalMinutes)}分";
                WeatherOldNoteText.Text = weather.IsStale
                    ? $"※取得失敗のため前回値を表示（取得 {fetched}）"
                    : $"※天気データが{thresholdText}以上古いです（取得 {fetched}）";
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
            SwitchBotText.Text = sb;
        }
        else
        {
            SwitchBotBox.Visibility = Visibility.Collapsed;
        }

        // 状態メッセージ（空のときは非表示）
        if (!string.IsNullOrEmpty(_state.StatusMessage))
        {
            StatusNoteText.Text = _state.StatusMessage;
            StatusNoteBox.Visibility = Visibility.Visible;
        }
        else
        {
            StatusNoteBox.Visibility = Visibility.Collapsed;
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
            PhotoRedFilter.Visibility = _state.IsRedMode ? Visibility.Visible : Visibility.Collapsed;
            LeftCanvas.Visibility = Visibility.Collapsed;
            PausePhotoBtn.Visibility = Visibility.Visible;
            PausePhotoBtn.Content = _state.Settings.PhotoPaused ? "再開" : "一時停止";
            LeftNoteText.Text = _state.Settings.PhotoPaused ? "送り停止中" : "クリックで次の写真";
            LeftNoteText.Visibility = Visibility.Visible;
            LoadPhoto(_state.Photos.CurrentPath);
        }
        else
        {
            PhotoImage.Visibility = Visibility.Collapsed;
            PhotoRedFilter.Visibility = Visibility.Collapsed;
            LeftCanvas.Visibility = Visibility.Visible;
            PausePhotoBtn.Visibility = Visibility.Collapsed;
            LeftNoteText.Text = string.Empty;
            LeftNoteText.Visibility = Visibility.Collapsed;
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
            LeftNoteText.Text = string.Empty;
            LeftNoteText.Visibility = Visibility.Collapsed;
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
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        var palette = _state.GetPalette();
        var phase = _currentMoonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float r = Math.Max(8f, Math.Min(cx, cy) - 4f);
        MoonRenderer.Draw(args.DrawingSession, cx, cy, r, phase.Illumination, phase.IsWaxing, palette);
    }

    private void OnLeftCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        float w = (float)sender.ActualWidth;
        float h = (float)sender.ActualHeight;
        if (w <= 1f || h <= 1f) return;

        var palette = _state.GetPalette();
        args.DrawingSession.Clear(palette.Background);
        var now = DateTimeOffset.Now;
        var options = _state.Settings.GetStarChartOptions();
        string font = _state.Settings.FontFamily;
        if (_state.Settings.HomeContent == "solar")
        {
            StarChartRenderer.DrawSolarSystem(args.DrawingSession, w, h, now, options, font, embedded: true, palette);
        }
        else
        {
            StarChartRenderer.DrawCurrentSky(
                args.DrawingSession, w, h, _state.CurrentProfile, now,
                options, font,
                _state.NextIssPass, _state.SatelliteEntries,
                _state.AircraftList, _state.AircraftFetchedAt, _state.AircraftIsStale,
                palette);
        }
    }

    private void UpdateWarningBanner(string municipality, IReadOnlyList<WeatherWarning>? warnings)
    {
        var groups = JmaWeatherParser.GroupWarningsByLevel(warnings);
        WarningSubList.Children.Clear();

        if (groups.Count == 0)
        {
            WarningSubList.Visibility = Visibility.Collapsed;
            WarningBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var top = groups[0];
        var topStyle = top.Style;
        WarningBanner.Background = new SolidColorBrush(ThemePalette.ToColor(topStyle.Background));
        WarningBanner.BorderBrush = new SolidColorBrush(ThemePalette.ToColor(topStyle.Border));
        WarningText.Foreground = new SolidColorBrush(ThemePalette.ToColor(topStyle.Foreground));
        WarningText.Text = $"【{topStyle.Label}】{municipality}: {string.Join("・", top.Warnings.Select(w => w.Name))}";

        if (groups.Count > 1)
        {
            var innerBorderBrush = new SolidColorBrush(ThemePalette.ToColor(topStyle.Foreground, 180));
            for (int i = 1; i < groups.Count; i++)
            {
                var group = groups[i];
                var style = group.Style;
                var strip = new Border
                {
                    Background = new SolidColorBrush(ThemePalette.ToColor(style.Background)),
                    BorderBrush = innerBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = new TextBlock
                    {
                        Text = $"【{style.Label}】{string.Join("・", group.Warnings.Select(w => w.Name))}",
                        Foreground = new SolidColorBrush(ThemePalette.ToColor(style.Foreground)),
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        IsTextSelectionEnabled = true,
                    },
                };
                WarningSubList.Children.Add(strip);
            }
            WarningSubList.Visibility = Visibility.Visible;
        }
        else
        {
            WarningSubList.Visibility = Visibility.Collapsed;
        }

        WarningBanner.Visibility = Visibility.Visible;
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
