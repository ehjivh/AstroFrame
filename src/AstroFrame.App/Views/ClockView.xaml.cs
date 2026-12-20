using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace AstroFrame.App.Views;

public sealed partial class ClockView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;

    public ClockView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var now = DateTimeOffset.Now;
        var profile = _state.CurrentProfile;
        var phase = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(now));

        bool analog = _state.Settings.ClockAnalog;
        DigitalClockText.Visibility = analog ? Visibility.Collapsed : Visibility.Visible;
        AnalogClockCanvas.Visibility = analog ? Visibility.Visible : Visibility.Collapsed;

        DigitalClockText.Text = ScheduleLogic.FormatTime(now);
        var (dateLine, detailLine) = ScheduleLogic.FormatClockFooter(now, profile.Label, phase.AgeDays, phase.PhaseNameJa);
        DateInfoText.Text = dateLine;
        SubInfoText.Text = detailLine;

        if (analog)
        {
            AnalogClockCanvas.Invalidate();
        }
    }

    private void OnAnalogDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        var palette = _state.GetPalette();
        ClockRenderer.DrawAnalogClock(args.DrawingSession, (float)sender.ActualWidth, (float)sender.ActualHeight, DateTimeOffset.Now, palette, _state.Settings.FontFamily);
    }

    private void OnSurfaceTapped(object sender, TappedRoutedEventArgs e)
    {
        _state.Settings.ClockAnalog = !_state.Settings.ClockAnalog;
        _state.SaveSettings();
        Refresh();
    }
}
