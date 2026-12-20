using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class AstroView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _page = 1;
    private string _seasonKey = ObservingCheatSheet.SeasonKeyForMonth(DateTimeOffset.Now.Month);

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
        ToCheatSheetBtn.Foreground = fgBrush;
        Page1HeaderRule.Background = fgBrush;
        MoonAgeText.Foreground = fgBrush;
        MoonPhaseDetailText.Foreground = subBrush;
        PlanetsHeaderText.Foreground = fgBrush;
        ColPlanetHead.Foreground = subBrush;
        ColMagHead.Foreground = subBrush;
        ColAltHead.Foreground = subBrush;
        ColAzHead.Foreground = subBrush;
        PlanetsHeaderRule.Background = lineBrush;
        PlanetsNoteText.Foreground = subBrush;
        IssDividerRule.Background = lineBrush;
        IssPassText.Foreground = fgBrush;
        IssNoteText.Foreground = faintBrush;
        MeteorDividerRule.Background = lineBrush;
        MeteorHeaderText.Foreground = fgBrush;

        BackToAstroBtn.Foreground = fgBrush;
        SeasonTitleText.Foreground = fgBrush;
        Page2HeaderRule.Background = fgBrush;
        CsHeadName.Foreground = subBrush;
        CsHeadKind.Foreground = subBrush;
        CsHeadDist.Foreground = subBrush;
        CsHeadNote.Foreground = subBrush;
        CheatSheetSourceText.Foreground = faintBrush;

        Page1Panel.IsVisible = _page == 1;
        Page2Panel.IsVisible = _page == 2;

        var surfaceBrush = new SolidColorBrush(palette.Surface);
        bool showExport = _state.Settings.ShowExportButtons;
        foreach (var btn in new[] { Page1ExportBtn, Page2ExportBtn })
        {
            btn.IsVisible = showExport;
            btn.Foreground = fgBrush;
            btn.Background = surfaceBrush;
            btn.BorderBrush = lineBrush;
        }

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

        // ISS 次回可視通過
        var pass = _state.NextIssPass;
        if (!_state.HasIssTle)
        {
            IssPassText.Text = "ISS 軌道要素（TLE）未取得";
            IssPassText.Foreground = subBrush;
        }
        else if (pass is null)
        {
            IssPassText.Text = "ISS 36時間以内に見える通過なし";
            IssPassText.Foreground = subBrush;
        }
        else
        {
            IssPassText.Text = $"ISS {pass.StartTime:MM/dd HH:mm}〜{pass.EndTime:HH:mm}　最大高度{pass.MaxAltitudeDeg:F0}°";
            IssPassText.Foreground = fgBrush;
        }
        string tleSuffix = _state.IssTleFetchedAt.HasValue
            ? $"（TLE 取得 {_state.IssTleFetchedAt.Value.ToOffset(now.Offset):MM/dd HH:mm}{(_state.IssTleIsStale ? "・前回値" : string.Empty)}）"
            : string.Empty;
        IssNoteText.Text = $"時刻は数分程度ずれることがあります。{tleSuffix}";

        // 流星群（出現期間中のものがない日は見出しごと非表示にして余白を詰める）
        MeteorGrid.Children.Clear();
        MeteorGrid.RowDefinitions.Clear();
        MeteorGrid.ColumnDefinitions.Clear();
        MeteorGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        MeteorGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        var activeShowers = MeteorShowers.GetActiveShowers(now.Month, now.Day);
        if (activeShowers.Count == 0)
        {
            MeteorSectionPanel.IsVisible = false;
        }
        else
        {
            MeteorSectionPanel.IsVisible = true;
            int rows = (activeShowers.Count + 1) / 2;
            for (int r = 0; r < rows; r++)
            {
                MeteorGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Auto));
            }
            for (int i = 0; i < activeShowers.Count; i++)
            {
                var s = activeShowers[i];
                string peakTag = s.NearPeak ? "（極大期）" : string.Empty;
                var tb = new SelectableTextBlock
                {
                    Text = $"{s.Name}{peakTag}　{s.PeriodText}・極大{s.PeakText}頃・ZHR {s.Zhr}・約{s.ExpectedHourlyJapan}個/時",
                    FontSize = 15,
                    FontWeight = s.NearPeak ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = s.NearPeak ? fgBrush : subBrush,
                    TextWrapping = TextWrapping.Wrap,
                };
                Grid.SetRow(tb, i / 2);
                Grid.SetColumn(tb, i % 2);
                MeteorGrid.Children.Add(tb);
            }
        }

        // 2ページ目: 季節別観望天体チートシート
        var season = ObservingCheatSheet.Seasons.First(s => s.Key == _seasonKey);
        SeasonTitleText.Text = $"{season.Label}の観望天体";
        SetSeasonButtonStyle(SeasonSpringBtn, _seasonKey == "spring", fgBrush, subBrush);
        SetSeasonButtonStyle(SeasonSummerBtn, _seasonKey == "summer", fgBrush, subBrush);
        SetSeasonButtonStyle(SeasonAutumnBtn, _seasonKey == "autumn", fgBrush, subBrush);
        SetSeasonButtonStyle(SeasonWinterBtn, _seasonKey == "winter", fgBrush, subBrush);

        CheatSheetRowsPanel.Children.Clear();
        CheatSheetRowsPanel.Children.Add(new Border { Height = 1, Background = lineBrush });
        foreach (var item in season.Items)
        {
            var row = new Grid { ColumnSpacing = 16, Margin = new Thickness(0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition(3, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(2, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(2, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(4, GridUnitType.Star));

            var c0 = new SelectableTextBlock { Text = item.Name, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = fgBrush, TextWrapping = TextWrapping.Wrap };
            var c1 = new SelectableTextBlock { Text = item.Kind, FontSize = 15, Foreground = subBrush, TextWrapping = TextWrapping.Wrap };
            var c2 = new SelectableTextBlock { Text = item.DistanceLightYears, FontSize = 15, Foreground = fgBrush, TextWrapping = TextWrapping.Wrap };
            var c3 = new SelectableTextBlock { Text = item.Note, FontSize = 14, Foreground = subBrush, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(c0, 0);
            Grid.SetColumn(c1, 1);
            Grid.SetColumn(c2, 2);
            Grid.SetColumn(c3, 3);
            row.Children.Add(c0);
            row.Children.Add(c1);
            row.Children.Add(c2);
            row.Children.Add(c3);

            CheatSheetRowsPanel.Children.Add(row);
            CheatSheetRowsPanel.Children.Add(new Border { Height = 1, Background = lineBrush });
        }
    }

    private static void SetSeasonButtonStyle(Button btn, bool active, IBrush fgBrush, IBrush subBrush)
    {
        btn.Foreground = active ? fgBrush : subBrush;
        btn.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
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

    private async void OnPage1ExportClick(object? sender, RoutedEventArgs e)
    {
        await MacExportService.ExportVisualAsync(
            Page1Panel,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_astro_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
            new Control[] { Page1ExportBtn });
    }

    private async void OnPage2ExportClick(object? sender, RoutedEventArgs e)
    {
        await MacExportService.ExportVisualAsync(
            Page2Panel,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_cheatsheet_{_seasonKey}_{DateTimeOffset.Now:yyyyMMdd}",
            new Control[] { Page2ExportBtn });
    }

    private void OnPage1Click(object? sender, RoutedEventArgs e)
    {
        _page = 1;
        Refresh();
    }

    private void OnPage2Click(object? sender, RoutedEventArgs e)
    {
        _page = 2;
        Refresh();
    }

    private void OnSeasonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string key)
        {
            _seasonKey = key;
            Refresh();
        }
    }

    private static string FmtJd(double? jd, TimeSpan offset) =>
        jd.HasValue ? AstronomyCalculator.JdToDateTimeOffset(jd.Value).ToOffset(offset).ToString("HH:mm") : "—";
}
