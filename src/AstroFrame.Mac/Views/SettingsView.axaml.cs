using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using AstroFrame.Core.Models;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Services;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Views;

public partial class SettingsView : UserControl
{
    private const string AutoWeatherPresetTag = "__auto__";
    private const string Class10TagPrefix = "c10:";

    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1;
    private bool _isUpdatingUi;
    private string? _lastProfileListSignature;
    private string? _lastWeatherAreaQuery;
    private string? _lastMunicipalitySignature;
    private string? _lastTempAreaSignature;
    private string? _editingCustomLocationId;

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
        _tab = 3;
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
            StartFullScreenCheck.IsChecked = s.StartFullScreen;
            AutoSwitchCheck.IsChecked = s.AutoSwitch;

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

            SelectOrAddIntervalOption(WeatherIntervalCombo, s.WeatherRefreshIntervalMinutes);
            SelectOrAddIntervalOption(SatelliteIntervalCombo, s.SatelliteRefreshIntervalMinutes);
        }
        finally
        {
            _isUpdatingUi = false;
        }

        UpdateTabVisibility();
        ApplyPalette();
        UpdatePhotoStatus();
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

        foreach (var rule in new[] { RuleLoc1, RuleLoc2, RulePhoto, RuleTheme, RuleFreq, RulePhase3, HelpRule1, HelpRule2, HelpRule3, HelpRule4, HelpRule5 })
        {
            rule.Background = lineBrush;
        }

        foreach (var (btn, idx) in new[] { (Tab1Btn, 1), (Tab2Btn, 2), (Tab3Btn, 3) })
        {
            bool active = idx == _tab;
            btn.Foreground = active ? fgBrush : subBrush;
            btn.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
        }

        foreach (var tb in new[]
        {
            LocationSectionText, AreaCatalogSectionText, CustomLocationFormTitle,
            PhotoSectionText, ThemeSectionText, StarSectionText, FreqSectionText,
            Phase3SectionText, HelpH1, HelpH2, HelpH3, HelpH4, HelpH5,
            DeviceHeaderText, DeviceInfoText,
        })
        {
            tb.Foreground = fgBrush;
        }

        foreach (var tb in new[]
        {
            SelectedLocationInfoText, WeatherAreaMatchCountText, MunicipalityLabelText,
            TempAreaLabelText, TempAreaNoteText, CustomNameLabel, CustomLatLabel,
            CustomLonLabel, CustomAreaLabel, CustomMunLabel, CustomLocationStatusText,
            PhotoIntervalLabel, FontLabelText, FreqNoteText, WeatherIntervalLabel,
            SatelliteIntervalLabel, Phase3ListText, HelpB1, HelpB2, HelpB3, HelpB4, HelpB5,
        })
        {
            tb.Foreground = subBrush;
        }

        ShortcutHintText.Foreground = faintBrush;

        foreach (var cb in new[]
        {
            PhotoPausedCheck, RedModeCheck, ClockAnalogCheck, StartFullScreenCheck, AutoSwitchCheck,
            StarLinesCheck, StarConstellationNamesCheck, StarNamesCheck, StarShowPlanetsCheck,
            StarPlanetNamesCheck, StarSatellitesCheck, StarSatelliteNamesCheck, StarAircraftCheck,
            StarAircraftNamesCheck, StarShowIssCheck, StarShowEclipticCheck, StarShowGridCheck,
        })
        {
            cb.Foreground = fgBrush;
        }

        foreach (var btn in new[]
        {
            EditCustomLocationBtn, DeleteCustomLocationBtn, ResetWeatherAreaBtn,
            AddCustomLocationBtn, CancelEditCustomLocationBtn,
            PickPhotoDirBtn, SavePhotoDirBtn, ClearPhotoDirBtn, RefreshAllBtn,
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
            PhotoStatusText.Text = $"対応画像（jpg / jpeg / png / bmp / webp）が見つかりません（星図へフォールバック中）。";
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

        DeviceInfoText.Text =
            $"アプリバージョン: {AppSettings.CurrentVersion}（Mac フェーズ2）\n" +
            $"OS: {RuntimeInformation.OSDescription}\n" +
            $"アーキテクチャ: {RuntimeInformation.OSArchitecture}\n" +
            $".NET ランタイム: {RuntimeInformation.FrameworkDescription}\n" +
            $"選択中の地点: {currentProfile.Label}\n" +
            $"適用テーマ: {appliedTheme}\n" +
            $"適用フォント: {_state.CurrentFontFamilyName}\n" +
            $"天気データ: {weatherState}\n" +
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
            var resolvedPreset = _state.Settings.WeatherAreaOverrides.TryGetValue(p.Id, out var ov) && ov is not null
                ? LocationProfile.ApplyWeatherArea(p, ov.JmaClass10Code, ov.MunicipalityCode, ov.JmaTempArea)
                : p;
            ProfileCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{resolvedPreset.Label}（{resolvedPreset.AreaLabel}）",
                Tag = resolvedPreset.Id,
            });
        }
        foreach (var custom in _state.Settings.CustomLocations)
        {
            var resolved = LocationProfile.ToProfile(custom);
            string areaSource = !string.IsNullOrWhiteSpace(custom.JmaClass10Code)
                ? resolved.AreaLabel
                : string.IsNullOrWhiteSpace(custom.WeatherPresetId)
                    ? $"最寄り:{resolved.AreaLabel}"
                    : resolved.AreaLabel;
            ProfileCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{resolved.Label}（{areaSource}）",
                Tag = resolved.Id,
            });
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
        SelectedLocationInfoText.Text =
            $"現在: {p.Label}（北緯 {p.Latitude:F2}° / 東経 {p.Longitude:F2}°）　天気予報区: {p.AreaLabel}（週間: {p.WeeklyLabel}）　警報: {p.Municipality}　気温: {tempLabel}　[{kind}]";
    }

    private void SyncLocationWeatherUiAfterChange()
    {
        _isUpdatingUi = true;
        try
        {
            PopulateProfilesIfChanged(force: true);
            SelectComboByTag(ProfileCombo, _state.Settings.ProfileId);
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
        string? id = GetSelectedTag(ProfileCombo);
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
        s.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        s.AutoSwitch = AutoSwitchCheck.IsChecked ?? false;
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
        _state.SaveSettings();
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
