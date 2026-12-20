using System.Globalization;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Export;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace AstroFrame.App.Views;

public sealed partial class SettingsView : UserControl
{
    private const string AutoWeatherPresetTag = "__auto__";

    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1;
    private bool _loading;
    private string? _latestReleaseUrl;
    private string? _lastProfileListSignature;
    private IReadOnlyList<SwitchBotDiscoveredDevice> _discoveredSwitchBotDevices = Array.Empty<SwitchBotDiscoveredDevice>();

    public SettingsView()
    {
        InitializeComponent();
        PopulateWeatherAreaPresets();
        PopulateFontChoices();
        PopulateProfilesIfChanged(force: true);
        LoadValues();
    }

    public void Refresh()
    {
        _loading = true;
        try
        {
            PopulateProfilesIfChanged(force: false);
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

    private void PopulateFontChoices()
    {
        FontCombo.Items.Clear();
        foreach (var (key, label) in AppSettings.SupportedFonts)
        {
            FontCombo.Items.Add(new ComboBoxItem
            {
                Content = label,
                Tag = key,
                FontFamily = new FontFamily(key),
            });
        }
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

    private string BuildProfileListSignature() =>
        string.Join("|", _state.Settings.CustomLocations.Select(c => $"{c.Id}:{c.Label}:{c.WeatherPresetId}"));

    /// <summary>
    /// 地点一覧の構成が変化したときのみ ComboBox.Items を再構築する。
    /// 通常の地点選択・データ更新のたびに Items.Clear() すると WinUI の選択状態更新と衝突しクラッシュする。
    /// </summary>
    private void PopulateProfilesIfChanged(bool force)
    {
        string sig = BuildProfileListSignature();
        if (!force && sig == _lastProfileListSignature && ProfileCombo.Items.Count > 0)
        {
            return;
        }
        _lastProfileListSignature = sig;

        ProfileCombo.IsDropDownOpen = false;
        ProfileCombo.SelectedIndex = -1;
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
        SelectByTag(FontCombo, s.FontFamily);

        RedModeCheck.IsChecked = s.RedMode;
        StartFullScreenCheck.IsChecked = s.StartFullScreen;
        AutoSwitchCheck.IsChecked = s.AutoSwitch;

        ClockAnalogCheck.IsChecked = s.ClockAnalog;
        ShowExportButtonsCheck.IsChecked = s.ShowExportButtons;
        SelectByTag(ExportFormatCombo, s.ExportFormat);

        StarLinesCheck.IsChecked = s.StarLines;
        StarConstellationNamesCheck.IsChecked = s.StarConstellationNames;
        StarNamesCheck.IsChecked = s.StarNames;
        StarShowPlanetsCheck.IsChecked = s.StarShowPlanets;
        StarPlanetNamesCheck.IsChecked = s.StarPlanetNames;
        StarSatellitesCheck.IsChecked = s.StarSatellites;
        StarSatelliteNamesCheck.IsChecked = s.StarSatelliteNames;
        StarAircraftCheck.IsChecked = s.StarAircraft;
        StarAircraftNamesCheck.IsChecked = s.StarAircraftNames;
        StarShowIssCheck.IsChecked = s.StarShowIss;
        StarShowEclipticCheck.IsChecked = s.StarShowEcliptic;
        StarShowGridCheck.IsChecked = s.StarShowGrid;

        SwitchBotCheck.IsChecked = s.SwitchBotEnabled;
        SbDevicesBox.Text = string.Join("\n", s.SwitchBotDevices.Select(d => $"{d.Id},{d.Label}"));
        SbHomeDeviceBox.Text = s.SwitchBotHomeDeviceId ?? string.Empty;

        GcalCheck.IsChecked = s.GoogleCalendarEnabled;
        GcalRecurringCheck.IsChecked = s.GoogleCalendarRecurring;
        GcalDotsCheck.IsChecked = s.GoogleCalendarDots;
        RebuildCalendarList();

        SelectOrAddIntervalOption(WeatherIntervalCombo, s.WeatherRefreshIntervalMinutes);
        SelectOrAddIntervalOption(SatelliteIntervalCombo, s.SatelliteRefreshIntervalMinutes);
        SelectOrAddIntervalOption(AircraftIntervalCombo, s.AircraftRefreshIntervalMinutes);
        SelectOrAddIntervalOption(SwitchBotIntervalCombo, s.SwitchBotRefreshIntervalMinutes);
        SelectOrAddIntervalOption(CalendarIntervalCombo, s.CalendarRefreshIntervalMinutes);
        TempHistoryTitleText.Text = $"SwitchBot 気温履歴（直近7日間・{s.SwitchBotRefreshIntervalMinutes}分ごとに記録）";
    }

    private void RebuildCalendarList()
    {
        GcalListPanel.Children.Clear();
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var lineBrush = new SolidColorBrush(palette.Line);

        if (_state.Settings.GoogleCalendars.Count == 0)
        {
            GcalListPanel.Children.Add(new TextBlock
            {
                Text = "登録されているカレンダーはありません。",
                FontSize = 12,
                Foreground = subBrush,
                IsTextSelectionEnabled = true,
            });
            return;
        }

        foreach (var entry in _state.Settings.GoogleCalendars)
        {
            bool hasUrl = !string.IsNullOrWhiteSpace(SecretVaultService.Instance.GetCalendarUrl(entry.Key));
            string stateText = hasUrl ? "このPCに保存済み" : "URL 未登録";

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

            var nameTb = new TextBlock
            {
                Text = entry.Label,
                FontSize = 14,
                Foreground = fgBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsTextSelectionEnabled = true,
            };
            var statusTb = new TextBlock
            {
                Text = stateText,
                FontSize = 12,
                Foreground = subBrush,
                VerticalAlignment = VerticalAlignment.Center,
                IsTextSelectionEnabled = true,
            };
            var delBtn = new Button
            {
                Content = "削除",
                Tag = entry.Key,
                FontSize = 12,
                Padding = new Thickness(10, 4, 10, 4),
            };
            if (_state.IsRedMode)
            {
                delBtn.Foreground = fgBrush;
                delBtn.Background = surfaceBrush;
                delBtn.BorderBrush = lineBrush;
            }
            delBtn.Click += OnDeleteCalendarClick;

            Grid.SetColumn(nameTb, 0);
            Grid.SetColumn(statusTb, 1);
            Grid.SetColumn(delBtn, 2);
            row.Children.Add(nameTb);
            row.Children.Add(statusTb);
            row.Children.Add(delBtn);
            GcalListPanel.Children.Add(row);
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

        DeviceInfoDivider.Background = lineBrush;

        foreach (var rule in new[] { HelpRule1, HelpRule2, HelpRule3, HelpRule4, HelpRule5, HelpRule6, HelpRule7 })
        {
            rule.Background = lineBrush;
        }

        var tabButtons = new (Button Btn, int Index)[]
        {
            (Tab1Btn, 1),
            (Tab2Btn, 2),
            (Tab3Btn, 3),
            (Tab4Btn, 4),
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
            CustomWeatherAreaCombo, GetCurrentLocationBtn, AddCustomLocationBtn, HomeContentCombo, PhotoDirBox, SavePhotoDirBtn,
            PhotoIntervalCombo, ThemeCombo, FontCombo, RedModeCheck, StartFullScreenCheck, AutoSwitchCheck,
            AutostartCheck, ExportBackupBtn, ImportBackupBtn, CheckUpdateBtn, OpenReleaseBtn, ClockAnalogCheck, ShowExportButtonsCheck,
            ExportFormatCombo, StarLinesCheck, StarConstellationNamesCheck, StarNamesCheck,
            StarShowPlanetsCheck, StarPlanetNamesCheck, StarSatellitesCheck, StarSatelliteNamesCheck,
            StarAircraftCheck, StarAircraftNamesCheck, StarShowIssCheck, StarShowEclipticCheck,
            StarShowGridCheck, SwitchBotCheck, SbTokenBox, SbSecretBox, FetchSbDevicesBtn,
            ApplySbDevicesBtn, SbDevicesBox, SbHomeDeviceBox, SaveSbBtn, OpenTempHistoryBtn,
            GcalCheck, GcalRecurringCheck, GcalDotsCheck, GcalLabelBox, GcalUrlBox, AddGcalBtn,
            WeatherIntervalCombo, SatelliteIntervalCombo, AircraftIntervalCombo,
            SwitchBotIntervalCombo, CalendarIntervalCombo, RefreshAllBtn,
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

        RebuildCalendarList();
        RebuildDiscoveredSwitchBotList();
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
    }

    private void UpdateTabVisibility()
    {
        Page1Panel.Visibility = _tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2Panel.Visibility = _tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        Page3Panel.Visibility = _tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        Page4Panel.Visibility = _tab == 4 ? Visibility.Visible : Visibility.Collapsed;

        ApplyPalette();
        if (_tab == 3) TempHistoryCanvas.Invalidate();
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
        if (string.IsNullOrEmpty(id)) return;
        if (string.Equals(id, _state.Settings.ProfileId, StringComparison.OrdinalIgnoreCase)) return;

        _state.SwitchProfile(id);
        UpdateSelectedLocationInfo();
    }

    private async void OnGetCurrentLocationClick(object sender, RoutedEventArgs e)
    {
        GetCurrentLocationBtn.IsEnabled = false;
        CustomLocationStatusText.Text = "現在地を取得中…";
        try
        {
            var result = await GeolocationService.GetCurrentLocationAsync();
            if (!result.Success)
            {
                CustomLocationStatusText.Text = result.ErrorMessage ?? "現在地の取得に失敗しました。";
                return;
            }

            CustomLatBox.Text = result.Latitude.ToString("F4", CultureInfo.InvariantCulture);
            CustomLonBox.Text = result.Longitude.ToString("F4", CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(CustomNameBox.Text))
            {
                CustomNameBox.Text = "現在地";
            }

            var nearest = LocationProfile.FindNearestPreset(result.Latitude, result.Longitude);
            string accuracyNote = result.AccuracyMeters.HasValue
                ? $" / 誤差目安 約{result.AccuracyMeters.Value:F0}m"
                : string.Empty;
            CustomLocationStatusText.Text =
                $"現在地を取得しました（北緯 {result.Latitude:F4}° / 東経 {result.Longitude:F4}°{accuracyNote}、最寄り予報区: {nearest.AreaLabel}）。必要に応じて地点名を編集し、「地点を追加して選択」を押してください。";
        }
        finally
        {
            GetCurrentLocationBtn.IsEnabled = true;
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
            _state.SwitchProfile(entry.Id);
            PopulateProfilesIfChanged(force: true);
            SelectByTag(ProfileCombo, _state.Settings.ProfileId);
        }
        finally
        {
            _loading = false;
        }
        UpdateSelectedLocationInfo();
    }

    private void OnDeleteCustomLocationClick(object sender, RoutedEventArgs e)
    {
        string currentId = _state.Settings.ProfileId;
        if (LocationProfile.IsPresetId(currentId)) return;

        int removed = _state.Settings.CustomLocations.RemoveAll(c =>
            string.Equals(c.Id, currentId, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return;

        CustomLocationStatusText.Text = "選択していたカスタム地点を削除しました。";

        _loading = true;
        try
        {
            _state.SwitchProfile("wakayama");
            PopulateProfilesIfChanged(force: true);
            SelectByTag(ProfileCombo, _state.Settings.ProfileId);
        }
        finally
        {
            _loading = false;
        }
        UpdateSelectedLocationInfo();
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
        s.FontFamily = GetSelectedTag(FontCombo) ?? AppSettings.DefaultFontFamily;
        s.RedMode = RedModeCheck.IsChecked ?? false;
        s.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        s.AutoSwitch = AutoSwitchCheck.IsChecked ?? false;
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

    private async void OnExportBackupClick(object sender, RoutedEventArgs e)
    {
        ExportBackupBtn.IsEnabled = false;
        try
        {
            var storage = StorageService.Instance;
            string json = AppDataBackup.Serialize(
                _state.Settings,
                storage.ReadText("temperature_history.csv"),
                storage.ReadText("battery_history.csv"));

            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = $"astroframe_backup_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
            };
            picker.FileTypeChoices.Add("JSON ファイル", new List<string> { ".json" });

            if (MainWindow.MainWindowHandle != nint.Zero)
            {
                InitializeWithWindow.Initialize(picker, MainWindow.MainWindowHandle);
            }

            StorageFile? file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                BackupStatusText.Text = "エクスポートをキャンセルしました。";
                return;
            }

            await FileIO.WriteTextAsync(file, json, Windows.Storage.Streams.UnicodeEncoding.Utf8);
            BackupStatusText.Text = $"設定と履歴を「{file.Name}」へエクスポートしました（認証情報は含まれていません）。";
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[バックアップエクスポート失敗] {ex}");
            BackupStatusText.Text = "エクスポートに失敗しました。保存先の権限や空き容量を確認してください。";
        }
        finally
        {
            ExportBackupBtn.IsEnabled = true;
        }
    }

    private async void OnImportBackupClick(object sender, RoutedEventArgs e)
    {
        ImportBackupBtn.IsEnabled = false;
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            };
            picker.FileTypeFilter.Add(".json");

            if (MainWindow.MainWindowHandle != nint.Zero)
            {
                InitializeWithWindow.Initialize(picker, MainWindow.MainWindowHandle);
            }

            StorageFile? file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                BackupStatusText.Text = "インポートをキャンセルしました。";
                return;
            }

            string json = await FileIO.ReadTextAsync(file, Windows.Storage.Streams.UnicodeEncoding.Utf8);
            if (!AppDataBackup.TryDeserialize(json, out var backup, out string? error) || backup is null)
            {
                BackupStatusText.Text = $"インポートできませんでした（既存データは保持）: {error ?? "形式が不正です。"}";
                return;
            }

            var (success, importError) = _state.ImportBackup(backup);
            if (!success)
            {
                BackupStatusText.Text = importError ?? "インポートに失敗しました。既存データは変更されていません。";
                return;
            }

            _loading = true;
            try
            {
                PopulateProfilesIfChanged(force: true);
                LoadValuesCore();
            }
            finally
            {
                _loading = false;
            }
            ApplyPalette();
            TempHistoryCanvas.Invalidate();
            BackupStatusText.Text =
                $"「{file.Name}」から設定と履歴を復元しました（気温履歴 {backup.TemperatureSampleCount}件／電池履歴 {backup.BatterySampleCount}件）。※認証情報・非公開URLはバックアップ対象外です。";
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[バックアップインポート失敗] {ex}");
            BackupStatusText.Text = "インポートに失敗しました（既存データは保持）。ファイル形式を確認してください。";
        }
        finally
        {
            ImportBackupBtn.IsEnabled = true;
        }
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

    private void OnPage2SettingChanged(object sender, RoutedEventArgs e) => SavePage2Settings();

    private void OnExportFormatChanged(object sender, SelectionChangedEventArgs e) => SavePage2Settings();

    private void SavePage2Settings()
    {
        if (_loading) return;
        var s = _state.Settings;
        s.ClockAnalog = ClockAnalogCheck.IsChecked ?? false;
        s.ShowExportButtons = ShowExportButtonsCheck.IsChecked ?? true;
        s.ExportFormat = GetSelectedTag(ExportFormatCombo) ?? "png";

        s.StarLines = StarLinesCheck.IsChecked ?? true;
        s.StarConstellationNames = StarConstellationNamesCheck.IsChecked ?? true;
        s.StarNames = StarNamesCheck.IsChecked ?? true;
        s.StarShowPlanets = StarShowPlanetsCheck.IsChecked ?? true;
        s.StarPlanetNames = StarPlanetNamesCheck.IsChecked ?? true;
        s.StarSatellites = StarSatellitesCheck.IsChecked ?? true;
        s.StarSatelliteNames = StarSatelliteNamesCheck.IsChecked ?? true;
        s.StarAircraft = StarAircraftCheck.IsChecked ?? false;
        s.StarAircraftNames = StarAircraftNamesCheck.IsChecked ?? true;
        s.StarShowIss = StarShowIssCheck.IsChecked ?? true;
        s.StarShowEcliptic = StarShowEclipticCheck.IsChecked ?? true;
        s.StarShowGrid = StarShowGridCheck.IsChecked ?? true;

        s.SwitchBotEnabled = SwitchBotCheck.IsChecked ?? false;
        s.GoogleCalendarEnabled = GcalCheck.IsChecked ?? false;
        s.GoogleCalendarRecurring = GcalRecurringCheck.IsChecked ?? true;
        s.GoogleCalendarDots = GcalDotsCheck.IsChecked ?? true;
        _state.SaveSettings();
    }

    private void OnRefreshIntervalChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var s = _state.Settings;
        if (int.TryParse(GetSelectedTag(WeatherIntervalCombo), out int wMin))
        {
            s.WeatherRefreshIntervalMinutes = wMin;
        }
        if (int.TryParse(GetSelectedTag(SatelliteIntervalCombo), out int satMin))
        {
            s.SatelliteRefreshIntervalMinutes = satMin;
        }
        if (int.TryParse(GetSelectedTag(AircraftIntervalCombo), out int acMin))
        {
            s.AircraftRefreshIntervalMinutes = acMin;
        }
        if (int.TryParse(GetSelectedTag(SwitchBotIntervalCombo), out int sbMin))
        {
            s.SwitchBotRefreshIntervalMinutes = sbMin;
        }
        if (int.TryParse(GetSelectedTag(CalendarIntervalCombo), out int calMin))
        {
            s.CalendarRefreshIntervalMinutes = calMin;
        }
        _state.SaveSettings();
        TempHistoryTitleText.Text = $"SwitchBot 気温履歴（直近7日間・{s.SwitchBotRefreshIntervalMinutes}分ごとに記録）";
    }

    private async void OnFetchSwitchBotDevicesClick(object sender, RoutedEventArgs e)
    {
        var (savedToken, savedSecret) = SecretVaultService.Instance.GetSwitchBotCredentials();
        string inputToken = SbTokenBox.Password.Trim();
        string inputSecret = SbSecretBox.Password.Trim();
        string token = !string.IsNullOrEmpty(inputToken) ? inputToken : (savedToken ?? string.Empty);
        string secret = !string.IsNullOrEmpty(inputSecret) ? inputSecret : (savedSecret ?? string.Empty);

        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(secret))
        {
            SbStatusText.Text = "トークンとシークレットを登録または入力してから取得してください。";
            return;
        }

        FetchSbDevicesBtn.IsEnabled = false;
        SbStatusText.Text = "デバイス一覧を取得中…";
        try
        {
            var (devices, error) = await NetworkDataService.Instance.FetchSwitchBotDevicesAsync(token, secret);
            if (error is not null)
            {
                SbStatusText.Text = $"デバイス一覧の取得に失敗しました: {error}";
                return;
            }
            if (devices.Count == 0)
            {
                _discoveredSwitchBotDevices = Array.Empty<SwitchBotDiscoveredDevice>();
                SbDiscoveredListPanel.Children.Clear();
                SbDiscoveredPanel.Visibility = Visibility.Collapsed;
                SbStatusText.Text = "デバイスが見つかりませんでした。";
                return;
            }

            _discoveredSwitchBotDevices = devices;
            RebuildDiscoveredSwitchBotList();
            SbDiscoveredPanel.Visibility = Visibility.Visible;
            int tempCount = devices.Count(d => d.IsTemperatureCapable);
            SbStatusText.Text = $"{devices.Count} 件のデバイスを取得しました（うち温湿度候補 {tempCount} 件）。反映するデバイスを選択してください。";
        }
        finally
        {
            FetchSbDevicesBtn.IsEnabled = true;
        }
    }

    private void RebuildDiscoveredSwitchBotList()
    {
        SbDiscoveredListPanel.Children.Clear();
        if (_discoveredSwitchBotDevices.Count == 0) return;

        var existingIds = _state.Settings.SwitchBotDevices
            .Select(d => d.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var lineBrush = new SolidColorBrush(palette.Line);

        foreach (var dev in _discoveredSwitchBotDevices)
        {
            string kindNote = dev.IsTemperatureCapable ? $"{dev.DeviceType}・温湿度候補" : dev.DeviceType;
            var cb = new CheckBox
            {
                Content = $"{dev.DeviceName}（{kindNote} / {dev.DeviceId}）",
                Tag = dev,
                IsChecked = existingIds.Contains(dev.DeviceId) || (existingIds.Count == 0 && dev.IsTemperatureCapable),
            };
            if (_state.IsRedMode)
            {
                cb.Foreground = fgBrush;
                cb.Background = surfaceBrush;
                cb.BorderBrush = lineBrush;
            }
            SbDiscoveredListPanel.Children.Add(cb);
        }
    }

    private void OnApplySwitchBotDevicesClick(object sender, RoutedEventArgs e)
    {
        var selected = new List<SwitchBotDeviceEntry>();
        foreach (var child in SbDiscoveredListPanel.Children)
        {
            if (child is CheckBox cb && cb.IsChecked == true && cb.Tag is SwitchBotDiscoveredDevice dev)
            {
                selected.Add(new SwitchBotDeviceEntry { Id = dev.DeviceId, Label = dev.DeviceName });
            }
        }

        if (selected.Count == 0)
        {
            SbStatusText.Text = "反映するデバイスを1台以上選択してください。";
            return;
        }

        string token = SbTokenBox.Password.Trim();
        string secret = SbSecretBox.Password.Trim();
        if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(secret))
        {
            SecretVaultService.Instance.SaveSwitchBotCredentials(token, secret);
            SbTokenBox.Password = string.Empty;
            SbSecretBox.Password = string.Empty;
        }

        SbDevicesBox.Text = string.Join("\n", selected.Select(d => $"{d.Id},{d.Label}"));
        _state.Settings.SwitchBotDevices = selected;
        string homeId = SbHomeDeviceBox.Text.Trim();
        _state.Settings.SwitchBotHomeDeviceId = string.IsNullOrEmpty(homeId) ? null : homeId;
        _state.SaveSettings();
        SbStatusText.Text = $"選択した {selected.Count} 台を設定へ反映しました。";

        if (_state.Settings.SwitchBotEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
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

    private void OnAddCalendarClick(object sender, RoutedEventArgs e)
    {
        string label = string.IsNullOrWhiteSpace(GcalLabelBox.Text) ? "カレンダー" : GcalLabelBox.Text.Trim();
        string rawSource = GcalUrlBox.Password.Trim();
        string? normalizedUrl = IcalParser.NormalizeCalendarSourceToUrl(rawSource);
        if (string.IsNullOrEmpty(normalizedUrl))
        {
            GcalStatusText.Text = "有効な iCal URL（https://...）または公開カレンダー ID（例: xxx@group.calendar.google.com）を入力してください。";
            return;
        }

        string key = $"cal_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        int seq = 1;
        while (_state.Settings.GoogleCalendars.Any(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase)))
        {
            seq++;
            key = $"cal_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{seq}";
        }

        bool saved = SecretVaultService.Instance.SaveCalendarUrl(key, normalizedUrl);
        if (!saved)
        {
            GcalStatusText.Text = "このPCへの URL 保存に失敗しました。";
            return;
        }

        _state.Settings.GoogleCalendars.Add(new CalendarEntry { Key = key, Label = label });
        GcalLabelBox.Text = string.Empty;
        GcalUrlBox.Password = string.Empty;
        _state.SaveSettings();
        RebuildCalendarList();
        GcalStatusText.Text = $"「{label}」を追加しました（このPCに保存）。";

        if (_state.Settings.GoogleCalendarEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnDeleteCalendarClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string key) return;

        var target = _state.Settings.GoogleCalendars.FirstOrDefault(c =>
            string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;

        _state.Settings.GoogleCalendars.Remove(target);
        SecretVaultService.Instance.RemoveCalendarUrl(target.Key);
        string safeKey = IcalParser.SanitizeCacheKey(target.Key);
        StorageService.Instance.DeleteFile($"gcal_{safeKey}.ics");
        StorageService.Instance.DeleteFile($"gcal_{safeKey}.time");

        _state.SaveSettings();
        RebuildCalendarList();
        GcalStatusText.Text = $"「{target.Label}」を削除しました。";

        if (_state.Settings.GoogleCalendarEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnTempChartDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (sender.ActualWidth <= 1 || sender.ActualHeight <= 1) return;
        HistoryChartRenderer.DrawTemperatureChart(
            args.DrawingSession,
            (float)sender.ActualWidth,
            (float)sender.ActualHeight,
            _state.LoadTemperatureHistory(),
            _state.GetPalette(),
            _state.Settings.FontFamily);
    }

    private async void OnRefreshAllClick(object sender, RoutedEventArgs e)
    {
        await _state.RefreshAllAsync(force: true);
        UpdateDeviceInfo();
    }

    private static void SelectOrAddIntervalOption(ComboBox combo, int minutes)
    {
        string tag = minutes.ToString(CultureInfo.InvariantCulture);
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }
        var customItem = new ComboBoxItem { Content = $"{minutes}分", Tag = tag };
        combo.Items.Add(customItem);
        combo.SelectedItem = customItem;
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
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
