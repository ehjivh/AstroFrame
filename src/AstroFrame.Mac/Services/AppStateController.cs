using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.Weather;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Services;

/// <summary>
/// Mac 版フェーズ2の状態・タイマー・外部データ取得・自動動作・テーマ／フォント・設定永続化を一元管理する。
/// </summary>
public sealed class AppStateController
{
    public static AppStateController Instance { get; } = new();

    public event Action? StateRefreshed;
    public event Action<string>? ScreenChanged;
    public event Action<bool>? FullScreenRequested;
    public event Action? ClockTicked;

    private readonly MacSettingsStore _store = new();
    private readonly MacNetworkDataService _network;
    private readonly MacSettingsDocument _document;
    private readonly HashSet<string> _knownWarningCodes = new(StringComparer.Ordinal);
    private bool _hasInitialWarningBaseline;

    private IPlatformSettings? _platformSettings;
    private DispatcherTimer? _minuteTimer;
    private DispatcherTimer? _secondTimer;
    private DispatcherTimer? _photoTimer;
    private bool _started;

    private DateTimeOffset? _manualHoldUntil;
    private DateTimeOffset? _lastWeatherCheckAt;
    private DateTimeOffset? _lastSatelliteCheckAt;
    private DateTimeOffset? _lastShiftAt;
    private int _shiftPhase;
    private bool _isBusy;
    private bool _pendingRefresh;
    private bool _pendingForce;
    private int _refreshGeneration;

    public AppSettings Settings => _document.Settings;
    public MacWindowPlacement WindowPlacement => _document.Window;
    public MacPhotoService Photos { get; } = new();
    public string SettingsFilePath => _store.FilePath;
    public string DataDirectoryPath => _store.DirectoryPath;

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
    public string? StatusMessage { get; private set; }

    public LocationProfile CurrentProfile => LocationProfile.Resolve(Settings);

    public TimeSpan WeatherOldDataThreshold =>
        TimeSpan.FromMinutes(Math.Max(JmaWeatherParser.OldDataThreshold.TotalMinutes, Settings.WeatherRefreshIntervalMinutes * 2));

    public ThemePalette GetPalette() => ThemePalette.Get(IsDarkTheme, IsRedMode);

    private AppStateController()
    {
        _network = new MacNetworkDataService(_store);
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

        _ = RefreshAllAsync(force: false);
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
        _started = false;
    }

    public void SaveSettings()
    {
        _document.Settings.Normalize();
        _document.MacFontFamily = MacFontCatalog.NormalizeFontKey(_document.MacFontFamily);
        _store.Save(_document);
        UpdateTheme(DateTimeOffset.Now);
        RestartPhotoTimer();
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
            StatusMessage = null;
            _refreshGeneration++;
        }

        _store.Save(_document);
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();

        _ = RefreshAllAsync(force: true);
    }

    public bool HasCurrentWeatherAreaOverride()
    {
        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            return Settings.WeatherAreaOverrides.ContainsKey(Settings.ProfileId);
        }
        var custom = Settings.CustomLocations.FirstOrDefault(c =>
            string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
        if (custom is null)
        {
            return false;
        }
        return !string.IsNullOrWhiteSpace(custom.JmaClass10Code)
            || !string.IsNullOrWhiteSpace(custom.MunicipalityCode)
            || !string.IsNullOrWhiteSpace(custom.JmaTempArea);
    }

    public void UpdateCurrentWeatherArea(
        string? class10Code,
        string? municipalityCode,
        string? tempAreaName,
        bool clearPresetOverride = false)
    {
        var previous = CurrentProfile;

        if (LocationProfile.IsPresetId(Settings.ProfileId))
        {
            if (clearPresetOverride)
            {
                Settings.WeatherAreaOverrides.Remove(Settings.ProfileId);
            }
            else
            {
                Settings.WeatherAreaOverrides[Settings.ProfileId] = new WeatherAreaOverride
                {
                    JmaClass10Code = string.IsNullOrWhiteSpace(class10Code) ? null : class10Code.Trim(),
                    MunicipalityCode = string.IsNullOrWhiteSpace(municipalityCode) ? null : municipalityCode.Trim(),
                    JmaTempArea = string.IsNullOrWhiteSpace(tempAreaName) ? null : tempAreaName.Trim(),
                };
            }
        }
        else
        {
            var custom = Settings.CustomLocations.FirstOrDefault(c =>
                string.Equals(c.Id, Settings.ProfileId, StringComparison.OrdinalIgnoreCase));
            if (custom is not null)
            {
                if (clearPresetOverride)
                {
                    custom.JmaClass10Code = null;
                    custom.MunicipalityCode = null;
                    custom.JmaTempArea = null;
                }
                else
                {
                    custom.JmaClass10Code = string.IsNullOrWhiteSpace(class10Code) ? null : class10Code.Trim();
                    custom.MunicipalityCode = string.IsNullOrWhiteSpace(municipalityCode) ? null : municipalityCode.Trim();
                    custom.JmaTempArea = string.IsNullOrWhiteSpace(tempAreaName) ? null : tempAreaName.Trim();
                }
            }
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

                bool fetchWeather = currentForce
                    || !_lastWeatherCheckAt.HasValue
                    || (utcNow - _lastWeatherCheckAt.Value).TotalMinutes >= Settings.WeatherRefreshIntervalMinutes;
                bool fetchSat = currentForce
                    || !_lastSatelliteCheckAt.HasValue
                    || (utcNow - _lastSatelliteCheckAt.Value).TotalMinutes >= Settings.SatelliteRefreshIntervalMinutes;

                var weatherTask = _network.LoadWeatherAsync(
                    requestedProfile,
                    currentForce,
                    allowFetch: fetchWeather,
                    Settings.WeatherRefreshIntervalMinutes);
                var issTask = _network.LoadIssTleAsync(
                    allowFetch: fetchSat,
                    Settings.SatelliteRefreshIntervalMinutes,
                    force: currentForce);

                await Task.WhenAll(weatherTask, issTask);

                if (fetchWeather)
                {
                    _lastWeatherCheckAt = utcNow;
                }
                if (fetchSat)
                {
                    _lastSatelliteCheckAt = utcNow;
                }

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

        if (weatherDue || satDue)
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
