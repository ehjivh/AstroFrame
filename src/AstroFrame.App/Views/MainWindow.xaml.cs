using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using WinRT.Interop;

namespace AstroFrame.App.Views;

public sealed partial class MainWindow : Window
{
    private readonly AppStateController _state = AppStateController.Instance;
    private AppWindow? _appWindow;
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
        ApplyThemeAndOverlay();
    }

    private void SetupAppWindow()
    {
        try
        {
            nint hwnd = WindowNative.GetWindowHandle(this);
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            _appWindow = AppWindow.GetFromWindowId(id);
            _appWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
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
            ApplyThemeAndOverlay();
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
        var palette = ThemePalette.Get(_state.IsDarkTheme);
        var accentBrush = new SolidColorBrush(palette.Accent);
        var normalBrush = new SolidColorBrush(palette.Surface);
        var buttons = new (Button Btn, string Id)[]
        {
            (NavHomeBtn, "home"),
            (NavCalendarBtn, "calendar"),
            (NavClockBtn, "clock"),
            (NavAstroBtn, "astro"),
            (NavWeatherBtn, "weather"),
            (NavStarBtn, "starchart"),
            (NavSettingsBtn, "settings"),
        };
        foreach (var (btn, id) in buttons)
        {
            btn.BorderBrush = id == activeId ? accentBrush : new SolidColorBrush(palette.Line);
            btn.BorderThickness = new Thickness(id == activeId ? 2 : 1);
            btn.Background = normalBrush;
        }
    }

    private void ApplyThemeAndOverlay()
    {
        var palette = ThemePalette.Get(_state.IsDarkTheme);
        RootGrid.RequestedTheme = _state.IsDarkTheme ? ElementTheme.Dark : ElementTheme.Light;
        RootGrid.Background = new SolidColorBrush(palette.Background);
        NavBar.Background = new SolidColorBrush(palette.Surface);
        NavBar.BorderBrush = new SolidColorBrush(palette.Line);
        DimOverlay.Opacity = _state.DimOverlayOpacity;
        HighlightNavButton(_state.CurrentScreen);
    }

    private void ApplyFullScreen(bool enable)
    {
        try
        {
            if (_appWindow is not null)
            {
                _appWindow.SetPresenter(enable ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
            }
            FullScreenBtn.Content = enable ? "解除" : "全画面";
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
            var dialog = new ContentDialog
            {
                Title = "終了の確認",
                Content = "AstroFrame for Windows を終了しますか？",
                PrimaryButtonText = "終了",
                CloseButtonText = "キャンセル",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot,
            };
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
