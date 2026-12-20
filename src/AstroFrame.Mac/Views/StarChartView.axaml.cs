using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Mac.Controls;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class StarChartView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _page = 1; // 1=今の空, 2=黄道図, 3=太陽系, 4=レイヤー案内
    private bool _isUpdatingUi;

    public StarChartView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var lineBrush = new SolidColorBrush(palette.Line);
        var bgBrush = new SolidColorBrush(palette.Background);
        var surfaceBrush = new SolidColorBrush(palette.Surface);

        ChartBorder.Background = bgBrush;
        ChartBorder.BorderBrush = lineBrush;
        DaytimeNoteText.Foreground = new SolidColorBrush(palette.StaleFg);
        PlaceholderTitleText.Foreground = fgBrush;
        PlaceholderBodyText.Foreground = subBrush;

        SetPageButtonStyle(SkyPageBtn, _page == 1, fgBrush, subBrush);
        SetPageButtonStyle(EclipticPageBtn, _page == 2, fgBrush, subBrush);
        SetPageButtonStyle(SolarPageBtn, _page == 3, fgBrush, subBrush);

        foreach (var btn in new[] { SatLayerBtn, AircraftLayerBtn })
        {
            btn.Foreground = subBrush;
            btn.BorderBrush = lineBrush;
        }
        RedrawBtn.Foreground = fgBrush;
        RedrawBtn.Background = surfaceBrush;
        RedrawBtn.BorderBrush = lineBrush;

        foreach (var cb in new[] { LabelsCheck, LinesCheck, PlanetsCheck })
        {
            cb.Foreground = fgBrush;
        }

        _isUpdatingUi = true;
        try
        {
            var s = _state.Settings;
            LabelsCheck.IsChecked = s.StarConstellationNames && s.StarNames && s.StarPlanetNames;
            LinesCheck.IsChecked = s.StarLines;
            PlanetsCheck.IsChecked = s.StarShowPlanets;
        }
        finally
        {
            _isUpdatingUi = false;
        }

        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        double jd = AstronomyCalculator.JdFromDateTimeOffset(now);
        var sun = AstronomyCalculator.GetSunPosition(jd);
        var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, profile.Latitude, profile.Longitude);

        if (_page is 1 or 2 or 3)
        {
            SkyChart.IsVisible = true;
            PlaceholderPanel.IsVisible = false;
            DaytimeNoteText.IsVisible = _page == 1 && sunH.AltitudeDeg > 0;
            DaytimeNoteText.Text = "昼間のため星は見えません";

            var mode = _page switch
            {
                2 => StarChartMode.Ecliptic,
                3 => StarChartMode.SolarSystem,
                _ => StarChartMode.CurrentSky,
            };
            SkyChart.Update(
                mode,
                profile,
                now,
                _state.Settings.GetStarChartOptions(),
                palette,
                _state.CurrentFontFamily,
                _state.NextIssPass,
                compact: false);
        }
        else
        {
            SkyChart.IsVisible = false;
            PlaceholderPanel.IsVisible = true;
            DaytimeNoteText.IsVisible = false;
            PlaceholderTitleText.Text = "人工衛星・飛行機レイヤー";
            PlaceholderBodyText.Text = "フェーズ3で実装予定です（フェーズ2では ISS 軌道要素のみ取得します）。";
        }
    }

    private static void SetPageButtonStyle(Button btn, bool active, IBrush fgBrush, IBrush subBrush)
    {
        btn.Foreground = active ? fgBrush : subBrush;
        btn.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
    }

    private void OnSkyPageClick(object? sender, RoutedEventArgs e)
    {
        _page = 1;
        Refresh();
    }

    private void OnEclipticPageClick(object? sender, RoutedEventArgs e)
    {
        _page = 2;
        Refresh();
    }

    private void OnSolarPageClick(object? sender, RoutedEventArgs e)
    {
        _page = 3;
        Refresh();
    }

    private void OnPhase3LayerClick(object? sender, RoutedEventArgs e)
    {
        _page = 4;
        Refresh();
    }

    private void OnLabelsToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        bool enable = LabelsCheck.IsChecked ?? true;
        var s = _state.Settings;
        s.StarConstellationNames = enable;
        s.StarNames = enable;
        s.StarPlanetNames = enable;
        _state.SaveSettings();
        Refresh();
    }

    private void OnLinesToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.StarLines = LinesCheck.IsChecked ?? true;
        _state.SaveSettings();
        Refresh();
    }

    private void OnPlanetsToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.StarShowPlanets = PlanetsCheck.IsChecked ?? true;
        _state.SaveSettings();
        Refresh();
    }

    private void OnRedrawClick(object? sender, RoutedEventArgs e)
    {
        Refresh();
    }
}
