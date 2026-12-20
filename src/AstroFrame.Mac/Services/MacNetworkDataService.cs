using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Models;
using AstroFrame.Core.Weather;

namespace AstroFrame.Mac.Services;

/// <summary>
/// 気象庁の天気・警報および CelesTrak ISS TLE の取得とローカルキャッシュを担当する。
/// 取得失敗時はキャッシュ済み前回値と取得時刻・stale フラグを返し、偽データを生成しない。
/// </summary>
public sealed class MacNetworkDataService
{
    private readonly HttpClient _http;
    private readonly MacSettingsStore _store;

    public MacNetworkDataService(MacSettingsStore store)
    {
        _store = store;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"AstroFrameMac/{AppSettings.CurrentVersion}");
    }

    public async Task<WeatherSnapshot> LoadWeatherAsync(
        LocationProfile profile,
        bool force,
        bool allowFetch,
        int intervalMinutes = AppSettings.DefaultRefreshIntervalMinutes)
    {
        if (string.IsNullOrWhiteSpace(profile.JmaOffice))
        {
            return new WeatherSnapshot(null, Array.Empty<WeatherWarning>(), null, null, true, "予報区コードが未設定です");
        }

        try
        {
            string forecastOffice = JmaWeatherParser.GetForecastOfficeCode(profile.JmaOffice);
            string forecastFile = $"weather_forecast_{forecastOffice}.json";
            string warningFile = $"weather_warning_{profile.JmaOffice}.json";
            string forecastTimeFile = $"weather_forecast_{forecastOffice}.time";
            string warningTimeFile = $"weather_warning_{profile.JmaOffice}.time";

            int intervalSeconds = AppSettings.NormalizeRefreshInterval(
                intervalMinutes, AppSettings.MinWeatherRefreshIntervalMinutes) * 60;
            var now = DateTimeOffset.UtcNow;
            bool stale = false;
            string? error = null;

            string? forecastJson = _store.ReadText(forecastFile);
            DateTimeOffset? forecastAt = ReadEpoch(forecastTimeFile);
            if (allowFetch && (force || forecastJson is null || !forecastAt.HasValue || (now - forecastAt.Value).TotalSeconds >= intervalSeconds))
            {
                var (body, err) = await TryGetStringAsync(JmaWeatherParser.GetForecastUrl(profile.JmaOffice));
                if (body is not null)
                {
                    forecastJson = body;
                    forecastAt = now;
                    _store.WriteText(forecastFile, body);
                    _store.WriteText(forecastTimeFile, now.ToUnixTimeSeconds().ToString());
                }
                else
                {
                    stale = true;
                    error = err ?? "天気予報の取得に失敗しました";
                }
            }

            string? warningJson = _store.ReadText(warningFile);
            DateTimeOffset? warningAt = ReadEpoch(warningTimeFile);
            if (allowFetch && (force || warningJson is null || !warningAt.HasValue || (now - warningAt.Value).TotalSeconds >= intervalSeconds))
            {
                var (body, err) = await TryGetStringAsync(JmaWeatherParser.GetWarningUrl(profile.JmaOffice));
                if (body is null && !string.Equals(forecastOffice, profile.JmaOffice, StringComparison.Ordinal))
                {
                    (body, err) = await TryGetStringAsync(JmaWeatherParser.GetWarningUrl(forecastOffice));
                }
                if (body is not null)
                {
                    warningJson = body;
                    warningAt = now;
                    _store.WriteText(warningFile, body);
                    _store.WriteText(warningTimeFile, now.ToUnixTimeSeconds().ToString());
                }
                else
                {
                    stale = true;
                    error ??= err ?? "警報情報の取得に失敗しました";
                }
            }

            var forecast = JmaWeatherParser.ParseForecast(forecastJson, profile.JmaSubarea, profile.JmaTempArea, profile.JmaOffice);
            var warnings = JmaWeatherParser.ParseWarnings(warningJson, profile.MunicipalityCode);
            return new WeatherSnapshot(forecast, warnings, forecastAt, warningAt, stale, error);
        }
        catch (Exception ex)
        {
            _store.AppendLog($"[天気取得エラー] {ex.Message}");
            return new WeatherSnapshot(null, Array.Empty<WeatherWarning>(), null, null, true, ex.Message);
        }
    }

    public async Task<(TleElements? Elements, DateTimeOffset? FetchedAt, bool IsStale)> LoadIssTleAsync(
        bool allowFetch,
        int intervalMinutes = AppSettings.DefaultRefreshIntervalMinutes,
        bool force = false)
    {
        const string file = "iss.tle";
        const string timeFile = "iss.time";
        int intervalSeconds = AppSettings.NormalizeRefreshInterval(
            intervalMinutes, AppSettings.MinSatelliteRefreshIntervalMinutes) * 60;
        var now = DateTimeOffset.UtcNow;
        string? body = _store.ReadText(file);
        DateTimeOffset? fetchedAt = ReadEpoch(timeFile);
        bool stale = false;

        if (allowFetch && (force || body is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= intervalSeconds))
        {
            var (fresh, _) = await TryGetStringAsync(TlePropagator.IssTleUrl);
            if (fresh is not null && TlePropagator.ParseTle(fresh) is not null)
            {
                body = fresh;
                fetchedAt = now;
                _store.WriteText(file, fresh);
                _store.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
            }
            else
            {
                stale = true;
            }
        }
        return (TlePropagator.ParseTle(body), fetchedAt, stale);
    }

    private DateTimeOffset? ReadEpoch(string fileName)
    {
        string? raw = _store.ReadText(fileName);
        return long.TryParse(raw?.Trim(), out long epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : null;
    }

    private async Task<(string? Body, string? Error)> TryGetStringAsync(string url)
    {
        try
        {
            using var resp = await _http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                return (null, $"HTTP {(int)resp.StatusCode}");
            }
            string body = await resp.Content.ReadAsStringAsync();
            return (body, null);
        }
        catch (Exception ex)
        {
            _store.AppendLog($"[通信失敗] {url}: {ex.Message}");
            return (null, "通信に失敗しました");
        }
    }
}
