using System.ComponentModel;
using System.Runtime.CompilerServices;
using AstroFrame.App.Rendering;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Export;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;
using Microsoft.UI.Dispatching;
using Windows.UI.ViewManagement;

namespace AstroFrame.App.Services;

/// <summary>
/// アプリ全体の状態・タイマー・外部データ・自動動作（自動切替、警報割り込み、焼き付き防止、テーマ追従）を管理する。
/// 過剰な MVVM フレームワークを入れず、標準の INotifyPropertyChanged で実装する。
/// </summary>
public sealed class AppStateController : INotifyPropertyChanged
{
    public static AppStateController Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? StateRefreshed;
    public event Action<string>? ScreenChanged;
    public event Action<bool>? FullScreenRequested;

    public AppSettings Settings { get; }
    public PhotoService Photos { get; } = new();

    private readonly StorageService _storage = StorageService.Instance;
    private readonly NetworkDataService _network = NetworkDataService.Instance;
    private readonly HashSet<string> _knownWarningCodes = new(StringComparer.Ordinal);
    private bool _hasInitialWarningBaseline;

    private DispatcherQueue? _dispatcherQueue;
    private DispatcherQueueTimer? _tickTimer;
    private DispatcherQueueTimer? _photoTimer;
    private DispatcherQueueTimer? _aircraftTimer;
    private UISettings? _uiSettings;

    private DateTimeOffset? _manualHoldUntil;
    private DateTimeOffset? _lastBatterySampleAt;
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

    public string CurrentScreen { get; private set; }
    public bool IsDarkTheme { get; private set; } = true;
    public bool IsRedMode => Settings.RedMode;
    public double ShiftOffsetX { get; private set; }
    public double ShiftOffsetY { get; private set; }

    public PowerStatusInfo PowerStatus { get; private set; } = new(false, null, false, true);
    public WeatherSnapshot? Weather { get; private set; }
    public IssPass? NextIssPass { get; private set; }
    public IReadOnlyList<SatelliteEntry> SatelliteEntries { get; private set; } = Array.Empty<SatelliteEntry>();
    public IReadOnlyList<AircraftInfo> AircraftList { get; private set; } = Array.Empty<AircraftInfo>();
    public DateTimeOffset? AircraftFetchedAt { get; private set; }
    public bool AircraftIsStale { get; private set; }

    public IReadOnlyList<IcalEvent> CalendarEvents { get; private set; } = Array.Empty<IcalEvent>();
    public DateTimeOffset? CalendarFetchedAt { get; private set; }
    public string? CalendarError { get; private set; }

    public IReadOnlyList<SwitchBotReading> SwitchBotReadings { get; private set; } = Array.Empty<SwitchBotReading>();
    public string? StatusMessage { get; private set; }

    public LocationProfile CurrentProfile => LocationProfile.Resolve(Settings);

    public TimeSpan WeatherOldDataThreshold =>
        TimeSpan.FromMinutes(Math.Max(JmaWeatherParser.OldDataThreshold.TotalMinutes, Settings.WeatherRefreshIntervalMinutes * 2));

    public ThemePalette GetPalette() => ThemePalette.Get(IsDarkTheme, IsRedMode);

    private AppStateController()
    {
        Settings = AppSettings.FromJson(_storage.ReadText("settings.json"));
        CurrentScreen = Settings.Screen;
        Photos.Reload(Settings.PhotoDirectory);
        try
        {
            _uiSettings = new UISettings();
        }
        catch
        {
            _uiSettings = null;
        }
        UpdateTheme(DateTimeOffset.Now);
    }

    public void Start(DispatcherQueue queue)
    {
        _dispatcherQueue = queue;
        PowerStatus = PowerService.GetStatus();
        ApplyPowerPolicy();
        UpdateTheme(DateTimeOffset.Now);

        if (_uiSettings is not null)
        {
            _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;
        }

        _tickTimer = queue.CreateTimer();
        _tickTimer.IsRepeating = false;
        _tickTimer.Tick += (_, _) => _ = OnTickAsync();

        _photoTimer = queue.CreateTimer();
        _photoTimer.IsRepeating = true;
        _photoTimer.Tick += (_, _) => OnPhotoTimerTick();

        _aircraftTimer = queue.CreateTimer();
        _aircraftTimer.IsRepeating = true;
        _aircraftTimer.Tick += (_, _) => _ = RefreshAircraftAsync(fromEntry: false);

        RestartPhotoTimer();
        RestartAircraftTimer();
        ScheduleNextTick();

        _ = RefreshAllAsync(force: false);
    }

    public void Stop()
    {
        if (_uiSettings is not null)
        {
            _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;
        }
        _tickTimer?.Stop();
        _photoTimer?.Stop();
        _aircraftTimer?.Stop();
        PowerService.ReleaseKeepAwake();
    }

    public void SaveSettings()
    {
        Settings.Normalize();
        _storage.WriteText("settings.json", Settings.ToJson());
        ApplyPowerPolicy();
        UpdateTheme(DateTimeOffset.Now);
        RestartPhotoTimer();
        RestartAircraftTimer();
        NotifyAll();
    }

    /// <summary>
    /// バックアップデータから設定と履歴（気温・電池）を復元する。
    /// 書き込みに失敗した場合は既存ファイルをロールバックし、認証情報（PasswordVault）は変更しない。
    /// </summary>
    public (bool Success, string? Error) ImportBackup(AppDataBackupData backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        string? prevSettings = _storage.ReadText("settings.json");
        string? prevTemp = _storage.ReadText("temperature_history.csv");
        string? prevBattery = _storage.ReadText("battery_history.csv");

        var cloned = AppSettings.FromJson(backup.Settings.ToJson());
        cloned.Screen = CurrentScreen;
        cloned.Normalize();

        var previousProfile = CurrentProfile;
        bool wroteSettings = false;
        bool wroteTemp = false;
        bool wroteBattery = false;

        try
        {
            if (!_storage.WriteText("settings.json", cloned.ToJson()))
            {
                return (false, "設定データの保存に失敗しました。既存データは変更されていません。");
            }
            wroteSettings = true;

            if (!_storage.WriteText("temperature_history.csv", backup.TemperatureHistoryCsv ?? string.Empty))
            {
                RollbackBackupFiles(wroteSettings, prevSettings, wroteTemp, prevTemp, wroteBattery, prevBattery);
                return (false, "気温履歴の保存に失敗しました。既存データは変更されていません。");
            }
            wroteTemp = true;

            if (!_storage.WriteText("battery_history.csv", backup.BatteryHistoryCsv ?? string.Empty))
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

        Settings.CopyFrom(cloned);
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
        ApplyPowerPolicy();
        UpdateTheme(DateTimeOffset.Now);
        RestartPhotoTimer();
        RestartAircraftTimer();
        NotifyAll();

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
            if (prevSettings is not null) _storage.WriteText("settings.json", prevSettings);
            else _storage.DeleteFile("settings.json");
        }
        if (wroteTemp)
        {
            if (prevTemp is not null) _storage.WriteText("temperature_history.csv", prevTemp);
            else _storage.DeleteFile("temperature_history.csv");
        }
        if (wroteBattery)
        {
            if (prevBattery is not null) _storage.WriteText("battery_history.csv", prevBattery);
            else _storage.DeleteFile("battery_history.csv");
        }
    }

    /// <summary>
    /// 地点を安全に切り替え、別予報区の天気・警報ベースラインや古い取得結果をクリアして再取得する。
    /// </summary>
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
            AircraftList = Array.Empty<AircraftInfo>();
            AircraftFetchedAt = null;
            AircraftIsStale = false;
            StatusMessage = null;
            _refreshGeneration++;
        }

        _storage.WriteText("settings.json", Settings.ToJson());
        UpdateTheme(DateTimeOffset.Now);
        NotifyAll();

        _ = RefreshAllAsync(force: true);
    }

    /// <summary>
    /// 現在の地点に予報区・警報対象市区町村・気温対象地点の手動上書きが設定されているか返す。
    /// </summary>
    public bool HasCurrentWeatherAreaOverride() =>
        LocationProfile.GetMappingFlags(Settings).HasAnyManualOverride;

    /// <summary>
    /// 選択中の既定プリセットをカスタム地点として複製し、複製先へ切り替える。
    /// </summary>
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

    /// <summary>
    /// カスタム地点を追加して選択する（気象庁マッピングは座標から自動判定）。
    /// </summary>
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

    /// <summary>
    /// 既存カスタム地点の名称・座標を更新する。手動上書きフラグが立った項目は維持する。
    /// </summary>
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

    /// <summary>
    /// 選択中カスタム地点の天気予報区（class10）を手動設定する（既定プリセット選択中は変更不可）。
    /// </summary>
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

    /// <summary>
    /// 選択中カスタム地点の警報・注意報対象市区町村を手動設定する（空文字・null で自動に戻す）。
    /// </summary>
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

    /// <summary>
    /// 選択中カスタム地点の気温対象地点を手動設定する（空文字・null で自動に戻す）。
    /// </summary>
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

    /// <summary>
    /// 選択中地点の気象庁マッピングを自動判定（既定プリセットは旧上書き解除）へ戻す。
    /// </summary>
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

    /// <summary>
    /// 地点設定（カスタム地点編集・予報区変更等）の保存後処理を一括で行う。
    /// </summary>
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
            AircraftList = Array.Empty<AircraftInfo>();
            AircraftFetchedAt = null;
            AircraftIsStale = false;
            _lastSatelliteCheckAt = null;
            _refreshGeneration++;
        }

        _storage.WriteText("settings.json", Settings.ToJson());
        UpdateTheme(DateTimeOffset.Now);
        NotifyAll();

        if (resetWeather || coordinatesChanged)
        {
            _ = RefreshAllAsync(force: true);
        }
    }

    /// <summary>
    /// 現在の予報オフィスに対応する予報 JSON 内の気温エリア一覧を取得する（ローカルキャッシュ対応）。
    /// </summary>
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
        string? cachedJson = _storage.ReadText($"weather_forecast_{forecastOffice}.json");
        return JmaWeatherParser.ExtractTempAreas(cachedJson);
    }

    public void NavigateTo(string screenId, bool isManual)
    {
        if (!ScheduleLogic.AllScreens.Contains(screenId)) return;
        CurrentScreen = screenId;
        Settings.Screen = screenId;
        if (isManual)
        {
            _manualHoldUntil = DateTimeOffset.Now.AddMinutes(30);
        }
        _storage.WriteText("settings.json", Settings.ToJson());
        ScreenChanged?.Invoke(screenId);
        NotifyChanged(nameof(CurrentScreen));
        StateRefreshed?.Invoke();

        if (IsStarLayerVisible())
        {
            _ = RefreshAircraftAsync(fromEntry: true);
        }
    }

    public void CycleScreen(int dir) => NavigateTo(ScheduleLogic.CycleScreen(CurrentScreen, dir), isManual: true);

    public void RequestFullScreen(bool enable)
    {
        Settings.IsFullScreen = enable;
        SaveSettings();
        FullScreenRequested?.Invoke(enable);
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
        RestartPhotoTimer();
        StateRefreshed?.Invoke();
    }

    public bool IsStarLayerVisible() =>
        CurrentScreen == "starchart"
        || (CurrentScreen == "home" && Settings.HomeContent == "star");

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

                var weatherTask = _network.LoadWeatherAsync(requestedProfile, currentForce, allowFetch: fetchWeather, Settings.WeatherRefreshIntervalMinutes);
                var issTask = _network.LoadIssTleAsync(allowFetch: fetchSat, Settings.SatelliteRefreshIntervalMinutes, force: currentForce);
                var satTask = Settings.StarSatellites
                    ? _network.LoadSatellitesAsync(allowFetch: fetchSat, Settings.SatelliteRefreshIntervalMinutes, force: currentForce)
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
                foreach (var c in currentCodes) _knownWarningCodes.Add(c);
                _hasInitialWarningBaseline = true;
                Weather = snapshot;

                var issTle = issTask.Result;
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

                SampleBatteryIfDue();
                UpdateTheme(DateTimeOffset.Now);
                NotifyAll();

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
            _storage.AppendLog($"[更新エラー] {ex}");
            StatusMessage = $"更新中にエラーが発生しました: {ex.Message}";
            NotifyAll();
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
        NotifyChanged(nameof(AircraftList));
        StateRefreshed?.Invoke();
    }

    public IReadOnlyList<BatterySample> LoadBatteryHistory() =>
        BatteryHistoryStore.ParseCsv(_storage.ReadText("battery_history.csv"));

    public IReadOnlyList<TemperatureSample> LoadTemperatureHistory() =>
        SwitchBotSigner.ParseHistoryCsv(_storage.ReadText("temperature_history.csv"));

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

    private void OnSystemColorValuesChanged(UISettings sender, object args)
    {
        if (Settings.Theme != "system") return;
        _dispatcherQueue?.TryEnqueue(() =>
        {
            UpdateTheme(DateTimeOffset.Now);
            NotifyAll();
        });
    }

    private async Task OnTickAsync()
    {
        try
        {
            var now = DateTimeOffset.Now;
            PowerStatus = PowerService.GetStatus();
            ApplyPowerPolicy();
            SampleBatteryIfDue();
            UpdateTheme(now);
            UpdateBurnInShift(now);

            // 自動切替（手動切替後30分は維持）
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

            // 定期再取得（設定された更新頻度に従う）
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
                await RefreshAllAsync(force: false);
            }
            else
            {
                NotifyAll();
            }
        }
        finally
        {
            ScheduleNextTick();
        }
    }

    private void OnPhotoTimerTick()
    {
        if (Settings.PhotoPaused) return;
        if (CurrentScreen == "home" && Settings.HomeContent == "photo")
        {
            Photos.Next(Settings.PhotoDirectory);
            StateRefreshed?.Invoke();
        }
    }

    private void ScheduleNextTick()
    {
        if (_tickTimer is null) return;
        _tickTimer.Interval = TimeSpan.FromSeconds(ScheduleLogic.SecondsToNextMinute(DateTimeOffset.Now));
        _tickTimer.Start();
    }

    private void RestartPhotoTimer()
    {
        if (_photoTimer is null) return;
        _photoTimer.Stop();
        if (Settings.PhotoPaused) return;
        _photoTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(Settings.PhotoIntervalSeconds, 30, 7200));
        _photoTimer.Start();
    }

    private void RestartAircraftTimer()
    {
        if (_aircraftTimer is null) return;
        _aircraftTimer.Stop();
        _aircraftTimer.Interval = TimeSpan.FromMinutes(Settings.AircraftRefreshIntervalMinutes);
        _aircraftTimer.Start();
    }

    private static void ApplyPowerPolicy()
    {
        PowerService.SetKeepAwake(true);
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
        if (_uiSettings is null) return true;
        try
        {
            var bg = _uiSettings.GetColorValue(UIColorType.Background);
            return ((5 * bg.G) + (2 * bg.R) + bg.B) <= (8 * 128);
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
        if (!sun.SunriseJd.HasValue || !sun.SunsetJd.HasValue) return true;
        double jdNow = AstronomyCalculator.JdFromDateTimeOffset(now);
        return jdNow < sun.SunriseJd.Value || jdNow >= sun.SunsetJd.Value;
    }

    private void UpdateBurnInShift(DateTimeOffset now)
    {
        if (_lastShiftAt.HasValue && (now - _lastShiftAt.Value).TotalMinutes < 30) return;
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

    private void SampleBatteryIfDue()
    {
        if (!PowerStatus.HasBattery || !PowerStatus.Percent.HasValue) return;
        var now = DateTimeOffset.UtcNow;
        if (_lastBatterySampleAt.HasValue && (now - _lastBatterySampleAt.Value).TotalSeconds < BatteryHistoryStore.SampleIntervalSeconds)
        {
            return;
        }
        _lastBatterySampleAt = now;
        var list = BatteryHistoryStore.ParseCsv(_storage.ReadText("battery_history.csv")).ToList();
        list.Add(new BatterySample(now.ToUnixTimeSeconds(), PowerStatus.Percent.Value, PowerStatus.IsCharging, false));
        _storage.WriteText("battery_history.csv", BatteryHistoryStore.FormatCsv(list, now.ToUnixTimeSeconds()));
    }

    private void NotifyAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        StateRefreshed?.Invoke();
    }

    private void NotifyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
