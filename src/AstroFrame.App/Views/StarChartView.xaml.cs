using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AstroFrame.App.Views;

public sealed partial class StarChartView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _page = 1; // 1=今の空, 2=黄道図, 3=太陽系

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

        ChartBorder.Background = new SolidColorBrush(palette.Background);
        ChartBorder.BorderBrush = lineBrush;
        DaytimeNoteText.Foreground = new SolidColorBrush(palette.StaleFg);

        SetPageButtonStyle(SkyPageBtn, _page == 1, fgBrush, subBrush);
        SetPageButtonStyle(EclipticPageBtn, _page == 2, fgBrush, subBrush);
        SetPageButtonStyle(SolarPageBtn, _page == 3, fgBrush, subBrush);

        StarExportBtn.Visibility = _state.Settings.ShowExportButtons ? Visibility.Visible : Visibility.Collapsed;

        var surfaceBrush = new SolidColorBrush(palette.Surface);
        foreach (var ctrl in new Control[] { LabelsCheck, LinesCheck, SatellitesCheck, AircraftCheck, RedrawBtn, StarExportBtn })
        {
            if (_state.IsRedMode)
            {
                ctrl.Foreground = fgBrush;
                ctrl.Background = surfaceBrush;
                ctrl.BorderBrush = lineBrush;
            }
            else
            {
                ctrl.ClearValue(ForegroundProperty);
                ctrl.ClearValue(BackgroundProperty);
                ctrl.ClearValue(BorderBrushProperty);
            }
        }

        var s = _state.Settings;
        bool allLabelsOn = s.StarConstellationNames && s.StarNames && s.StarPlanetNames && s.StarSatelliteNames && s.StarAircraftNames;
        bool allLabelsOff = !s.StarConstellationNames && !s.StarNames && !s.StarPlanetNames && !s.StarSatelliteNames && !s.StarAircraftNames;
        LabelsCheck.IsChecked = allLabelsOn ? true : allLabelsOff ? false : null;
        LinesCheck.IsChecked = s.StarLines;
        SatellitesCheck.IsChecked = s.StarSatellites;
        AircraftCheck.IsChecked = s.StarAircraft;

        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        double jd = AstronomyCalculator.JdFromDateTimeOffset(now);
        var sun = AstronomyCalculator.GetSunPosition(jd);
        var sunH = AstronomyCalculator.EquatorialToHorizontal(sun.RaDeg, sun.DecDeg, jd, profile.Latitude, profile.Longitude);
        if (_page == 1 && sunH.AltitudeDeg > 0)
        {
            DaytimeNoteText.Text = "昼間のため星は見えません";
            DaytimeNoteText.Visibility = Visibility.Visible;
        }
        else
        {
            DaytimeNoteText.Visibility = Visibility.Collapsed;
        }

        ChartCanvas.Invalidate();
    }

    private static void SetPageButtonStyle(Button btn, bool active, SolidColorBrush fgBrush, SolidColorBrush subBrush)
    {
        btn.Foreground = active ? fgBrush : subBrush;
        btn.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
    }

    private void OnChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        float w = (float)sender.ActualWidth;
        float h = (float)sender.ActualHeight;
        if (w <= 1f || h <= 1f) return;

        var palette = _state.GetPalette();
        args.DrawingSession.Clear(palette.Background);
        DrawPage(args.DrawingSession, w, h, DateTimeOffset.Now, palette);
    }

    private void DrawPage(CanvasDrawingSession ds, float w, float h, DateTimeOffset now, ThemePalette palette)
    {
        var options = _state.Settings.GetStarChartOptions();
        string font = _state.Settings.FontFamily;

        switch (_page)
        {
            case 2:
                StarChartRenderer.DrawEclipticChart(
                    ds, w, h, _state.CurrentProfile, now, options, font, palette);
                break;
            case 3:
                StarChartRenderer.DrawSolarSystem(
                    ds, w, h, now, options, font, embedded: false, palette);
                break;
            default:
                StarChartRenderer.DrawCurrentSky(
                    ds, w, h, _state.CurrentProfile, now, options, font,
                    _state.NextIssPass, _state.SatelliteEntries,
                    _state.AircraftList, _state.AircraftFetchedAt, _state.AircraftIsStale,
                    palette);
                break;
        }
    }

    private void OnSkyPageClick(object sender, RoutedEventArgs e) { _page = 1; Refresh(); }
    private void OnEclipticPageClick(object sender, RoutedEventArgs e) { _page = 2; Refresh(); }
    private void OnSolarPageClick(object sender, RoutedEventArgs e) { _page = 3; Refresh(); }

    private void OnLabelsToggle(object sender, RoutedEventArgs e)
    {
        bool enable = LabelsCheck.IsChecked ?? true;
        var s = _state.Settings;
        s.StarConstellationNames = enable;
        s.StarNames = enable;
        s.StarPlanetNames = enable;
        s.StarSatelliteNames = enable;
        s.StarAircraftNames = enable;
        _state.SaveSettings();
        ChartCanvas.Invalidate();
    }

    private void OnLinesToggle(object sender, RoutedEventArgs e)
    {
        _state.Settings.StarLines = LinesCheck.IsChecked ?? true;
        _state.SaveSettings();
        ChartCanvas.Invalidate();
    }

    private async void OnSatellitesToggle(object sender, RoutedEventArgs e)
    {
        _state.Settings.StarSatellites = SatellitesCheck.IsChecked ?? true;
        _state.SaveSettings();
        if (_state.Settings.StarSatellites && _state.SatelliteEntries.Count == 0)
        {
            await _state.RefreshAllAsync(force: false);
        }
        ChartCanvas.Invalidate();
    }

    private async void OnAircraftToggle(object sender, RoutedEventArgs e)
    {
        _state.Settings.StarAircraft = AircraftCheck.IsChecked ?? false;
        _state.SaveSettings();
        if (_state.Settings.StarAircraft)
        {
            await _state.RefreshAircraftAsync(fromEntry: true);
        }
        ChartCanvas.Invalidate();
    }

    private async void OnRedrawClick(object sender, RoutedEventArgs e)
    {
        if (_state.Settings.StarAircraft)
        {
            await _state.RefreshAircraftAsync(fromEntry: true);
        }
        Refresh();
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        var palette = _state.GetPalette();
        var now = DateTimeOffset.Now;
        string suffix = _page switch
        {
            2 => "ecliptic",
            3 => "solar",
            _ => "sky",
        };
        await ExportService.ExportCanvasAsync(
            (float)ChartCanvas.ActualWidth,
            (float)ChartCanvas.ActualHeight,
            (ds, w, h) => DrawPage(ds, w, h, now, palette),
            palette,
            _state.Settings.ExportFormat,
            $"astroframe_starchart_{suffix}_{now:yyyyMMdd_HHmm}");
    }
}
