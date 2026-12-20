using System.Globalization;
using AstroFrame.App.Rendering;
using AstroFrame.App.Services;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Export;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;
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
    private const string Class10TagPrefix = "c10:";

    private sealed record WeatherAreaOption(string Code, string DisplayText);

    private readonly AppStateController _state = AppStateController.Instance;
    private int _tab = 1; // 1=基本設定, 2=地点, 3=表示・連携, 4=気温履歴, 5=ヘルプ
    private bool _loading;
    private string? _latestReleaseUrl;
    private string? _lastProfileListSignature;
    private string? _lastWeatherAreaQuery;
    private string? _lastMunicipalitySignature;
    private string? _lastTempAreaSignature;
    private string? _editingCustomLocationId;
    private IReadOnlyList<SwitchBotDiscoveredDevice> _discoveredSwitchBotDevices = Array.Empty<SwitchBotDiscoveredDevice>();

    public SettingsView()
    {
        InitializeComponent();
        _loading = true;
        try
        {
            PopulateCustomWeatherAreaChoices(query: null, selectedTag: AutoWeatherPresetTag);
            PopulateFontChoices();
            PopulateProfilesIfChanged(force: true);
            PopulateWeatherAreaListIfChanged(force: true);
            LoadValuesCore();
        }
        finally
        {
            _loading = false;
        }
        _ = UpdateAutostartStatusAsync();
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

    private void PopulateCustomWeatherAreaChoices(string? query, string? selectedTag)
    {
        string? preserveTag = selectedTag ?? GetSelectedTag(CustomWeatherAreaCombo) ?? AutoWeatherPresetTag;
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

        // 絞り込み結果に現在の選択が含まれない場合も選択を保持する
        if (!string.IsNullOrEmpty(preserveTag)
            && preserveTag.StartsWith(Class10TagPrefix, StringComparison.Ordinal)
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

        SelectByTag(CustomWeatherAreaCombo, preserveTag);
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
            CustomMunicipalityCombo.Visibility = Visibility.Collapsed;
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
        CustomMunicipalityCombo.Visibility = muns.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectByTag(CustomMunicipalityCombo, string.IsNullOrWhiteSpace(selectedMunicipalityCode) ? AutoWeatherPresetTag : selectedMunicipalityCode);
    }

    private void PopulateWeatherAreaListIfChanged(bool force)
    {
        string query = WeatherAreaSearchBox.Text ?? string.Empty;
        if (!force && string.Equals(query, _lastWeatherAreaQuery, StringComparison.Ordinal) && WeatherAreaListView.Items.Count > 0)
        {
            SyncWeatherAreaSelection();
            return;
        }
        _lastWeatherAreaQuery = query;

        var matches = JmaAreaCatalog.Default.SearchClass10(query);
        var options = matches
            .Select(a => new WeatherAreaOption(a.Code, JmaAreaCatalog.FormatClass10Display(a)))
            .ToList();

        WeatherAreaListView.SelectedIndex = -1;
        WeatherAreaListView.ItemsSource = options;
        WeatherAreaMatchCountText.Text = string.IsNullOrWhiteSpace(query)
            ? $"全 {JmaAreaCatalog.Default.Class10Areas.Count} 件を表示中（{JmaAreaCatalog.SourceName}・{JmaAreaCatalog.FetchedDate} 取得・オフライン同梱）"
            : $"該当 {options.Count} 件 / 全 {JmaAreaCatalog.Default.Class10Areas.Count} 件";

        SyncWeatherAreaSelection();
    }

    private void SyncWeatherAreaSelection()
    {
        if (WeatherAreaListView.ItemsSource is not IReadOnlyList<WeatherAreaOption> options)
        {
            return;
        }
        string currentSubarea = _state.CurrentProfile.JmaSubarea;
        int matchIdx = -1;
        for (int i = 0; i < options.Count; i++)
        {
            if (string.Equals(options[i].Code, currentSubarea, StringComparison.Ordinal))
            {
                matchIdx = i;
                break;
            }
        }
        if (WeatherAreaListView.SelectedIndex != matchIdx)
        {
            WeatherAreaListView.SelectedIndex = matchIdx;
        }
    }

    private void PopulateMunicipalitiesIfChanged(bool force)
    {
        var profile = _state.CurrentProfile;
        string query = MunicipalitySearchBox.Text ?? string.Empty;
        string sig = $"{profile.JmaSubarea}|{query}";

        if (!force && string.Equals(sig, _lastMunicipalitySignature, StringComparison.Ordinal) && MunicipalityCombo.Items.Count > 0)
        {
            SelectByTag(MunicipalityCombo, profile.MunicipalityCode);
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
        SelectByTag(MunicipalityCombo, profile.MunicipalityCode);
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
            TempAreaCombo.Items.Add(new ComboBoxItem
            {
                Content = name,
                Tag = name,
            });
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
        SelectByTag(TempAreaCombo, target);
    }

    private string BuildProfileListSignature() =>
        string.Join("|", _state.Settings.CustomLocations.Select(c => $"{c.Id}:{c.Label}:{c.WeatherPresetId}:{c.JmaClass10Code}:{c.MunicipalityCode}:{c.JmaTempArea}"))
        + "##"
        + string.Join("|", _state.Settings.WeatherAreaOverrides.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => $"{kv.Key}:{kv.Value.JmaClass10Code}:{kv.Value.MunicipalityCode}:{kv.Value.JmaTempArea}"));

    /// <summary>
    /// 地点一覧の構成が変化したときのみ ComboBox.Items を再構築する。
    /// 通常の地点選択・データ更新のたびに Items.Clear() すると WinUI の選択状態更新と衝突しクラッシュする。
    /// </summary>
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
                combo.Items.Add(new ComboBoxItem
                {
                    Content = content,
                    Tag = tag,
                });
            }
        }
    }

    private void LoadValuesCore()
    {
        var s = _state.Settings;
        SelectByTag(ProfileCombo, s.ProfileId);
        SelectByTag(LocProfileCombo, s.ProfileId);
        PopulateWeatherAreaListIfChanged(force: false);
        PopulateMunicipalitiesIfChanged(force: false);
        PopulateTempAreasIfChanged(force: false);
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
        EditCustomLocationBtn.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        DeleteCustomLocationBtn.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        ResetWeatherAreaBtn.Visibility = _state.HasCurrentWeatherAreaOverride() ? Visibility.Visible : Visibility.Collapsed;
        string kind = isCustom ? "カスタム地点" : "既定プリセット";
        string tempLabel = string.IsNullOrWhiteSpace(p.JmaTempArea) ? "代表地点（自動）" : p.JmaTempArea;
        string summary =
            $"現在: {p.Label}（北緯 {p.Latitude:F2}° / 東経 {p.Longitude:F2}°）　天気予報区: {p.AreaLabel}（週間: {p.WeeklyLabel}）　警報: {p.Municipality}　気温: {tempLabel}　[{kind}]";
        SelectedLocationInfoText.Text = summary;
        LocSelectedInfoText.Text = summary;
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
            ProfileCombo, LocProfileCombo, EditCustomLocationBtn, DeleteCustomLocationBtn,
            ResetWeatherAreaBtn, WeatherAreaSearchBox, WeatherAreaListView,
            MunicipalitySearchBox, MunicipalityCombo, TempAreaCombo,
            CustomNameBox, CustomLatBox, CustomLonBox, CustomWeatherAreaSearchBox,
            CustomWeatherAreaCombo, CustomMunicipalityCombo, GetCurrentLocationBtn,
            AddCustomLocationBtn, CancelEditCustomLocationBtn, HomeContentCombo, PhotoDirBox, SavePhotoDirBtn,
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
        if (!_state.IsRedMode)
        {
            WeatherAreaListView.BorderBrush = lineBrush;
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
        Page5Panel.Visibility = _tab == 5 ? Visibility.Visible : Visibility.Collapsed;

        ApplyPalette();
        if (_tab == 4) TempHistoryCanvas.Invalidate();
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
        if (sender is not ComboBox combo) return;
        string? id = GetSelectedTag(combo);
        if (string.IsNullOrEmpty(id)) return;
        if (string.Equals(id, _state.Settings.ProfileId, StringComparison.OrdinalIgnoreCase)) return;

        if (_editingCustomLocationId is not null)
        {
            ExitCustomLocationEditMode();
        }
        _state.SwitchProfile(id);
        SyncLocationWeatherUiAfterChange(forceRebuildProfiles: false);
    }

    private void SyncLocationWeatherUiAfterChange(bool forceRebuildProfiles = true)
    {
        _loading = true;
        try
        {
            PopulateProfilesIfChanged(force: forceRebuildProfiles);
            SelectByTag(ProfileCombo, _state.Settings.ProfileId);
            SelectByTag(LocProfileCombo, _state.Settings.ProfileId);
            PopulateWeatherAreaListIfChanged(force: false);
            PopulateMunicipalitiesIfChanged(force: true);
            PopulateTempAreasIfChanged(force: true);
        }
        finally
        {
            _loading = false;
        }
        UpdateSelectedLocationInfo();
    }

    private void OnWeatherAreaSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            PopulateWeatherAreaListIfChanged(force: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnWeatherAreaSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (WeatherAreaListView.SelectedItem is not WeatherAreaOption option) return;
        if (string.Equals(option.Code, _state.CurrentProfile.JmaSubarea, StringComparison.Ordinal)) return;

        var area = JmaAreaCatalog.Default.FindClass10(option.Code);
        if (area is null) return;

        _state.UpdateCurrentWeatherArea(area.Code, area.DefaultMunicipalityCode, tempAreaName: null);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnMunicipalitySearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            PopulateMunicipalitiesIfChanged(force: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnMunicipalityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        string? munCode = GetSelectedTag(MunicipalityCombo);
        if (string.IsNullOrWhiteSpace(munCode)) return;
        if (string.Equals(munCode, _state.CurrentProfile.MunicipalityCode, StringComparison.Ordinal)) return;

        var current = _state.CurrentProfile;
        string? tempOverride = string.IsNullOrWhiteSpace(current.JmaTempArea) ? null : current.JmaTempArea;
        _state.UpdateCurrentWeatherArea(current.JmaSubarea, munCode, tempOverride);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnTempAreaChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        string? tag = GetSelectedTag(TempAreaCombo);
        if (string.IsNullOrEmpty(tag)) return;

        string? tempAreaName = tag == AutoWeatherPresetTag ? null : tag;
        string currentTemp = _state.CurrentProfile.JmaTempArea ?? string.Empty;
        if (string.Equals(tempAreaName ?? string.Empty, currentTemp, StringComparison.Ordinal)) return;

        var current = _state.CurrentProfile;
        _state.UpdateCurrentWeatherArea(current.JmaSubarea, current.MunicipalityCode, tempAreaName);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnResetWeatherAreaClick(object sender, RoutedEventArgs e)
    {
        _state.UpdateCurrentWeatherArea(null, null, null, clearPresetOverride: true);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnCustomWeatherAreaSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            string? selectedMun = GetSelectedTag(CustomMunicipalityCombo);
            string? selectedAreaTag = GetSelectedTag(CustomWeatherAreaCombo);
            PopulateCustomWeatherAreaChoices(CustomWeatherAreaSearchBox.Text, selectedAreaTag);
            string? class10Code = GetSelectedCustomClass10Code();
            if (!string.IsNullOrEmpty(class10Code) && !string.IsNullOrEmpty(selectedMun) && selectedMun != AutoWeatherPresetTag)
            {
                SelectByTag(CustomMunicipalityCombo, selectedMun);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnCustomWeatherAreaChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            PopulateCustomMunicipalityChoices(GetSelectedCustomClass10Code(), selectedMunicipalityCode: null);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnEditCustomLocationClick(object sender, RoutedEventArgs e)
    {
        string currentId = _state.Settings.ProfileId;
        var entry = _state.Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, currentId, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return;

        _editingCustomLocationId = entry.Id;
        CustomLocationFormTitle.Text = $"地点を編集: {entry.Label}";
        AddCustomLocationBtn.Content = "変更を保存";
        CancelEditCustomLocationBtn.Visibility = Visibility.Visible;

        _loading = true;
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
            _loading = false;
        }
        CustomLocationStatusText.Text = "内容を編集して「変更を保存」を押してください。";
    }

    private void OnCancelEditCustomLocationClick(object sender, RoutedEventArgs e)
    {
        ExitCustomLocationEditMode();
        CustomLocationStatusText.Text = "編集をキャンセルしました。";
    }

    private void ExitCustomLocationEditMode()
    {
        _editingCustomLocationId = null;
        CustomLocationFormTitle.Text = "カスタム地点を追加";
        AddCustomLocationBtn.Content = "地点を追加して選択";
        CancelEditCustomLocationBtn.Visibility = Visibility.Collapsed;

        _loading = true;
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
            _loading = false;
        }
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

        _loading = true;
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
            _loading = false;
        }
        _state.SwitchProfile(entry.Id);
        SyncLocationWeatherUiAfterChange();
    }

    private void OnDeleteCustomLocationClick(object sender, RoutedEventArgs e)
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

    private void OnPage3SettingChanged(object sender, RoutedEventArgs e) => SavePage3Settings();

    private void OnExportFormatChanged(object sender, SelectionChangedEventArgs e) => SavePage3Settings();

    private void SavePage3Settings()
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
