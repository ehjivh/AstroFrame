using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AstroFrame.Core.Models;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Services;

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
    private DateTimeOffset _lastFullScreenToggleAt = DateTimeOffset.MinValue;

    public MainWindow()
    {
        InitializeComponent();
        FontFamily = _state.CurrentFontFamily;

        RestoreWindowPlacement();
        BuildWindowNativeMenu();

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

    private void BuildWindowNativeMenu()
    {
        var windowMenu = new NativeMenu();

        // 表示
        var viewRoot = new NativeMenuItem("表示");
        var viewSub = new NativeMenu();
        var navEntries = new (string Label, string ScreenId, Key Key)[]
        {
            ("ホーム", "home", Key.D1),
            ("カレンダー", "calendar", Key.D2),
            ("時計", "clock", Key.D3),
            ("天文", "astro", Key.D4),
            ("天気", "weather", Key.D5),
            ("星図", "starchart", Key.D6),
            ("設定", "settings", Key.D7),
        };
        foreach (var (label, screenId, key) in navEntries)
        {
            var item = new NativeMenuItem(label)
            {
                Gesture = new KeyGesture(key, KeyModifiers.Meta),
            };
            string targetId = screenId;
            item.Click += (_, _) => _state.NavigateTo(targetId, isManual: true);
            viewSub.Add(item);
        }

        viewSub.Add(new NativeMenuItemSeparator());

        var refreshItem = new NativeMenuItem("今すぐ更新")
        {
            Gesture = new KeyGesture(Key.R, KeyModifiers.Meta),
        };
        refreshItem.Click += (_, _) => _state.RefreshNow();
        viewSub.Add(refreshItem);

        viewSub.Add(new NativeMenuItemSeparator());

        var exportPngItem = new NativeMenuItem("現在の画面を PNG で保存…");
        exportPngItem.Click += (_, _) => _ = ExportCurrentScreenAsync("png");
        viewSub.Add(exportPngItem);

        var exportPdfItem = new NativeMenuItem("現在の画面を PDF で保存…");
        exportPdfItem.Click += (_, _) => _ = ExportCurrentScreenAsync("pdf");
        viewSub.Add(exportPdfItem);

        viewSub.Add(new NativeMenuItemSeparator());

        var fullScreenViewItem = new NativeMenuItem("フルスクリーン切替")
        {
            Gesture = new KeyGesture(Key.F, KeyModifiers.Meta | KeyModifiers.Control),
        };
        fullScreenViewItem.Click += (_, _) => ToggleFullScreen();
        viewSub.Add(fullScreenViewItem);

        viewRoot.Menu = viewSub;
        windowMenu.Add(viewRoot);

        // ウィンドウ
        var winRoot = new NativeMenuItem("ウィンドウ");
        var winSub = new NativeMenu();

        var minimizeItem = new NativeMenuItem("最小化")
        {
            Gesture = new KeyGesture(Key.M, KeyModifiers.Meta),
        };
        minimizeItem.Click += (_, _) => WindowState = WindowState.Minimized;
        winSub.Add(minimizeItem);

        var fullScreenWinItem = new NativeMenuItem("フルスクリーン切替");
        fullScreenWinItem.Click += (_, _) => ToggleFullScreen();
        winSub.Add(fullScreenWinItem);

        winSub.Add(new NativeMenuItemSeparator());

        var closeWinItem = new NativeMenuItem("ウィンドウを閉じる")
        {
            Gesture = new KeyGesture(Key.W, KeyModifiers.Meta),
        };
        closeWinItem.Click += (_, _) => Close();
        winSub.Add(closeWinItem);

        winRoot.Menu = winSub;
        windowMenu.Add(winRoot);

        // ヘルプ
        var helpRoot = new NativeMenuItem("ヘルプ");
        var helpSub = new NativeMenu();

        var guideItem = new NativeMenuItem("操作ガイド・データ出典を開く");
        guideItem.Click += (_, _) =>
        {
            _state.NavigateTo("settings", isManual: true);
            SettingsScreen.OpenHelpTab();
        };
        helpSub.Add(guideItem);

        helpSub.Add(new NativeMenuItemSeparator());

        var aboutItem = new NativeMenuItem("AstroFrame について…");
        aboutItem.Click += (_, _) => ShowAboutDialog();
        helpSub.Add(aboutItem);

        helpRoot.Menu = helpSub;
        windowMenu.Add(helpRoot);

        NativeMenu.SetMenu(this, windowMenu);
    }

    public async void ShowAboutDialog()
    {
        if (_dialogOpen)
        {
            return;
        }
        _dialogOpen = true;
        try
        {
            var palette = _state.GetPalette();
            var bgBrush = new SolidColorBrush(palette.Background);
            var surfaceBrush = new SolidColorBrush(palette.Surface);
            var fgBrush = new SolidColorBrush(palette.Foreground);
            var subBrush = new SolidColorBrush(palette.Subtext);
            var lineBrush = new SolidColorBrush(palette.Line);

            var dialog = new Window
            {
                Title = "AstroFrame について",
                Width = 460,
                Height = 280,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = bgBrush,
                FontFamily = _state.CurrentFontFamily,
                RequestedThemeVariant = (_state.IsDarkTheme || _state.IsRedMode) ? ThemeVariant.Dark : ThemeVariant.Light,
            };

            var closeBtn = new Button
            {
                Content = "閉じる",
                MinWidth = 96,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Foreground = fgBrush,
                Background = surfaceBrush,
                BorderBrush = lineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 6),
            };
            closeBtn.Click += (_, _) => dialog.Close();

            dialog.Content = new Border
            {
                Padding = new Thickness(22),
                Child = new Grid
                {
                    RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                    RowSpacing = 12,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = $"AstroFrame for Mac（v{AppSettings.CurrentVersion} フェーズ3）",
                            FontSize = 18,
                            FontWeight = FontWeight.Bold,
                            Foreground = fgBrush,
                        },
                        new SelectableTextBlock
                        {
                            [Grid.RowProperty] = 1,
                            FontSize = 13,
                            Foreground = subBrush,
                            TextWrapping = TextWrapping.Wrap,
                            LineHeight = 21,
                            Text =
                                "横置きフォトフレーム兼天文・天気ダッシュボード（Avalonia）。\n\n" +
                                $"• 天気・警報・予報区: {JmaAreaCatalog.SourceName}（{JmaAreaCatalog.SourceLicense}）\n" +
                                "• ISS・人工衛星軌道要素: CelesTrak（近似計算のため数分ずれる場合があります）\n" +
                                "• 飛行機（ON 時のみ）: adsb.fi / adsbdb.com\n" +
                                "• 流星群: 国立天文台 ／ IMO\n" +
                                "• 星座線等: Astro Commons",
                        },
                        new StackPanel
                        {
                            [Grid.RowProperty] = 2,
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Children = { closeBtn },
                        },
                    },
                },
            };

            await dialog.ShowDialog(this);
        }
        finally
        {
            _dialogOpen = false;
        }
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

        FontFamily = _state.CurrentFontFamily;
        RootGrid.RenderTransform = new TranslateTransform(_state.ShiftOffsetX, _state.ShiftOffsetY);

        var bgBrush = new SolidColorBrush(palette.Background);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var lineBrush = new SolidColorBrush(palette.Line);
        Background = bgBrush;
        RootGrid.Background = bgBrush;
        NavBar.Background = bgBrush;
        NavBar.BorderBrush = lineBrush;

        bool showBanner = _state.HasUpdateAvailable && !_state.UpdateBannerDismissed;
        UpdateBanner.IsVisible = showBanner;
        if (showBanner)
        {
            UpdateBanner.Background = new SolidColorBrush(palette.StaleBg);
            UpdateBanner.BorderBrush = lineBrush;
            UpdateBannerText.Foreground = new SolidColorBrush(palette.StaleFg);
            UpdateBannerText.Text = $"新しいバージョン {_state.LatestReleaseTag ?? string.Empty} が公開されています（現在 v{AppSettings.CurrentVersion}）。自動更新は行いません。";
            foreach (var btn in new[] { UpdateBannerOpenBtn, UpdateBannerDismissBtn })
            {
                btn.Foreground = fgBrush;
                btn.Background = surfaceBrush;
                btn.BorderBrush = lineBrush;
            }
        }

        HighlightNavButton(_state.CurrentScreen);
    }

    private void ToggleFullScreen()
    {
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastFullScreenToggleAt).TotalMilliseconds < 250)
        {
            return;
        }
        _lastFullScreenToggleAt = now;
        _state.RequestFullScreen(WindowState != WindowState.FullScreen);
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

    private async void OnUpdateBannerOpenClick(object? sender, RoutedEventArgs e)
    {
        string target = !string.IsNullOrWhiteSpace(_state.LatestReleaseUrl)
            ? _state.LatestReleaseUrl
            : $"https://github.com/{AppSettings.GitHubRepo}/releases";
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null)
            {
                await launcher.LaunchUriAsync(uri);
            }
        }
    }

    private void OnUpdateBannerDismissClick(object? sender, RoutedEventArgs e)
    {
        _state.DismissUpdateBanner();
    }

    private async Task ExportCurrentScreenAsync(string format)
    {
        Control target = _state.CurrentScreen switch
        {
            "home" => HomeScreen,
            "calendar" => CalendarScreen,
            "clock" => ClockScreen,
            "astro" => AstroScreen,
            "weather" => WeatherScreen,
            "starchart" => StarChartScreen,
            "settings" => SettingsScreen,
            _ => ContentHost,
        };
        await MacExportService.ExportVisualAsync(
            target,
            _state.GetPalette(),
            format,
            $"astroframe_{_state.CurrentScreen}_{DateTimeOffset.Now:yyyyMMdd_HHmm}");
    }

    private void OnNavClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            _state.NavigateTo(id, isManual: true);
        }
    }

    private void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        _state.RefreshNow();
    }

    private void OnFullScreenClick(object? sender, RoutedEventArgs e)
    {
        ToggleFullScreen();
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
            FontFamily = _state.CurrentFontFamily,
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
                case Key.D1: _state.NavigateTo("home", isManual: true); e.Handled = true; return;
                case Key.D2: _state.NavigateTo("calendar", isManual: true); e.Handled = true; return;
                case Key.D3: _state.NavigateTo("clock", isManual: true); e.Handled = true; return;
                case Key.D4: _state.NavigateTo("astro", isManual: true); e.Handled = true; return;
                case Key.D5: _state.NavigateTo("weather", isManual: true); e.Handled = true; return;
                case Key.D6: _state.NavigateTo("starchart", isManual: true); e.Handled = true; return;
                case Key.D7: _state.NavigateTo("settings", isManual: true); e.Handled = true; return;
                case Key.R: _state.RefreshNow(); e.Handled = true; return;
            }
        }

        if (meta && ctrl && e.Key == Key.F)
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
        {
            _state.RequestFullScreen(false);
            e.Handled = true;
            return;
        }

        if (!meta && !ctrl && FocusManager?.GetFocusedElement() is not (TextBox or ComboBox or ListBox or ListBoxItem))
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
