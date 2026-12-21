using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Controls;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class WeatherView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;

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
        var lineBrush = new SolidColorBrush(palette.Line);
        var accentBrush = new SolidColorBrush(palette.IsRedMode ? palette.Foreground : palette.Accent);

        HeaderText.Text = $"天気　{profile.Label}（{profile.AreaLabel}）";
        HeaderText.Foreground = fgBrush;
        HeaderDividerRule.Background = fgBrush;
        TomorrowDividerRule.Background = lineBrush;
        WeeklyDividerRule.Background = subBrush;
        WeeklyHeaderText.Text = $"週間予報（{profile.WeeklyLabel}）";
        WeeklyHeaderText.Foreground = fgBrush;
        WeeklyEmptyText.Foreground = subBrush;
        TodayTitleText.Foreground = fgBrush;
        TodayDetailText.Foreground = subBrush;
        TodayTimelineHeaderText.Foreground = subBrush;
        TomorrowTitleText.Foreground = fgBrush;
        TomorrowDetailText.Foreground = subBrush;
        SwitchBotAllText.Foreground = fgBrush;
        SourceText.Foreground = subBrush;
        StaleBanner.Background = new SolidColorBrush(palette.StaleBg);
        StaleText.Foreground = new SolidColorBrush(palette.StaleFg);

        WeatherExportBtn.IsVisible = _state.Settings.ShowExportButtons;
        WeatherExportBtn.Foreground = fgBrush;
        WeatherExportBtn.Background = new SolidColorBrush(palette.Surface);
        WeatherExportBtn.BorderBrush = lineBrush;

        var weather = _state.Weather;
        if (weather is null)
        {
            SourceText.Text = "出典：気象庁（未取得）";
            TodayDetailText.Text = "天気データを取得中、または取得できていません。";
            TomorrowDetailText.Text = "—";
            TodayIcon.Update(null, palette);
            TomorrowIcon.Update(null, palette);
            UpdateTodayTimeline(null, fgBrush, subBrush, lineBrush, accentBrush);
            UpdateWeekly(null, fgBrush, subBrush, palette);
            StaleBanner.IsVisible = false;
            UpdateWarningBanner(profile.Municipality, null);
            SwitchBotAllText.IsVisible = false;
            return;
        }

        string fetched = weather.ForecastFetchedAt.HasValue
            ? weather.ForecastFetchedAt.Value.ToLocalTime().ToString("MM/dd HH:mm")
            : "不明";
        string reportRaw = weather.Forecast?.ReportDatetime ?? "不明";
        string report = reportRaw.Length >= 16 ? reportRaw[..16].Replace('T', ' ') : reportRaw;
        SourceText.Text = $"出典：気象庁（{report}発表）　取得 {fetched}";

        var oldThreshold = _state.WeatherOldDataThreshold;
        if (weather.IsStale || weather.IsForecastOld(DateTimeOffset.UtcNow, oldThreshold))
        {
            StaleBanner.IsVisible = true;
            string thresholdText = oldThreshold.TotalMinutes >= 60 && oldThreshold.TotalMinutes % 60 == 0
                ? $"{(int)oldThreshold.TotalHours}時間"
                : $"{(int)Math.Round(oldThreshold.TotalMinutes)}分";
            StaleText.Text = weather.IsStale
                ? $"取得失敗のため前回値を表示しています（取得 {fetched}）。{weather.ErrorMessage}"
                : $"天気データが{thresholdText}以上古いです（取得 {fetched}）。";
        }
        else
        {
            StaleBanner.IsVisible = false;
        }

        UpdateWarningBanner(profile.Municipality, weather.Warnings);

        // SwitchBot 全台
        if (_state.Settings.SwitchBotEnabled && _state.SwitchBotReadings.Count > 0)
        {
            SwitchBotAllText.IsVisible = true;
            SwitchBotAllText.Text = "現在の気温（実測）　" + string.Join("　", _state.SwitchBotReadings.Select(r =>
            {
                if (!r.TemperatureC.HasValue) return $"{r.Label}: 取得不可";
                string hum = r.HumidityPercent.HasValue ? $" 湿度{r.HumidityPercent.Value:F0}%" : string.Empty;
                return $"{r.Label} {r.TemperatureC.Value:F1}℃{hum}";
            }));
        }
        else
        {
            SwitchBotAllText.IsVisible = false;
        }

        var days = weather.Forecast?.Days;
        if (days is { Count: > 0 })
        {
            var today = days[0];
            TodayIcon.Update(today.WeatherCode, palette);
            var timeline = JmaWeatherParser.BuildTodayTimeline(today);
            TodayDetailText.Text = FormatDay(today, includePopsLine: timeline.Count == 0);
            UpdateTodayTimeline(timeline, fgBrush, subBrush, lineBrush, accentBrush);
        }
        else
        {
            TodayIcon.Update(null, palette);
            TodayDetailText.Text = "データなし";
            UpdateTodayTimeline(null, fgBrush, subBrush, lineBrush, accentBrush);
        }

        if (days is { Count: > 1 })
        {
            TomorrowIcon.Update(days[1].WeatherCode, palette);
            TomorrowDetailText.Text = FormatDay(days[1], includePopsLine: true);
        }
        else
        {
            TomorrowIcon.Update(null, palette);
            TomorrowDetailText.Text = "データなし";
        }

        UpdateWeekly(weather.Forecast?.Weekly, fgBrush, subBrush, palette);
    }

    private void UpdateTodayTimeline(
        IReadOnlyList<HourlyWeatherPoint>? timeline,
        IBrush fgBrush,
        IBrush subBrush,
        IBrush lineBrush,
        IBrush accentBrush)
    {
        TodayTimelineGrid.Children.Clear();
        TodayTimelineGrid.ColumnDefinitions.Clear();

        if (timeline is not { Count: > 0 })
        {
            TodayTimelinePane.IsVisible = false;
            Grid.SetColumnSpan(TodayPane, 2);
            return;
        }

        Grid.SetColumnSpan(TodayPane, 1);
        TodayTimelinePane.IsVisible = true;

        for (int i = 0; i < timeline.Count; i++)
        {
            var pt = timeline[i];
            TodayTimelineGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var col = new StackPanel
            {
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            col.Children.Add(new SelectableTextBlock
            {
                Text = pt.TimeLabel,
                FontSize = 12,
                Foreground = subBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            // 降水確率バー（高さ 0〜32px）
            const double maxBarH = 32.0;
            double barH = pt.Pop.HasValue ? Math.Max(2.0, maxBarH * Math.Clamp(pt.Pop.Value, 0, 100) / 100.0) : 2.0;
            var barHost = new Grid { Width = 18, Height = maxBarH, HorizontalAlignment = HorizontalAlignment.Center };
            barHost.Children.Add(new Border
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = lineBrush,
            });
            if (pt.Pop.HasValue)
            {
                barHost.Children.Add(new Border
                {
                    Height = barH,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = pt.Pop.Value > 0 ? accentBrush : lineBrush,
                    CornerRadius = new CornerRadius(2, 2, 0, 0),
                });
            }
            col.Children.Add(barHost);

            col.Children.Add(new SelectableTextBlock
            {
                Text = pt.Pop.HasValue ? $"{pt.Pop.Value}%" : "—",
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                Foreground = fgBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            col.Children.Add(new SelectableTextBlock
            {
                Text = pt.TempC.HasValue ? $"{pt.TempC.Value}℃" : "—",
                FontSize = 12,
                Foreground = subBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            Grid.SetColumn(col, i);
            TodayTimelineGrid.Children.Add(col);
        }
    }

    private void UpdateWeekly(
        IReadOnlyList<WeeklyForecastDay>? weekly,
        IBrush fgBrush,
        IBrush subBrush,
        global::AstroFrame.Mac.Theme.ThemePalette palette)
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
            WeeklyGrid.IsVisible = false;
            WeeklyEmptyText.IsVisible = true;
            return;
        }

        WeeklyGrid.IsVisible = true;
        WeeklyEmptyText.IsVisible = false;

        for (int i = 0; i < 7; i++)
        {
            if (i >= weekly.Count)
            {
                cols[i].IsVisible = false;
                icons[i].Update(null, palette);
                continue;
            }

            var w = weekly[i];
            cols[i].IsVisible = true;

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
            icons[i].Update(w.WeatherCode, palette);
        }
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        await MacExportService.ExportVisualAsync(
            WeatherExportContent,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_weather_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
            new Control[] { WeatherExportBtn });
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
        WarningText.Text = $"【{topStyle.Label}】{municipality} 発表中：{string.Join("・", top.Warnings.Select(w => w.Name))}";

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
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(10, 4, 10, 4),
                    Child = new SelectableTextBlock
                    {
                        Text = $"【{style.Label}】{string.Join("・", group.Warnings.Select(w => w.Name))}",
                        Foreground = new SolidColorBrush(global::AstroFrame.Mac.Theme.ThemePalette.ToColor(style.Foreground)),
                        FontSize = 14,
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

    private static string FormatDay(DayForecast d, bool includePopsLine)
    {
        string text = !string.IsNullOrWhiteSpace(d.WeatherText) ? d.WeatherText : JmaWeatherParser.GetCodeLabel(d.WeatherCode);
        string tmin = d.TempMin.HasValue ? $"{d.TempMin}℃" : "—";
        string tmax = d.TempMax.HasValue ? $"{d.TempMax}℃" : "—";
        string wind = !string.IsNullOrWhiteSpace(d.WindText) ? d.WindText : "—";
        if (includePopsLine)
        {
            string pops = d.Pops.Count > 0 ? string.Join(" / ", d.Pops.Select(p => $"{p.Hour}時 {p.Probability}%")) : "—";
            return $"{text}\n気温 {tmin} / {tmax}　降水確率 {pops}\n風 {wind}";
        }
        return $"{text}\n気温 {tmin} / {tmax}\n風 {wind}";
    }
}
