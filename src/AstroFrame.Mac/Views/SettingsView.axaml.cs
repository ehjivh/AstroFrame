using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Export;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Services;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Views;

public partial class SettingsView : UserControl
{
    private const string AutoWeatherPresetTag = "__auto__";
    private const string Class10TagPrefix = "c10:";

    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1; // 1=基本設定, 2=地点, 3=表示・連携, 4=気温履歴, 5=ヘルプ
    private bool _isUpdatingUi;
    private string? _lastProfileListSignature;
    private string? _lastWeatherAreaQuery;
    private string? _lastMunicipalitySignature;
    private string? _lastTempAreaSignature;
    private string? _editingCustomLocationId;
    private IReadOnlyList<SwitchBotDiscoveredDevice> _discoveredSwitchBotDevices = Array.Empty<SwitchBotDiscoveredDevice>();

    public SettingsView()
    {
        InitializeComponent();
        InitializeFonts();
        PopulateCustomWeatherAreaChoices(query: null, selectedTag: AutoWeatherPresetTag);
        PopulateProfilesIfChanged(force: true);
        PopulateWeatherAreaListIfChanged(force: true);
    }

    public void OpenHelpTab()
    {
        _tab = 5;
        UpdateTabVisibility();
        ApplyPalette();
    }

    private void InitializeFonts()
    {
        FontCombo.Items.Clear();
        foreach (var (key, label) in MacFontCatalog.SupportedFonts)
        {
            FontCombo.Items.Add(new ComboBoxItem
            {
                Content = label,
                Tag = key,
                FontFamily = OperatingSystem.IsMacOS() ? new FontFamily(key) : FontFamily.Default,
            });
        }
    }

    public void Refresh()
    {
        _isUpdatingUi = true;
        try
        {
            PopulateProfilesIfChanged(force: false);
            var s = _state.Settings;
            SelectComboByTag(ProfileCombo, s.ProfileId);
            SelectComboByTag(LocProfileCombo, s.ProfileId);
            PopulateWeatherAreaListIfChanged(force: false);
            PopulateMunicipalitiesIfChanged(force: false);
            PopulateTempAreasIfChanged(force: false);
            UpdateSelectedLocationInfo();

            SelectComboByTag(HomeContentCombo, s.HomeContent);
            PhotoDirBox.Text = s.PhotoDirectory ?? string.Empty;
            SelectComboByTag(PhotoIntervalCombo, s.PhotoIntervalSeconds.ToString(CultureInfo.InvariantCulture));
            PhotoPausedCheck.IsChecked = s.PhotoPaused;

            SelectComboByTag(ThemeCombo, s.Theme);
            SelectComboByTag(FontCombo, _state.CurrentFontFamilyName);
            RedModeCheck.IsChecked = s.RedMode;
            ClockAnalogCheck.IsChecked = s.ClockAnalog;
            ClockShowSecondsCheck.IsChecked = _state.ClockShowSeconds;
            StartFullScreenCheck.IsChecked = s.StartFullScreen;
            AutoSwitchCheck.IsChecked = s.AutoSwitch;

            AutostartCheck.IsChecked = _state.Autostart.IsEnabled();
            PreventSleepCheck.IsChecked = _state.PreventSleep;
            CheckUpdatesOnStartupCheck.IsChecked = _state.CheckUpdatesOnStartup;

            ShowExportButtonsCheck.IsChecked = s.ShowExportButtons;
            SelectComboByTag(ExportFormatCombo, s.ExportFormat);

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

            GcalCheck.IsChecked = s.GoogleCalendarEnabled;
            GcalRecurringCheck.IsChecked = s.GoogleCalendarRecurring;
            GcalDotsCheck.IsChecked = s.GoogleCalendarDots;

            SwitchBotCheck.IsChecked = s.SwitchBotEnabled;
            SbDevicesBox.Text = string.Join("\n", s.SwitchBotDevices.Select(d => $"{d.Id},{d.Label}"));
            SbHomeDeviceBox.Text = s.SwitchBotHomeDeviceId ?? string.Empty;

            SelectOrAddIntervalOption(WeatherIntervalCombo, s.WeatherRefreshIntervalMinutes);
            SelectOrAddIntervalOption(SatelliteIntervalCombo, s.SatelliteRefreshIntervalMinutes);
            SelectOrAddIntervalOption(AircraftIntervalCombo, s.AircraftRefreshIntervalMinutes);
            SelectOrAddIntervalOption(SwitchBotIntervalCombo, s.SwitchBotRefreshIntervalMinutes);
            SelectOrAddIntervalOption(CalendarIntervalCombo, s.CalendarRefreshIntervalMinutes);

            TempHistoryTitleText.Text = $"SwitchBot 気温履歴（直近7日間・{s.SwitchBotRefreshIntervalMinutes}分ごとに記録）";
            if (!string.IsNullOrEmpty(_state.UpdateStatusMessage))
            {
                UpdateStatusText.Text = _state.UpdateStatusMessage;
                OpenReleaseBtn.IsVisible = _state.HasUpdateAvailable || !string.IsNullOrWhiteSpace(_state.LatestReleaseUrl);
            }
        }
        finally
        {
            _isUpdatingUi = false;
        }

        UpdateTabVisibility();
        ApplyPalette();
        RebuildCalendarList();
        UpdateSwitchBotCredentialStatus();
        UpdatePhotoStatus();
        UpdateAutostartStatus();
        UpdatePreventSleepStatus();
        UpdateTempChart();
        UpdateDeviceInfo();
    }

    private void ApplyPalette()
    {
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var faintBrush = new SolidColorBrush(palette.Faint);
        var lineBrush = new SolidColorBrush(palette.Line);
        var surfaceBrush = new SolidColorBrush(palette.Surface);

        TabRule.Background = fgBrush;
        DividerRule.Background = lineBrush;
        DeviceRule.Background = lineBrush;

        foreach (var rule in new[]
        {
            RulePhoto, RuleTheme, RuleMacBehavior, RuleBackup, RuleUpdate,
            RuleLoc1, RuleLoc2, RuleStar, RuleGcal, RuleSb, RuleFreq,
            HelpRule1, HelpRule2, HelpRule3, HelpRule4, HelpRule5,
        })
        {
            rule.Background = lineBrush;
        }

        foreach (var (btn, idx) in new[] { (Tab1Btn, 1), (Tab2Btn, 2), (Tab3Btn, 3), (Tab4Btn, 4), (Tab5Btn, 5) })
        {
            bool active = idx == _tab;
            btn.Foreground = active ? fgBrush : subBrush;
            btn.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
        }

        foreach (var tb in new[]
        {
            LocationSectionText, PhotoSectionText, ThemeSectionText, MacBehaviorSectionText,
            BackupSectionText, UpdateSectionText,
            LocTabLocationHeader, CustomLocationFormTitle, AreaCatalogSectionText,
            ExportSectionText, StarSectionText, GcalSectionText, GcalListHeaderText, GcalAddHeaderText,
            SbSectionText, SbDiscoveredHeaderText, FreqSectionText,
            TempHistoryTitleText,
            HelpH1, HelpH2, HelpH3, HelpH4, HelpH5,
            DeviceHeaderText, DeviceInfoText,
        })
        {
            tb.Foreground = fgBrush;
        }

        foreach (var tb in new[]
        {
            SelectedLocationInfoText, LocationTabHintText, PhotoIntervalLabel, FontLabelText,
            AutostartStatusText, PreventSleepStatusText, BackupStatusText, BackupNoteText,
            UpdateStatusText, UpdateNoteText,
            LocSelectedInfoText, CustomNameLabel, CustomLatLabel, CustomLonLabel,
            CustomAreaLabel, CustomMunLabel, CustomLocationStatusText, LocationPermissionNoteText,
            WeatherAreaMatchCountText, MunicipalityLabelText, TempAreaLabelText, TempAreaNoteText,
            ExportFormatLabel, GcalStatusText, SbCredentialStateText, SbDevicesLabel,
            SbHomeDeviceLabel, SbStatusText, FreqNoteText,
            WeatherIntervalLabel, SatelliteIntervalLabel, AircraftIntervalLabel,
            SwitchBotIntervalLabel, CalendarIntervalLabel,
            HelpB1, HelpB2, HelpB3, HelpB4, HelpB5,
        })
        {
            tb.Foreground = subBrush;
        }

        ShortcutHintText.Foreground = faintBrush;

        foreach (var cb in new[]
        {
            PhotoPausedCheck, RedModeCheck, ClockAnalogCheck, ClockShowSecondsCheck,
            StartFullScreenCheck, AutoSwitchCheck, AutostartCheck, PreventSleepCheck,
            CheckUpdatesOnStartupCheck, ShowExportButtonsCheck,
            StarLinesCheck, StarConstellationNamesCheck, StarNamesCheck, StarShowPlanetsCheck,
            StarPlanetNamesCheck, StarSatellitesCheck, StarSatelliteNamesCheck, StarAircraftCheck,
            StarAircraftNamesCheck, StarShowIssCheck, StarShowEclipticCheck, StarShowGridCheck,
            GcalCheck, GcalRecurringCheck, GcalDotsCheck, SwitchBotCheck,
        })
        {
            cb.Foreground = fgBrush;
        }

        foreach (var btn in new[]
        {
            PickPhotoDirBtn, SavePhotoDirBtn, ClearPhotoDirBtn,
            ExportBackupBtn, ImportBackupBtn, CheckUpdateBtn, OpenReleaseBtn,
            EditCustomLocationBtn, DeleteCustomLocationBtn, GetCurrentLocationBtn,
            AddCustomLocationBtn, CancelEditCustomLocationBtn, ResetWeatherAreaBtn,
            AddGcalBtn, SaveSbCredsBtn, DeleteSbCredsBtn, FetchSbDevicesBtn,
            ApplySbDevicesBtn, SaveSbBtn, OpenTempHistoryBtn, RefreshAllBtn,
        })
        {
            btn.Foreground = fgBrush;
            btn.Background = surfaceBrush;
            btn.BorderBrush = lineBrush;
        }

        WeatherAreaListBox.BorderBrush = lineBrush;
    }

    private void UpdateTabVisibility()
    {
        Page1Panel.IsVisible = _tab == 1;
        Page2Panel.IsVisible = _tab == 2;
        Page3Panel.IsVisible = _tab == 3;
        Page4Panel.IsVisible = _tab == 4;
        Page5Panel.IsVisible = _tab == 5;
        if (_tab == 4)
        {
            UpdateTempChart();
        }
    }

    private void UpdateTempChart()
    {
        TempHistoryChart.Update(
            _state.LoadTemperatureHistory(),
            _state.Settings.SwitchBotDevices,
            _state.GetPalette(),
            _state.CurrentFontFamily);
    }

    private void UpdateAutostartStatus()
    {
        bool enabled = _state.Autostart.IsEnabled();
        AutostartStatusText.Text = enabled
            ? $"有効（{_state.Autostart.PlistPath}）"
            : "無効（~/Library/LaunchAgents/ に plist なし）";
    }

    private void UpdatePreventSleepStatus()
    {
        PreventSleepStatusText.Text = _state.Power.IsPreventingSleep
            ? "有効（caffeinate 実行中・アプリ終了時に自動解除）"
            : _state.PreventSleep
                ? "ON（macOS 以外または caffeinate 起動不可）"
                : "無効";
    }

    private void UpdateSwitchBotCredentialStatus()
    {
        var (hasToken, hasSecret) = _state.Keychain.HasSwitchBotCredentials();
        string tokenState = hasToken ? "登録済み" : "未登録";
        string secretState = hasSecret ? "登録済み" : "未登録";
        SbCredentialStateText.Text = $"キーチェーン状態: API トークン [{tokenState}] ／ API シークレット [{secretState}]（サービス名: {MacKeychainService.ServiceName}）";
    }

    private void UpdatePhotoStatus()
    {
        var palette = _state.GetPalette();
        string? dir = _state.Settings.PhotoDirectory;
        if (string.IsNullOrWhiteSpace(dir))
        {
            PhotoStatusText.Text = "写真フォルダ未指定です（ホーム左ペインは星図を表示します）。";
            PhotoStatusText.Foreground = new SolidColorBrush(palette.Subtext);
        }
        else if (_state.Photos.IsDirectoryMissing)
        {
            PhotoStatusText.Text = $"⚠ 指定されたフォルダが見つかりません（星図へフォールバック中）: {dir}";
            PhotoStatusText.Foreground = new SolidColorBrush(palette.StaleFg);
        }
        else if (_state.Photos.PhotoCount == 0)
        {
            PhotoStatusText.Text = "対応画像（jpg / jpeg / png / bmp / webp）が見つかりません（星図へフォールバック中）。";
            PhotoStatusText.Foreground = new SolidColorBrush(palette.StaleFg);
        }
        else
        {
            PhotoStatusText.Text = $"読み込み済み: {_state.Photos.PhotoCount} 枚（アプリ内へコピーしません）";
            PhotoStatusText.Foreground = new SolidColorBrush(palette.Subtext);
        }
    }

    private void UpdateDeviceInfo()
    {
        var currentProfile = _state.CurrentProfile;
        string appliedTheme = _state.IsRedMode
            ? "赤色表示モード"
            : (_state.IsDarkTheme ? "ダーク" : "ライト");

        string weatherState;
        if (_state.Weather?.ForecastFetchedAt is { } fetchedAt)
        {
            string stamp = fetchedAt.ToLocalTime().ToString("MM/dd HH:mm");
            weatherState = _state.Weather.IsStale ? $"前回値表示（取得 {stamp}）" : $"取得済み（{stamp}）";
        }
        else
        {
            weatherState = "未取得";
        }

        string powerSummary = MacPowerService.GetPowerStatusSummary();
        string sleepState = _state.Power.IsPreventingSleep ? "抑止中（caffeinate）" : "通常";
        string autostartState = _state.Autostart.IsEnabled() ? "有効（LaunchAgent）" : "無効";

        DeviceInfoText.Text =
            $"アプリバージョン: {AppSettings.CurrentVersion}（Mac フェーズ3）\n" +
            $"OS: {RuntimeInformation.OSDescription}\n" +
            $"アーキテクチャ: {RuntimeInformation.OSArchitecture}\n" +
            $".NET ランタイム: {RuntimeInformation.FrameworkDescription}\n" +
            $"電源状態: {powerSummary}\n" +
            $"スリープ抑止: {sleepState}\n" +
            $"ログイン時起動: {autostartState}\n" +
            $"選択中の地点: {currentProfile.Label}\n" +
            $"適用テーマ: {appliedTheme}\n" +
            $"適用フォント: {_state.CurrentFontFamilyName}\n" +
            $"天気データ: {weatherState}\n" +
            $"キーチェーン: {(_state.Keychain.IsSupported ? "利用可能" : "非対応環境")}\n" +
            $"データ・設定保存先:\n{_state.DataDirectoryPath}";
    }

    private string BuildProfileListSignature() =>
        string.Join("|", _state.Settings.CustomLocations.Select(c =>
            $"{c.Id}:{c.Label}:{c.WeatherPresetId}:{c.JmaClass10Code}:{c.MunicipalityCode}:{c.JmaTempArea}"))
        + "##"
        + string.Join("|", _state.Settings.WeatherAreaOverrides
            .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => $"{kv.Key}:{kv.Value.JmaClass10Code}:{kv.Value.MunicipalityCode}:{kv.Value.JmaTempArea}"));

    private void PopulateProfilesIfChanged(bool force)
    {
        string sig = BuildProfileListSignature();
        if (!force && sig == _lastProfileListSignature && ProfileCombo.Items.Count > 0 && LocProfileCombo.Items.Count > 0)
        {
            return;
        }
        _lastProfileListSignature = sig;

        var entries = new List<(string Content, string Tag)>();
        foreach (var p in LocationProfile.Defaults)
        {
            var resolvedPreset = _state.Settings.WeatherAreaOverrides.TryGetValue(p.Id, out var ov) && ov is not null
                ? LocationProfile.ApplyWeatherArea(p, ov.JmaClass10Code, ov.MunicipalityCode, ov.JmaTempArea)
                : p;
            entries.Add(($"{resolvedPreset.Label}（{resolvedPreset.AreaLabel}）", resolvedPreset.Id));
        }
        foreach (var custom in _state.Settings.CustomLocations)
        {
            var resolved = LocationProfile.ToProfile(custom);
            string areaSource = !string.IsNullOrWhiteSpace(custom.JmaClass10Code)
                ? resolved.AreaLabel
                : string.IsNullOrWhiteSpace(custom.WeatherPresetId)
                    ? $"最寄り:{resolved.AreaLabel}"
                    : resolved.AreaLabel;
            entries.Add(($"{resolved.Label}（{areaSource}）", resolved.Id));
        }

        foreach (var combo in new[] { ProfileCombo, LocProfileCombo })
        {
            combo.IsDropDownOpen = false;
            combo.SelectedIndex = -1;
            combo.Items.Clear();
            foreach (var (content, tag) in entries)
            {
                combo.Items.Add(new ComboBoxItem { Content = content, Tag = tag });
            }
        }
    }

    private void PopulateWeatherAreaListIfChanged(bool force)
    {
        string query = WeatherAreaSearchBox.Text ?? string.Empty;
        if (!force && string.Equals(query, _lastWeatherAreaQuery, StringComparison.Ordinal) && WeatherAreaListBox.Items.Count > 0)
        {
            SyncWeatherAreaSelection();
            return;
        }
        _lastWeatherAreaQuery = query;

        var matches = JmaAreaCatalog.Default.SearchClass10(query);
        WeatherAreaListBox.SelectedIndex = -1;
        WeatherAreaListBox.Items.Clear();
        foreach (var area in matches)
        {
            WeatherAreaListBox.Items.Add(new ListBoxItem
            {
                Content = JmaAreaCatalog.FormatClass10Display(area),
                Tag = area.Code,
            });
        }

        WeatherAreaMatchCountText.Text = string.IsNullOrWhiteSpace(query)
            ? $"全 {JmaAreaCatalog.Default.Class10Areas.Count} 件を表示中（{JmaAreaCatalog.SourceName}・{JmaAreaCatalog.FetchedDate} 取得・オフライン同梱）"
            : $"該当 {matches.Count} 件 / 全 {JmaAreaCatalog.Default.Class10Areas.Count} 件";

        SyncWeatherAreaSelection();
    }

    private void SyncWeatherAreaSelection()
    {
        string currentSubarea = _state.CurrentProfile.JmaSubarea;
        for (int i = 0; i < WeatherAreaListBox.Items.Count; i++)
        {
            if (WeatherAreaListBox.Items[i] is ListBoxItem item &&
                item.Tag is string code &&
                string.Equals(code, currentSubarea, StringComparison.Ordinal))
            {
                if (WeatherAreaListBox.SelectedIndex != i)
                {
                    WeatherAreaListBox.SelectedIndex = i;
                }
                return;
            }
        }
        WeatherAreaListBox.SelectedIndex = -1;
    }

    private void PopulateMunicipalitiesIfChanged(bool force)
    {
        var profile = _state.CurrentProfile;
        string query = MunicipalitySearchBox.Text ?? string.Empty;
        string sig = $"{profile.JmaSubarea}|{query}";

        if (!force && string.Equals(sig, _lastMunicipalitySignature, StringComparison.Ordinal) && MunicipalityCombo.Items.Count > 0)
        {
            SelectComboByTag(MunicipalityCombo, profile.MunicipalityCode);
            return;
        }
        _lastMunicipalitySignature = sig;

        var muns = JmaAreaCatalog.Default.SearchMunicipalities(query, profile.JmaSubarea);
        MunicipalityCombo.IsDropDownOpen = false;
        MunicipalityCombo.SelectedIndex = -1;
        MunicipalityCombo.Items.Clear();

        bool containsCurrent = false;
        foreach (var mun in muns)
        {
            if (string.Equals(mun.Code, profile.MunicipalityCode, StringComparison.Ordinal))
            {
                containsCurrent = true;
            }
            MunicipalityCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{mun.Name}（{mun.Code}）",
                Tag = mun.Code,
            });
        }
        if (!containsCurrent && !string.IsNullOrWhiteSpace(profile.MunicipalityCode))
        {
            MunicipalityCombo.Items.Insert(0, new ComboBoxItem
            {
                Content = $"{profile.Municipality}（{profile.MunicipalityCode}）",
                Tag = profile.MunicipalityCode,
            });
        }
        SelectComboByTag(MunicipalityCombo, profile.MunicipalityCode);
    }

    private void PopulateTempAreasIfChanged(bool force)
    {
        var profile = _state.CurrentProfile;
        var available = _state.GetAvailableTempAreasForCurrentOffice();
        string sig = $"{profile.JmaOffice}|{string.Join(",", available)}|{profile.JmaTempArea}";

        if (!force && string.Equals(sig, _lastTempAreaSignature, StringComparison.Ordinal) && TempAreaCombo.Items.Count > 0)
        {
            SelectTempAreaTag();
            return;
        }
        _lastTempAreaSignature = sig;

        TempAreaCombo.IsDropDownOpen = false;
        TempAreaCombo.SelectedIndex = -1;
        TempAreaCombo.Items.Clear();
        TempAreaCombo.Items.Add(new ComboBoxItem
        {
            Content = "代表地点（自動・予報JSONの先頭エリアを使用）",
            Tag = AutoWeatherPresetTag,
        });

        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in available)
        {
            if (string.IsNullOrWhiteSpace(name) || !added.Add(name)) continue;
            TempAreaCombo.Items.Add(new ComboBoxItem { Content = name, Tag = name });
        }
        if (!string.IsNullOrWhiteSpace(profile.JmaTempArea) && added.Add(profile.JmaTempArea))
        {
            TempAreaCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{profile.JmaTempArea}（現在の指定）",
                Tag = profile.JmaTempArea,
            });
        }

        SelectTempAreaTag();

        if (available.Count == 0)
        {
            TempAreaNoteText.Text = "※予報データ取得後に気温エリア一覧を選択できます（未取得時は代表地点を使用）。";
        }
        else if (available.Count == 1)
        {
            TempAreaNoteText.Text = $"この予報区の気温エリアは「{available[0]}」のみです。";
        }
        else
        {
            TempAreaNoteText.Text = $"予報JSON内の {available.Count} 地点から選択できます。未指定時は先頭の「{available[0]}」を使います。";
        }
    }

    private void SelectTempAreaTag()
    {
        string target = string.IsNullOrWhiteSpace(_state.CurrentProfile.JmaTempArea)
            ? AutoWeatherPresetTag
            : _state.CurrentProfile.JmaTempArea;
        SelectComboByTag(TempAreaCombo, target);
    }

    private void PopulateCustomWeatherAreaChoices(string? query, string? selectedTag)
    {
        string preserveTag = selectedTag ?? GetSelectedTag(CustomWeatherAreaCombo) ?? AutoWeatherPresetTag;
        var matches = JmaAreaCatalog.Default.SearchClass10(query);

        CustomWeatherAreaCombo.IsDropDownOpen = false;
        CustomWeatherAreaCombo.SelectedIndex = -1;
        CustomWeatherAreaCombo.Items.Clear();
        CustomWeatherAreaCombo.Items.Add(new ComboBoxItem
        {
            Content = "自動（緯度・経度から最寄りのプリセットを流用）",
            Tag = AutoWeatherPresetTag,
        });
        foreach (var area in matches)
        {
            CustomWeatherAreaCombo.Items.Add(new ComboBoxItem
            {
                Content = JmaAreaCatalog.FormatClass10Display(area),
                Tag = Class10TagPrefix + area.Code,
            });
        }

        if (preserveTag.StartsWith(Class10TagPrefix, StringComparison.Ordinal)
            && !matches.Any(a => string.Equals(Class10TagPrefix + a.Code, preserveTag, StringComparison.OrdinalIgnoreCase)))
        {
            var preserved = JmaAreaCatalog.Default.FindClass10(preserveTag[Class10TagPrefix.Length..]);
            if (preserved is not null)
            {
                CustomWeatherAreaCombo.Items.Add(new ComboBoxItem
                {
                    Content = JmaAreaCatalog.FormatClass10Display(preserved),
                    Tag = Class10TagPrefix + preserved.Code,
                });
            }
        }

        SelectComboByTag(CustomWeatherAreaCombo, preserveTag);
        PopulateCustomMunicipalityChoices(GetSelectedCustomClass10Code(), selectedMunicipalityCode: null);
    }

    private string? GetSelectedCustomClass10Code()
    {
        string? tag = GetSelectedTag(CustomWeatherAreaCombo);
        if (string.IsNullOrEmpty(tag) || !tag.StartsWith(Class10TagPrefix, StringComparison.Ordinal))
        {
            return null;
        }
        return tag[Class10TagPrefix.Length..];
    }

    private void PopulateCustomMunicipalityChoices(string? class10Code, string? selectedMunicipalityCode)
    {
        if (string.IsNullOrWhiteSpace(class10Code))
        {
            CustomMunicipalityPanel.IsVisible = false;
            CustomMunicipalityCombo.SelectedIndex = -1;
            CustomMunicipalityCombo.Items.Clear();
            return;
        }

        var muns = JmaAreaCatalog.Default.GetMunicipalitiesForClass10(class10Code);
        CustomMunicipalityCombo.IsDropDownOpen = false;
        CustomMunicipalityCombo.SelectedIndex = -1;
        CustomMunicipalityCombo.Items.Clear();
        CustomMunicipalityCombo.Items.Add(new ComboBoxItem
        {
            Content = "代表市区町村（自動）",
            Tag = AutoWeatherPresetTag,
        });
        foreach (var mun in muns)
        {
            CustomMunicipalityCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{mun.Name}（{mun.Code}）",
                Tag = mun.Code,
            });
        }
        CustomMunicipalityPanel.IsVisible = muns.Count > 0;
        SelectComboByTag(
            CustomMunicipalityCombo,
            string.IsNullOrWhiteSpace(selectedMunicipalityCode) ? AutoWeatherPresetTag : selectedMunicipalityCode);
    }

    private void UpdateSelectedLocationInfo()
    {
        var p = _state.CurrentProfile;
        bool isCustom = !LocationProfile.IsPresetId(_state.Settings.ProfileId);
        EditCustomLocationBtn.IsVisible = isCustom;
        DeleteCustomLocationBtn.IsVisible = isCustom;
        ResetWeatherAreaBtn.IsVisible = _state.HasCurrentWeatherAreaOverride();
        string kind = isCustom ? "カスタム地点" : "既定プリセット";
        string tempLabel = string.IsNullOrWhiteSpace(p.JmaTempArea) ? "代表地点（自動）" : p.JmaTempArea;
        string summary = $"現在: {p.Label}（北緯 {p.Latitude:F2}° / 東経 {p.Longitude:F2}°）　天気予報区: {p.AreaLabel}（週間: {p.WeeklyLabel}）　警報: {p.Municipality}　気温: {tempLabel}　[{kind}]";
        SelectedLocationInfoText.Text = summary;
        LocSelectedInfoText.Text = summary;
    }

    private void SyncLocationWeatherUiAfterChange()
    {
        _isUpdatingUi = true;
        try
        {
            PopulateProfilesIfChanged(force: true);
            SelectComboByTag(ProfileCombo, _state.Settings.ProfileId);
            SelectComboByTag(LocProfileCombo, _state.Settings.ProfileId);
            PopulateWeatherAreaListIfChanged(force: false);
            PopulateMunicipalitiesIfChanged(force: true);
            PopulateTempAreasIfChanged(force: true);
        }
        finally
        {
            _isUpdatingUi = false;
        }
        UpdateSelectedLocationInfo();
        UpdateDeviceInfo();
    }

    private void OnTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && int.TryParse(tag, out int page))
        {
            _tab = page;
            UpdateTabVisibility();
            ApplyPalette();
        }
    }

    private void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        if (sender is not ComboBox combo) return;
        string? id = GetSelectedTag(combo);
        if (string.IsNullOrEmpty(id)) return;
        if (string.Equals(id, _state.Settings.ProfileId, StringComparison.OrdinalIgnoreCase)) return;

        if (_editingCustomLocationId is not null)
        {
            ExitCustomLocationEditMode();
        }
        _state.SwitchProfile(id);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnWeatherAreaSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _isUpdatingUi = true;
        try
        {
            PopulateWeatherAreaListIfChanged(force: true);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void OnWeatherAreaSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        if (WeatherAreaListBox.SelectedItem is not ListBoxItem item || item.Tag is not string code) return;
        if (string.Equals(code, _state.CurrentProfile.JmaSubarea, StringComparison.Ordinal)) return;

        var area = JmaAreaCatalog.Default.FindClass10(code);
        if (area is null) return;

        _state.UpdateCurrentWeatherArea(area.Code, area.DefaultMunicipalityCode, tempAreaName: null);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnMunicipalitySearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _isUpdatingUi = true;
        try
        {
            PopulateMunicipalitiesIfChanged(force: true);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void OnMunicipalityChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        string? munCode = GetSelectedTag(MunicipalityCombo);
        if (string.IsNullOrWhiteSpace(munCode)) return;
        if (string.Equals(munCode, _state.CurrentProfile.MunicipalityCode, StringComparison.Ordinal)) return;

        var current = _state.CurrentProfile;
        string? tempOverride = string.IsNullOrWhiteSpace(current.JmaTempArea) ? null : current.JmaTempArea;
        _state.UpdateCurrentWeatherArea(current.JmaSubarea, munCode, tempOverride);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnTempAreaChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        string? tag = GetSelectedTag(TempAreaCombo);
        if (string.IsNullOrEmpty(tag)) return;

        string? tempAreaName = tag == AutoWeatherPresetTag ? null : tag;
        string currentTemp = _state.CurrentProfile.JmaTempArea ?? string.Empty;
        if (string.Equals(tempAreaName ?? string.Empty, currentTemp, StringComparison.Ordinal)) return;

        var current = _state.CurrentProfile;
        _state.UpdateCurrentWeatherArea(current.JmaSubarea, current.MunicipalityCode, tempAreaName);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnResetWeatherAreaClick(object? sender, RoutedEventArgs e)
    {
        _state.UpdateCurrentWeatherArea(null, null, null, clearPresetOverride: true);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnCustomWeatherAreaSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _isUpdatingUi = true;
        try
        {
            string? selectedMun = GetSelectedTag(CustomMunicipalityCombo);
            string? selectedAreaTag = GetSelectedTag(CustomWeatherAreaCombo);
            PopulateCustomWeatherAreaChoices(CustomWeatherAreaSearchBox.Text, selectedAreaTag);
            string? class10Code = GetSelectedCustomClass10Code();
            if (!string.IsNullOrEmpty(class10Code) && !string.IsNullOrEmpty(selectedMun) && selectedMun != AutoWeatherPresetTag)
            {
                SelectComboByTag(CustomMunicipalityCombo, selectedMun);
            }
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void OnCustomWeatherAreaChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _isUpdatingUi = true;
        try
        {
            PopulateCustomMunicipalityChoices(GetSelectedCustomClass10Code(), selectedMunicipalityCode: null);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void OnEditCustomLocationClick(object? sender, RoutedEventArgs e)
    {
        string currentId = _state.Settings.ProfileId;
        var entry = _state.Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, currentId, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return;

        _editingCustomLocationId = entry.Id;
        CustomLocationFormTitle.Text = $"カスタム地点を編集: {entry.Label}";
        AddCustomLocationBtn.Content = "変更を保存";
        CancelEditCustomLocationBtn.IsVisible = true;

        _isUpdatingUi = true;
        try
        {
            CustomNameBox.Text = entry.Label;
            CustomLatBox.Text = entry.Latitude.ToString("F4", CultureInfo.InvariantCulture);
            CustomLonBox.Text = entry.Longitude.ToString("F4", CultureInfo.InvariantCulture);
            CustomWeatherAreaSearchBox.Text = string.Empty;

            string areaTag = !string.IsNullOrWhiteSpace(entry.JmaClass10Code)
                ? Class10TagPrefix + entry.JmaClass10Code
                : AutoWeatherPresetTag;
            if (areaTag == AutoWeatherPresetTag && LocationProfile.IsPresetId(entry.WeatherPresetId))
            {
                areaTag = Class10TagPrefix + LocationProfile.GetById(entry.WeatherPresetId).JmaSubarea;
            }
            PopulateCustomWeatherAreaChoices(query: null, selectedTag: areaTag);
            PopulateCustomMunicipalityChoices(GetSelectedCustomClass10Code(), entry.MunicipalityCode);
        }
        finally
        {
            _isUpdatingUi = false;
        }
        CustomLocationStatusText.Text = "内容を編集して「変更を保存」を押してください。";
    }

    private void OnCancelEditCustomLocationClick(object? sender, RoutedEventArgs e)
    {
        ExitCustomLocationEditMode();
        CustomLocationStatusText.Text = "編集をキャンセルしました。";
    }

    private void ExitCustomLocationEditMode()
    {
        _editingCustomLocationId = null;
        CustomLocationFormTitle.Text = "カスタム地点を追加";
        AddCustomLocationBtn.Content = "地点を追加して選択";
        CancelEditCustomLocationBtn.IsVisible = false;

        _isUpdatingUi = true;
        try
        {
            CustomNameBox.Text = string.Empty;
            CustomLatBox.Text = string.Empty;
            CustomLonBox.Text = string.Empty;
            CustomWeatherAreaSearchBox.Text = string.Empty;
            PopulateCustomWeatherAreaChoices(query: null, selectedTag: AutoWeatherPresetTag);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private async void OnGetCurrentLocationClick(object? sender, RoutedEventArgs e)
    {
        GetCurrentLocationBtn.IsEnabled = false;
        CustomLocationStatusText.Text = "現在地を取得中…（macOS の位置情報許可ダイアログが表示された場合は許可してください）";
        try
        {
            var result = await MacLocationService.GetCurrentLocationAsync();
            if (!result.Success)
            {
                CustomLocationStatusText.Text = result.ErrorMessage ?? "現在地の取得に失敗しました。緯度・経度を手入力してください。";
                return;
            }

            // 自動上書きはせず、地点候補として入力欄へ提示する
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
                $"現在地候補を取得しました（北緯 {result.Latitude:F4}° / 東経 {result.Longitude:F4}°{accuracyNote}、最寄り予報区: {nearest.AreaLabel}）。自動で登録・上書きはされていません。必要に応じて名称・予報区を編集し、「{AddCustomLocationBtn.Content}」を押してください。";
        }
        finally
        {
            GetCurrentLocationBtn.IsEnabled = true;
        }
    }

    private void OnAddCustomLocationClick(object? sender, RoutedEventArgs e)
    {
        string name = (CustomNameBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
        {
            CustomLocationStatusText.Text = "名称を入力してください。";
            return;
        }

        string latRaw = (CustomLatBox.Text ?? string.Empty).Trim();
        string lonRaw = (CustomLonBox.Text ?? string.Empty).Trim();
        if (!double.TryParse(latRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
            && !double.TryParse(latRaw, NumberStyles.Float, CultureInfo.CurrentCulture, out lat))
        {
            CustomLocationStatusText.Text = "緯度は数値（-90〜90）で入力してください。";
            return;
        }
        if (!double.TryParse(lonRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)
            && !double.TryParse(lonRaw, NumberStyles.Float, CultureInfo.CurrentCulture, out lon))
        {
            CustomLocationStatusText.Text = "経度は数値（-180〜180）で入力してください。";
            return;
        }
        if (lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            CustomLocationStatusText.Text = "緯度は -90〜90、経度は -180〜180 の範囲で入力してください。";
            return;
        }

        string? class10Code = GetSelectedCustomClass10Code();
        string? munTag = GetSelectedTag(CustomMunicipalityCombo);
        string? municipalityCode = !string.IsNullOrWhiteSpace(class10Code)
            && !string.IsNullOrWhiteSpace(munTag)
            && munTag != AutoWeatherPresetTag
            ? munTag
            : null;

        if (_editingCustomLocationId is not null)
        {
            var existing = _state.Settings.CustomLocations.FirstOrDefault(c =>
                string.Equals(c.Id, _editingCustomLocationId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                var previousProfile = _state.CurrentProfile;
                bool coordsChanged = Math.Abs(existing.Latitude - lat) > 1e-6 || Math.Abs(existing.Longitude - lon) > 1e-6;
                bool areaChanged = !string.Equals(existing.JmaClass10Code, class10Code, StringComparison.Ordinal);

                existing.Label = name;
                existing.Latitude = lat;
                existing.Longitude = lon;
                existing.WeatherPresetId = null;
                existing.JmaClass10Code = class10Code;
                existing.MunicipalityCode = municipalityCode;
                if (areaChanged)
                {
                    existing.JmaTempArea = null;
                }

                var updatedResolved = LocationProfile.ToProfile(existing);
                string editAreaNote = class10Code is null
                    ? $"最寄りの「{updatedResolved.AreaLabel}」を流用"
                    : $"「{updatedResolved.AreaLabel}」（警報: {updatedResolved.Municipality}）を使用";
                CustomLocationStatusText.Text = $"「{existing.Label}」を更新しました（予報区: {editAreaNote}）。";

                ExitCustomLocationEditMode();
                _state.ApplyProfileMutation(previousProfile, coordsChanged);
                SyncLocationWeatherUiAfterChange();
                return;
            }
            ExitCustomLocationEditMode();
        }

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
            WeatherPresetId = null,
            JmaClass10Code = class10Code,
            MunicipalityCode = municipalityCode,
        };
        _state.Settings.CustomLocations.Add(entry);

        var resolved = LocationProfile.ToProfile(entry);
        string areaNote = class10Code is null
            ? $"最寄りの「{resolved.AreaLabel}」を流用"
            : $"「{resolved.AreaLabel}」（警報: {resolved.Municipality}）を使用";
        CustomLocationStatusText.Text = $"「{entry.Label}」を追加しました（予報区: {areaNote}）。";

        _isUpdatingUi = true;
        try
        {
            CustomNameBox.Text = string.Empty;
            CustomLatBox.Text = string.Empty;
            CustomLonBox.Text = string.Empty;
            CustomWeatherAreaSearchBox.Text = string.Empty;
            PopulateCustomWeatherAreaChoices(query: null, selectedTag: AutoWeatherPresetTag);
        }
        finally
        {
            _isUpdatingUi = false;
        }
        _state.SwitchProfile(entry.Id);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnDeleteCustomLocationClick(object? sender, RoutedEventArgs e)
    {
        string currentId = _state.Settings.ProfileId;
        if (LocationProfile.IsPresetId(currentId)) return;

        int removed = _state.Settings.CustomLocations.RemoveAll(c =>
            string.Equals(c.Id, currentId, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return;

        if (_editingCustomLocationId is not null)
        {
            ExitCustomLocationEditMode();
        }
        CustomLocationStatusText.Text = "選択していたカスタム地点を削除しました。";

        _state.SwitchProfile("wakayama");
        SyncLocationWeatherUiAfterChange();
    }

    private async void OnPickPhotoDirClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider is null || !topLevel.StorageProvider.CanPickFolder)
            {
                PhotoStatusText.Text = "この環境ではフォルダ選択ダイアログを利用できません。パスを直接入力してください。";
                return;
            }

            IStorageFolder? startFolder = null;
            if (!string.IsNullOrWhiteSpace(PhotoDirBox.Text) && Directory.Exists(PhotoDirBox.Text))
            {
                startFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(PhotoDirBox.Text);
            }

            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "写真フォルダを選択",
                AllowMultiple = false,
                SuggestedStartLocation = startFolder,
            });
            if (folders.Count == 0)
            {
                return;
            }
            string? path = folders[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                PhotoDirBox.Text = path;
                _state.SetPhotoDirectory(path);
                UpdatePhotoStatus();
            }
        }
        catch (Exception ex)
        {
            PhotoStatusText.Text = $"フォルダ選択に失敗しました: {ex.Message}";
        }
    }

    private void OnSavePhotoDirClick(object? sender, RoutedEventArgs e)
    {
        _state.SetPhotoDirectory(PhotoDirBox.Text);
        UpdatePhotoStatus();
    }

    private void OnClearPhotoDirClick(object? sender, RoutedEventArgs e)
    {
        PhotoDirBox.Text = string.Empty;
        _state.SetPhotoDirectory(null);
        UpdatePhotoStatus();
    }

    private void OnBasicComboChanged(object? sender, SelectionChangedEventArgs e) => SaveBasicSettings();

    private void OnBasicCheckClick(object? sender, RoutedEventArgs e) => SaveBasicSettings();

    private void SaveBasicSettings()
    {
        if (_isUpdatingUi) return;
        var s = _state.Settings;
        s.HomeContent = GetSelectedTag(HomeContentCombo) ?? "photo";
        if (int.TryParse(GetSelectedTag(PhotoIntervalCombo), out int interval))
        {
            s.PhotoIntervalSeconds = interval;
        }
        s.PhotoPaused = PhotoPausedCheck.IsChecked ?? false;
        s.Theme = GetSelectedTag(ThemeCombo) ?? "auto";
        s.RedMode = RedModeCheck.IsChecked ?? false;
        s.ClockAnalog = ClockAnalogCheck.IsChecked ?? false;
        _state.ClockShowSeconds = ClockShowSecondsCheck.IsChecked ?? true;
        s.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        s.AutoSwitch = AutoSwitchCheck.IsChecked ?? false;
        _state.CheckUpdatesOnStartup = CheckUpdatesOnStartupCheck.IsChecked ?? false;
        _state.SaveSettings();
    }

    private void OnFontChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        string? fontKey = GetSelectedTag(FontCombo);
        if (!string.IsNullOrEmpty(fontKey))
        {
            _state.SetFontFamily(fontKey);
        }
    }

    private void OnAutostartClick(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        bool want = AutostartCheck.IsChecked ?? false;
        var (_, isEnabled, msg) = _state.Autostart.SetEnabled(want);
        _isUpdatingUi = true;
        try
        {
            AutostartCheck.IsChecked = isEnabled;
        }
        finally
        {
            _isUpdatingUi = false;
        }
        AutostartStatusText.Text = msg;
        _state.Settings.Autostart = isEnabled;
        _state.SaveSettings();
        UpdateDeviceInfo();
    }

    private void OnPreventSleepClick(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        bool want = PreventSleepCheck.IsChecked ?? false;
        _state.PreventSleep = want;
        string? err = _state.ApplyPreventSleepPolicy();
        _state.SaveSettings();
        UpdatePreventSleepStatus();
        if (!string.IsNullOrEmpty(err))
        {
            PreventSleepStatusText.Text = err;
        }
        UpdateDeviceInfo();
    }

    private async void OnExportBackupClick(object? sender, RoutedEventArgs e)
    {
        ExportBackupBtn.IsEnabled = false;
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider is null || !topLevel.StorageProvider.CanSave)
            {
                BackupStatusText.Text = "この環境では保存ダイアログを利用できません。";
                return;
            }

            string json = AppDataBackup.Serialize(
                _state.Settings,
                _state.ReadTemperatureHistoryCsv(),
                _state.ReadBatteryHistoryCsv());

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "設定・履歴バックアップを保存",
                SuggestedFileName = $"astroframe_backup_{DateTimeOffset.Now:yyyyMMdd_HHmm}",
                DefaultExtension = "json",
                ShowOverwritePrompt = true,
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("JSON ファイル")
                    {
                        Patterns = new[] { "*.json" },
                        MimeTypes = new[] { "application/json" },
                        AppleUniformTypeIdentifiers = new[] { "public.json" },
                    },
                },
            });
            if (file is null)
            {
                BackupStatusText.Text = "エクスポートをキャンセルしました。";
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(json);
            await writer.FlushAsync();

            BackupStatusText.Text = $"設定と履歴を「{file.Name}」へエクスポートしました（認証情報は含まれていません）。";
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = $"エクスポートに失敗しました: {ex.Message}";
        }
        finally
        {
            ExportBackupBtn.IsEnabled = true;
        }
    }

    private async void OnImportBackupClick(object? sender, RoutedEventArgs e)
    {
        ImportBackupBtn.IsEnabled = false;
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider is null || !topLevel.StorageProvider.CanOpen)
            {
                BackupStatusText.Text = "この環境ではファイル選択ダイアログを利用できません。";
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "設定・履歴バックアップを選択",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("JSON ファイル")
                    {
                        Patterns = new[] { "*.json" },
                        MimeTypes = new[] { "application/json" },
                        AppleUniformTypeIdentifiers = new[] { "public.json" },
                    },
                },
            });
            if (files.Count == 0)
            {
                BackupStatusText.Text = "インポートをキャンセルしました。";
                return;
            }

            var file = files[0];
            string json;
            await using (var stream = await file.OpenReadAsync())
            using (var reader = new StreamReader(stream))
            {
                json = await reader.ReadToEndAsync();
            }

            if (!AppDataBackup.TryDeserialize(json, out var backup, out string? error) || backup is null)
            {
                BackupStatusText.Text = $"インポートできませんでした（既存データは保持）: {error ?? "形式が不正です。"}";
                return;
            }

            string exportedLabel = backup.ExportedAtUtc.HasValue
                ? backup.ExportedAtUtc.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm")
                : "不明";
            string msg =
                $"「{file.Name}」から設定と履歴を復元しますか？\n\n" +
                $"• 出力日時: {exportedLabel}\n" +
                $"• 気温履歴: {backup.TemperatureSampleCount} 件\n" +
                $"• 電池履歴: {backup.BatterySampleCount} 件\n\n" +
                "※現在の設定と履歴は上書きされます。\n" +
                "※キーチェーンの認証情報（SwitchBot・Google カレンダー URL）は変更されません。";

            bool confirmed = await ShowConfirmDialogAsync("バックアップの復元確認", msg, "復元する");
            if (!confirmed)
            {
                BackupStatusText.Text = "インポートをキャンセルしました。";
                return;
            }

            var (success, importError) = _state.ImportBackup(backup);
            if (!success)
            {
                BackupStatusText.Text = importError ?? "インポートに失敗しました。既存データは変更されていません。";
                return;
            }

            _lastProfileListSignature = null;
            Refresh();
            BackupStatusText.Text =
                $"「{file.Name}」から設定と履歴を復元しました（気温履歴 {backup.TemperatureSampleCount}件／電池履歴 {backup.BatterySampleCount}件）。※認証情報・非公開 URL はバックアップ対象外です。";
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = $"インポートに失敗しました（既存データは保持）: {ex.Message}";
        }
        finally
        {
            ImportBackupBtn.IsEnabled = true;
        }
    }

    private async Task<bool> ShowConfirmDialogAsync(string title, string message, string okLabel)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null)
        {
            return false;
        }

        var palette = _state.GetPalette();
        var bgBrush = new SolidColorBrush(palette.Background);
        var surfaceBrush = new SolidColorBrush(palette.Surface);
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var lineBrush = new SolidColorBrush(palette.Line);

        var dialog = new Window
        {
            Title = title,
            Width = 440,
            Height = 250,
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

        var okBtn = new Button
        {
            Content = okLabel,
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Foreground = bgBrush,
            Background = fgBrush,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 6),
        };
        okBtn.Click += (_, _) => dialog.Close(true);

        dialog.Content = new Border
        {
            Padding = new Thickness(20),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                RowSpacing = 12,
                Children =
                {
                    new SelectableTextBlock
                    {
                        Text = message,
                        FontSize = 13,
                        Foreground = fgBrush,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 20,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new StackPanel
                    {
                        [Grid.RowProperty] = 1,
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { cancelBtn, okBtn },
                    },
                },
            },
        };

        return await dialog.ShowDialog<bool>(owner);
    }

    private async void OnCheckUpdateClick(object? sender, RoutedEventArgs e)
    {
        CheckUpdateBtn.IsEnabled = false;
        UpdateStatusText.Text = "確認中…";
        try
        {
            var (hasUpdate, release, msg) = await _state.CheckForUpdateAsync(isStartup: false);
            UpdateStatusText.Text = msg;
            OpenReleaseBtn.IsVisible = hasUpdate || release is not null;
        }
        finally
        {
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    private async void OnOpenReleaseClick(object? sender, RoutedEventArgs e)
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

    private void OnPage3SettingChanged(object? sender, RoutedEventArgs e) => SavePage3Settings();

    private void OnExportFormatChanged(object? sender, SelectionChangedEventArgs e) => SavePage3Settings();

    private void SavePage3Settings()
    {
        if (_isUpdatingUi) return;
        var s = _state.Settings;
        s.ShowExportButtons = ShowExportButtonsCheck.IsChecked ?? true;
        s.ExportFormat = GetSelectedTag(ExportFormatCombo) ?? "png";
        s.GoogleCalendarEnabled = GcalCheck.IsChecked ?? false;
        s.GoogleCalendarRecurring = GcalRecurringCheck.IsChecked ?? true;
        s.GoogleCalendarDots = GcalDotsCheck.IsChecked ?? true;
        s.SwitchBotEnabled = SwitchBotCheck.IsChecked ?? false;
        _state.SaveSettings();
    }

    private void OnStarSettingChanged(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        var s = _state.Settings;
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
        _state.SaveSettings();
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
            GcalListPanel.Children.Add(new SelectableTextBlock
            {
                Text = "登録されているカレンダーはありません。",
                FontSize = 12,
                Foreground = subBrush,
            });
            return;
        }

        foreach (var entry in _state.Settings.GoogleCalendars)
        {
            bool hasUrl = _state.Keychain.HasCalendarUrl(entry.Key);
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Auto));

            var label = new SelectableTextBlock
            {
                Text = $"{entry.Label}（キーチェーン: {(hasUrl ? "登録済み" : "未登録")}）",
                FontSize = 13,
                Foreground = fgBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            };
            var delBtn = new Button
            {
                Content = "削除",
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4),
                Foreground = fgBrush,
                Background = surfaceBrush,
                BorderBrush = lineBrush,
                Tag = entry.Key,
            };
            delBtn.Click += OnDeleteCalendarClick;

            Grid.SetColumn(label, 0);
            Grid.SetColumn(delBtn, 1);
            row.Children.Add(label);
            row.Children.Add(delBtn);
            GcalListPanel.Children.Add(row);
        }
    }

    private void OnAddCalendarClick(object? sender, RoutedEventArgs e)
    {
        string label = string.IsNullOrWhiteSpace(GcalLabelBox.Text) ? "カレンダー" : GcalLabelBox.Text.Trim();
        string rawSource = (GcalUrlBox.Text ?? string.Empty).Trim();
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

        bool saved = _state.Keychain.SaveCalendarUrl(key, normalizedUrl);
        if (!saved)
        {
            GcalStatusText.Text = "macOS キーチェーンへの URL 保存に失敗しました。";
            return;
        }

        _state.Settings.GoogleCalendars.Add(new CalendarEntry { Key = key, Label = label });
        GcalLabelBox.Text = string.Empty;
        GcalUrlBox.Text = string.Empty;
        _state.SaveSettings();
        RebuildCalendarList();
        GcalStatusText.Text = $"「{label}」を追加しました（URL はキーチェーンへ保存済み）。";

        if (_state.Settings.GoogleCalendarEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnDeleteCalendarClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string key) return;
        var target = _state.Settings.GoogleCalendars.FirstOrDefault(c =>
            string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
        if (target is null) return;

        _state.Settings.GoogleCalendars.Remove(target);
        _state.Keychain.DeleteCalendarUrl(target.Key);
        string safeKey = IcalParser.SanitizeCacheKey(target.Key);
        _state.DeleteCacheFile($"gcal_{safeKey}.ics");
        _state.DeleteCacheFile($"gcal_{safeKey}.time");

        _state.SaveSettings();
        RebuildCalendarList();
        GcalStatusText.Text = $"「{target.Label}」を削除しました（キーチェーン・キャッシュも削除）。";

        if (_state.Settings.GoogleCalendarEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnSaveSwitchBotCredentialsClick(object? sender, RoutedEventArgs e)
    {
        string token = (SbTokenBox.Text ?? string.Empty).Trim();
        string secret = (SbSecretBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(token) && string.IsNullOrEmpty(secret))
        {
            SbStatusText.Text = "保存する API トークンまたはシークレットを入力してください。";
            return;
        }

        bool saved = _state.Keychain.SaveSwitchBotCredentials(
            string.IsNullOrEmpty(token) ? null : token,
            string.IsNullOrEmpty(secret) ? null : secret);
        SbTokenBox.Text = string.Empty;
        SbSecretBox.Text = string.Empty;
        UpdateSwitchBotCredentialStatus();
        SbStatusText.Text = saved
            ? "SwitchBot 認証情報を macOS キーチェーンへ保存しました（入力値は画面へ再表示しません）。"
            : "macOS キーチェーンへの保存に失敗しました。";
    }

    private void OnDeleteSwitchBotCredentialsClick(object? sender, RoutedEventArgs e)
    {
        bool deleted = _state.Keychain.DeleteSwitchBotCredentials();
        SbTokenBox.Text = string.Empty;
        SbSecretBox.Text = string.Empty;
        UpdateSwitchBotCredentialStatus();
        SbStatusText.Text = deleted
            ? "キーチェーンから SwitchBot 認証情報を削除しました。"
            : "キーチェーンからの削除に失敗しました。";
    }

    private async void OnFetchSwitchBotDevicesClick(object? sender, RoutedEventArgs e)
    {
        var (savedToken, savedSecret) = _state.Keychain.GetSwitchBotCredentials();
        string inputToken = (SbTokenBox.Text ?? string.Empty).Trim();
        string inputSecret = (SbSecretBox.Text ?? string.Empty).Trim();
        string token = !string.IsNullOrEmpty(inputToken) ? inputToken : (savedToken ?? string.Empty);
        string secret = !string.IsNullOrEmpty(inputSecret) ? inputSecret : (savedSecret ?? string.Empty);

        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(secret))
        {
            SbStatusText.Text = "トークンとシークレットをキーチェーンへ登録または入力してから取得してください。";
            return;
        }

        FetchSbDevicesBtn.IsEnabled = false;
        SbStatusText.Text = "デバイス一覧を取得中…";
        try
        {
            var (devices, error) = await _state.FetchSwitchBotDevicesAsync(token, secret);
            if (error is not null)
            {
                SbStatusText.Text = $"デバイス一覧の取得に失敗しました: {error}";
                return;
            }
            if (devices.Count == 0)
            {
                _discoveredSwitchBotDevices = Array.Empty<SwitchBotDiscoveredDevice>();
                SbDiscoveredListPanel.Children.Clear();
                SbDiscoveredPanel.IsVisible = false;
                SbStatusText.Text = "デバイスが見つかりませんでした。";
                return;
            }

            _discoveredSwitchBotDevices = devices;
            RebuildDiscoveredSwitchBotList();
            SbDiscoveredPanel.IsVisible = true;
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
        var fgBrush = new SolidColorBrush(_state.GetPalette().Foreground);

        foreach (var dev in _discoveredSwitchBotDevices)
        {
            string kindNote = dev.IsTemperatureCapable ? $"{dev.DeviceType}・温湿度候補" : dev.DeviceType;
            SbDiscoveredListPanel.Children.Add(new CheckBox
            {
                Content = $"{dev.DeviceName}（{kindNote} / {dev.DeviceId}）",
                Tag = dev,
                Foreground = fgBrush,
                IsChecked = existingIds.Contains(dev.DeviceId) || (existingIds.Count == 0 && dev.IsTemperatureCapable),
            });
        }
    }

    private void OnApplySwitchBotDevicesClick(object? sender, RoutedEventArgs e)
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

        string token = (SbTokenBox.Text ?? string.Empty).Trim();
        string secret = (SbSecretBox.Text ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(token) || !string.IsNullOrEmpty(secret))
        {
            _state.Keychain.SaveSwitchBotCredentials(
                string.IsNullOrEmpty(token) ? null : token,
                string.IsNullOrEmpty(secret) ? null : secret);
            SbTokenBox.Text = string.Empty;
            SbSecretBox.Text = string.Empty;
            UpdateSwitchBotCredentialStatus();
        }

        SbDevicesBox.Text = string.Join("\n", selected.Select(d => $"{d.Id},{d.Label}"));
        _state.Settings.SwitchBotDevices = selected;
        string homeId = (SbHomeDeviceBox.Text ?? string.Empty).Trim();
        _state.Settings.SwitchBotHomeDeviceId = string.IsNullOrEmpty(homeId) ? null : homeId;
        _state.SaveSettings();
        SbStatusText.Text = $"選択した {selected.Count} 台を設定へ反映しました。";

        if (_state.Settings.SwitchBotEnabled)
        {
            _ = _state.RefreshAllAsync(force: true);
        }
    }

    private void OnSaveSwitchBotClick(object? sender, RoutedEventArgs e)
    {
        string token = (SbTokenBox.Text ?? string.Empty).Trim();
        string secret = (SbSecretBox.Text ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(token) || !string.IsNullOrEmpty(secret))
        {
            _state.Keychain.SaveSwitchBotCredentials(
                string.IsNullOrEmpty(token) ? null : token,
                string.IsNullOrEmpty(secret) ? null : secret);
            SbTokenBox.Text = string.Empty;
            SbSecretBox.Text = string.Empty;
            UpdateSwitchBotCredentialStatus();
        }

        var devices = new List<SwitchBotDeviceEntry>();
        foreach (var line in (SbDevicesBox.Text ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',', 2);
            string id = parts[0].Trim();
            if (string.IsNullOrEmpty(id)) continue;
            string label = parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1].Trim() : "気温";
            devices.Add(new SwitchBotDeviceEntry { Id = id, Label = label });
        }
        _state.Settings.SwitchBotDevices = devices;
        string homeId = (SbHomeDeviceBox.Text ?? string.Empty).Trim();
        _state.Settings.SwitchBotHomeDeviceId = string.IsNullOrEmpty(homeId) ? null : homeId;
        _state.SaveSettings();
        SbStatusText.Text = "SwitchBot 設定を保存しました（認証情報は macOS キーチェーンへ保存）。";
    }

    private void OnRefreshIntervalChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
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

    private void OnRefreshAllClick(object? sender, RoutedEventArgs e)
    {
        _state.RefreshNow();
    }

    private static string? GetSelectedTag(ComboBox combo) =>
        combo.SelectedItem is ComboBoxItem item && item.Tag is string tag ? tag : null;

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item &&
                item.Tag is string itemTag &&
                string.Equals(itemTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private static void SelectOrAddIntervalOption(ComboBox combo, int minutes)
    {
        string tag = minutes.ToString(CultureInfo.InvariantCulture);
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && item.Tag is string t && t == tag)
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        var added = new ComboBoxItem { Content = $"{minutes}分", Tag = tag };
        combo.Items.Add(added);
        combo.SelectedItem = added;
    }
}
