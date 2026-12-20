using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Models;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;

namespace AstroFrame.App.Views;

public sealed partial class SettingsView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1;
    private bool _loading;
    private string? _latestReleaseUrl;

    public SettingsView()
    {
        InitializeComponent();
        PopulateProfiles();
        LoadValues();
    }

    public void Refresh()
    {
        LoadValues();
        UpdateDeviceInfo();
        UpdateTabVisibility();
    }

    private void PopulateProfiles()
    {
        ProfileCombo.Items.Clear();
        foreach (var p in LocationProfile.Defaults)
        {
            ProfileCombo.Items.Add(new ComboBoxItem { Content = $"{p.Label}（{p.AreaLabel}）", Tag = p.Id });
        }
    }

    private void LoadValues()
    {
        _loading = true;
        try
        {
            var s = _state.Settings;
            SelectByTag(ProfileCombo, s.ProfileId);
            ManualCoordCheck.IsChecked = s.UseManualCoordinates;
            ManualLatBox.Text = s.ManualLatitude?.ToString() ?? string.Empty;
            ManualLonBox.Text = s.ManualLongitude?.ToString() ?? string.Empty;

            SelectByTag(HomeContentCombo, s.HomeContent);
            PhotoDirBox.Text = s.PhotoDirectory ?? string.Empty;
            SelectByTag(PhotoIntervalCombo, s.PhotoIntervalSeconds.ToString());
            SelectByTag(ThemeCombo, s.Theme);
            SelectByTag(PowerModeCombo, s.PowerMode);

            StartFullScreenCheck.IsChecked = s.StartFullScreen;
            AutoSwitchCheck.IsChecked = s.AutoSwitch;
            NightDimCheck.IsChecked = s.NightDim;
            UltraLowPowerCheck.IsChecked = s.UltraLowPower;

            BrightnessSlider.Value = s.Brightness;
            BrightnessLabelText.Text = $"画面の明るさ（減光オーバーレイ）: {s.Brightness} / 24";
            ClockAnalogCheck.IsChecked = s.ClockAnalog;
            StarLabelsCheck.IsChecked = s.StarLabels;
            StarLinesCheck.IsChecked = s.StarLines;
            StarSatellitesCheck.IsChecked = s.StarSatellites;
            StarAircraftCheck.IsChecked = s.StarAircraft;

            SwitchBotCheck.IsChecked = s.SwitchBotEnabled;
            SbDevicesBox.Text = string.Join("\n", s.SwitchBotDevices.Select(d => $"{d.Id},{d.Label}"));
            SbHomeDeviceBox.Text = s.SwitchBotHomeDeviceId ?? string.Empty;

            GcalCheck.IsChecked = s.GoogleCalendarEnabled;
            GcalRecurringCheck.IsChecked = s.GoogleCalendarRecurring;
            GcalDotsCheck.IsChecked = s.GoogleCalendarDots;
            if (s.GoogleCalendars.Count > 0)
            {
                GcalLabelBox.Text = s.GoogleCalendars[0].Label;
            }
        }
        finally
        {
            _loading = false;
        }
        _ = UpdateAutostartStatusAsync();
    }

    private async Task UpdateAutostartStatusAsync()
    {
        var (enabled, text) = await StartupTaskService.GetStateAsync();
        AutostartCheck.IsChecked = enabled;
        AutostartStatusText.Text = text;
    }

    private void UpdateDeviceInfo()
    {
        var info = SystemInfoService.Collect();
        DeviceInfoText.Text = string.Join("\n", new[]
        {
            $"バージョン: {info.Version}",
            $"OS: {info.OsDescription}",
            $"IP アドレス: {info.IpAddress}",
            $"電源・電池: {info.PowerText}",
            $"空き容量: {info.FreeSpaceText}",
            $"データ保存先: {info.DataDirectory}",
        });

        var samples = _state.LoadBatteryHistory();
        if (!_state.PowerStatus.HasBattery)
        {
            BatteryHistorySummaryText.Text = "電池なし（デスクトップ機のため残量グラフは記録されません）";
        }
        else
        {
            double? rate = BatteryHistoryStore.CalculateDrainRatePercentPerHour(samples);
            string rateText = rate.HasValue ? $"{rate.Value:F2}%/時" : "計測中または充電中";
            BatteryHistorySummaryText.Text = $"現在: {_state.PowerStatus.FormatJa()}　放電速度: {rateText}　記録件数: {samples.Count}件（直近7日）";
        }
    }

    private void UpdateTabVisibility()
    {
        Page1Panel.Visibility = _tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2Panel.Visibility = _tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        Page3Panel.Visibility = _tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        Page4Panel.Visibility = _tab == 4 ? Visibility.Visible : Visibility.Collapsed;
        Page5Panel.Visibility = _tab == 5 ? Visibility.Visible : Visibility.Collapsed;

        if (_tab == 4) BatteryHistoryCanvas.Invalidate();
        if (_tab == 5) TempHistoryCanvas.Invalidate();
    }

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && int.TryParse(tag, out int page))
        {
            _tab = page;
            UpdateTabVisibility();
        }
    }

    private void OnProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        string? id = GetSelectedTag(ProfileCombo);
        if (!string.IsNullOrEmpty(id))
        {
            _state.Settings.ProfileId = id;
            _state.SaveSettings();
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnBasicCheckClick(object sender, RoutedEventArgs e) => SaveBasicSettings();

    private void OnBasicComboChanged(object sender, SelectionChangedEventArgs e) => SaveBasicSettings();

    private void SaveBasicSettings()
    {
        if (_loading) return;
        var s = _state.Settings;
        s.UseManualCoordinates = ManualCoordCheck.IsChecked ?? false;
        s.HomeContent = GetSelectedTag(HomeContentCombo) ?? "photo";
        if (int.TryParse(GetSelectedTag(PhotoIntervalCombo), out int interval))
        {
            s.PhotoIntervalSeconds = interval;
        }
        s.Theme = GetSelectedTag(ThemeCombo) ?? "dark";
        s.PowerMode = GetSelectedTag(PowerModeCombo) ?? "auto";
        s.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        s.AutoSwitch = AutoSwitchCheck.IsChecked ?? true;
        s.NightDim = NightDimCheck.IsChecked ?? true;
        s.UltraLowPower = UltraLowPowerCheck.IsChecked ?? false;
        _state.SaveSettings();
    }

    private void OnSaveManualCoordsClick(object sender, RoutedEventArgs e)
    {
        if (double.TryParse(ManualLatBox.Text.Trim(), out double lat)
            && double.TryParse(ManualLonBox.Text.Trim(), out double lon)
            && lat is >= -90 and <= 90
            && lon is >= -180 and <= 180)
        {
            _state.Settings.ManualLatitude = lat;
            _state.Settings.ManualLongitude = lon;
            _state.Settings.UseManualCoordinates = true;
            ManualCoordCheck.IsChecked = true;
            _state.SaveSettings();
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnSavePhotoDirClick(object sender, RoutedEventArgs e)
    {
        string dir = PhotoDirBox.Text.Trim();
        _state.Settings.PhotoDirectory = string.IsNullOrEmpty(dir) ? null : dir;
        _state.Photos.Reload(_state.Settings.PhotoDirectory);
        _state.SaveSettings();
    }

    private async void OnAutostartClick(object sender, RoutedEventArgs e)
    {
        bool want = AutostartCheck.IsChecked ?? false;
        var (_, isEnabled, msg) = await StartupTaskService.SetEnabledAsync(want);
        AutostartCheck.IsChecked = isEnabled;
        AutostartStatusText.Text = msg;
        _state.Settings.Autostart = isEnabled;
        _state.SaveSettings();
    }

    private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = "確認中…";
        var (hasUpdate, release, msg) = await NetworkDataService.Instance.CheckForUpdateAsync();
        UpdateStatusText.Text = msg;
        _latestReleaseUrl = release?.Url;
        OpenReleaseBtn.Visibility = (hasUpdate || release is not null) ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnOpenReleaseClick(object sender, RoutedEventArgs e)
    {
        string target = !string.IsNullOrEmpty(_latestReleaseUrl)
            ? _latestReleaseUrl
            : $"https://github.com/{AppSettings.GitHubRepo}/releases";
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            await Launcher.LaunchUriAsync(uri);
        }
    }

    private void OnBrightnessChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        int val = (int)Math.Round(e.NewValue);
        BrightnessLabelText.Text = $"画面の明るさ（減光オーバーレイ）: {val} / 24";
        _state.Settings.Brightness = val;
        _state.SaveSettings();
    }

    private void OnPage2SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _state.Settings;
        s.ClockAnalog = ClockAnalogCheck.IsChecked ?? false;
        s.StarLabels = StarLabelsCheck.IsChecked ?? true;
        s.StarLines = StarLinesCheck.IsChecked ?? true;
        s.StarSatellites = StarSatellitesCheck.IsChecked ?? true;
        s.StarAircraft = StarAircraftCheck.IsChecked ?? false;
        s.SwitchBotEnabled = SwitchBotCheck.IsChecked ?? false;
        s.GoogleCalendarEnabled = GcalCheck.IsChecked ?? false;
        s.GoogleCalendarRecurring = GcalRecurringCheck.IsChecked ?? true;
        s.GoogleCalendarDots = GcalDotsCheck.IsChecked ?? true;
        _state.SaveSettings();
    }

    private void OnSaveSwitchBotClick(object sender, RoutedEventArgs e)
    {
        string token = SbTokenBox.Password.Trim();
        string secret = SbSecretBox.Password.Trim();
        if (!string.IsNullOrEmpty(token) || !string.IsNullOrEmpty(secret))
        {
            SecretVaultService.Instance.SaveSwitchBotCredentials(token, secret);
            SbTokenBox.Password = string.Empty;
            SbSecretBox.Password = string.Empty;
        }

        var devices = new List<SwitchBotDeviceEntry>();
        foreach (var line in SbDevicesBox.Text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',', 2);
            string id = parts[0].Trim();
            if (string.IsNullOrEmpty(id)) continue;
            string label = parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1].Trim() : "気温";
            devices.Add(new SwitchBotDeviceEntry { Id = id, Label = label });
        }
        _state.Settings.SwitchBotDevices = devices;
        string homeId = SbHomeDeviceBox.Text.Trim();
        _state.Settings.SwitchBotHomeDeviceId = string.IsNullOrEmpty(homeId) ? null : homeId;
        _state.SaveSettings();
        SbStatusText.Text = "SwitchBot 設定を保存しました（認証情報は PasswordVault に保存）。";
    }

    private void OnSaveCalendarClick(object sender, RoutedEventArgs e)
    {
        string label = string.IsNullOrWhiteSpace(GcalLabelBox.Text) ? "カレンダー" : GcalLabelBox.Text.Trim();
        string url = GcalUrlBox.Password.Trim();
        const string key = "primary";
        if (!string.IsNullOrEmpty(url))
        {
            SecretVaultService.Instance.SaveCalendarUrl(key, url);
            GcalUrlBox.Password = string.Empty;
        }
        _state.Settings.GoogleCalendars = new List<CalendarEntry> { new() { Key = key, Label = label } };
        _state.SaveSettings();
        GcalStatusText.Text = "カレンダー設定を保存しました（非公開 URL は PasswordVault に保存）。";
    }

    private void OnBatteryChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        HistoryChartRenderer.DrawBatteryChart(
            args.DrawingSession,
            (float)sender.ActualWidth,
            (float)sender.ActualHeight,
            _state.LoadBatteryHistory(),
            ThemePalette.Get(_state.IsDarkTheme));
    }

    private void OnTempChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        HistoryChartRenderer.DrawTemperatureChart(
            args.DrawingSession,
            (float)sender.ActualWidth,
            (float)sender.ActualHeight,
            _state.LoadTemperatureHistory(),
            ThemePalette.Get(_state.IsDarkTheme));
    }

    private async void OnRefreshAllClick(object sender, RoutedEventArgs e)
    {
        await _state.RefreshAllAsync(force: true);
        UpdateDeviceInfo();
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && cbi.Tag as string == tag)
            {
                combo.SelectedItem = cbi;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string? GetSelectedTag(ComboBox combo) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag as string;
}
