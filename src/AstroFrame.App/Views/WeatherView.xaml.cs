using System.Globalization;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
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

        WeatherExportBtn.Visibility = _state.Settings.ShowExportButtons ? Visibility.Visible : Visibility.Collapsed;
        if (_state.IsRedMode)
        {
            WeatherExportBtn.Foreground = fgBrush;
            WeatherExportBtn.Background = new SolidColorBrush(palette.Surface);
            WeatherExportBtn.BorderBrush = lineBrush;
        }
        else
        {
            WeatherExportBtn.ClearValue(ForegroundProperty);
            WeatherExportBtn.ClearValue(BackgroundProperty);
            WeatherExportBtn.ClearValue(BorderBrushProperty);
        }

        var weather = _state.Weather;
        if (weather is null)
        {
            SourceText.Text = "出典：気象庁（未取得）";
            TodayDetailText.Text = "天気データを取得できていません。";
            TomorrowDetailText.Text = "—";
            _todayCode = null;
            _tomorrowCode = null;
            UpdateTodayTimeline(null, fgBrush, subBrush, lineBrush, accentBrush);
            TodayIconCanvas.Invalidate();
            TomorrowIconCanvas.Invalidate();
            UpdateWeekly(null, fgBrush, subBrush);
            StaleBanner.Visibility = Visibility.Collapsed;
            UpdateWarningBanner(profile.Municipality, null);
            SwitchBotAllText.Visibility = Visibility.Collapsed;
            return;
        }

        string fetched = weather.ForecastFetchedAt.HasValue
            ? weather.ForecastFetchedAt.Value.ToLocalTime().ToString("HH:mm")
            : "不明";
        string reportRaw = weather.Forecast?.ReportDatetime ?? "不明";
        string report = reportRaw.Length >= 16 ? reportRaw[..16].Replace('T', ' ') : reportRaw;
        SourceText.Text = $"出典：気象庁（{report}発表）　取得 {fetched}";

        var oldThreshold = _state.WeatherOldDataThreshold;
        if (weather.IsStale || weather.IsForecastOld(DateTimeOffset.UtcNow, oldThreshold))
        {
            StaleBanner.Visibility = Visibility.Visible;
            string thresholdText = oldThreshold.TotalMinutes >= 60 && oldThreshold.TotalMinutes % 60 == 0
                ? $"{(int)oldThreshold.TotalHours}時間"
                : $"{(int)Math.Round(oldThreshold.TotalMinutes)}分";
            StaleText.Text = weather.IsStale
                ? $"取得失敗のため前回値を表示しています（取得 {fetched}）。{weather.ErrorMessage}"
                : $"天気データが{thresholdText}以上古いです（取得 {fetched}）。";
        }
        else
        {
            StaleBanner.Visibility = Visibility.Collapsed;
        }

        UpdateWarningBanner(profile.Municipality, weather.Warnings);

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
            var today = days[0];
            _todayCode = today.WeatherCode;
            var timeline = JmaWeatherParser.BuildTodayTimeline(today);
            TodayDetailText.Text = FormatDay(today, includePopsLine: timeline.Count == 0);
            UpdateTodayTimeline(timeline, fgBrush, subBrush, lineBrush, accentBrush);
        }
        else
        {
            _todayCode = null;
            TodayDetailText.Text = "データなし";
            UpdateTodayTimeline(null, fgBrush, subBrush, lineBrush, accentBrush);
        }

        if (days is { Count: > 1 })
        {
            _tomorrowCode = days[1].WeatherCode;
            TomorrowDetailText.Text = FormatDay(days[1], includePopsLine: true);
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

    private void UpdateTodayTimeline(
        IReadOnlyList<HourlyWeatherPoint>? timeline,
        SolidColorBrush fgBrush,
        SolidColorBrush subBrush,
        SolidColorBrush lineBrush,
        SolidColorBrush accentBrush)
    {
        TodayTimelineGrid.Children.Clear();
        TodayTimelineGrid.ColumnDefinitions.Clear();

        if (timeline is not { Count: > 0 })
        {
            TodayTimelinePane.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(TodayPane, 2);
            return;
        }

        Grid.SetColumnSpan(TodayPane, 1);
        TodayTimelinePane.Visibility = Visibility.Visible;

        for (int i = 0; i < timeline.Count; i++)
        {
            var pt = timeline[i];
            TodayTimelineGrid.ColumnDefinitions.Add(new ColumnDefinition());

            var col = new StackPanel
            {
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            col.Children.Add(new TextBlock
            {
                Text = pt.TimeLabel,
                FontSize = 12,
                Foreground = subBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTextSelectionEnabled = true,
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

            col.Children.Add(new TextBlock
            {
                Text = pt.Pop.HasValue ? $"{pt.Pop.Value}%" : "—",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = fgBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTextSelectionEnabled = true,
            });

            col.Children.Add(new TextBlock
            {
                Text = pt.TempC.HasValue ? $"{pt.TempC.Value}℃" : "—",
                FontSize = 12,
                Foreground = subBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTextSelectionEnabled = true,
            });

            Grid.SetColumn(col, i);
            TodayTimelineGrid.Children.Add(col);
        }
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
        WarningText.Text = $"【{topStyle.Label}】{municipality} 発表中：{string.Join("・", top.Warnings.Select(w => w.Name))}";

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
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(10, 4, 10, 4),
                    Child = new TextBlock
                    {
                        Text = $"【{style.Label}】{string.Join("・", group.Warnings.Select(w => w.Name))}",
                        Foreground = new SolidColorBrush(ThemePalette.ToColor(style.Foreground)),
                        FontSize = 14,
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

    private void OnTodayIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float size = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.9f;
        WeatherIconRenderer.Draw(args.DrawingSession, cx, cy, size, _todayCode, _state.GetPalette());
    }

    private void OnTomorrowIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float size = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.9f;
        WeatherIconRenderer.Draw(args.DrawingSession, cx, cy, size, _tomorrowCode, _state.GetPalette());
    }

    private void OnWeeklyIconDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        int idx = sender.Tag is string s && int.TryParse(s, out int n) ? n : -1;
        string? code = idx is >= 0 and < 7 ? _weeklyCodes[idx] : null;
        if (string.IsNullOrEmpty(code)) return;
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float size = Math.Min((float)sender.ActualWidth, (float)sender.ActualHeight) * 0.95f;
        WeatherIconRenderer.Draw(args.DrawingSession, cx, cy, size, code, _state.GetPalette());
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        var palette = _state.GetPalette();
        var overlays = new List<ExportService.CanvasOverlay>
        {
            new(TodayIconCanvas, (ds, cw, ch) =>
                WeatherIconRenderer.Draw(ds, cw / 2f, ch / 2f, Math.Min(cw, ch) * 0.9f, _todayCode, palette)),
            new(TomorrowIconCanvas, (ds, cw, ch) =>
                WeatherIconRenderer.Draw(ds, cw / 2f, ch / 2f, Math.Min(cw, ch) * 0.9f, _tomorrowCode, palette)),
        };

        var weeklyIcons = new[] { WeeklyIcon0, WeeklyIcon1, WeeklyIcon2, WeeklyIcon3, WeeklyIcon4, WeeklyIcon5, WeeklyIcon6 };
        var weeklyCols = new[] { WeeklyCol0, WeeklyCol1, WeeklyCol2, WeeklyCol3, WeeklyCol4, WeeklyCol5, WeeklyCol6 };
        for (int i = 0; i < 7; i++)
        {
            string? code = _weeklyCodes[i];
            if (weeklyCols[i].Visibility == Visibility.Visible && !string.IsNullOrEmpty(code))
            {
                string capturedCode = code;
                overlays.Add(new(weeklyIcons[i], (ds, cw, ch) =>
                    WeatherIconRenderer.Draw(ds, cw / 2f, ch / 2f, Math.Min(cw, ch) * 0.95f, capturedCode, palette)));
            }
        }

        await ExportService.ExportElementAsync(
            WeatherExportContent,
            overlays,
            palette,
            _state.Settings.ExportFormat,
            $"astroframe_weather_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
            new UIElement[] { WeatherExportBtn });
    }
}
