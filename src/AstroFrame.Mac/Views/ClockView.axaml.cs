using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class ClockView : UserControl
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
        var palette = _state.GetPalette();
        var phase = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.JdFromDateTimeOffset(now));

        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var faintBrush = new SolidColorBrush(palette.Faint);

        DigitalClockText.Foreground = fgBrush;
        DateInfoText.Foreground = fgBrush;
        SubInfoText.Foreground = subBrush;
        HintText.Foreground = faintBrush;

        bool analog = _state.Settings.ClockAnalog;
        bool showSeconds = _state.ClockShowSeconds;
        DigitalClockText.IsVisible = !analog;
        AnalogClock.IsVisible = analog;

        DigitalClockText.Text = showSeconds ? now.ToString("HH:mm:ss") : ScheduleLogic.FormatTime(now);
        var (dateLine, detailLine) = ScheduleLogic.FormatClockFooter(now, profile.Label, phase.AgeDays, phase.PhaseNameJa);
        DateInfoText.Text = dateLine;
        SubInfoText.Text = detailLine;

        if (analog)
        {
            AnalogClock.Update(now, palette, _state.CurrentFontFamily, showSeconds);
        }
    }

    private void OnClockSurfaceTapped(object? sender, TappedEventArgs e)
    {
        _state.Settings.ClockAnalog = !_state.Settings.ClockAnalog;
        _state.SaveSettings();
        Refresh();
    }
}
