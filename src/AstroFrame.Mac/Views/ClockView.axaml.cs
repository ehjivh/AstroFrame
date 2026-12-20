using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var lineBrush = new SolidColorBrush(palette.Line);

        DigitalClockText.Foreground = fgBrush;
        DateInfoText.Foreground = fgBrush;
        SubInfoText.Foreground = subBrush;
        HintText.Foreground = faintBrush;
        ToggleModeBtn.Foreground = fgBrush;
        ToggleModeBtn.Background = surfaceBrush;
        ToggleModeBtn.BorderBrush = lineBrush;

        bool analog = _state.Settings.ClockAnalog;
        DigitalClockText.IsVisible = !analog;
        AnalogClock.IsVisible = analog;
        ToggleModeBtn.Content = analog ? "デジタル時計へ切替" : "アナログ時計へ切替";

        DigitalClockText.Text = now.ToString("HH:mm:ss");
        var (dateLine, detailLine) = ScheduleLogic.FormatClockFooter(now, profile.Label, phase.AgeDays, phase.PhaseNameJa);
        DateInfoText.Text = dateLine;
        SubInfoText.Text = detailLine;

        if (analog)
        {
            AnalogClock.Update(now, palette, _state.CurrentFontFamily);
        }
    }

    private void ToggleClockMode()
    {
        _state.Settings.ClockAnalog = !_state.Settings.ClockAnalog;
        _state.SaveSettings();
        Refresh();
    }

    private void OnClockSurfaceTapped(object? sender, TappedEventArgs e)
    {
        ToggleClockMode();
    }

    private void OnToggleModeClick(object? sender, RoutedEventArgs e)
    {
        ToggleClockMode();
    }
}
