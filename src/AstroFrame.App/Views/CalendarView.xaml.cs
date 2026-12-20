using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Weather;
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

    public CalendarView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        BuildMonthGrid();
        UpdateDetail();
    }

    private void BuildMonthGrid()
    {
        MonthTitleText.Text = $"{_year}年{_month}月";
        DaysGrid.Children.Clear();
        DaysGrid.RowDefinitions.Clear();
        DaysGrid.ColumnDefinitions.Clear();

        for (int c = 0; c < 7; c++) DaysGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < 6; r++) DaysGrid.RowDefinitions.Add(new RowDefinition());

        var palette = ThemePalette.Get(_state.IsDarkTheme);
        var holidays = ScheduleLogic.GetJapaneseHolidaysInMonth(_year, _month);
        var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
        var eventDays = (_state.Settings.GoogleCalendarEnabled && _state.Settings.GoogleCalendarDots)
            ? IcalParser.GetDaysWithEvents(_state.CalendarEvents, _year, _month, _state.Settings.GoogleCalendarRecurring)
            : new HashSet<DateOnly>();

        var majorPhases = ComputeMajorPhasesInMonth(_year, _month);
        var first = new DateOnly(_year, _month, 1);
        int startCol = (int)first.DayOfWeek;
        int daysInMonth = DateTime.DaysInMonth(_year, _month);

        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(_year, _month, day);
            int idx = startCol + day - 1;
            int row = idx / 7;
            int col = idx % 7;

            var panel = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Stretch };
            var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var dayNum = new TextBlock
            {
                Text = day.ToString(),
                FontSize = 15,
                FontWeight = (date == today || date == _selectedDate) ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
                Foreground = new SolidColorBrush(
                    holidays.ContainsKey(day) || col == 0 ? Windows.UI.Color.FromArgb(255, 248, 113, 113)
                    : col == 6 ? Windows.UI.Color.FromArgb(255, 96, 165, 250)
                    : palette.Foreground),
            };
            topRow.Children.Add(dayNum);

            if (date == today)
            {
                topRow.Children.Add(new TextBlock { Text = "●", FontSize = 10, Foreground = new SolidColorBrush(palette.Accent), VerticalAlignment = VerticalAlignment.Center });
            }
            if (eventDays.Contains(date))
            {
                topRow.Children.Add(new TextBlock { Text = "・", FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 52, 211, 153)), VerticalAlignment = VerticalAlignment.Center });
            }
            panel.Children.Add(topRow);

            if (holidays.TryGetValue(day, out var holName))
            {
                panel.Children.Add(new TextBlock { Text = holName, FontSize = 10, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 248, 113, 113)), TextTrimming = TextTrimming.CharacterEllipsis });
            }
            if (majorPhases.TryGetValue(day, out var phaseLabel))
            {
                panel.Children.Add(new TextBlock { Text = phaseLabel, FontSize = 10, Foreground = new SolidColorBrush(palette.Subtext) });
            }

            var btn = new Button
            {
                Content = panel,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
                Margin = new Thickness(2),
                Padding = new Thickness(6, 4, 4, 4),
                BorderThickness = new Thickness(date == _selectedDate ? 2 : 1),
                BorderBrush = new SolidColorBrush(date == _selectedDate ? palette.Accent : palette.Line),
                Background = new SolidColorBrush(palette.Surface),
                Tag = date,
            };
            btn.Click += OnDayClick;
            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, col);
            DaysGrid.Children.Add(btn);
        }
    }

    private void UpdateDetail()
    {
        var profile = _state.CurrentProfile;
        DetailDateText.Text = ScheduleLogic.FormatDateJa(_selectedDate);

        var holidays = ScheduleLogic.GetJapaneseHolidaysInMonth(_selectedDate.Year, _selectedDate.Month);
        if (holidays.TryGetValue(_selectedDate.Day, out var hol))
        {
            DetailHolidayText.Text = hol;
            DetailHolidayText.Visibility = Visibility.Visible;
        }
        else
        {
            DetailHolidayText.Visibility = Visibility.Collapsed;
        }

        var noon = new DateTimeOffset(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day, 12, 0, 0, TimeSpan.FromHours(9));
        double jd = AstronomyCalculator.JdFromDateTimeOffset(noon);
        var phase = AstronomyCalculator.GetMoonPhase(jd);
        var term = AstronomyCalculator.GetSolarTerm(jd);
        var kyureki = AstronomyCalculator.GetLunisolarDate(jd);
        var showers = MeteorShowers.GetActiveShowers(_selectedDate.Month, _selectedDate.Day);

        var astroLines = new List<string>
        {
            $"月齢 {phase.AgeDays:F1}（{phase.PhaseNameJa}・{phase.Illumination * 100:F0}%）",
            $"旧暦: {(kyureki is not null ? kyureki.FormatJa() : "不明")}（概算）",
            $"二十四節気: {term.Current}（次: {term.NextName}）",
        };
        if (showers.Count > 0)
        {
            astroLines.Add("流星群: " + string.Join("、", showers.Select(s => s.NearPeak ? $"{s.Name}【極大期】" : s.Name)));
        }
        DetailAstroText.Text = string.Join("\n", astroLines);

        // 予定
        if (!_state.Settings.GoogleCalendarEnabled)
        {
            DetailEventsText.Text = "Google カレンダー連携は OFF です。";
        }
        else
        {
            var occ = IcalParser.GetEventsOnDay(_state.CalendarEvents, _selectedDate, _state.Settings.GoogleCalendarRecurring);
            if (occ.Count == 0)
            {
                DetailEventsText.Text = _state.CalendarError is not null
                    ? $"予定なし（取得エラー: {_state.CalendarError}）"
                    : "予定なし";
            }
            else
            {
                DetailEventsText.Text = string.Join("\n", occ.Select(o =>
                    o.AllDay ? $"・[終日] {o.Title}" : $"・{o.StartTime:HH:mm} {o.Title}"));
            }
        }

        // おすすめ観望時間
        var win = ObservingScore.CalculateBestWindow(profile.Latitude, profile.Longitude, _selectedDate.Year, _selectedDate.Month, _selectedDate.Day);
        var scoreLines = new List<string>
        {
            $"{win.StartTime:HH:mm}〜{win.EndTime:HH:mm}（最良 {win.BestTime:HH:mm}・スコア {win.BestScore:F1}：{ObservingScore.ScoreLabel(win.BestScore)}）",
        };
        scoreLines.Add(string.Join(" / ", win.Hourly.Where((_, i) => i % 2 == 0).Select(s => $"{s.Time:HH}時:{s.Score:F1}")));
        DetailBestWindowText.Text = string.Join("\n", scoreLines);

        // 20:00 の惑星
        var evening = new DateTimeOffset(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day, 20, 0, 0, TimeSpan.FromHours(9));
        double jdEve = AstronomyCalculator.JdFromDateTimeOffset(evening);
        var planetLines = new List<string>();
        foreach (var key in AstronomyCalculator.PlanetKeys)
        {
            var pos = AstronomyCalculator.GetPlanetPosition(key, jdEve);
            var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jdEve, profile.Latitude, profile.Longitude);
            if (h.AltitudeDeg > 0)
            {
                planetLines.Add($"・{pos.NameJa}: 高度 {h.AltitudeDeg:F0}° {AstronomyCalculator.AzimuthNameJa(h.AzimuthDeg)}（{pos.Magnitude:F1}等）");
            }
        }
        DetailPlanetsText.Text = planetLines.Count > 0 ? string.Join("\n", planetLines) : "20:00 に地平線上の惑星はありません。";

        // 1週間の天気
        var weekly = _state.Weather?.Forecast?.Weekly;
        if (weekly is { Count: > 0 })
        {
            DetailWeeklyText.Text = string.Join("\n", weekly.Take(7).Select(w =>
            {
                string label = JmaWeatherParser.GetCodeLabel(w.WeatherCode);
                string tmin = w.TempMin.HasValue ? $"{w.TempMin}℃" : "—";
                string tmax = w.TempMax.HasValue ? $"{w.TempMax}℃" : "—";
                string pop = w.Pop.HasValue ? $"{w.Pop}%" : "—";
                string dText = w.Date.Length >= 10 ? w.Date[5..].Replace('-', '/') : w.Date;
                return $"{dText} {label}  {tmin}/{tmax}  降水{pop}";
            }));
        }
        else
        {
            DetailWeeklyText.Text = "週間予報データがありません。";
        }
    }

    private static Dictionary<int, string> ComputeMajorPhasesInMonth(int year, int month)
    {
        var result = new Dictionary<int, string>();
        int days = DateTime.DaysInMonth(year, month);
        double prevAge = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JstMidnightJd(year, month, 1) - 1).AgeDays;
        for (int day = 1; day <= days; day++)
        {
            double age = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JstMidnightJd(year, month, day) + 0.5).AgeDays;
            if (age < prevAge) result[day] = "●新月";
            else if (prevAge < 7.38 && age >= 7.38) result[day] = "◐上弦";
            else if (prevAge < 14.77 && age >= 14.77) result[day] = "○満月";
            else if (prevAge < 22.15 && age >= 22.15) result[day] = "◑下弦";
            prevAge = age;
        }
        return result;
    }

    private void OnDayClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is DateOnly d)
        {
            _selectedDate = d;
            Refresh();
        }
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
}
