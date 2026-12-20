using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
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

        if (_state.IsRedMode)
        {
            LabelsCheck.Foreground = fgBrush;
            LinesCheck.Foreground = fgBrush;
            SatellitesCheck.Foreground = fgBrush;
            AircraftCheck.Foreground = fgBrush;
            RedrawBtn.Foreground = fgBrush;
            RedrawBtn.Background = new SolidColorBrush(palette.Surface);
            RedrawBtn.BorderBrush = lineBrush;
        }
        else
        {
            LabelsCheck.ClearValue(ForegroundProperty);
            LinesCheck.ClearValue(ForegroundProperty);
            SatellitesCheck.ClearValue(ForegroundProperty);
            AircraftCheck.ClearValue(ForegroundProperty);
            RedrawBtn.ClearValue(ForegroundProperty);
            RedrawBtn.ClearValue(BackgroundProperty);
            RedrawBtn.ClearValue(BorderBrushProperty);
        }

        LabelsCheck.IsChecked = _state.Settings.StarLabels;
        LinesCheck.IsChecked = _state.Settings.StarLines;
        SatellitesCheck.IsChecked = _state.Settings.StarSatellites;
        AircraftCheck.IsChecked = _state.Settings.StarAircraft;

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
        var palette = _state.GetPalette();
        var now = DateTimeOffset.Now;
        float w = (float)sender.ActualWidth;
        float h = (float)sender.ActualHeight;
        args.DrawingSession.Clear(palette.Background);

        switch (_page)
        {
            case 2:
                StarChartRenderer.DrawEclipticChart(
                    args.DrawingSession, w, h, _state.CurrentProfile, now,
                    _state.Settings.StarLabels, _state.Settings.StarLines, palette);
                break;
            case 3:
                StarChartRenderer.DrawSolarSystem(
                    args.DrawingSession, w, h, now,
                    _state.Settings.StarLabels, embedded: false, palette);
                break;
            default:
                StarChartRenderer.DrawCurrentSky(
                    args.DrawingSession, w, h, _state.CurrentProfile, now,
                    _state.Settings.StarLabels, _state.Settings.StarLines,
                    _state.NextIssPass, _state.SatelliteEntries, _state.Settings.StarSatellites,
                    _state.AircraftList, _state.Settings.StarAircraft, _state.AircraftFetchedAt, _state.AircraftIsStale,
                    palette);
                break;
        }
    }

    private void OnSkyPageClick(object sender, RoutedEventArgs e) { _page = 1; Refresh(); }
    private void OnEclipticPageClick(object sender, RoutedEventArgs e) { _page = 2; Refresh(); }
    private void OnSolarPageClick(object sender, RoutedEventArgs e) { _page = 3; Refresh(); }

    private void OnLayerToggle(object sender, RoutedEventArgs e)
    {
        _state.Settings.StarLabels = LabelsCheck.IsChecked ?? true;
        _state.Settings.StarLines = LinesCheck.IsChecked ?? true;
        _state.Settings.StarSatellites = SatellitesCheck.IsChecked ?? true;
        _state.SaveSettings();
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
}
