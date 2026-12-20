using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AstroFrame.App.Views;

public sealed partial class WeatherView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private string? _todayCode;
    private string? _tomorrowCode;

    public WeatherView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var profile = _state.CurrentProfile;
        HeaderText.Text = $"天気予報（{profile.AreaLabel} ／ {profile.Municipality}）";

        var weather = _state.Weather;
        if (weather is null)
        {
            SourceText.Text = "出典: 気象庁（未取得）";
            TodayDetailText.Text = "天気データを取得できていません。";
            TomorrowDetailText.Text = "—";
            WeeklyText.Text = "—";
            StaleBanner.Visibility = Visibility.Collapsed;
            WarningBanner.Visibility = Visibility.Collapsed;
            return;
        }

        string fetched = weather.ForecastFetchedAt.HasValue
            ? weather.ForecastFetchedAt.Value.ToLocalTime().ToString("MM/dd HH:mm")
            : "不明";
        string report = weather.Forecast?.ReportDatetime ?? "不明";
        SourceText.Text = $"出典: 気象庁（発表 {report} ／ 取得 {fetched}）";

        if (weather.IsStale || weather.IsForecastOld(DateTimeOffset.UtcNow, JmaWeatherParser.OldDataThreshold))
        {
            StaleBanner.Visibility = Visibility.Visible;
            StaleText.Text = weather.IsStale
                ? $"取得失敗のため前回値を表示しています（取得 {fetched}）。{weather.ErrorMessage}"
                : $"天気データが2時間以上古いです（取得 {fetched}）。";
        }
        else
        {
            StaleBanner.Visibility = Visibility.Collapsed;
        }

        if (weather.Warnings.Count > 0)
        {
            WarningBanner.Visibility = Visibility.Visible;
            WarningText.Text = $"{profile.Municipality} 発表中: {string.Join("・", weather.Warnings.Select(w => w.Name))}";
        }
        else
        {
            WarningBanner.Visibility = Visibility.Collapsed;
        }

        // SwitchBot 全台
        if (_state.Settings.SwitchBotEnabled && _state.SwitchBotReadings.Count > 0)
        {
            SwitchBotPanel.Visibility = Visibility.Visible;
            SwitchBotAllText.Text = string.Join("\n", _state.SwitchBotReadings.Select(r =>
            {
                if (!r.TemperatureC.HasValue) return $"・{r.Label}: 取得失敗（{r.ErrorMessage}）";
                string hum = r.HumidityPercent.HasValue ? $" / 湿度 {r.HumidityPercent.Value:F0}%" : string.Empty;
                return $"・{r.Label}: {r.TemperatureC.Value:F1}℃{hum}";
            }));
        }
        else
        {
            SwitchBotPanel.Visibility = Visibility.Collapsed;
        }

        var days = weather.Forecast?.Days;
        if (days is { Count: > 0 })
        {
            _todayCode = days[0].WeatherCode;
            TodayDetailText.Text = FormatDay(days[0]);
        }
        else
        {
            _todayCode = null;
            TodayDetailText.Text = "データなし";
        }

        if (days is { Count: > 1 })
        {
            _tomorrowCode = days[1].WeatherCode;
            TomorrowDetailText.Text = FormatDay(days[1]);
        }
        else
        {
            _tomorrowCode = null;
            TomorrowDetailText.Text = "データなし";
        }

        TodayIconCanvas.Invalidate();
        TomorrowIconCanvas.Invalidate();

        var weekly = weather.Forecast?.Weekly;
        if (weekly is { Count: > 0 })
        {
            WeeklyText.Text = string.Join("\n", weekly.Select(w =>
            {
                string dText = w.Date.Length >= 10 ? w.Date[5..].Replace('-', '/') : w.Date;
                string label = JmaWeatherParser.GetCodeLabel(w.WeatherCode);
                string tmin = w.TempMin.HasValue ? $"{w.TempMin,3}℃" : "  — ";
                string tmax = w.TempMax.HasValue ? $"{w.TempMax,3}℃" : "  — ";
                string pop = w.Pop.HasValue ? $"{w.Pop,3}%" : "  — ";
                string rel = !string.IsNullOrEmpty(w.Reliability) ? $"信頼度{w.Reliability}" : string.Empty;
                return $"{dText}  {label,-10}  {tmin} / {tmax}  降水 {pop}  {rel}";
            }));
        }
        else
        {
            WeeklyText.Text = "週間予報データがありません。";
        }
    }

    private static string FormatDay(DayForecast d)
    {
        string text = !string.IsNullOrWhiteSpace(d.WeatherText) ? d.WeatherText : JmaWeatherParser.GetCodeLabel(d.WeatherCode);
        string tmin = d.TempMin.HasValue ? $"{d.TempMin}℃" : "—";
        string tmax = d.TempMax.HasValue ? $"{d.TempMax}℃" : "—";
        string pops = d.Pops.Count > 0 ? string.Join(" / ", d.Pops.Select(p => $"{p.Hour}時:{p.Probability}%")) : "—";
        string wind = !string.IsNullOrWhiteSpace(d.WindText) ? d.WindText : "—";
        return $"{text}\n気温: 最低 {tmin} ／ 最高 {tmax}\n降水確率: {pops}\n風: {wind}";
    }

    private void OnTodayIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        WeatherIconRenderer.Draw(args.DrawingSession, 40f, 40f, 70f, _todayCode, ThemePalette.Get(_state.IsDarkTheme));
    }

    private void OnTomorrowIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        WeatherIconRenderer.Draw(args.DrawingSession, 40f, 40f, 70f, _tomorrowCode, ThemePalette.Get(_state.IsDarkTheme));
    }
}
