using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class CalendarView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _year = DateTimeOffset.Now.Year;
    private int _month = DateTimeOffset.Now.Month;

    public CalendarView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var bgBrush = new SolidColorBrush(palette.Background);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var faintBrush = new SolidColorBrush(palette.Faint);
        var holBrush = new SolidColorBrush(palette.HolidayColor);
        var satBrush = new SolidColorBrush(palette.SaturdayColor);

        PrevMonthBtn.Foreground = subBrush;
        NextMonthBtn.Foreground = subBrush;
        TodayBtn.Foreground = fgBrush;
        MonthTitleText.Foreground = fgBrush;
        MonthHeaderRule.Background = fgBrush;
        Phase2NoteText.Foreground = faintBrush;

        DowSunText.Foreground = holBrush;
        DowMonText.Foreground = fgBrush;
        DowTueText.Foreground = fgBrush;
        DowWedText.Foreground = fgBrush;
        DowThuText.Foreground = fgBrush;
        DowFriText.Foreground = fgBrush;
        DowSatText.Foreground = satBrush;

        MonthTitleText.Text = $"{_year}年{_month}月";

        DaysGrid.Children.Clear();
        DaysGrid.RowDefinitions.Clear();
        DaysGrid.ColumnDefinitions.Clear();

        var first = new DateOnly(_year, _month, 1);
        int startCol = (int)first.DayOfWeek;
        int daysInMonth = DateTime.DaysInMonth(_year, _month);
        int rows = (int)Math.Ceiling((startCol + daysInMonth) / 7.0);

        for (int c = 0; c < 7; c++)
        {
            DaysGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        }
        for (int r = 0; r < rows; r++)
        {
            DaysGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        }

        var holidays = ScheduleLogic.GetJapaneseHolidaysInMonth(_year, _month);
        var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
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
                FontWeight = (isToday || isHoliday) ? FontWeight.Bold : FontWeight.Normal,
                Foreground = dayFg,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (isToday)
            {
                cellPanel.Children.Add(new Border
                {
                    Width = 42,
                    Height = 42,
                    CornerRadius = new CornerRadius(21),
                    Background = fgBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = dayText,
                });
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

            var cell = new Border
            {
                Child = cellPanel,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(2),
            };
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, col);
            DaysGrid.Children.Add(cell);
        }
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

    private void OnPrevMonthClick(object? sender, RoutedEventArgs e)
    {
        var prev = new DateOnly(_year, _month, 1).AddMonths(-1);
        _year = prev.Year;
        _month = prev.Month;
        Refresh();
    }

    private void OnNextMonthClick(object? sender, RoutedEventArgs e)
    {
        var next = new DateOnly(_year, _month, 1).AddMonths(1);
        _year = next.Year;
        _month = next.Month;
        Refresh();
    }

    private void OnTodayClick(object? sender, RoutedEventArgs e)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
        _year = today.Year;
        _month = today.Month;
        Refresh();
    }
}
