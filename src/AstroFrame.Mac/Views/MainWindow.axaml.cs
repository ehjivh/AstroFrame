using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AstroFrame.Mac.Services;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Views;

public partial class MainWindow : Window
{
    private const string EnterFullScreenPath =
        "M5,5H10V7H7V10H5V5M14,5H19V10H17V7H14V5M17,14H19V19H14V17H17V14M10,17V19H5V14H7V17H10Z";
    private const string ExitFullScreenPath =
        "M14,14H19V16H16V19H14V14M5,14H10V19H8V16H5V14M8,5H10V10H5V8H8V5M19,8V10H14V5H16V8H19Z";

    private readonly AppStateController _state = AppStateController.Instance;
    private bool _closingConfirmed;
    private bool _dialogOpen;

    public MainWindow()
    {
        InitializeComponent();
        FontFamily = ThemePalette.DefaultFontFamily;

        RestoreWindowPlacement();

        AddHandler(InputElement.KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);

        _state.StateRefreshed += OnStateRefreshed;
        _state.ScreenChanged += OnScreenChanged;
        _state.FullScreenRequested += ApplyFullScreen;
        _state.ClockTicked += OnClockTicked;

        Opened += OnWindowOpened;
        Closed += OnWindowClosed;

        _state.AttachPlatformSettings(this.GetPlatformSettings());
        _state.Start();

        ShowScreen(_state.CurrentScreen);
        ApplyTheme();
    }

    private void RestoreWindowPlacement()
    {
        var placement = _state.WindowPlacement;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.X.HasValue && placement.Y.HasValue)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(placement.X.Value, placement.Y.Value);
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        _state.AttachPlatformSettings(this.GetPlatformSettings());
        if (_state.Settings.StartFullScreen)
        {
            ApplyFullScreen(true);
            _state.SyncFullScreenState(true);
        }
        else
        {
            UpdateFullScreenButton(WindowState == WindowState.FullScreen);
        }
    }

    private void OnStateRefreshed()
    {
        ApplyTheme();
        RefreshActiveScreen();
    }

    private void OnClockTicked()
    {
        if (_state.CurrentScreen == "clock")
        {
            ClockScreen.Refresh();
        }
    }

    private void OnScreenChanged(string screenId)
    {
        ShowScreen(screenId);
    }

    private void ShowScreen(string screenId)
    {
        HomeScreen.IsVisible = screenId == "home";
        CalendarScreen.IsVisible = screenId == "calendar";
        ClockScreen.IsVisible = screenId == "clock";
        AstroScreen.IsVisible = screenId == "astro";
        WeatherScreen.IsVisible = screenId == "weather";
        StarChartScreen.IsVisible = screenId == "starchart";
        SettingsScreen.IsVisible = screenId == "settings";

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
            indicator.IsVisible = active;
            label.Foreground = active ? activeBrush : inactiveBrush;
            label.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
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
        bool useDarkVariant = _state.IsDarkTheme || _state.IsRedMode;
        var variant = useDarkVariant ? ThemeVariant.Dark : ThemeVariant.Light;
        RequestedThemeVariant = variant;
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = variant;
        }

        var bgBrush = new SolidColorBrush(palette.Background);
        var lineBrush = new SolidColorBrush(palette.Line);
        Background = bgBrush;
        RootGrid.Background = bgBrush;
        NavBar.Background = bgBrush;
        NavBar.BorderBrush = lineBrush;

        HighlightNavButton(_state.CurrentScreen);
    }

    private void ApplyFullScreen(bool enable)
    {
        WindowState = enable ? WindowState.FullScreen : WindowState.Normal;
        UpdateFullScreenButton(enable);
    }

    private void UpdateFullScreenButton(bool isFullScreen)
    {
        FullScreenIcon.Data = Geometry.Parse(isFullScreen ? ExitFullScreenPath : EnterFullScreenPath);
        string tip = isFullScreen ? "全画面を解除" : "全画面";
        ToolTip.SetTip(FullScreenBtn, tip);
        AutomationProperties.SetName(FullScreenBtn, tip);
    }

    private void OnNavClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            _state.NavigateTo(id);
        }
    }

    private void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        _state.RefreshNow();
    }

    private void OnFullScreenClick(object? sender, RoutedEventArgs e)
    {
        bool next = WindowState != WindowState.FullScreen;
        _state.RequestFullScreen(next);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closingConfirmed)
        {
            return;
        }
        e.Cancel = true;
        if (_dialogOpen)
        {
            return;
        }
        await ConfirmAndCloseAsync();
    }

    private async Task ConfirmAndCloseAsync()
    {
        _dialogOpen = true;
        try
        {
            bool confirmed = await ShowCloseConfirmDialogAsync();
            if (confirmed)
            {
                SaveCurrentPlacement();
                _closingConfirmed = true;
                _state.Stop();
                Close();
            }
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async Task<bool> ShowCloseConfirmDialogAsync()
    {
        var palette = _state.GetPalette();
        var bgBrush = new SolidColorBrush(palette.Background);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var lineBrush = new SolidColorBrush(palette.Line);

        var dialog = new Window
        {
            Title = "終了の確認",
            Width = 380,
            Height = 160,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = bgBrush,
            FontFamily = ThemePalette.DefaultFontFamily,
            RequestedThemeVariant = (_state.IsDarkTheme || _state.IsRedMode) ? ThemeVariant.Dark : ThemeVariant.Light,
        };

        var cancelBtn = new Button
        {
            Content = "キャンセル",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Foreground = fgBrush,
            Background = surfaceBrush,
            BorderBrush = lineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 6),
        };
        cancelBtn.Click += (_, _) => dialog.Close(false);

        var quitBtn = new Button
        {
            Content = "終了",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Foreground = bgBrush,
            Background = fgBrush,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 6),
        };
        quitBtn.Click += (_, _) => dialog.Close(true);

        dialog.Content = new Border
        {
            Padding = new Thickness(20),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                Children =
                {
                    new TextBlock
                    {
                        Text = "AstroFrame を終了しますか？",
                        FontSize = 15,
                        Foreground = fgBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new StackPanel
                    {
                        [Grid.RowProperty] = 1,
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { cancelBtn, quitBtn },
                    },
                },
            },
        };

        return await dialog.ShowDialog<bool>(this);
    }

    private void SaveCurrentPlacement()
    {
        if (WindowState == WindowState.FullScreen)
        {
            _state.SaveSettings();
            return;
        }
        double width = ClientSize.Width >= MacWindowPlacement.MinWidth ? ClientSize.Width : Width;
        double height = ClientSize.Height >= MacWindowPlacement.MinHeight ? ClientSize.Height : Height;
        _state.SaveWindowPlacement(width, height, Position.X, Position.Y);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        bool meta = e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);

        if (meta && !ctrl)
        {
            switch (e.Key)
            {
                case Key.D1: _state.NavigateTo("home"); e.Handled = true; return;
                case Key.D2: _state.NavigateTo("calendar"); e.Handled = true; return;
                case Key.D3: _state.NavigateTo("clock"); e.Handled = true; return;
                case Key.D4: _state.NavigateTo("astro"); e.Handled = true; return;
                case Key.D5: _state.NavigateTo("weather"); e.Handled = true; return;
                case Key.D6: _state.NavigateTo("starchart"); e.Handled = true; return;
                case Key.D7: _state.NavigateTo("settings"); e.Handled = true; return;
                case Key.R: _state.RefreshNow(); e.Handled = true; return;
            }
        }

        if (meta && ctrl && e.Key == Key.F)
        {
            _state.RequestFullScreen(WindowState != WindowState.FullScreen);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
        {
            _state.RequestFullScreen(false);
            e.Handled = true;
            return;
        }

        if (!meta && !ctrl && FocusManager?.GetFocusedElement() is not (TextBox or ComboBox))
        {
            if (e.Key == Key.Left)
            {
                _state.CycleScreen(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                _state.CycleScreen(1);
                e.Handled = true;
            }
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _state.StateRefreshed -= OnStateRefreshed;
        _state.ScreenChanged -= OnScreenChanged;
        _state.FullScreenRequested -= ApplyFullScreen;
        _state.ClockTicked -= OnClockTicked;
        _state.Stop();
    }
}
