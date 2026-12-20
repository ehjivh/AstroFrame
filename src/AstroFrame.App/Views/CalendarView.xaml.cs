using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AstroFrame.App.Views;

public sealed partial class CalendarView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _year = DateTimeOffset.Now.Year;
    private int _month = DateTimeOffset.Now.Month;
    private DateOnly _selectedDate = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
    private bool _showingDetail;
    private MoonPhaseInfo? _detailMoonPhase;

    public CalendarView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var palette = _state.GetPalette();
        ApplyChromeColors(palette);

        MonthPanel.Visibility = _showingDetail ? Visibility.Collapsed : Visibility.Visible;
        DayDetailPanel.Visibility = _showingDetail ? Visibility.Visible : Visibility.Collapsed;

        if (_showingDetail)
        {
            UpdateDetail(palette);
        }
        else
        {
            BuildMonthGrid(palette);
        }
    }

    private void ApplyChromeColors(ThemePalette palette)
    {
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var lineBrush = new SolidColorBrush(palette.Line);
        var faintBrush = new SolidColorBrush(palette.Faint);

        PrevMonthBtn.Foreground = subBrush;
        NextMonthBtn.Foreground = subBrush;
        TodayBtn.Foreground = fgBrush;
        MonthTitleText.Foreground = fgBrush;
        MonthHeaderRule.Background = fgBrush;

        DowSunText.Foreground = new SolidColorBrush(palette.HolidayColor);
        DowMonText.Foreground = fgBrush;
        DowTueText.Foreground = fgBrush;
        DowWedText.Foreground = fgBrush;
        DowThuText.Foreground = fgBrush;
        DowFriText.Foreground = fgBrush;
        DowSatText.Foreground = new SolidColorBrush(palette.SaturdayColor);

        BackToMonthBtn.Foreground = subBrush;
        PrevDayBtn.Foreground = subBrush;
        NextDayBtn.Foreground = subBrush;
        DetailDateText.Foreground = fgBrush;
        DetailHeaderRule.Background = fgBrush;
        DetailMoonAgeText.Foreground = fgBrush;
        DetailMoonIllumText.Foreground = subBrush;
        DetailEventsHeader.Foreground = subBrush;
        DetailEventsText.Foreground = fgBrush;
        DetailBestHeader.Foreground = subBrush;
        DetailBestTimeText.Foreground = fgBrush;
        DetailBestReasonText.Foreground = subBrush;
        DetailPlanetsHeader.Foreground = subBrush;
        DetailPlanetsText.Foreground = subBrush;
        DetailShowersText.Foreground = fgBrush;
        DetailWeatherRule.Background = lineBrush;
        DetailWeatherText.Foreground = fgBrush;
        DetailFooterNoteText.Foreground = faintBrush;

        var exportVis = _state.Settings.ShowExportButtons ? Visibility.Visible : Visibility.Collapsed;
        MonthExportBtn.Visibility = exportVis;
        DetailExportBtn.Visibility = exportVis;
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        foreach (var btn in new[] { MonthExportBtn, DetailExportBtn })
        {
            if (_state.IsRedMode)
            {
                btn.Foreground = fgBrush;
                btn.Background = surfaceBrush;
                btn.BorderBrush = lineBrush;
            }
            else
            {
                btn.ClearValue(ForegroundProperty);
                btn.ClearValue(BackgroundProperty);
                btn.ClearValue(BorderBrushProperty);
            }
        }
    }

    private void BuildMonthGrid(ThemePalette palette)
    {
        MonthTitleText.Text = $"{_year}年{_month}月";
        DaysGrid.Children.Clear();
        DaysGrid.RowDefinitions.Clear();
        DaysGrid.ColumnDefinitions.Clear();

        var first = new DateOnly(_year, _month, 1);
        int startCol = (int)first.DayOfWeek;
        int daysInMonth = DateTime.DaysInMonth(_year, _month);
        int rows = (int)Math.Ceiling((startCol + daysInMonth) / 7.0);

        for (int c = 0; c < 7; c++) DaysGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < rows; r++) DaysGrid.RowDefinitions.Add(new RowDefinition());

        var fgBrush = new SolidColorBrush(palette.Foreground);
        var bgBrush = new SolidColorBrush(palette.Background);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var holBrush = new SolidColorBrush(palette.HolidayColor);
        var satBrush = new SolidColorBrush(palette.SaturdayColor);

        var holidays = ScheduleLogic.GetJapaneseHolidaysInMonth(_year, _month);
        var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
        var eventDays = (_state.Settings.GoogleCalendarEnabled && _state.Settings.GoogleCalendarDots)
            ? IcalParser.GetDaysWithEvents(_state.CalendarEvents, _year, _month, _state.Settings.GoogleCalendarRecurring)
            : new HashSet<DateOnly>();
        var majorPhases = ComputeMajorPhasesInMonth(_year, _month);

        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(_year, _month, day);
            int idx = startCol + day - 1;
            int row = idx / 7;
            int col = idx % 7;
            bool isToday = date == today;
            bool isHoliday = holidays.ContainsKey(day);

            var cellPanel = new StackPanel
            {
                Spacing = 2,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var dayFg = isToday
                ? bgBrush
                : (isHoliday || col == 0) ? holBrush
                : col == 6 ? satBrush
                : fgBrush;

            var dayText = new TextBlock
            {
                Text = day.ToString(),
                FontSize = 22,
                FontWeight = (isToday || isHoliday) ? FontWeights.Bold : FontWeights.Normal,
                Foreground = dayFg,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (isToday)
            {
                var circle = new Border
                {
                    Width = 42,
                    Height = 42,
                    CornerRadius = new CornerRadius(21),
                    Background = fgBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = dayText,
                };
                cellPanel.Children.Add(circle);
            }
            else
            {
                cellPanel.Children.Add(new Border
                {
                    Height = 42,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = dayText,
                });
            }

            if (holidays.TryGetValue(day, out var holName))
            {
                cellPanel.Children.Add(new TextBlock
                {
                    Text = holName,
                    FontSize = 11,
                    Foreground = holBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            if (majorPhases.TryGetValue(day, out var phaseLabel))
            {
                cellPanel.Children.Add(new TextBlock
                {
                    Text = phaseLabel,
                    FontSize = 11,
                    Foreground = subBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
            }

            if (eventDays.Contains(date))
            {
                cellPanel.Children.Add(new Border
                {
                    Width = 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = fgBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 0),
                });
            }

            var btn = new Button
            {
                Content = cellPanel,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)),
                Padding = new Thickness(2),
                Tag = date,
            };
            btn.Click += OnDayClick;
            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, col);
            DaysGrid.Children.Add(btn);
        }
    }

    private void UpdateDetail(ThemePalette palette)
    {
        var profile = _state.CurrentProfile;
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);

        DetailDateText.Text = $"{ScheduleLogic.FormatDateJa(_selectedDate)}　{profile.Label}";

        var jst = TimeSpan.FromHours(9);
        var noon = new DateTimeOffset(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day, 12, 0, 0, jst);
        double jdNoon = AstronomyCalculator.JdFromDateTimeOffset(noon);
        double jdMidnight = AstronomyCalculator.JstMidnightJd(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day);

        _detailMoonPhase = AstronomyCalculator.GetMoonPhase(jdNoon);
        DetailMoonAgeText.Text = $"月齢 {_detailMoonPhase.AgeDays:F1}日　{_detailMoonPhase.PhaseNameJa}";
        DetailMoonIllumText.Text = $"輝面比 {_detailMoonPhase.Illumination * 100:F0}%";
        DetailMoonCanvas.Invalidate();

        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, jdMidnight);
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, jdMidnight);
        var kyureki = AstronomyCalculator.GetLunisolarDate(jdNoon);
        string? exactSolarTerm = AstronomyCalculator.GetSolarTermOnDate(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day);
        var holidays = ScheduleLogic.GetJapaneseHolidaysInMonth(_selectedDate.Year, _selectedDate.Month);

        DetailLeftRows.Children.Clear();
        if (holidays.TryGetValue(_selectedDate.Day, out var holName))
        {
            DetailLeftRows.Children.Add(CreateKeyValueRow("祝日", holName, subBrush, new SolidColorBrush(palette.HolidayColor)));
        }
        DetailLeftRows.Children.Add(CreateKeyValueRow("月の出", FmtJd(moonEv.MoonriseJd, jst), subBrush, fgBrush));
        DetailLeftRows.Children.Add(CreateKeyValueRow("月の入", FmtJd(moonEv.MoonsetJd, jst), subBrush, fgBrush));
        DetailLeftRows.Children.Add(CreateKeyValueRow("南中", $"{FmtJd(moonEv.Transit.Jd, jst)}（高度{moonEv.Transit.AltitudeDeg:F0}°）", subBrush, fgBrush));
        if (kyureki is not null)
        {
            DetailLeftRows.Children.Add(CreateKeyValueRow("旧暦", kyureki.FormatJa(), subBrush, fgBrush));
        }
        if (!string.IsNullOrEmpty(exactSolarTerm))
        {
            DetailLeftRows.Children.Add(CreateKeyValueRow("二十四節気", exactSolarTerm, subBrush, fgBrush));
        }

        // 予定（Google カレンダー有効時）
        if (_state.Settings.GoogleCalendarEnabled)
        {
            DetailEventsSection.Visibility = Visibility.Visible;
            var occ = IcalParser.GetEventsOnDay(_state.CalendarEvents, _selectedDate, _state.Settings.GoogleCalendarRecurring);
            if (occ.Count == 0)
            {
                DetailEventsText.Text = _state.CalendarError ?? "予定なし";
            }
            else
            {
                bool showCalLabel = _state.Settings.GoogleCalendars.Count > 1;
                DetailEventsText.Text = string.Join("\n", occ.Take(12).Select(o =>
                {
                    string prefix = showCalLabel && !string.IsNullOrWhiteSpace(o.CalendarLabel)
                        ? $"[{o.CalendarLabel}] "
                        : string.Empty;
                    return o.AllDay ? $"{prefix}終日 {o.Title}" : $"{prefix}{o.StartTime:HH:mm} {o.Title}";
                }));
            }
        }
        else
        {
            DetailEventsSection.Visibility = Visibility.Collapsed;
        }

        // 右カラム: おすすめ観望時間
        var win = ObservingScore.CalculateBestWindow(profile.Latitude, profile.Longitude, _selectedDate.Year, _selectedDate.Month, _selectedDate.Day);
        DetailBestTimeText.Text = $"{win.StartTime:HH:mm} - {win.EndTime:HH:mm}";
        DetailBestReasonText.Text = GetBestWindowReason(win);

        BuildHourlyStrip(win, palette);

        DetailRightRows.Children.Clear();
        DetailRightRows.Children.Add(CreateKeyValueRow("日の入 / 日の出", $"{FmtJd(sunEv.SunsetJd, jst)} / {FmtJd(sunEv.SunriseJd, jst)}", subBrush, fgBrush));
        DetailRightRows.Children.Add(CreateKeyValueRow("天文薄明 終了 / 開始", $"{FmtJd(sunEv.AstronomicalDuskJd, jst)} / {FmtJd(sunEv.AstronomicalDawnJd, jst)}", subBrush, fgBrush));
        DetailRightRows.Children.Add(CreateKeyValueRow("市民薄明 終了 / 開始", $"{FmtJd(sunEv.CivilDuskJd, jst)} / {FmtJd(sunEv.CivilDawnJd, jst)}", subBrush, fgBrush));

        // 20:00 の惑星
        var evening = new DateTimeOffset(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day, 20, 0, 0, jst);
        double jdEve = AstronomyCalculator.JdFromDateTimeOffset(evening);
        var visiblePlanets = new List<string>();
        foreach (var key in AstronomyCalculator.PlanetKeys)
        {
            var pos = AstronomyCalculator.GetPlanetPosition(key, jdEve);
            var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jdEve, profile.Latitude, profile.Longitude);
            if (h.AltitudeDeg > 5)
            {
                visiblePlanets.Add($"{pos.NameJa}（高度{h.AltitudeDeg:F0}°{AstronomyCalculator.AzimuthNameJa(h.AzimuthDeg)}）");
            }
        }
        DetailPlanetsText.Text = visiblePlanets.Count > 0 ? string.Join("、", visiblePlanets) : "なし";

        // 流星群
        var showers = MeteorShowers.GetActiveShowers(_selectedDate.Month, _selectedDate.Day);
        if (showers.Count > 0)
        {
            DetailShowersText.Text = "流星群　" + string.Join("、", showers.Select(s => s.NearPeak ? $"{s.Name}（極大期）" : s.Name));
            DetailShowersText.Visibility = Visibility.Visible;
        }
        else
        {
            DetailShowersText.Visibility = Visibility.Collapsed;
        }

        // 該当日の天気のみ表示
        UpdateSelectedDayWeather();
    }

    private void UpdateSelectedDayWeather()
    {
        var forecast = _state.Weather?.Forecast;
        if (forecast is null)
        {
            DetailWeatherText.Text = "天気（気象庁） 予報を取得できていません";
            return;
        }

        var summary = JmaWeatherParser.FindForecastForDate(forecast, _selectedDate);
        if (summary is null)
        {
            DetailWeatherText.Text = "天気（気象庁） この日の予報データはありません";
            return;
        }

        var parts = new List<string> { $"天気（気象庁） {summary.WeatherLabel}" };
        if (summary.Pop.HasValue)
        {
            parts.Add($"降水確率 {summary.Pop}%");
        }
        if (summary.TempMin.HasValue && summary.TempMax.HasValue)
        {
            parts.Add($"{summary.TempMin}〜{summary.TempMax}℃");
        }
        else if (summary.TempMax.HasValue)
        {
            parts.Add($"最高 {summary.TempMax}℃");
        }
        else if (summary.TempMin.HasValue)
        {
            parts.Add($"最低 {summary.TempMin}℃");
        }
        DetailWeatherText.Text = string.Join("　", parts);
    }

    private void BuildHourlyStrip(ObservingWindow win, ThemePalette palette)
    {
        DetailHourlyGrid.Children.Clear();
        DetailHourlyGrid.ColumnDefinitions.Clear();
        DetailHourlyGrid.RowDefinitions.Clear();
        DetailHourlyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        DetailHourlyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var labelBrush = new SolidColorBrush(palette.Faint);
        var lineBrush = new SolidColorBrush(palette.Line);

        for (int i = 0; i < win.Hourly.Count; i++)
        {
            var step = win.Hourly[i];
            DetailHourlyGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Windows.UI.Color shade = step.Score switch
            {
                >= 2.4 => palette.Foreground,
                >= 1.6 => palette.Subtext,
                >= 0.8 => palette.Faint,
                >= 0.0 => palette.Line,
                _ => palette.Background,
            };

            var bar = new Border
            {
                Margin = new Thickness(1, 0, 1, 0),
                Background = new SolidColorBrush(shade),
                BorderBrush = step.Score < 0 ? lineBrush : null,
                BorderThickness = step.Score < 0 ? new Thickness(0, 2, 0, 0) : new Thickness(0),
            };
            Grid.SetRow(bar, 0);
            Grid.SetColumn(bar, i);
            DetailHourlyGrid.Children.Add(bar);

            if (i % 3 == 0)
            {
                var lbl = new TextBlock
                {
                    Text = step.Time.ToString("HH"),
                    FontSize = 11,
                    Foreground = labelBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 3, 0, 0),
                };
                Grid.SetRow(lbl, 1);
                Grid.SetColumn(lbl, i);
                DetailHourlyGrid.Children.Add(lbl);
            }
        }
    }

    private static string GetBestWindowReason(ObservingWindow best)
    {
        if (best.BestScore < 1.0) return "この夜は条件が厳しい（月明かり・薄明）";
        if (best.MoonAltitudeAtStart < 0 && best.MoonIlluminationAtBest > 0.3) return "天文薄明の終了後で、月も沈んでいる時間帯";
        if (best.MoonIlluminationAtBest < 0.15) return "新月に近く、月明かりが少ない夜";
        if (best.MoonAltitudeAtBest > 0 && best.MoonIlluminationAtBest > 0.5) return "月明かりがあるため、明るい天体向き";
        return "天文薄明の終了後、最も暗い時間帯";
    }

    private static Grid CreateKeyValueRow(string label, string value, SolidColorBrush labelBrush, SolidColorBrush valueBrush)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var l = new TextBlock { Text = label, FontSize = 15, Foreground = labelBrush, VerticalAlignment = VerticalAlignment.Center, IsTextSelectionEnabled = true };
        var v = new TextBlock
        {
            Text = value,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = valueBrush,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            IsTextSelectionEnabled = true,
        };
        Grid.SetColumn(l, 0);
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);
        return grid;
    }

    private static Dictionary<int, string> ComputeMajorPhasesInMonth(int year, int month)
    {
        var result = new Dictionary<int, string>();
        int days = DateTime.DaysInMonth(year, month);
        for (int day = 1; day <= days; day++)
        {
            double age = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JstMidnightJd(year, month, day) + 0.5).AgeDays;
            if (IsNearestQuarter(age, 0.0)) result[day] = "●新月";
            else if (IsNearestQuarter(age, 7.38)) result[day] = "◐上弦";
            else if (IsNearestQuarter(age, 14.77)) result[day] = "○満月";
            else if (IsNearestQuarter(age, 22.15)) result[day] = "◑下弦";
        }
        return result;
    }

    private static bool IsNearestQuarter(double age, double target)
    {
        static double CyclicDist(double a, double t) =>
            Math.Min(Math.Abs(a - t), Math.Min(Math.Abs(a - t - 29.53), Math.Abs(a - t + 29.53)));

        double d = CyclicDist(age, target);
        double prev = CyclicDist(age - 1.0, target);
        double next = CyclicDist(age + 1.0, target);
        return d < 0.75 && d <= prev && d < next;
    }

    private void OnDetailMoonDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        var palette = _state.GetPalette();
        var phase = _detailMoonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float r = Math.Max(8f, Math.Min(cx, cy) - 6f);
        MoonRenderer.Draw(args.DrawingSession, cx, cy, r, phase.Illumination, phase.IsWaxing, palette);
    }

    private async void OnMonthExportClick(object sender, RoutedEventArgs e)
    {
        await ExportService.ExportElementAsync(
            MonthPanel,
            null,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_calendar_{_year:D4}{_month:D2}",
            new UIElement[] { MonthExportBtn });
    }

    private async void OnDetailExportClick(object sender, RoutedEventArgs e)
    {
        var palette = _state.GetPalette();
        var phase = _detailMoonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        var overlays = new[]
        {
            new ExportService.CanvasOverlay(DetailMoonCanvas, (ds, cw, ch) =>
            {
                float cx = cw / 2f;
                float cy = ch / 2f;
                float r = Math.Max(8f, Math.Min(cx, cy) - 6f);
                MoonRenderer.Draw(ds, cx, cy, r, phase.Illumination, phase.IsWaxing, palette);
            }),
        };
        await ExportService.ExportElementAsync(
            DayDetailPanel,
            overlays,
            palette,
            _state.Settings.ExportFormat,
            $"astroframe_calendar_detail_{_selectedDate:yyyyMMdd}",
            new UIElement[] { DetailExportBtn });
    }

    private void OnDayClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is DateOnly d)
        {
            _selectedDate = d;
            _showingDetail = true;
            Refresh();
        }
    }

    private void OnBackToMonthClick(object sender, RoutedEventArgs e)
    {
        _showingDetail = false;
        Refresh();
    }

    private void OnPrevDayClick(object sender, RoutedEventArgs e)
    {
        _selectedDate = _selectedDate.AddDays(-1);
        _year = _selectedDate.Year;
        _month = _selectedDate.Month;
        Refresh();
    }

    private void OnNextDayClick(object sender, RoutedEventArgs e)
    {
        _selectedDate = _selectedDate.AddDays(1);
        _year = _selectedDate.Year;
        _month = _selectedDate.Month;
        Refresh();
    }

    private void OnPrevMonthClick(object sender, RoutedEventArgs e)
    {
        var prev = new DateOnly(_year, _month, 1).AddMonths(-1);
        _year = prev.Year;
        _month = prev.Month;
        _selectedDate = new DateOnly(_year, _month, Math.Min(_selectedDate.Day, DateTime.DaysInMonth(_year, _month)));
        Refresh();
    }

    private void OnNextMonthClick(object sender, RoutedEventArgs e)
    {
        var next = new DateOnly(_year, _month, 1).AddMonths(1);
        _year = next.Year;
        _month = next.Month;
        _selectedDate = new DateOnly(_year, _month, Math.Min(_selectedDate.Day, DateTime.DaysInMonth(_year, _month)));
        Refresh();
    }

    private void OnTodayClick(object sender, RoutedEventArgs e)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
        _year = today.Year;
        _month = today.Month;
        _selectedDate = today;
        Refresh();
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
