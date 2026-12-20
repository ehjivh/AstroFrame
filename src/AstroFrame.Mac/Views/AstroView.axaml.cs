using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class AstroView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;

    public AstroView()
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
        var faintBrush = new SolidColorBrush(palette.Faint);

        HeaderText.Text = $"{ScheduleLogic.FormatDateJa(now)}　天文情報（{profile.Label}）";
        HeaderText.Foreground = fgBrush;
        HeaderRule.Background = fgBrush;
        MoonAgeText.Foreground = fgBrush;
        MoonPhaseDetailText.Foreground = subBrush;
        PlanetsHeaderText.Foreground = fgBrush;
        ColPlanetHead.Foreground = subBrush;
        ColMagHead.Foreground = subBrush;
        ColAltHead.Foreground = subBrush;
        ColAzHead.Foreground = subBrush;
        PlanetsHeaderRule.Background = lineBrush;
        PlanetsNoteText.Foreground = subBrush;
        Phase2DividerRule.Background = lineBrush;
        Phase2InfoText.Foreground = faintBrush;

        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);

        // 月
        var moonPhase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonPos = AstronomyCalculator.GetMoonPosition(jdNow);
        var moonH = AstronomyCalculator.EquatorialToHorizontal(moonPos.RaDeg, moonPos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        MoonAgeText.Text = $"月齢 {moonPhase.AgeDays:F1}日";
        MoonPhaseDetailText.Text = $"{moonPhase.PhaseNameJa}　輝面比 {moonPhase.Illumination * 100.0:F0}%";
        MoonCanvas.Update(moonPhase.Illumination, moonPhase.IsWaxing, palette);

        // 太陽・暦
        var sunEv = AstronomyCalculator.GetSunEvents(profile.Latitude, profile.Longitude, midnightJd);
        var term = AstronomyCalculator.GetSolarTerm(jdNow);
        var kyureki = AstronomyCalculator.GetLunisolarDate(jdNow);
        string nextTermDate = term.NextJd.HasValue
            ? AstronomyCalculator.JdToDateTimeOffset(term.NextJd.Value).ToOffset(now.Offset).ToString("MM/dd")
            : "—";

        MoonSunRows.Children.Clear();
        MoonSunRows.Children.Add(CreateKeyValueRow("月の出", FmtJd(moonEv.MoonriseJd, now.Offset), subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("月の入", FmtJd(moonEv.MoonsetJd, now.Offset), subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("南中", $"{FmtJd(moonEv.Transit.Jd, now.Offset)}（高度{moonEv.Transit.AltitudeDeg:F0}°）", subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("現在の月", $"高度{moonH.AltitudeDeg:F0}° {AstronomyCalculator.AzimuthNameJa(moonH.AzimuthDeg)}", subBrush, fgBrush));
        MoonSunRows.Children.Add(new Border { Height = 8 });
        MoonSunRows.Children.Add(CreateKeyValueRow("日の出", FmtJd(sunEv.SunriseJd, now.Offset), subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("日の入", FmtJd(sunEv.SunsetJd, now.Offset), subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("市民薄明", $"{FmtJd(sunEv.CivilDawnJd, now.Offset)} - {FmtJd(sunEv.CivilDuskJd, now.Offset)}", subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("航海薄明", $"{FmtJd(sunEv.NauticalDawnJd, now.Offset)} - {FmtJd(sunEv.NauticalDuskJd, now.Offset)}", subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("天文薄明", $"{FmtJd(sunEv.AstronomicalDawnJd, now.Offset)} - {FmtJd(sunEv.AstronomicalDuskJd, now.Offset)}", subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("二十四節気", $"{term.Current}（次 {term.NextName} {nextTermDate}）", subBrush, fgBrush));
        MoonSunRows.Children.Add(CreateKeyValueRow("旧暦", kyureki is not null ? kyureki.FormatJa() : "不明", subBrush, fgBrush));

        // 惑星7天体
        PlanetsRowsPanel.Children.Clear();
        foreach (var key in AstronomyCalculator.PlanetKeys)
        {
            var pos = AstronomyCalculator.GetPlanetPosition(key, jdNow);
            var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
            bool up = h.AltitudeDeg >= 0;
            var brush = up ? fgBrush : subBrush;
            var weight = up ? FontWeight.Bold : FontWeight.Normal;

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition(2, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var c0 = new SelectableTextBlock { Text = pos.NameJa, FontSize = 17, FontWeight = weight, Foreground = brush };
            var c1 = new SelectableTextBlock { Text = $"{pos.Magnitude:F1}等", FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right };
            var c2 = new SelectableTextBlock { Text = $"{h.AltitudeDeg:F0}°", FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right };
            var c3 = new SelectableTextBlock { Text = AstronomyCalculator.AzimuthNameJa(h.AzimuthDeg), FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(c0, 0);
            Grid.SetColumn(c1, 1);
            Grid.SetColumn(c2, 2);
            Grid.SetColumn(c3, 3);
            row.Children.Add(c0);
            row.Children.Add(c1);
            row.Children.Add(c2);
            row.Children.Add(c3);
            PlanetsRowsPanel.Children.Add(row);
        }
    }

    private static Grid CreateKeyValueRow(string label, string value, IBrush labelBrush, IBrush valueBrush)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        var l = new SelectableTextBlock { Text = label, FontSize = 16, Foreground = labelBrush, VerticalAlignment = VerticalAlignment.Center };
        var v = new SelectableTextBlock
        {
            Text = value,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = valueBrush,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(l, 0);
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);
        return grid;
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
