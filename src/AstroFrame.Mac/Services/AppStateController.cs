using Avalonia.Platform;
using Avalonia.Threading;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Services;

/// <summary>
/// Mac 版フェーズ1の状態・タイマー・テーマ解決・設定永続化を一元管理する。
/// </summary>
public sealed class AppStateController
{
    public static AppStateController Instance { get; } = new();

    public event Action? StateRefreshed;
    public event Action<string>? ScreenChanged;
    public event Action<bool>? FullScreenRequested;
    public event Action? ClockTicked;

    private readonly MacSettingsStore _store = new();
    private readonly MacSettingsDocument _document;
    private IPlatformSettings? _platformSettings;
    private DispatcherTimer? _minuteTimer;
    private DispatcherTimer? _secondTimer;
    private bool _started;

    public AppSettings Settings => _document.Settings;
    public MacWindowPlacement WindowPlacement => _document.Window;
    public string SettingsFilePath => _store.FilePath;

    public string CurrentScreen { get; private set; }
    public bool IsDarkTheme { get; private set; } = true;
    public bool IsRedMode => Settings.RedMode;
    public bool IsFullScreen { get; private set; }
    public LocationProfile CurrentProfile => LocationProfile.Resolve(Settings);

    public ThemePalette GetPalette() => ThemePalette.Get(IsDarkTheme, IsRedMode);

    private AppStateController()
    {
        _document = _store.Load();
        CurrentScreen = _document.Settings.Screen;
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

        UpdateTheme(DateTimeOffset.Now);

        _minuteTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(ScheduleLogic.SecondsToNextMinute(DateTimeOffset.Now)),
        };
        _minuteTimer.Tick += OnMinuteTimerTick;
        _minuteTimer.Start();

        _secondTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _secondTimer.Tick += OnSecondTimerTick;
        _secondTimer.Start();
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
        _started = false;
    }

    public void SaveSettings()
    {
        _document.Settings.Normalize();
        _store.Save(_document);
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();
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

    public void NavigateTo(string screenId)
    {
        if (!ScheduleLogic.AllScreens.Contains(screenId))
        {
            screenId = "home";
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
        NavigateTo(next);
    }

    public void RefreshNow()
    {
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();
        ClockTicked?.Invoke();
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

    private void OnMinuteTimerTick(object? sender, EventArgs e)
    {
        if (_minuteTimer is not null)
        {
            _minuteTimer.Interval = TimeSpan.FromSeconds(ScheduleLogic.SecondsToNextMinute(DateTimeOffset.Now));
        }
        UpdateTheme(DateTimeOffset.Now);
        StateRefreshed?.Invoke();
    }

    private void OnSecondTimerTick(object? sender, EventArgs e)
    {
        ClockTicked?.Invoke();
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
