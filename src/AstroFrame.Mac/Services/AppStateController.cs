using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Export;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Services;

/// <summary>
/// Mac 版フェーズ3の状態・タイマー・外部データ取得・自動動作・連携・テーマ／フォント・設定永続化を一元管理する。
/// </summary>
public sealed class AppStateController
{
    public static AppStateController Instance { get; } = new();

    public event Action? StateRefreshed;
    public event Action<string>? ScreenChanged;
    public event Action<bool>? FullScreenRequested;
    public event Action? ClockTicked;

    private readonly MacSettingsStore _store = new();
    private readonly MacKeychainService _keychain = new();
    private readonly MacAutostartService _autostart = new();
    private readonly MacPowerService _power = new();
    private readonly MacNetworkDataService _network;
    private readonly MacSettingsDocument _document;
    private readonly HashSet<string> _knownWarningCodes = new(StringComparer.Ordinal);
    private bool _hasInitialWarningBaseline;

    private IPlatformSettings? _platformSettings;
    private DispatcherTimer? _minuteTimer;
    private DispatcherTimer? _secondTimer;
    private DispatcherTimer? _photoTimer;
    private DispatcherTimer? _aircraftTimer;
    private bool _started;

    private DateTimeOffset? _manualHoldUntil;
    private DateTimeOffset? _lastWeatherCheckAt;
    private DateTimeOffset? _lastSatelliteCheckAt;
    private DateTimeOffset? _lastCalendarCheckAt;
    private DateTimeOffset? _lastSwitchBotFetchAt;
    private DateTimeOffset? _lastShiftAt;
    private int _shiftPhase;
    private bool _isBusy;
    private bool _pendingRefresh;
    private bool _pendingForce;
    private int _refreshGeneration;

    public AppSettings Settings => _document.Settings;
    public MacWindowPlacement WindowPlacement => _document.Window;
    public MacPhotoService Photos { get; } = new();
    public MacKeychainService Keychain => _keychain;
    public MacAutostartService Autostart => _autostart;
    public MacPowerService Power => _power;
    public string SettingsFilePath => _store.FilePath;
    public string DataDirectoryPath => _store.DirectoryPath;

    public bool ClockShowSeconds
    {
        get => _document.ClockShowSeconds;
        set => _document.ClockShowSeconds = value;
    }

    public bool PreventSleep
    {
        get => _document.PreventSleep;
        set => _document.PreventSleep = value;
    }

    public bool CheckUpdatesOnStartup
    {
        get => _document.CheckUpdatesOnStartup;
        set => _document.CheckUpdatesOnStartup = value;
    }

    public string CurrentFontFamilyName => MacFontCatalog.NormalizeFontKey(_document.MacFontFamily);
    public FontFamily CurrentFontFamily => MacFontCatalog.ResolveFontFamily(_document.MacFontFamily);

    public string CurrentScreen { get; private set; }
    public bool IsDarkTheme { get; private set; } = true;
    public bool IsRedMode => Settings.RedMode;
    public bool IsFullScreen { get; private set; }
    public double ShiftOffsetX { get; private set; }
    public double ShiftOffsetY { get; private set; }

    public WeatherSnapshot? Weather { get; private set; }
    public IssPass? NextIssPass { get; private set; }
    public bool HasIssTle { get; private set; }
    public bool IssTleIsStale { get; private set; }
    public DateTimeOffset? IssTleFetchedAt { get; private set; }

    public IReadOnlyList<SatelliteEntry> SatelliteEntries { get; private set; } = Array.Empty<SatelliteEntry>();
    public IReadOnlyList<AircraftInfo> AircraftList { get; private set; } = Array.Empty<AircraftInfo>();
    public DateTimeOffset? AircraftFetchedAt { get; private set; }
    public bool AircraftIsStale { get; private set; }

    public IReadOnlyList<IcalEvent> CalendarEvents { get; private set; } = Array.Empty<IcalEvent>();
    public DateTimeOffset? CalendarFetchedAt { get; private set; }
    public string? CalendarError { get; private set; }

    public IReadOnlyList<SwitchBotReading> SwitchBotReadings { get; private set; } = Array.Empty<SwitchBotReading>();
    public string? StatusMessage { get; private set; }

    public bool HasUpdateAvailable { get; private set; }
    public string? LatestReleaseTag { get; private set; }
    public string? LatestReleaseUrl { get; private set; }
    public string? UpdateStatusMessage { get; private set; }
    public bool UpdateBannerDismissed { get; private set; }

    public LocationProfile CurrentProfile => LocationProfile.Resolve(Settings);

    public TimeSpan WeatherOldDataThreshold =>
        TimeSpan.FromMinutes(Math.Max(JmaWeatherParser.OldDataThreshold.TotalMinutes, Settings.WeatherRefreshIntervalMinutes * 2));

    public ThemePalette GetPalette() => ThemePalette.Get(IsDarkTheme, IsRedMode);

    private AppStateController()
    {
        _network = new MacNetworkDataService(_store, _keychain);
        _document = _store.Load();
        CurrentScreen = _document.Settings.Screen;
        Photos.Reload(_document.Settings.PhotoDirectory);
        _lastShiftAt = DateTimeOffset.Now;
        UpdateTheme(DateTimeOffset.Now);
    }

    public void AttachPlatformSettings(IPlatformSettings? platformSettings)
    {
        if (ReferenceEquals(_platformSettings, platformSettings))
        {
            return;
        }
        if (_platformSettings is not null)
        {
            _platformSettings.ColorValuesChanged -= OnPlatformColorValuesChanged;
        }
        _platformSettings = platformSettings;
        if (_platformSettings is not null)
        {
            _platformSettings.ColorValuesChanged += OnPlatformColorValuesChanged;
        }
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }
        _started = true;

        var now = DateTimeOffset.Now;
        _lastShiftAt = now;
        Settings.Autostart = _autostart.IsEnabled();
        ApplyPreventSleepPolicy();
        UpdateTheme(now);

        _minuteTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(ScheduleLogic.SecondsToNextMinute(now)),
        };
        _minuteTimer.Tick += OnMinuteTimerTick;
        _minuteTimer.Start();

        _secondTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _secondTimer.Tick += OnSecondTimerTick;
        _secondTimer.Start();

        _photoTimer = new DispatcherTimer();
        _photoTimer.Tick += OnPhotoTimerTick;
        RestartPhotoTimer();

        _aircraftTimer = new DispatcherTimer();
        _aircraftTimer.Tick += OnAircraftTimerTick;
        RestartAircraftTimer();

        _ = RefreshAllAsync(force: false);

        if (_document.CheckUpdatesOnStartup)
        {
            _ = CheckForUpdateAsync(isStartup: true);
        }
    }

    public void Stop()
    {
        if (_platformSettings is not null)
        {
            _platformSettings.ColorValuesChanged -= OnPlatformColorValuesChanged;
            _platformSettings = null;
        }
        if (_minuteTimer is not null)
        {
            _minuteTimer.Stop();
            _minuteTimer.Tick -= OnMinuteTimerTick;
            _minuteTimer = null;
        }
        if (_secondTimer is not null)
        {
            _secondTimer.Stop();
            _secondTimer.Tick -= OnSecondTimerTick;
            _secondTimer = null;
        }
        if (_photoTimer is not null)
        {
            _photoTimer.Stop();
            _photoTimer.Tick -= OnPhotoTimerTick;
            _photoTimer = null;
        }
        if (_aircraftTimer is not null)
        {
            _aircraftTimer.Stop();
            _aircraftTimer.Tick -= OnAircraftTimerTick;
            _aircraftTimer = null;
        }
        _power.Release();
        _started = false;
    }

    public string? ApplyPreventSleepPolicy()
    {
        var (_, error) = _power.ApplyPreventSleep(_document.PreventSleep);
        return error;
    }

    public void SaveSettings()
    {
        _document.Settings.Normalize();
        _document.MacFontFamily = MacFontCatalog.NormalizeFontKey(_document.MacFontFamily);
        _store.Save(_document);
        ApplyPreventSleepPolicy();
        UpdateTheme(DateTimeOffset.Now);
        RestartPhotoTimer();
        RestartAircraftTimer();
        StateRefreshed?.Invoke();
    }

    public void SetFontFamily(string fontKey)
    {
        _document.MacFontFamily = MacFontCatalog.NormalizeFontKey(fontKey);
        SaveSettings();
    }

    public void SetPhotoDirectory(string? directory)
    {
        string? normalized = string.IsNullOrWhiteSpace(directory) ? null : directory.Trim();
        Settings.PhotoDirectory = normalized;
        Photos.Reload(normalized);
        SaveSettings();
    }

    public void AdvancePhoto()
    {
        Photos.Next(Settings.PhotoDirectory);
        StateRefreshed?.Invoke();
    }

    public void TogglePhotoPause()
    {
        Settings.PhotoPaused = !Settings.PhotoPaused;
        SaveSettings();
    }

    public void SaveWindowPlacement(double width, double height, int x, int y)
    {
        _document.Window.Width = width;
        _document.Window.Height = height;
        _document.Window.X = x;
        _document.Window.Y = y;
        _document.Window.Normalize();
        _store.Save(_document);
    }

    public bool IsStarLayerVisible() =>
        CurrentScreen == "starchart"
        || (CurrentScreen == "home" && Settings.HomeContent == "star");

    public void NavigateTo(string screenId) => NavigateTo(screenId, isManual: true);

    public void NavigateTo(string screenId, bool isManual)
    {
        if (!ScheduleLogic.AllScreens.Contains(screenId))
        {
            screenId = "home";
        }
        if (isManual)
        {
            _manualHoldUntil = DateTimeOffset.Now.AddMinutes(30);
        }
        if (CurrentScreen == screenId)
        {
            return;
        }
        CurrentScreen = screenId;
        Settings.Screen = screenId;
        _store.Save(_document);
        ScreenChanged?.Invoke(screenId);

        if (IsStarLayerVisible())
        {
            _ = RefreshAircraftAsync(fromEntry: true);
        }
    }

    public void CycleScreen(int direction)
    {
        string next = ScheduleLogic.CycleScreen(CurrentScreen, direction);
        NavigateTo(next, isManual: true);
    }

    public void RefreshNow()
    {
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();
        ClockTicked?.Invoke();
        _ = RefreshAllAsync(force: true);
    }

    public void RequestFullScreen(bool enable)
    {
        IsFullScreen = enable;
        Settings.IsFullScreen = enable;
        _store.Save(_document);
        FullScreenRequested?.Invoke(enable);
    }

    public void SyncFullScreenState(bool isFullScreen)
    {
        IsFullScreen = isFullScreen;
    }

    public void SwitchProfile(string profileId)
    {
        var previous = CurrentProfile;
        Settings.ProfileId = profileId;
        Settings.Normalize();
        var next = CurrentProfile;

        bool idChanged = !string.Equals(previous.Id, next.Id, StringComparison.OrdinalIgnoreCase);
        bool resetWeather = ScheduleLogic.ShouldResetWeatherState(previous, next);
        bool resetWarnings = ScheduleLogic.ShouldResetWarningBaseline(previous, next);

        if (resetWarnings)
        {
            _knownWarningCodes.Clear();
            _hasInitialWarningBaseline = false;
        }
        if (resetWeather)
        {
            Weather = null;
        }
        if (idChanged)
        {
            _lastWeatherCheckAt = null;
            _lastSatelliteCheckAt = null;
            NextIssPass = null;
            HasIssTle = false;
            IssTleIsStale = false;
            IssTleFetchedAt = null;
            AircraftList = Array.Empty<AircraftInfo>();
            AircraftFetchedAt = null;
            AircraftIsStale = false;
            StatusMessage = null;
            _refreshGeneration++;
        }

        _store.Save(_document);
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();

        _ = RefreshAllAsync(force: true);
    }

    public bool HasCurrentWeatherAreaOverride() =>
        LocationProfile.GetMappingFlags(Settings).HasAnyManualOverride;

    public CustomLocationEntry? DuplicateCurrentPresetAsCustom()
    {
        if (!LocationProfile.IsPresetId(Settings.ProfileId))
        {
            return null;
        }
        var entry = LocationProfile.DuplicatePresetAsCustom(Settings, Settings.ProfileId);
        SwitchProfile(entry.Id);
        return entry;
    }

    public CustomLocationEntry AddCustomLocation(string label, double latitude, double longitude)
    {
        string id = $"custom_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        int seq = 1;
        while (Settings.CustomLocations.Any(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            seq++;
            id = $"custom_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{seq}";
        }

        var entry = new CustomLocationEntry
        {
            Id = id,
            Label = label.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            WeatherPresetId = null,
        };
        Settings.CustomLocations.Add(entry);
        SwitchProfile(entry.Id);
        return entry;
    }

    public (bool Success, CustomLocationEntry? Entry, bool CoordinatesChanged) UpdateCustomLocation(
        string id,
        string label,
        double latitude,
        double longitude)
    {
        var existing = Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return (false, null, false);
        }

        var previous = CurrentProfile;
        bool coordsChanged = Math.Abs(existing.Latitude - latitude) > 1e-6
            || Math.Abs(existing.Longitude - longitude) > 1e-6;
        LocationProfile.UpdateCustomLocationCoordinates(existing, latitude, longitude, label);
        ApplyProfileMutation(previous, coordsChanged);
        return (true, existing, coordsChanged);
    }

    public void UpdateCurrentForecastArea(string class10Code)
    {
        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            return;
        }
        var custom = Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
        if (custom is null)
        {
            return;
        }

        var previous = CurrentProfile;
        if (!LocationProfile.ApplyManualForecastArea(custom, class10Code))
        {
            return;
        }
        ApplyProfileMutation(previous, coordinatesChanged: false);
    }

    public void UpdateCurrentWarningMunicipality(string? municipalityCode)
    {
        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            return;
        }
        var custom = Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
        if (custom is null)
        {
            return;
        }

        var previous = CurrentProfile;
        if (!LocationProfile.ApplyManualWarningMunicipality(custom, municipalityCode))
        {
            return;
        }
        ApplyProfileMutation(previous, coordinatesChanged: false);
    }

    public void UpdateCurrentTempArea(string? tempAreaName)
    {
        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            return;
        }
        var custom = Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
        if (custom is null)
        {
            return;
        }

        var previous = CurrentProfile;
        LocationProfile.ApplyManualTempArea(custom, tempAreaName);
        ApplyProfileMutation(previous, coordinatesChanged: false);
    }

    public void ResetCurrentWeatherMappingToAuto()
    {
        var previous = CurrentProfile;
        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            Settings.WeatherAreaOverrides.Remove(Settings.ProfileId);
        }
        else
        {
            var custom = Settings.CustomLocations.FirstOrDefault(c =>
                string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
            if (custom is null)
            {
                return;
            }
            LocationProfile.ResetAutoWeatherMapping(custom);
        }
        ApplyProfileMutation(previous, coordinatesChanged: false);
    }

    public void ApplyProfileMutation(LocationProfile previousProfile, bool coordinatesChanged)
    {
        Settings.Normalize();
        var next = CurrentProfile;

        bool resetWeather = ScheduleLogic.ShouldResetWeatherState(previousProfile, next);
        bool resetWarnings = ScheduleLogic.ShouldResetWarningBaseline(previousProfile, next);

        if (resetWarnings)
        {
            _knownWarningCodes.Clear();
            _hasInitialWarningBaseline = false;
        }
        if (resetWeather)
        {
            Weather = null;
            _lastWeatherCheckAt = null;
            _refreshGeneration++;
        }
        if (coordinatesChanged)
        {
            NextIssPass = null;
            HasIssTle = false;
            IssTleIsStale = false;
            IssTleFetchedAt = null;
            AircraftList = Array.Empty<AircraftInfo>();
            AircraftFetchedAt = null;
            AircraftIsStale = false;
            _lastSatelliteCheckAt = null;
            _refreshGeneration++;
        }

        _store.Save(_document);
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();

        if (resetWeather || coordinatesChanged)
        {
            _ = RefreshAllAsync(force: true);
        }
    }

    public IReadOnlyList<string> GetAvailableTempAreasForCurrentOffice()
    {
        var live = Weather?.Forecast?.AvailableTempAreas;
        if (live is { Count: > 0 })
        {
            return live;
        }
        string forecastOffice = JmaWeatherParser.GetForecastOfficeCode(CurrentProfile.JmaOffice);
        if (string.IsNullOrWhiteSpace(forecastOffice))
        {
            return Array.Empty<string>();
        }
        string? cachedJson = _store.ReadText($"weather_forecast_{forecastOffice}.json");
        return JmaWeatherParser.ExtractTempAreas(cachedJson);
    }

    public string? ReadTemperatureHistoryCsv() => _store.ReadText("temperature_history.csv");

    public string? ReadBatteryHistoryCsv() => _store.ReadText("battery_history.csv");

    public void DeleteCacheFile(string fileName) => _store.DeleteFile(fileName);

    public IReadOnlyList<TemperatureSample> LoadTemperatureHistory() =>
        SwitchBotSigner.ParseHistoryCsv(_store.ReadText("temperature_history.csv"));

    public string GetHomeSwitchBotSummary()
    {
        if (!Settings.SwitchBotEnabled || SwitchBotReadings.Count == 0)
        {
            return string.Empty;
        }
        var target = !string.IsNullOrEmpty(Settings.SwitchBotHomeDeviceId)
            ? SwitchBotReadings.FirstOrDefault(r => r.DeviceId == Settings.SwitchBotHomeDeviceId) ?? SwitchBotReadings[0]
            : SwitchBotReadings[0];
        return SwitchBotSigner.FormatHomeSummary(target);
    }

    public async Task<(IReadOnlyList<SwitchBotDiscoveredDevice> Devices, string? Error)> FetchSwitchBotDevicesAsync(string token, string secret) =>
        await _network.FetchSwitchBotDevicesAsync(token, secret);

    /// <summary>
    /// Windows 版互換バックアップ JSON から設定と履歴（気温・電池）を復元する。
    /// Mac 固有設定（ウィンドウ配置・フォント・画面・実際の LaunchAgent 状態）とキーチェーン認証情報は保持する。
    /// </summary>
    public (bool Success, string? Error) ImportBackup(AppDataBackupData backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        string? prevSettings = _store.ReadText(MacSettingsStore.FileName);
        string? prevTemp = _store.ReadText("temperature_history.csv");
        string? prevBattery = _store.ReadText("battery_history.csv");

        var cloned = AppSettings.FromJson(backup.Settings.ToJson());
        cloned.Screen = CurrentScreen;
        cloned.Autostart = _autostart.IsEnabled();
        cloned.Normalize();

        var previousProfile = CurrentProfile;
        var backupSnapshotDoc = new MacSettingsDocument
        {
            Settings = cloned,
            Window = _document.Window,
            MacFontFamily = _document.MacFontFamily,
            ClockShowSeconds = _document.ClockShowSeconds,
            PreventSleep = _document.PreventSleep,
            CheckUpdatesOnStartup = _document.CheckUpdatesOnStartup,
        };

        bool wroteSettings = false;
        bool wroteTemp = false;
        bool wroteBattery = false;

        try
        {
            if (!_store.Save(backupSnapshotDoc))
            {
                return (false, "設定データの保存に失敗しました。既存データは変更されていません。");
            }
            wroteSettings = true;

            if (!_store.WriteText("temperature_history.csv", backup.TemperatureHistoryCsv ?? string.Empty))
            {
                RollbackBackupFiles(wroteSettings, prevSettings, wroteTemp, prevTemp, wroteBattery, prevBattery);
                return (false, "気温履歴の保存に失敗しました。既存データは変更されていません。");
            }
            wroteTemp = true;

            if (!_store.WriteText("battery_history.csv", backup.BatteryHistoryCsv ?? string.Empty))
            {
                RollbackBackupFiles(wroteSettings, prevSettings, wroteTemp, prevTemp, wroteBattery, prevBattery);
                return (false, "電池履歴の保存に失敗しました。既存データは変更されていません。");
            }
            wroteBattery = true;
        }
        catch
        {
            RollbackBackupFiles(wroteSettings, prevSettings, wroteTemp, prevTemp, wroteBattery, prevBattery);
            return (false, "データの保存に失敗しました。既存データは変更されていません。");
        }

        _document.Settings.CopyFrom(cloned);
        var nextProfile = CurrentProfile;

        if (ScheduleLogic.ShouldResetWarningBaseline(previousProfile, nextProfile))
        {
            _knownWarningCodes.Clear();
            _hasInitialWarningBaseline = false;
        }
        if (ScheduleLogic.ShouldResetWeatherState(previousProfile, nextProfile))
        {
            Weather = null;
        }

        _lastWeatherCheckAt = null;
        _lastSatelliteCheckAt = null;
        _lastCalendarCheckAt = null;
        _lastSwitchBotFetchAt = null;
        NextIssPass = null;
        HasIssTle = false;
        IssTleIsStale = false;
        IssTleFetchedAt = null;
        SatelliteEntries = Array.Empty<SatelliteEntry>();
        AircraftList = Array.Empty<AircraftInfo>();
        AircraftFetchedAt = null;
        AircraftIsStale = false;
        SwitchBotReadings = Array.Empty<SwitchBotReading>();
        CalendarEvents = Array.Empty<IcalEvent>();
        CalendarFetchedAt = null;
        CalendarError = null;
        StatusMessage = null;
        _refreshGeneration++;

        Photos.Reload(Settings.PhotoDirectory);
        ApplyPreventSleepPolicy();
        UpdateTheme(DateTimeOffset.Now);
        RestartPhotoTimer();
        RestartAircraftTimer();
        StateRefreshed?.Invoke();

        _ = RefreshAllAsync(force: true);
        return (true, null);
    }

    private void RollbackBackupFiles(
        bool wroteSettings, string? prevSettings,
        bool wroteTemp, string? prevTemp,
        bool wroteBattery, string? prevBattery)
    {
        if (wroteSettings)
        {
            if (prevSettings is not null) _store.WriteText(MacSettingsStore.FileName, prevSettings);
            else _store.DeleteFile(MacSettingsStore.FileName);
        }
        if (wroteTemp)
        {
            if (prevTemp is not null) _store.WriteText("temperature_history.csv", prevTemp);
            else _store.DeleteFile("temperature_history.csv");
        }
        if (wroteBattery)
        {
            if (prevBattery is not null) _store.WriteText("battery_history.csv", prevBattery);
            else _store.DeleteFile("battery_history.csv");
        }
    }

    public async Task<(bool HasUpdate, ReleaseInfo? Release, string Message)> CheckForUpdateAsync(bool isStartup = false)
    {
        var (hasUpdate, release, message) = await _network.CheckForUpdateAsync();
        HasUpdateAvailable = hasUpdate;
        LatestReleaseTag = release?.Tag;
        LatestReleaseUrl = release?.Url;
        UpdateStatusMessage = message;
        if (hasUpdate)
        {
            UpdateBannerDismissed = false;
        }
        if (!isStartup || hasUpdate)
        {
            StateRefreshed?.Invoke();
        }
        return (hasUpdate, release, message);
    }

    public void DismissUpdateBanner()
    {
        UpdateBannerDismissed = true;
        StateRefreshed?.Invoke();
    }

    public async Task RefreshAllAsync(bool force)
    {
        if (_isBusy)
        {
            _pendingRefresh = true;
            _pendingForce |= force;
            return;
        }
        _isBusy = true;
        bool currentForce = force;
        try
        {
            do
            {
                _pendingRefresh = false;
                var requestedProfile = CurrentProfile;
                int gen = ++_refreshGeneration;
                var utcNow = DateTimeOffset.UtcNow;
                var localNow = DateTimeOffset.Now;

                bool fetchWeather = currentForce
                    || !_lastWeatherCheckAt.HasValue
                    || (utcNow - _lastWeatherCheckAt.Value).TotalMinutes >= Settings.WeatherRefreshIntervalMinutes;
                bool fetchSat = currentForce
                    || !_lastSatelliteCheckAt.HasValue
                    || (utcNow - _lastSatelliteCheckAt.Value).TotalMinutes >= Settings.SatelliteRefreshIntervalMinutes;
                bool fetchCal = Settings.GoogleCalendarEnabled
                    && Settings.GoogleCalendars.Count > 0
                    && (currentForce
                        || !_lastCalendarCheckAt.HasValue
                        || (utcNow - _lastCalendarCheckAt.Value).TotalMinutes >= Settings.CalendarRefreshIntervalMinutes);
                bool fetchSb = Settings.SwitchBotEnabled
                    && Settings.SwitchBotDevices.Count > 0
                    && (currentForce
                        || !_lastSwitchBotFetchAt.HasValue
                        || (localNow - _lastSwitchBotFetchAt.Value).TotalMinutes >= Settings.SwitchBotRefreshIntervalMinutes);

                var weatherTask = _network.LoadWeatherAsync(
                    requestedProfile,
                    currentForce,
                    allowFetch: fetchWeather,
                    Settings.WeatherRefreshIntervalMinutes);
                var issTask = _network.LoadIssTleAsync(
                    allowFetch: fetchSat,
                    Settings.SatelliteRefreshIntervalMinutes,
                    force: currentForce);
                var satTask = Settings.StarSatellites
                    ? _network.LoadSatellitesAsync(
                        allowFetch: fetchSat,
                        Settings.SatelliteRefreshIntervalMinutes,
                        force: currentForce)
                    : Task.FromResult<IReadOnlyList<SatelliteEntry>>(Array.Empty<SatelliteEntry>());
                var calTask = _network.LoadCalendarsAsync(Settings, currentForce, allowFetch: fetchCal);

                await Task.WhenAll(weatherTask, issTask, satTask, calTask);

                if (fetchWeather) _lastWeatherCheckAt = utcNow;
                if (fetchSat) _lastSatelliteCheckAt = utcNow;
                if (fetchCal) _lastCalendarCheckAt = utcNow;

                // 取得中に別地点へ切り替わっていたら古い結果を破棄し、新地点で再取得する
                if (!string.Equals(CurrentProfile.Id, requestedProfile.Id, StringComparison.OrdinalIgnoreCase)
                    || gen != _refreshGeneration)
                {
                    if (_pendingRefresh)
                    {
                        currentForce = _pendingForce;
                        _pendingForce = false;
                    }
                    else
                    {
                        currentForce = true;
                        _pendingRefresh = true;
                    }
                    continue;
                }

                var snapshot = weatherTask.Result;
                bool hasNewWarning = false;
                var currentCodes = snapshot.Warnings.Select(w => w.Code).ToList();
                if (_hasInitialWarningBaseline && currentCodes.Count > 0)
                {
                    hasNewWarning = ScheduleLogic.HasNewWarning(_knownWarningCodes, currentCodes);
                }
                _knownWarningCodes.Clear();
                foreach (var c in currentCodes)
                {
                    _knownWarningCodes.Add(c);
                }
                _hasInitialWarningBaseline = true;
                Weather = snapshot;

                var (issTle, issFetchedAt, issStale) = issTask.Result;
                HasIssTle = issTle is not null;
                IssTleFetchedAt = issFetchedAt;
                IssTleIsStale = issStale;
                NextIssPass = issTle is not null
                    ? TlePropagator.FindNextIssPass(issTle, DateTimeOffset.Now, requestedProfile.Latitude, requestedProfile.Longitude)
                    : null;
                SatelliteEntries = satTask.Result;

                var calResult = calTask.Result;
                CalendarEvents = calResult.Events;
                CalendarFetchedAt = calResult.FetchedAt;
                CalendarError = calResult.Error;

                if (fetchSb)
                {
                    SwitchBotReadings = await _network.FetchSwitchBotAsync(Settings, allowFetch: true);
                    _lastSwitchBotFetchAt = DateTimeOffset.Now;
                }

                if (IsStarLayerVisible())
                {
                    await RefreshAircraftAsync(fromEntry: true);
                }

                if (!string.Equals(CurrentProfile.Id, requestedProfile.Id, StringComparison.OrdinalIgnoreCase)
                    || gen != _refreshGeneration)
                {
                    if (_pendingRefresh)
                    {
                        currentForce = _pendingForce;
                        _pendingForce = false;
                    }
                    else
                    {
                        currentForce = true;
                        _pendingRefresh = true;
                    }
                    continue;
                }

                if (hasNewWarning && CurrentScreen != "home" && CurrentScreen != "settings")
                {
                    StatusMessage = "新しい警報・注意報が発表されたためホームへ切り替えました。";
                    NavigateTo("home", isManual: false);
                }
                else
                {
                    StatusMessage = snapshot.IsStale ? $"天気更新失敗（前回値表示）: {snapshot.ErrorMessage}" : null;
                }

                UpdateTheme(DateTimeOffset.Now);
                StateRefreshed?.Invoke();

                if (_pendingRefresh)
                {
                    currentForce = _pendingForce;
                    _pendingForce = false;
                }
            }
            while (_pendingRefresh);
        }
        catch (Exception ex)
        {
            _store.AppendLog($"[更新エラー] {ex}");
            StatusMessage = $"更新中にエラーが発生しました: {ex.Message}";
            StateRefreshed?.Invoke();
        }
        finally
        {
            _pendingRefresh = false;
            _pendingForce = false;
            _isBusy = false;
        }
    }

    public async Task RefreshAircraftAsync(bool fromEntry)
    {
        if (!Settings.StarAircraft || !IsStarLayerVisible())
        {
            if (!Settings.StarAircraft)
            {
                AircraftList = Array.Empty<AircraftInfo>();
                AircraftFetchedAt = null;
                AircraftIsStale = false;
            }
            return;
        }

        if (!fromEntry && AircraftFetchedAt.HasValue)
        {
            if ((DateTimeOffset.Now - AircraftFetchedAt.Value).TotalSeconds < Settings.AircraftRefreshIntervalMinutes * 60)
            {
                return;
            }
        }

        var profile = CurrentProfile;
        var (list, fetchedAt, _) = await _network.FetchAircraftAsync(profile.Latitude, profile.Longitude, allowFetch: true);
        if (list is not null)
        {
            AircraftList = list;
            AircraftFetchedAt = fetchedAt;
            AircraftIsStale = false;
        }
        else if (AircraftFetchedAt.HasValue)
        {
            double age = (DateTimeOffset.Now - AircraftFetchedAt.Value).TotalSeconds;
            long maxStaleAge = Math.Max(AircraftFilter.StaleMaxAgeSeconds, Settings.AircraftRefreshIntervalMinutes * 120L);
            if (age <= maxStaleAge)
            {
                AircraftIsStale = true;
            }
            else
            {
                AircraftList = Array.Empty<AircraftInfo>();
                AircraftIsStale = true;
            }
        }
        StateRefreshed?.Invoke();
    }

    private void OnMinuteTimerTick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.Now;
        if (_minuteTimer is not null)
        {
            _minuteTimer.Interval = TimeSpan.FromSeconds(ScheduleLogic.SecondsToNextMinute(now));
        }

        UpdateTheme(now);
        UpdateBurnInShift(now);

        // 時間帯自動切替（手動切替後30分は保持）
        if (Settings.AutoSwitch
            && (!_manualHoldUntil.HasValue || now >= _manualHoldUntil.Value))
        {
            var profile = CurrentProfile;
            var sun = AstronomyCalculator.GetSunEvents(
                profile.Latitude,
                profile.Longitude,
                AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day));
            DateTimeOffset? dusk = sun.AstronomicalDuskJd.HasValue
                ? AstronomyCalculator.JdToDateTimeOffset(sun.AstronomicalDuskJd.Value).ToOffset(now.Offset)
                : null;
            string target = ScheduleLogic.GetAutoScreen(now.Hour, now, dusk);
            if (target != CurrentScreen)
            {
                NavigateTo(target, isManual: false);
            }
        }

        var utcNow = DateTimeOffset.UtcNow;
        bool weatherDue = !_lastWeatherCheckAt.HasValue
            || (utcNow - _lastWeatherCheckAt.Value).TotalMinutes >= Settings.WeatherRefreshIntervalMinutes;
        bool satDue = !_lastSatelliteCheckAt.HasValue
            || (utcNow - _lastSatelliteCheckAt.Value).TotalMinutes >= Settings.SatelliteRefreshIntervalMinutes;
        bool calDue = Settings.GoogleCalendarEnabled
            && Settings.GoogleCalendars.Count > 0
            && (!_lastCalendarCheckAt.HasValue
                || (utcNow - _lastCalendarCheckAt.Value).TotalMinutes >= Settings.CalendarRefreshIntervalMinutes);
        bool sbDue = Settings.SwitchBotEnabled
            && Settings.SwitchBotDevices.Count > 0
            && (!_lastSwitchBotFetchAt.HasValue
                || (now - _lastSwitchBotFetchAt.Value).TotalMinutes >= Settings.SwitchBotRefreshIntervalMinutes);

        if (weatherDue || satDue || calDue || sbDue)
        {
            _ = RefreshAllAsync(force: false);
        }
        else
        {
            StateRefreshed?.Invoke();
        }
    }

    private void OnSecondTimerTick(object? sender, EventArgs e)
    {
        ClockTicked?.Invoke();
    }

    private void OnPhotoTimerTick(object? sender, EventArgs e)
    {
        if (Settings.PhotoPaused)
        {
            return;
        }
        if (CurrentScreen == "home" && Settings.HomeContent == "photo" && Photos.PhotoCount > 0)
        {
            Photos.Next(Settings.PhotoDirectory);
            StateRefreshed?.Invoke();
        }
    }

    private void OnAircraftTimerTick(object? sender, EventArgs e)
    {
        if (Settings.StarAircraft && IsStarLayerVisible())
        {
            _ = RefreshAircraftAsync(fromEntry: false);
        }
    }

    private void RestartPhotoTimer()
    {
        if (_photoTimer is null)
        {
            return;
        }
        _photoTimer.Stop();
        if (Settings.PhotoPaused)
        {
            return;
        }
        _photoTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(Settings.PhotoIntervalSeconds, 30, 7200));
        _photoTimer.Start();
    }

    private void RestartAircraftTimer()
    {
        if (_aircraftTimer is null)
        {
            return;
        }
        _aircraftTimer.Stop();
        if (!Settings.StarAircraft)
        {
            return;
        }
        int minutes = AppSettings.NormalizeRefreshInterval(
            Settings.AircraftRefreshIntervalMinutes, AppSettings.MinAircraftRefreshIntervalMinutes);
        _aircraftTimer.Interval = TimeSpan.FromMinutes(minutes);
        _aircraftTimer.Start();
    }

    private void UpdateBurnInShift(DateTimeOffset now)
    {
        if (_lastShiftAt.HasValue && (now - _lastShiftAt.Value).TotalMinutes < 30)
        {
            return;
        }
        _lastShiftAt = now;
        _shiftPhase = (_shiftPhase + 1) % 4;
        (ShiftOffsetX, ShiftOffsetY) = _shiftPhase switch
        {
            1 => (1, 0),
            2 => (1, 1),
            3 => (0, 1),
            _ => (0, 0),
        };
    }

    private void OnPlatformColorValuesChanged(object? sender, PlatformColorValues e)
    {
        if (Settings.Theme != "system")
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            UpdateTheme(DateTimeOffset.Now);
            StateRefreshed?.Invoke();
        });
    }

    private void UpdateTheme(DateTimeOffset now)
    {
        IsDarkTheme = Settings.Theme switch
        {
            "light" => false,
            "dark" => true,
            "system" => ComputeSystemIsDark(),
            _ => ComputeAutoIsDark(now),
        };
    }

    private bool ComputeSystemIsDark()
    {
        try
        {
            var colors = _platformSettings?.GetColorValues();
            if (colors is null)
            {
                return true;
            }
            return colors.ThemeVariant == PlatformThemeVariant.Dark;
        }
        catch
        {
            return true;
        }
    }

    private bool ComputeAutoIsDark(DateTimeOffset now)
    {
        var profile = CurrentProfile;
        var sun = AstronomyCalculator.GetSunEvents(
            profile.Latitude,
            profile.Longitude,
            AstronomyCalculator.JstMidnightJd(now.Year, now.Month, now.Day));
        if (!sun.SunriseJd.HasValue || !sun.SunsetJd.HasValue)
        {
            return true;
        }
        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        return jdNow < sun.SunriseJd.Value || jdNow >= sun.SunsetJd.Value;
    }
}
