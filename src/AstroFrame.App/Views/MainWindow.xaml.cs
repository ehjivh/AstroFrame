using System.Runtime.InteropServices;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace AstroFrame.App.Views;

public sealed partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    public static nint MainWindowHandle { get; private set; }

    private readonly AppStateController _state = AppStateController.Instance;
    private AppWindow? _appWindow;
    private nint _hwnd;
    private bool _closingConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        SetupAppWindow();

        _state.StateRefreshed += OnStateRefreshed;
        _state.ScreenChanged += OnScreenChanged;
        _state.FullScreenRequested += ApplyFullScreen;
        Closed += OnWindowClosed;

        _state.Start(DispatcherQueue);

        if (_state.Settings.StartFullScreen)
        {
            ApplyFullScreen(true);
        }
        else
        {
            ApplyFullScreen(_state.Settings.IsFullScreen);
        }

        ShowScreen(_state.CurrentScreen);
        ApplyTheme();
    }

    private void SetupAppWindow()
    {
        try
        {
            _hwnd = WindowNative.GetWindowHandle(this);
            MainWindowHandle = _hwnd;
            var id = Win32Interop.GetWindowIdFromWindow(_hwnd);
            _appWindow = AppWindow.GetFromWindowId(id);
            _appWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
            _appWindow.Title = "AstroFrame for Windows";
            _appWindow.Closing += async (_, args) =>
            {
                if (_closingConfirmed) return;
                args.Cancel = true;
                await ConfirmAndCloseAsync();
            };
        }
        catch
        {
            // 非対応環境では既定ウィンドウ動作に委ねる
        }
    }

    private void OnStateRefreshed()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ApplyTheme();
            BurnInShift.X = _state.ShiftOffsetX;
            BurnInShift.Y = _state.ShiftOffsetY;
            RefreshActiveScreen();
        });
    }

    private void OnScreenChanged(string screenId)
    {
        DispatcherQueue.TryEnqueue(() => ShowScreen(screenId));
    }

    private void ShowScreen(string screenId)
    {
        HomeScreen.Visibility = screenId == "home" ? Visibility.Visible : Visibility.Collapsed;
        CalendarScreen.Visibility = screenId == "calendar" ? Visibility.Visible : Visibility.Collapsed;
        ClockScreen.Visibility = screenId == "clock" ? Visibility.Visible : Visibility.Collapsed;
        AstroScreen.Visibility = screenId == "astro" ? Visibility.Visible : Visibility.Collapsed;
        WeatherScreen.Visibility = screenId == "weather" ? Visibility.Visible : Visibility.Collapsed;
        StarChartScreen.Visibility = screenId == "starchart" ? Visibility.Visible : Visibility.Collapsed;
        SettingsScreen.Visibility = screenId == "settings" ? Visibility.Visible : Visibility.Collapsed;

        HighlightNavButton(screenId);
        RefreshActiveScreen();
    }

    private void RefreshActiveScreen()
    {
        switch (_state.CurrentScreen)
        {
            case "home": HomeScreen.Refresh(); break;
            case "calendar": CalendarScreen.Refresh(); break;
            case "clock": ClockScreen.Refresh(); break;
            case "astro": AstroScreen.Refresh(); break;
            case "weather": WeatherScreen.Refresh(); break;
            case "starchart": StarChartScreen.Refresh(); break;
            case "settings": SettingsScreen.Refresh(); break;
        }
    }

    private void HighlightNavButton(string activeId)
    {
        var palette = _state.GetPalette();
        var activeBrush = new SolidColorBrush(palette.Foreground);
        var inactiveBrush = new SolidColorBrush(palette.Subtext);

        var items = new (Border Indicator, TextBlock Label, string Id)[]
        {
            (NavHomeIndicator, NavHomeLabel, "home"),
            (NavCalendarIndicator, NavCalendarLabel, "calendar"),
            (NavClockIndicator, NavClockLabel, "clock"),
            (NavAstroIndicator, NavAstroLabel, "astro"),
            (NavWeatherIndicator, NavWeatherLabel, "weather"),
            (NavStarIndicator, NavStarLabel, "starchart"),
            (NavSettingsIndicator, NavSettingsLabel, "settings"),
        };

        foreach (var (indicator, label, id) in items)
        {
            bool active = id == activeId;
            indicator.Background = activeBrush;
            indicator.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            label.Foreground = active ? activeBrush : inactiveBrush;
            label.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
        }

        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var lineBrush = new SolidColorBrush(palette.Line);
        foreach (var btn in new[] { RefreshBtn, FullScreenBtn, CloseBtn })
        {
            btn.Foreground = activeBrush;
            btn.Background = surfaceBrush;
            btn.BorderBrush = lineBrush;
        }
    }

    private void ApplyTheme()
    {
        var palette = _state.GetPalette();
        bool useDarkElementTheme = _state.IsDarkTheme || _state.IsRedMode;
        RootGrid.RequestedTheme = useDarkElementTheme ? ElementTheme.Dark : ElementTheme.Light;
        RootGrid.Background = new SolidColorBrush(palette.Background);
        NavBar.Background = new SolidColorBrush(palette.Background);

        var fgBrush = new SolidColorBrush(palette.Foreground);
        HomeScreen.Foreground = fgBrush;
        CalendarScreen.Foreground = fgBrush;
        ClockScreen.Foreground = fgBrush;
        AstroScreen.Foreground = fgBrush;
        WeatherScreen.Foreground = fgBrush;
        StarChartScreen.Foreground = fgBrush;
        SettingsScreen.Foreground = fgBrush;

        ApplyTitleBarColors(palette);
        HighlightNavButton(_state.CurrentScreen);
        FontHelper.ApplyFontFamily(RootGrid, _state.Settings.FontFamily);
    }

    private void ApplyTitleBarColors(ThemePalette palette)
    {
        bool isDarkFrame = _state.IsDarkTheme || _state.IsRedMode;
        try
        {
            if (_hwnd != nint.Zero)
            {
                int useDark = isDarkFrame ? 1 : 0;
                DwmSetWindowAttribute(_hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
            }
        }
        catch
        {
            // 非対応 OS では無視
        }

        try
        {
            if (_appWindow is null || !AppWindowTitleBar.IsCustomizationSupported()) return;
            var tb = _appWindow.TitleBar;

            if (_state.IsRedMode)
            {
                var bg = palette.Background;
                var fg = palette.Foreground;
                var inactiveFg = palette.Subtext;
                var hoverBg = Color.FromArgb(255, 42, 8, 8);
                var pressedBg = Color.FromArgb(255, 64, 14, 14);
                tb.BackgroundColor = bg;
                tb.InactiveBackgroundColor = bg;
                tb.ForegroundColor = fg;
                tb.InactiveForegroundColor = inactiveFg;
                tb.ButtonBackgroundColor = bg;
                tb.ButtonInactiveBackgroundColor = bg;
                tb.ButtonForegroundColor = fg;
                tb.ButtonInactiveForegroundColor = inactiveFg;
                tb.ButtonHoverBackgroundColor = hoverBg;
                tb.ButtonHoverForegroundColor = fg;
                tb.ButtonPressedBackgroundColor = pressedBg;
                tb.ButtonPressedForegroundColor = fg;
            }
            else if (_state.IsDarkTheme)
            {
                var bg = Colors.Black;
                var fg = Colors.White;
                var inactiveFg = Color.FromArgb(255, 160, 160, 160);
                var hoverBg = Color.FromArgb(255, 38, 38, 38);
                var pressedBg = Color.FromArgb(255, 64, 64, 64);
                tb.BackgroundColor = bg;
                tb.InactiveBackgroundColor = bg;
                tb.ForegroundColor = fg;
                tb.InactiveForegroundColor = inactiveFg;
                tb.ButtonBackgroundColor = bg;
                tb.ButtonInactiveBackgroundColor = bg;
                tb.ButtonForegroundColor = fg;
                tb.ButtonInactiveForegroundColor = inactiveFg;
                tb.ButtonHoverBackgroundColor = hoverBg;
                tb.ButtonHoverForegroundColor = fg;
                tb.ButtonPressedBackgroundColor = pressedBg;
                tb.ButtonPressedForegroundColor = fg;
            }
            else
            {
                var bg = Colors.White;
                var fg = Colors.Black;
                var inactiveFg = Color.FromArgb(255, 110, 110, 110);
                var hoverBg = Color.FromArgb(255, 232, 232, 232);
                var pressedBg = Color.FromArgb(255, 210, 210, 210);
                tb.BackgroundColor = bg;
                tb.InactiveBackgroundColor = bg;
                tb.ForegroundColor = fg;
                tb.InactiveForegroundColor = inactiveFg;
                tb.ButtonBackgroundColor = bg;
                tb.ButtonInactiveBackgroundColor = bg;
                tb.ButtonForegroundColor = fg;
                tb.ButtonInactiveForegroundColor = inactiveFg;
                tb.ButtonHoverBackgroundColor = hoverBg;
                tb.ButtonHoverForegroundColor = fg;
                tb.ButtonPressedBackgroundColor = pressedBg;
                tb.ButtonPressedForegroundColor = fg;
            }
        }
        catch
        {
            // 非対応環境では既定タイトルバー色に委ねる
        }
    }

    private void ApplyFullScreen(bool enable)
    {
        try
        {
            if (_appWindow is not null)
            {
                _appWindow.SetPresenter(enable ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
            }
            FullScreenIcon.Symbol = enable ? Symbol.BackToWindow : Symbol.FullScreen;
            string tip = enable ? "全画面を解除" : "全画面";
            ToolTipService.SetToolTip(FullScreenBtn, tip);
            AutomationProperties.SetName(FullScreenBtn, tip);
        }
        catch
        {
            // 無視
        }
    }

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            _state.NavigateTo(id, isManual: true);
        }
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await _state.RefreshAllAsync(force: true);
    }

    private void OnFullScreenClick(object sender, RoutedEventArgs e)
    {
        _state.RequestFullScreen(!_state.Settings.IsFullScreen);
    }

    private async void OnCloseClick(object sender, RoutedEventArgs e)
    {
        await ConfirmAndCloseAsync();
    }

    private async Task ConfirmAndCloseAsync()
    {
        try
        {
            var palette = _state.GetPalette();
            var dialog = new ContentDialog
            {
                Title = "終了の確認",
                Content = "AstroFrame for Windows を終了しますか？",
                PrimaryButtonText = "終了",
                CloseButtonText = "キャンセル",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot,
                FontFamily = new FontFamily(_state.Settings.FontFamily),
                RequestedTheme = (_state.IsDarkTheme || _state.IsRedMode) ? ElementTheme.Dark : ElementTheme.Light,
            };
            if (_state.IsRedMode)
            {
                dialog.Background = new SolidColorBrush(palette.Surface);
                dialog.Foreground = new SolidColorBrush(palette.Foreground);
            }
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                _closingConfirmed = true;
                _state.Stop();
                Close();
            }
        }
        catch
        {
            _closingConfirmed = true;
            _state.Stop();
            Close();
        }
    }

    private async void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Number1: _state.NavigateTo("home", true); e.Handled = true; break;
            case VirtualKey.Number2: _state.NavigateTo("calendar", true); e.Handled = true; break;
            case VirtualKey.Number3: _state.NavigateTo("clock", true); e.Handled = true; break;
            case VirtualKey.Number4: _state.NavigateTo("astro", true); e.Handled = true; break;
            case VirtualKey.Number5: _state.NavigateTo("weather", true); e.Handled = true; break;
            case VirtualKey.Number6: _state.NavigateTo("starchart", true); e.Handled = true; break;
            case VirtualKey.Number7: _state.NavigateTo("settings", true); e.Handled = true; break;
            case VirtualKey.F11: _state.RequestFullScreen(!_state.Settings.IsFullScreen); e.Handled = true; break;
            case VirtualKey.Escape:
                if (_state.Settings.IsFullScreen)
                {
                    _state.RequestFullScreen(false);
                    e.Handled = true;
                }
                break;
            case VirtualKey.F5:
                await _state.RefreshAllAsync(force: true);
                e.Handled = true;
                break;
            case VirtualKey.Left: _state.CycleScreen(-1); e.Handled = true; break;
            case VirtualKey.Right: _state.CycleScreen(1); e.Handled = true; break;
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _state.StateRefreshed -= OnStateRefreshed;
        _state.ScreenChanged -= OnScreenChanged;
        _state.FullScreenRequested -= ApplyFullScreen;
        _state.Stop();
    }
}
