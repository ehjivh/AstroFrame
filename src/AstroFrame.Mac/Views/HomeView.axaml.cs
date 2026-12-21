using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Controls;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class HomeView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private string? _lastPhotoPath;
    private Bitmap? _currentBitmap;

    public HomeView()
    {
        InitializeComponent();
        DetachedFromVisualTree += (_, _) => DisposeBitmap();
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
        var surfaceBrush = new SolidColorBrush(palette.Surface);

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

        PausePhotoBtn.Foreground = fgBrush;
        PausePhotoBtn.Background = surfaceBrush;
        PausePhotoBtn.BorderBrush = lineBrush;

        ClockText.Text = ScheduleLogic.FormatTime(now);
        DateLocationText.Text = ScheduleLogic.FormatDateJa(now);

        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);
        var phase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);

        MoonCanvas.Update(phase.Illumination, phase.IsWaxing, palette);
        MoonPhaseText.Text = $"月齢 {phase.AgeDays:F1}　{phase.PhaseNameJa}";
        MoonTimesText.Text = $"月の出 {FmtJd(moonEv.MoonriseJd, now.Offset)} ／ 月の入 {FmtJd(moonEv.MoonsetJd, now.Offset)}";

        SunTimesText.Text = $"日の出 {FmtJd(sunEv.SunriseJd, now.Offset)} ／ 日の入 {FmtJd(sunEv.SunsetJd, now.Offset)}";
        TwilightText.Text = $"天文薄明 {FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} / {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}";

        // 警報・今日の天気
        var weather = _state.Weather;
        UpdateWarningBanner(profile.Municipality, weather?.Warnings);

        if (weather?.Forecast is { Days.Count: > 0 } fc)
        {
            var today = fc.Days[0];
            string label = JmaWeatherParser.GetCodeLabel(today.WeatherCode);
            string summary = !string.IsNullOrEmpty(label) ? label : (today.WeatherText ?? "—");
            string temps = $"最低 {(today.TempMin.HasValue ? $"{today.TempMin}℃" : "—")} ／ 最高 {(today.TempMax.HasValue ? $"{today.TempMax}℃" : "—")}";
            string pop = today.Pops.Count > 0
                ? $"降水確率 {string.Join(" / ", today.Pops.Select(p => $"{p.Hour}時:{p.Probability}%"))}"
                : "降水確率 —";
            WeatherSummaryText.Text = summary;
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
                WeatherOldNoteText.IsVisible = true;
            }
            else
            {
                WeatherOldNoteText.IsVisible = false;
            }
        }
        else
        {
            WeatherSummaryText.Text = "天気データ未取得";
            WeatherDetailText.Text = "気象庁から取得中、または未取得です。";
            WeatherOldNoteText.IsVisible = false;
        }

        // SwitchBot（選択1台・値のみ）
        string sb = _state.GetHomeSwitchBotSummary();
        if (!string.IsNullOrEmpty(sb))
        {
            SwitchBotBox.IsVisible = true;
            SwitchBotText.Text = sb;
        }
        else
        {
            SwitchBotBox.IsVisible = false;
        }

        if (!string.IsNullOrEmpty(_state.StatusMessage))
        {
            StatusNoteText.Text = _state.StatusMessage;
            StatusNoteBox.IsVisible = true;
        }
        else
        {
            StatusNoteBox.IsVisible = false;
        }

        UpdateLeftPane(now, profile, palette);
    }

    private void UpdateLeftPane(DateTimeOffset now, AstroFrame.Core.Models.LocationProfile profile, global::AstroFrame.Mac.Theme.ThemePalette palette)
    {
        string content = _state.Settings.HomeContent;
        bool usePhoto = content == "photo" && _state.Photos.PhotoCount > 0;

        if (usePhoto)
        {
            PhotoImage.IsVisible = true;
            PhotoRedFilter.IsVisible = _state.IsRedMode;
            HomeStarChart.IsVisible = false;
            PausePhotoBtn.IsVisible = true;
            string btnText = _state.Settings.PhotoPaused ? "再開" : "一時停止";
            PausePhotoBtn.Content = btnText;
            AutomationProperties.SetName(PausePhotoBtn, _state.Settings.PhotoPaused ? "写真送りを再開" : "写真送りを一時停止");
            LeftNoteText.Text = _state.Settings.PhotoPaused ? "送り停止中" : "クリックで次の写真";
            LeftNoteText.IsVisible = true;
            LoadPhoto(_state.Photos.CurrentPath);
        }
        else
        {
            PhotoImage.IsVisible = false;
            PhotoRedFilter.IsVisible = false;
            HomeStarChart.IsVisible = true;
            PausePhotoBtn.IsVisible = false;
            LeftNoteText.Text = string.Empty;
            LeftNoteText.IsVisible = false;

            var mode = content == "solar" ? StarChartMode.SolarSystem : StarChartMode.CurrentSky;
            HomeStarChart.Update(
                mode,
                profile,
                now,
                _state.Settings.GetStarChartOptions(),
                palette,
                _state.CurrentFontFamily,
                _state.NextIssPass,
                _state.SatelliteEntries,
                _state.AircraftList,
                _state.AircraftFetchedAt,
                _state.AircraftIsStale,
                compact: true);
        }
    }

    private void LoadPhoto(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            DisposeBitmap();
            return;
        }
        if (string.Equals(path, _lastPhotoPath, StringComparison.Ordinal) && _currentBitmap is not null)
        {
            return;
        }
        try
        {
            var next = new Bitmap(path);
            PhotoImage.Source = next;
            _currentBitmap?.Dispose();
            _currentBitmap = next;
            _lastPhotoPath = path;
        }
        catch
        {
            DisposeBitmap();
            LeftNoteText.Text = "画像を読み込めません";
        }
    }

    private void DisposeBitmap()
    {
        PhotoImage.Source = null;
        _currentBitmap?.Dispose();
        _currentBitmap = null;
        _lastPhotoPath = null;
    }

    private void OnPhotoTapped(object? sender, TappedEventArgs e)
    {
        _state.AdvancePhoto();
    }

    private void OnPausePhotoClick(object? sender, RoutedEventArgs e)
    {
        _state.TogglePhotoPause();
    }

    private void UpdateWarningBanner(string municipality, IReadOnlyList<WeatherWarning>? warnings)
    {
        var groups = JmaWeatherParser.GroupWarningsByLevel(warnings);
        WarningSubList.Children.Clear();

        if (groups.Count == 0)
        {
            WarningSubList.IsVisible = false;
            WarningBanner.IsVisible = false;
            return;
        }

        var top = groups[0];
        var topStyle = top.Style;
        WarningBanner.Background = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(topStyle.Background));
        WarningBanner.BorderBrush = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(topStyle.Border));
        WarningText.Foreground = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(topStyle.Foreground));
        WarningText.Text = $"【{topStyle.Label}】{municipality}: {string.Join("・", top.Warnings.Select(w => w.Name))}";

        if (groups.Count > 1)
        {
            var innerBorderBrush = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(topStyle.Foreground, 180));
            for (int i = 1; i < groups.Count; i++)
            {
                var group = groups[i];
                var style = group.Style;
                var strip = new Border
                {
                    Background = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(style.Background)),
                    BorderBrush = innerBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = new SelectableTextBlock
                    {
                        Text = $"【{style.Label}】{string.Join("・", group.Warnings.Select(w => w.Name))}",
                        Foreground = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(style.Foreground)),
                        FontSize = 13,
                        FontWeight = FontWeight.Bold,
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                };
                WarningSubList.Children.Add(strip);
            }
            WarningSubList.IsVisible = true;
        }
        else
        {
            WarningSubList.IsVisible = false;
        }

        WarningBanner.IsVisible = true;
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
