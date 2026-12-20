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
    private int _page = 1; // 1=今の空, 2=黄道図, 3=太陽系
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

        SetPageButtonStyle(SkyPageBtn, _page == 1, fgBrush, subBrush);
        SetPageButtonStyle(EclipticPageBtn, _page == 2, fgBrush, subBrush);
        SetPageButtonStyle(SolarPageBtn, _page == 3, fgBrush, subBrush);

        StarExportBtn.IsVisible = _state.Settings.ShowExportButtons;
        foreach (var btn in new[] { RedrawBtn, StarExportBtn })
        {
            btn.Foreground = fgBrush;
            btn.Background = surfaceBrush;
            btn.BorderBrush = lineBrush;
        }

        foreach (var cb in new[] { LabelsCheck, LinesCheck, SatellitesCheck, AircraftCheck })
        {
            cb.Foreground = fgBrush;
        }

        _isUpdatingUi = true;
        try
        {
            var s = _state.Settings;
            bool allLabelsOn = s.StarConstellationNames && s.StarNames && s.StarPlanetNames && s.StarSatelliteNames && s.StarAircraftNames;
            bool allLabelsOff = !s.StarConstellationNames && !s.StarNames && !s.StarPlanetNames && !s.StarSatelliteNames && !s.StarAircraftNames;
            LabelsCheck.IsChecked = allLabelsOn ? true : allLabelsOff ? false : null;
            LinesCheck.IsChecked = s.StarLines;
            SatellitesCheck.IsChecked = s.StarSatellites;
            AircraftCheck.IsChecked = s.StarAircraft;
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
            _state.SatelliteEntries,
            _state.AircraftList,
            _state.AircraftFetchedAt,
            _state.AircraftIsStale,
            compact: false);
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

    private void OnLabelsToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        bool enable = LabelsCheck.IsChecked ?? true;
        var s = _state.Settings;
        s.StarConstellationNames = enable;
        s.StarNames = enable;
        s.StarPlanetNames = enable;
        s.StarSatelliteNames = enable;
        s.StarAircraftNames = enable;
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

    private async void OnSatellitesToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.StarSatellites = SatellitesCheck.IsChecked ?? true;
        _state.SaveSettings();
        if (_state.Settings.StarSatellites && _state.SatelliteEntries.Count == 0)
        {
            await _state.RefreshAllAsync(force: false);
        }
        Refresh();
    }

    private async void OnAircraftToggle(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.StarAircraft = AircraftCheck.IsChecked ?? false;
        _state.SaveSettings();
        if (_state.Settings.StarAircraft)
        {
            await _state.RefreshAircraftAsync(fromEntry: true);
        }
        Refresh();
    }

    private async void OnRedrawClick(object? sender, RoutedEventArgs e)
    {
        if (_state.Settings.StarAircraft)
        {
            await _state.RefreshAircraftAsync(fromEntry: true);
        }
        Refresh();
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        string suffix = _page switch
        {
            2 => "ecliptic",
            3 => "solar",
            _ => "sky",
        };
        await MacExportService.ExportVisualAsync(
            SkyChart,
            _state.GetPalette(),
            _state.Settings.ExportFormat,
            $"astroframe_starchart_{suffix}_{DateTimeOffset.Now:yyyyMMdd_HHmm}");
    }
}
