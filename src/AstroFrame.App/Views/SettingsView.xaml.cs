using System.Globalization;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Models;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace AstroFrame.App.Views;

public sealed partial class SettingsView : UserControl
{
    private const string AutoWeatherPresetTag = "__auto__";

    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1;
    private bool _loading;
    private string? _latestReleaseUrl;

    public SettingsView()
    {
        InitializeComponent();
        PopulateWeatherAreaPresets();
        PopulateProfiles();
        LoadValues();
    }

    public void Refresh()
    {
        _loading = true;
        try
        {
            PopulateProfiles();
            LoadValuesCore();
        }
        finally
        {
            _loading = false;
        }
        ApplyPalette();
        UpdateDeviceInfo();
        UpdateTabVisibility();
        _ = UpdateAutostartStatusAsync();
    }

    private void PopulateWeatherAreaPresets()
    {
        CustomWeatherAreaCombo.Items.Clear();
        CustomWeatherAreaCombo.Items.Add(new ComboBoxItem
        {
            Content = "自動（緯度・経度から最寄りのプリセットを使用）",
            Tag = AutoWeatherPresetTag,
        });
        foreach (var p in LocationProfile.Defaults)
        {
            CustomWeatherAreaCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{p.Label}（{p.AreaLabel}）",
                Tag = p.Id,
            });
        }
        CustomWeatherAreaCombo.SelectedIndex = 0;
    }

    private void PopulateProfiles()
    {
        ProfileCombo.Items.Clear();
        foreach (var p in LocationProfile.Defaults)
        {
            ProfileCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{p.Label}（{p.AreaLabel}）",
                Tag = p.Id,
            });
        }
        foreach (var custom in _state.Settings.CustomLocations)
        {
            var resolved = LocationProfile.ToProfile(custom);
            string areaSource = string.IsNullOrWhiteSpace(custom.WeatherPresetId)
                ? $"最寄り:{resolved.AreaLabel}"
                : resolved.AreaLabel;
            ProfileCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{resolved.Label}（{areaSource}）",
                Tag = resolved.Id,
            });
        }
    }

    private void LoadValues()
    {
        _loading = true;
        try
        {
            LoadValuesCore();
        }
        finally
        {
            _loading = false;
        }
        _ = UpdateAutostartStatusAsync();
    }

    private void LoadValuesCore()
    {
        var s = _state.Settings;
        SelectByTag(ProfileCombo, s.ProfileId);
        UpdateSelectedLocationInfo();

        SelectByTag(HomeContentCombo, s.HomeContent);
        PhotoDirBox.Text = s.PhotoDirectory ?? string.Empty;
        SelectByTag(PhotoIntervalCombo, s.PhotoIntervalSeconds.ToString(CultureInfo.InvariantCulture));
        SelectByTag(ThemeCombo, s.Theme);

        RedModeCheck.IsChecked = s.RedMode;
        StartFullScreenCheck.IsChecked = s.StartFullScreen;
        AutoSwitchCheck.IsChecked = s.AutoSwitch;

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

    private void UpdateSelectedLocationInfo()
    {
        var p = _state.CurrentProfile;
        bool isCustom = !LocationProfile.IsPresetId(_state.Settings.ProfileId);
        DeleteCustomLocationBtn.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        string kind = isCustom ? "カスタム地点・予報区は流用" : "既定プリセット";
        SelectedLocationInfoText.Text = $"現在: {p.Label}（北緯 {p.Latitude:F2}° / 東経 {p.Longitude:F2}°）　天気予報区: {p.AreaLabel}　[{kind}]";
    }

    private void ApplyPalette()
    {
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var lineBrush = new SolidColorBrush(palette.Line);

        AddLocationBox.BorderBrush = lineBrush;
        AddLocationBox.Background = surfaceBrush;
        DeviceInfoBorder.BorderBrush = lineBrush;
        DeviceInfoBorder.Background = surfaceBrush;
        BatteryChartBorder.BorderBrush = lineBrush;
        BatteryChartBorder.Background = surfaceBrush;
        TempChartBorder.BorderBrush = lineBrush;
        TempChartBorder.Background = surfaceBrush;

        var tabButtons = new (Button Btn, int Index)[]
        {
            (Tab1Btn, 1),
            (Tab2Btn, 2),
            (Tab3Btn, 3),
            (Tab4Btn, 4),
            (Tab5Btn, 5),
        };
        foreach (var (btn, idx) in tabButtons)
        {
            bool active = idx == _tab;
            btn.Foreground = active ? fgBrush : subBrush;
            btn.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
        }

        var controlsToTint = new Control[]
        {
            ProfileCombo, DeleteCustomLocationBtn, CustomNameBox, CustomLatBox, CustomLonBox,
            CustomWeatherAreaCombo, AddCustomLocationBtn, HomeContentCombo, PhotoDirBox, SavePhotoDirBtn,
            PhotoIntervalCombo, ThemeCombo, RedModeCheck, StartFullScreenCheck, AutoSwitchCheck,
            AutostartCheck, CheckUpdateBtn, OpenReleaseBtn, ClockAnalogCheck, StarLabelsCheck,
            StarLinesCheck, StarSatellitesCheck, StarAircraftCheck, SwitchBotCheck, SbTokenBox,
            SbSecretBox, SbDevicesBox, SbHomeDeviceBox, SaveSbBtn, OpenTempHistoryBtn, GcalCheck,
            GcalRecurringCheck, GcalDotsCheck, GcalLabelBox, GcalUrlBox, SaveGcalBtn,
            OpenBatteryHistoryBtn, RefreshAllBtn,
        };

        foreach (var ctrl in controlsToTint)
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
    }

    private async Task UpdateAutostartStatusAsync()
    {
        var (enabled, text) = await StartupTaskService.GetStateAsync();
        _loading = true;
        try
        {
            AutostartCheck.IsChecked = enabled;
        }
        finally
        {
            _loading = false;
        }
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

        ApplyPalette();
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
            UpdateSelectedLocationInfo();
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnAddCustomLocationClick(object sender, RoutedEventArgs e)
    {
        string name = CustomNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            CustomLocationStatusText.Text = "名称を入力してください。";
            return;
        }

        if (!double.TryParse(CustomLatBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
            && !double.TryParse(CustomLatBox.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out lat))
        {
            CustomLocationStatusText.Text = "緯度は数値（-90〜90）で入力してください。";
            return;
        }
        if (!double.TryParse(CustomLonBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)
            && !double.TryParse(CustomLonBox.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out lon))
        {
            CustomLocationStatusText.Text = "経度は数値（-180〜180）で入力してください。";
            return;
        }
        if (lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            CustomLocationStatusText.Text = "緯度は -90〜90、経度は -180〜180 の範囲で入力してください。";
            return;
        }

        string? presetTag = GetSelectedTag(CustomWeatherAreaCombo);
        string? weatherPresetId = presetTag == AutoWeatherPresetTag || string.IsNullOrWhiteSpace(presetTag)
            ? null
            : presetTag;

        string id = $"custom_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        int seq = 1;
        while (_state.Settings.CustomLocations.Any(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            seq++;
            id = $"custom_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{seq}";
        }

        var entry = new CustomLocationEntry
        {
            Id = id,
            Label = name,
            Latitude = lat,
            Longitude = lon,
            WeatherPresetId = weatherPresetId,
        };
        _state.Settings.CustomLocations.Add(entry);
        _state.Settings.ProfileId = entry.Id;
        _state.SaveSettings();

        var resolved = LocationProfile.ToProfile(entry);
        string areaNote = weatherPresetId is null
            ? $"最寄りの「{resolved.AreaLabel}」を流用"
            : $"「{resolved.AreaLabel}」を使用";
        CustomLocationStatusText.Text = $"「{entry.Label}」を追加しました（予報区: {areaNote}）。";

        CustomNameBox.Text = string.Empty;
        CustomLatBox.Text = string.Empty;
        CustomLonBox.Text = string.Empty;
        CustomWeatherAreaCombo.SelectedIndex = 0;

        _loading = true;
        try
        {
            PopulateProfiles();
            SelectByTag(ProfileCombo, _state.Settings.ProfileId);
        }
        finally
        {
            _loading = false;
        }
        UpdateSelectedLocationInfo();
        _ = _state.RefreshAllAsync(force: true);
    }

    private void OnDeleteCustomLocationClick(object sender, RoutedEventArgs e)
    {
        string currentId = _state.Settings.ProfileId;
        if (LocationProfile.IsPresetId(currentId)) return;

        int removed = _state.Settings.CustomLocations.RemoveAll(c =>
            string.Equals(c.Id, currentId, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return;

        _state.Settings.ProfileId = "wakayama";
        _state.SaveSettings();
        CustomLocationStatusText.Text = "選択していたカスタム地点を削除しました。";

        _loading = true;
        try
        {
            PopulateProfiles();
            SelectByTag(ProfileCombo, _state.Settings.ProfileId);
        }
        finally
        {
            _loading = false;
        }
        UpdateSelectedLocationInfo();
        _ = _state.RefreshAllAsync(force: true);
    }

    private void OnBasicCheckClick(object sender, RoutedEventArgs e) => SaveBasicSettings();

    private void OnBasicComboChanged(object sender, SelectionChangedEventArgs e) => SaveBasicSettings();

    private void SaveBasicSettings()
    {
        if (_loading) return;
        var s = _state.Settings;
        s.HomeContent = GetSelectedTag(HomeContentCombo) ?? "photo";
        if (int.TryParse(GetSelectedTag(PhotoIntervalCombo), out int interval))
        {
            s.PhotoIntervalSeconds = interval;
        }
        s.Theme = GetSelectedTag(ThemeCombo) ?? "auto";
        s.RedMode = RedModeCheck.IsChecked ?? false;
        s.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        s.AutoSwitch = AutoSwitchCheck.IsChecked ?? true;
        _state.SaveSettings();
        ApplyPalette();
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
        if (_loading) return;
        bool want = AutostartCheck.IsChecked ?? false;
        var (_, isEnabled, msg) = await StartupTaskService.SetEnabledAsync(want);
        _loading = true;
        try
        {
            AutostartCheck.IsChecked = isEnabled;
        }
        finally
        {
            _loading = false;
        }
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
        SbStatusText.Text = "SwitchBot 設定を保存しました（認証情報はこのPCに保存）。";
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
        GcalStatusText.Text = "カレンダー設定を保存しました（非公開 URL はこのPCに保存）。";
    }

    private void OnBatteryChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        HistoryChartRenderer.DrawBatteryChart(
            args.DrawingSession,
            (float)sender.ActualWidth,
            (float)sender.ActualHeight,
            _state.LoadBatteryHistory(),
            _state.GetPalette());
    }

    private void OnTempChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        HistoryChartRenderer.DrawTemperatureChart(
            args.DrawingSession,
            (float)sender.ActualWidth,
            (float)sender.ActualHeight,
            _state.LoadTemperatureHistory(),
            _state.GetPalette());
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
