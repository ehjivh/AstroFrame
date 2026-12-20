using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AstroFrame.App.Views;

public sealed partial class AstroView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _page = 1;
    private string _seasonKey = ObservingCheatSheet.SeasonKeyForMonth(DateTimeOffset.Now.Month);
    private MoonPhaseInfo? _moonPhase;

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

        var exportVis = _state.Settings.ShowExportButtons ? Visibility.Visible : Visibility.Collapsed;
        Page1ExportBtn.Visibility = exportVis;
        Page2ExportBtn.Visibility = exportVis;
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        foreach (var btn in new[] { Page1ExportBtn, Page2ExportBtn })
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

        Page1Panel.Visibility = _page == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2Panel.Visibility = _page == 2 ? Visibility.Visible : Visibility.Collapsed;

        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        double midnightJd = AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day);

        // 月
        _moonPhase = AstronomyCalculator.GetMoonPhase(jdNow);
        var moonPos = AstronomyCalculator.GetMoonPosition(jdNow);
        var moonH = AstronomyCalculator.EquatorialToHorizontal(moonPos.RaDeg, moonPos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
        var moonEv = AstronomyCalculator.GetMoonEvents(profile.Latitude, profile.Longitude, midnightJd);
        MoonAgeText.Text = $"月齢 {_moonPhase.AgeDays:F1}日";
        MoonPhaseDetailText.Text = $"{_moonPhase.PhaseNameJa}　輝面比 {_moonPhase.Illumination * 100:F0}%";
        MoonCanvas.Invalidate();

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

        // 惑星7天体（4列揃え）
        PlanetsRowsPanel.Children.Clear();
        foreach (var key in AstronomyCalculator.PlanetKeys)
        {
            var pos = AstronomyCalculator.GetPlanetPosition(key, jdNow);
            var h = AstronomyCalculator.EquatorialToHorizontal(pos.RaDeg, pos.DecDeg, jdNow, profile.Latitude, profile.Longitude);
            bool up = h.AltitudeDeg >= 0;
            var brush = up ? fgBrush : subBrush;
            var weight = up ? FontWeights.Bold : FontWeights.Normal;

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var c0 = new TextBlock { Text = pos.NameJa, FontSize = 17, FontWeight = weight, Foreground = brush, IsTextSelectionEnabled = true };
            var c1 = new TextBlock { Text = $"{pos.Magnitude:F1}等", FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right, IsTextSelectionEnabled = true };
            var c2 = new TextBlock { Text = $"{h.AltitudeDeg:F0}°", FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right, IsTextSelectionEnabled = true };
            var c3 = new TextBlock { Text = AstronomyCalculator.AzimuthNameJa(h.AzimuthDeg), FontSize = 17, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Right, IsTextSelectionEnabled = true };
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
        if (pass is null)
        {
            IssPassText.Text = "ISS 36時間以内に見える通過なし";
            IssPassText.Foreground = subBrush;
        }
        else
        {
            IssPassText.Text = $"ISS {pass.StartTime:MM/dd HH:mm}〜{pass.EndTime:HH:mm}　最大高度{pass.MaxAltitudeDeg:F0}°";
            IssPassText.Foreground = fgBrush;
        }

        // 流星群
        MeteorGrid.Children.Clear();
        MeteorGrid.RowDefinitions.Clear();
        MeteorGrid.ColumnDefinitions.Clear();
        MeteorGrid.ColumnDefinitions.Add(new ColumnDefinition());
        MeteorGrid.ColumnDefinitions.Add(new ColumnDefinition());

        var activeShowers = MeteorShowers.GetActiveShowers(now.Month, now.Day);
        if (activeShowers.Count == 0)
        {
            MeteorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var none = new TextBlock
            {
                Text = "本日、出現期間中の主な流星群はありません。",
                FontSize = 15,
                Foreground = subBrush,
            };
            Grid.SetColumnSpan(none, 2);
            MeteorGrid.Children.Add(none);
        }
        else
        {
            int rows = (activeShowers.Count + 1) / 2;
            for (int r = 0; r < rows; r++) MeteorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < activeShowers.Count; i++)
            {
                var s = activeShowers[i];
                string peakTag = s.NearPeak ? "（極大期）" : string.Empty;
                var tb = new TextBlock
                {
                    Text = $"{s.Name}{peakTag}　{s.PeriodText}・極大{s.PeakText}頃・ZHR {s.Zhr}・約{s.ExpectedHourlyJapan}個/時",
                    FontSize = 15,
                    FontWeight = s.NearPeak ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = s.NearPeak ? fgBrush : subBrush,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                };
                Grid.SetRow(tb, i / 2);
                Grid.SetColumn(tb, i % 2);
                MeteorGrid.Children.Add(tb);
            }
        }

        // チートシート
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
            var row = new Grid { ColumnSpacing = 16, Padding = new Thickness(0, 10, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });

            var c0 = new TextBlock { Text = item.Name, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = fgBrush, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            var c1 = new TextBlock { Text = item.Kind, FontSize = 15, Foreground = subBrush, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            var c2 = new TextBlock { Text = item.DistanceLightYears, FontSize = 15, Foreground = fgBrush, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            var c3 = new TextBlock { Text = item.Note, FontSize = 14, Foreground = subBrush, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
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

    private static void SetSeasonButtonStyle(Button btn, bool active, SolidColorBrush fgBrush, SolidColorBrush subBrush)
    {
        btn.Foreground = active ? fgBrush : subBrush;
        btn.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
    }

    private static Grid CreateKeyValueRow(string label, string value, SolidColorBrush labelBrush, SolidColorBrush valueBrush)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var l = new TextBlock { Text = label, FontSize = 16, Foreground = labelBrush, VerticalAlignment = VerticalAlignment.Center, IsTextSelectionEnabled = true };
        var v = new TextBlock
        {
            Text = value,
            FontSize = 16,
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

    private void OnMoonCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        var palette = _state.GetPalette();
        var phase = _moonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        float cx = (float)sender.ActualWidth / 2f;
        float cy = (float)sender.ActualHeight / 2f;
        float r = Math.Max(8f, Math.Min(cx, cy) - 6f);
        MoonRenderer.Draw(args.DrawingSession, cx, cy, r, phase.Illumination, phase.IsWaxing, palette);
    }

    private async void OnPage1ExportClick(object sender, RoutedEventArgs e)
    {
        var palette = _state.GetPalette();
        var phase = _moonPhase ?? AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(DateTimeOffset.Now));
        var overlays = new[]
        {
            new ExportService.CanvasOverlay(MoonCanvas, (ds, cw, ch) =>
            {
                float cx = cw / 2f;
                float cy = ch / 2f;
                float r = Math.Max(8f, Math.Min(cx, cy) - 6f);
                MoonRenderer.Draw(ds, cx, cy, r, phase.Illumination, phase.IsWaxing, palette);
            }),
        };
        await ExportService.ExportElementAsync(
            Page1Panel,
            overlays,
            palette,
            _state.Settings.ExportFormat,
            $"astroframe_astro_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
            new UIElement[] { Page1ExportBtn });
    }

    private async void OnPage2ExportClick(object sender, RoutedEventArgs e)
    {
        await ExportService.ExportElementAsync(
            Page2Panel,
            null,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_cheatsheet_{_seasonKey}_{DateTimeOffset.Now:yyyyMMdd}",
            new UIElement[] { Page2ExportBtn });
    }

    private void OnPage1Click(object sender, RoutedEventArgs e)
    {
        _page = 1;
        Refresh();
    }

    private void OnPage2Click(object sender, RoutedEventArgs e)
    {
        _page = 2;
        Refresh();
    }

    private void OnSeasonClick(object sender, RoutedEventArgs e)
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
