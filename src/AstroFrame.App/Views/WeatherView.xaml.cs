using System.Globalization;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AstroFrame.App.Views;

public sealed partial class WeatherView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private string? _todayCode;
    private string? _tomorrowCode;
    private readonly string?[] _weeklyCodes = new string?[7];

    public WeatherView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var profile = _state.CurrentProfile;
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);

        HeaderText.Text = $"天気　{profile.Label}（{profile.AreaLabel}）";
        HeaderText.Foreground = fgBrush;
        HeaderDividerRule.Background = fgBrush;
        WeeklyDividerRule.Background = subBrush;
        WeeklyHeaderText.Text = $"週間予報（{profile.WeeklyLabel}）";
        WeeklyHeaderText.Foreground = fgBrush;
        WeeklyEmptyText.Foreground = subBrush;
        TodayTitleText.Foreground = fgBrush;
        TodayDetailText.Foreground = subBrush;
        TomorrowTitleText.Foreground = fgBrush;
        TomorrowDetailText.Foreground = subBrush;
        SwitchBotAllText.Foreground = fgBrush;
        SourceText.Foreground = subBrush;
        StaleBanner.Background = new SolidColorBrush(palette.StaleBg);
        StaleText.Foreground = new SolidColorBrush(palette.StaleFg);
        WarningBanner.Background = new SolidColorBrush(palette.WarningBg);
        WarningText.Foreground = new SolidColorBrush(palette.WarningFg);

        var weather = _state.Weather;
        if (weather is null)
        {
            SourceText.Text = "出典：気象庁（未取得）";
            TodayDetailText.Text = "天気データを取得できていません。";
            TomorrowDetailText.Text = "—";
            _todayCode = null;
            _tomorrowCode = null;
            TodayIconCanvas.Invalidate();
            TomorrowIconCanvas.Invalidate();
            UpdateWeekly(null, fgBrush, subBrush);
            StaleBanner.Visibility = Visibility.Collapsed;
            WarningBanner.Visibility = Visibility.Collapsed;
            SwitchBotAllText.Visibility = Visibility.Collapsed;
            return;
        }

        string fetched = weather.ForecastFetchedAt.HasValue
            ? weather.ForecastFetchedAt.Value.ToLocalTime().ToString("HH:mm")
            : "不明";
        string reportRaw = weather.Forecast?.ReportDatetime ?? "不明";
        string report = reportRaw.Length >= 16 ? reportRaw[..16].Replace('T', ' ') : reportRaw;
        SourceText.Text = $"出典：気象庁（{report}発表）　取得 {fetched}";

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
            WarningText.Text = $"{profile.Municipality} 発表中：{string.Join("・", weather.Warnings.Select(w => w.Name))}";
        }
        else
        {
            WarningBanner.Visibility = Visibility.Collapsed;
        }

        // SwitchBot 全台
        if (_state.Settings.SwitchBotEnabled && _state.SwitchBotReadings.Count > 0)
        {
            SwitchBotAllText.Visibility = Visibility.Visible;
            SwitchBotAllText.Text = "現在の気温（実測）　" + string.Join("　", _state.SwitchBotReadings.Select(r =>
            {
                if (!r.TemperatureC.HasValue) return $"{r.Label}: 取得不可";
                string hum = r.HumidityPercent.HasValue ? $" 湿度{r.HumidityPercent.Value:F0}%" : string.Empty;
                return $"{r.Label} {r.TemperatureC.Value:F1}℃{hum}";
            }));
        }
        else
        {
            SwitchBotAllText.Visibility = Visibility.Collapsed;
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

        UpdateWeekly(weather.Forecast?.Weekly, fgBrush, subBrush);
    }

    private void UpdateWeekly(IReadOnlyList<WeeklyForecastDay>? weekly, SolidColorBrush fgBrush, SolidColorBrush subBrush)
    {
        var cols = new[] { WeeklyCol0, WeeklyCol1, WeeklyCol2, WeeklyCol3, WeeklyCol4, WeeklyCol5, WeeklyCol6 };
        var dates = new[] { WeeklyDate0, WeeklyDate1, WeeklyDate2, WeeklyDate3, WeeklyDate4, WeeklyDate5, WeeklyDate6 };
        var dows = new[] { WeeklyDow0, WeeklyDow1, WeeklyDow2, WeeklyDow3, WeeklyDow4, WeeklyDow5, WeeklyDow6 };
        var icons = new[] { WeeklyIcon0, WeeklyIcon1, WeeklyIcon2, WeeklyIcon3, WeeklyIcon4, WeeklyIcon5, WeeklyIcon6 };
        var labels = new[] { WeeklyLabel0, WeeklyLabel1, WeeklyLabel2, WeeklyLabel3, WeeklyLabel4, WeeklyLabel5, WeeklyLabel6 };
        var pops = new[] { WeeklyPop0, WeeklyPop1, WeeklyPop2, WeeklyPop3, WeeklyPop4, WeeklyPop5, WeeklyPop6 };
        var temps = new[] { WeeklyTemp0, WeeklyTemp1, WeeklyTemp2, WeeklyTemp3, WeeklyTemp4, WeeklyTemp5, WeeklyTemp6 };

        if (weekly is not { Count: > 0 })
        {
            WeeklyGrid.Visibility = Visibility.Collapsed;
            WeeklyEmptyText.Visibility = Visibility.Visible;
            Array.Clear(_weeklyCodes);
            return;
        }

        WeeklyGrid.Visibility = Visibility.Visible;
        WeeklyEmptyText.Visibility = Visibility.Collapsed;

        for (int i = 0; i < 7; i++)
        {
            if (i >= weekly.Count)
            {
                cols[i].Visibility = Visibility.Collapsed;
                _weeklyCodes[i] = null;
                continue;
            }

            var w = weekly[i];
            cols[i].Visibility = Visibility.Visible;
            _weeklyCodes[i] = w.WeatherCode;

            if (DateOnly.TryParseExact(w.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                dates[i].Text = $"{d.Month}/{d.Day}";
                dows[i].Text = ScheduleLogic.GetWeekdayJa(d.DayOfWeek);
            }
            else
            {
                dates[i].Text = w.Date.Length >= 10 ? w.Date[5..].Replace('-', '/') : w.Date;
                dows[i].Text = string.Empty;
            }

            labels[i].Text = JmaWeatherParser.GetCodeLabel(w.WeatherCode);
            pops[i].Text = w.Pop.HasValue ? $"{w.Pop}%" : "-";
            string tmin = w.TempMin.HasValue ? w.TempMin.Value.ToString(CultureInfo.InvariantCulture) : "-";
            string tmax = w.TempMax.HasValue ? w.TempMax.Value.ToString(CultureInfo.InvariantCulture) : "-";
            temps[i].Text = $"{tmin}/{tmax}℃";

            dates[i].Foreground = fgBrush;
            dows[i].Foreground = subBrush;
            labels[i].Foreground = fgBrush;
            pops[i].Foreground = subBrush;
            temps[i].Foreground = subBrush;

            icons[i].Invalidate();
        }
    }

    private static string FormatDay(DayForecast d)
    {
        string text = !string.IsNullOrWhiteSpace(d.WeatherText) ? d.WeatherText : JmaWeatherParser.GetCodeLabel(d.WeatherCode);
        string tmin = d.TempMin.HasValue ? $"{d.TempMin}℃" : "—";
        string tmax = d.TempMax.HasValue ? $"{d.TempMax}℃" : "—";
        string pops = d.Pops.Count > 0 ? string.Join(" / ", d.Pops.Select(p => $"{p.Hour}時 {p.Probability}%")) : "—";
        string wind = !string.IsNullOrWhiteSpace(d.WindText) ? d.WindText : "—";
        return $"{text}\n気温 {tmin} / {tmax}\n降水確率 {pops}\n風 {wind}";
    }

    private void OnTodayIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        WeatherIconRenderer.Draw(args.DrawingSession, 40f, 40f, 70f, _todayCode, _state.GetPalette());
    }

    private void OnTomorrowIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        WeatherIconRenderer.Draw(args.DrawingSession, 40f, 40f, 70f, _tomorrowCode, _state.GetPalette());
    }

    private void OnWeeklyIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        int idx = sender.Tag is string s && int.TryParse(s, out int n) ? n : -1;
        string? code = idx is >= 0 and < 7 ? _weeklyCodes[idx] : null;
        if (string.IsNullOrEmpty(code)) return;
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float size = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.95f;
        WeatherIconRenderer.Draw(args.DrawingSession, cx, cy, size, code, _state.GetPalette());
    }
}
