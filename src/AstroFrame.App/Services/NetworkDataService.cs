using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;

namespace AstroFrame.App.Services;

/// <summary>
/// 外部データの取得とローカルキャッシュを担当する。
/// 設定が OFF の連携は通信しない。取得失敗時は前回値と stale フラグを返し、古い値を新しく見せない。
/// </summary>
public sealed class NetworkDataService
{
    public static NetworkDataService Instance { get; } = new();

    private readonly HttpClient _http;
    private readonly StorageService _storage = StorageService.Instance;

    private NetworkDataService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"AstroFrameWindows/{AppSettings.CurrentVersion}");
    }

    public async Task<WeatherSnapshot> LoadWeatherAsync(LocationProfile profile, bool force, bool allowFetch)
    {
        if (string.IsNullOrWhiteSpace(profile.JmaOffice))
        {
            return new WeatherSnapshot(null, Array.Empty<WeatherWarning>(), null, null, true, "予報区コードが未設定です");
        }

        try
        {
            string forecastFile = $"weather_forecast_{profile.JmaOffice}.json";
            string warningFile = $"weather_warning_{profile.JmaOffice}.json";
            string forecastTimeFile = $"weather_forecast_{profile.JmaOffice}.time";
            string warningTimeFile = $"weather_warning_{profile.JmaOffice}.time";

            var now = DateTimeOffset.UtcNow;
            bool stale = false;
            string? error = null;

            string? forecastJson = _storage.ReadText(forecastFile);
            DateTimeOffset? forecastAt = ReadEpoch(forecastTimeFile);
            if (allowFetch && (force || forecastJson is null || !forecastAt.HasValue || (now - forecastAt.Value).TotalSeconds >= JmaWeatherParser.ForecastIntervalSeconds))
            {
                var (body, err) = await TryGetStringAsync(JmaWeatherParser.GetForecastUrl(profile.JmaOffice));
                if (body is not null)
                {
                    forecastJson = body;
                    forecastAt = now;
                    _storage.WriteText(forecastFile, body);
                    _storage.WriteText(forecastTimeFile, now.ToUnixTimeSeconds().ToString());
                }
                else
                {
                    stale = true;
                    error = err ?? "天気予報の取得に失敗しました";
                }
            }

            string? warningJson = _storage.ReadText(warningFile);
            DateTimeOffset? warningAt = ReadEpoch(warningTimeFile);
            if (allowFetch && (force || warningJson is null || !warningAt.HasValue || (now - warningAt.Value).TotalSeconds >= JmaWeatherParser.WarningIntervalSeconds))
            {
                var (body, err) = await TryGetStringAsync(JmaWeatherParser.GetWarningUrl(profile.JmaOffice));
                if (body is not null)
                {
                    warningJson = body;
                    warningAt = now;
                    _storage.WriteText(warningFile, body);
                    _storage.WriteText(warningTimeFile, now.ToUnixTimeSeconds().ToString());
                }
                else
                {
                    stale = true;
                    error ??= err ?? "警報情報の取得に失敗しました";
                }
            }

            var forecast = JmaWeatherParser.ParseForecast(forecastJson, profile.JmaSubarea, profile.JmaTempArea);
            var warnings = JmaWeatherParser.ParseWarnings(warningJson, profile.MunicipalityCode);
            return new WeatherSnapshot(forecast, warnings, forecastAt, warningAt, stale, error);
        }
        catch (Exception ex)
        {
            _storage.AppendLog($"[天気取得エラー] {ex.Message}");
            return new WeatherSnapshot(null, Array.Empty<WeatherWarning>(), null, null, true, ex.Message);
        }
    }

    public async Task<TleElements?> LoadIssTleAsync(bool allowFetch)
    {
        const string file = "iss.tle";
        const string timeFile = "iss.time";
        var now = DateTimeOffset.UtcNow;
        string? body = _storage.ReadText(file);
        DateTimeOffset? fetchedAt = ReadEpoch(timeFile);

        if (allowFetch && (body is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= TlePropagator.CacheIntervalSeconds))
        {
            var (fresh, _) = await TryGetStringAsync(TlePropagator.IssTleUrl);
            if (fresh is not null && TlePropagator.ParseTle(fresh) is not null)
            {
                body = fresh;
                _storage.WriteText(file, fresh);
                _storage.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
            }
        }
        return TlePropagator.ParseTle(body);
    }

    public async Task<IReadOnlyList<SatelliteEntry>> LoadSatellitesAsync(bool allowFetch)
    {
        const string file = "satellites_visual.tle";
        const string timeFile = "satellites_visual.time";
        var now = DateTimeOffset.UtcNow;
        string? body = _storage.ReadText(file);
        DateTimeOffset? fetchedAt = ReadEpoch(timeFile);

        if (allowFetch && (body is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= TlePropagator.CacheIntervalSeconds))
        {
            var (fresh, _) = await TryGetStringAsync(TlePropagator.VisualSatellitesTleUrl);
            if (fresh is not null && TlePropagator.ParseGroup(fresh).Count > 0)
            {
                body = fresh;
                _storage.WriteText(file, fresh);
                _storage.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
            }
        }
        return TlePropagator.ParseGroup(body);
    }

    public async Task<(IReadOnlyList<AircraftInfo>? List, DateTimeOffset? FetchedAt, string? Error)> FetchAircraftAsync(
        double latDeg, double lonDeg, bool allowFetch)
    {
        if (!allowFetch) return (null, null, null);

        var (json, err) = await TryGetStringAsync(AircraftFilter.BuildAdsbFiUrl(latDeg, lonDeg));
        if (json is null)
        {
            return (null, null, err ?? "航空機データの取得に失敗しました");
        }

        var list = AircraftFilter.ParseAdsbFiResponse(json, latDeg, lonDeg).ToList();
        var cache = AircraftFilter.ParseCache(_storage.ReadText("adsbdb_cache.tsv"));
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int lookups = 0;
        bool cacheDirty = false;

        foreach (var ac in list)
        {
            string? key = AircraftFilter.BuildCacheKey(ac);
            var (meta, needsRefresh) = AircraftFilter.LookupCache(cache, key, nowUnix);
            ac.Meta = meta;

            if (needsRefresh && lookups < AircraftFilter.AdsbdbMaxPerFetch && key is not null)
            {
                string? url = AircraftFilter.BuildAdsbdbUrl(ac.Hex, ac.Callsign);
                if (url is not null)
                {
                    lookups++;
                    var (metaJson, statusCode) = await TryGetStringWithStatusAsync(url);
                    if (metaJson is not null)
                    {
                        var parsed = AircraftFilter.ParseAdsbdbResponse(metaJson);
                        if (parsed is not null)
                        {
                            ac.Meta = parsed;
                            AircraftFilter.StoreCache(cache, key, parsed, "ok", nowUnix);
                            cacheDirty = true;
                        }
                    }
                    else if (statusCode == 404)
                    {
                        AircraftFilter.StoreCache(cache, key, null, "404", nowUnix);
                        cacheDirty = true;
                    }
                }
            }
        }

        if (cacheDirty)
        {
            _storage.WriteText("adsbdb_cache.tsv", AircraftFilter.SerializeCache(cache));
        }

        return (list, DateTimeOffset.Now, null);
    }

    public async Task<(IReadOnlyList<IcalEvent> Events, DateTimeOffset? FetchedAt, string? Error)> LoadCalendarsAsync(
        AppSettings settings, bool force, bool allowFetch)
    {
        if (!settings.GoogleCalendarEnabled || settings.GoogleCalendars.Count == 0)
        {
            return (Array.Empty<IcalEvent>(), null, null);
        }

        var now = DateTimeOffset.UtcNow;
        var allEvents = new List<IcalEvent>();
        DateTimeOffset? lastFetched = null;
        var errors = new List<string>();

        foreach (var entry in settings.GoogleCalendars)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Key)) continue;
            string safeKey = IcalParser.SanitizeCacheKey(entry.Key);
            string cacheFile = $"gcal_{safeKey}.ics";
            string timeFile = $"gcal_{safeKey}.time";
            string? ics = _storage.ReadText(cacheFile);
            DateTimeOffset? fetchedAt = ReadEpoch(timeFile);

            bool shouldFetch = allowFetch && (force || ics is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= IcalParser.FetchIntervalSeconds);
            if (shouldFetch)
            {
                string? rawUrl = SecretVaultService.Instance.GetCalendarUrl(entry.Key);
                string? url = IcalParser.NormalizeCalendarSourceToUrl(rawUrl);
                if (!string.IsNullOrWhiteSpace(url))
                {
                    var (fresh, err) = await TryGetStringAsync(url);
                    if (fresh is not null)
                    {
                        ics = fresh;
                        fetchedAt = now;
                        _storage.WriteText(cacheFile, fresh);
                        _storage.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
                    }
                    else
                    {
                        errors.Add($"「{entry.Label}」: {err ?? "取得失敗"}");
                    }
                }
                else
                {
                    errors.Add($"「{entry.Label}」: URL 未登録");
                }
            }

            if (fetchedAt.HasValue && (!lastFetched.HasValue || fetchedAt.Value > lastFetched.Value))
            {
                lastFetched = fetchedAt;
            }

            if (ics is not null)
            {
                allEvents.AddRange(IcalParser.Parse(ics, entry.Label));
            }
        }

        string? combinedError = errors.Count > 0 ? string.Join(" / ", errors) : null;
        return (allEvents, lastFetched, combinedError);
    }

    public async Task<IReadOnlyList<SwitchBotReading>> FetchSwitchBotAsync(AppSettings settings, bool allowFetch)
    {
        if (!settings.SwitchBotEnabled || settings.SwitchBotDevices.Count == 0)
        {
            return Array.Empty<SwitchBotReading>();
        }
        if (!allowFetch)
        {
            return Array.Empty<SwitchBotReading>();
        }

        var (token, secret) = SecretVaultService.Instance.GetSwitchBotCredentials();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(secret))
        {
            return settings.SwitchBotDevices
                .Select(d => new SwitchBotReading(d.Id, d.Label, null, null, null, "トークンまたはシークレットが未設定です"))
                .ToList();
        }

        var readings = new List<SwitchBotReading>();
        var samples = SwitchBotSigner.ParseHistoryCsv(_storage.ReadText("temperature_history.csv")).ToList();
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nowLocal = DateTimeOffset.Now;

        foreach (var dev in settings.SwitchBotDevices)
        {
            if (string.IsNullOrWhiteSpace(dev.Id)) continue;
            try
            {
                string t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
                string nonce = Guid.NewGuid().ToString("N");
                string sign = SwitchBotSigner.ComputeSignature(token, secret, t, nonce);

                using var req = new HttpRequestMessage(HttpMethod.Get, SwitchBotSigner.BuildStatusUrl(dev.Id));
                req.Headers.TryAddWithoutValidation("Authorization", token);
                req.Headers.TryAddWithoutValidation("sign", sign);
                req.Headers.TryAddWithoutValidation("nonce", nonce);
                req.Headers.TryAddWithoutValidation("t", t);

                using var resp = await _http.SendAsync(req);
                if (!resp.IsSuccessStatusCode)
                {
                    readings.Add(new SwitchBotReading(dev.Id, dev.Label, null, null, null, $"HTTP {(int)resp.StatusCode}"));
                    continue;
                }
                string body = await resp.Content.ReadAsStringAsync();
                var (temp, hum, err) = SwitchBotSigner.ParseStatusResponse(body);
                if (temp.HasValue)
                {
                    samples.Add(new TemperatureSample(nowUnix, dev.Id, temp.Value, hum));
                    readings.Add(new SwitchBotReading(dev.Id, dev.Label, temp, hum, nowLocal));
                }
                else
                {
                    readings.Add(new SwitchBotReading(dev.Id, dev.Label, null, null, null, err));
                }
            }
            catch (Exception ex)
            {
                readings.Add(new SwitchBotReading(dev.Id, dev.Label, null, null, null, ex.Message));
            }
        }

        _storage.WriteText("temperature_history.csv", SwitchBotSigner.FormatHistoryCsv(samples, nowUnix));
        return readings;
    }

    public async Task<(bool HasUpdate, ReleaseInfo? Release, string Message)> CheckForUpdateAsync()
    {
        string url = $"https://api.github.com/repos/{AppSettings.GitHubRepo}/releases/latest";
        var (json, err) = await TryGetStringAsync(url);
        if (json is null)
        {
            return (false, null, err ?? "リリース情報の取得に失敗しました");
        }
        var rel = ScheduleLogic.ParseReleaseJson(json);
        if (rel is null)
        {
            return (false, null, "リリース情報を解釈できませんでした");
        }
        int cmp = ScheduleLogic.CompareVersions(rel.Tag, AppSettings.CurrentVersion);
        if (cmp > 0)
        {
            return (true, rel, $"新しい版 {rel.Tag} があります（現在 v{AppSettings.CurrentVersion}）。MSIX の自動更新は行わないため、リリースページから導入してください。");
        }
        return (false, rel, $"最新です（現在 v{AppSettings.CurrentVersion} / 公開 {rel.Tag}）");
    }

    private DateTimeOffset? ReadEpoch(string fileName)
    {
        string? raw = _storage.ReadText(fileName);
        return long.TryParse(raw?.Trim(), out long epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : null;
    }

    private async Task<(string? Body, string? Error)> TryGetStringAsync(string url)
    {
        var (body, status) = await TryGetStringWithStatusAsync(url);
        if (body is not null) return (body, null);
        return (null, status.HasValue ? $"HTTP {status.Value}" : "通信に失敗しました");
    }

    private async Task<(string? Body, int? StatusCode)> TryGetStringWithStatusAsync(string url)
    {
        try
        {
            using var resp = await _http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                return (null, (int)resp.StatusCode);
            }
            string body = await resp.Content.ReadAsStringAsync();
            return (body, (int)resp.StatusCode);
        }
        catch (Exception ex)
        {
            _storage.AppendLog($"[通信失敗] {url}: {ex.Message}");
            return (null, null);
        }
    }
}
