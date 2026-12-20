using System.Text.Json;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;

namespace AstroFrame.Mac.Services;

/// <summary>
/// 気象庁の天気・警報、CelesTrak（ISS・人工衛星）、飛行機（adsb.fi / adsbdb.com）、
/// Google カレンダー（iCal）、SwitchBot、GitHub Releases 更新確認の取得とローカルキャッシュを担当する。
/// 設定が OFF の連携では通信せず、非公開 URL や認証情報はログに書かない。
/// </summary>
public sealed class MacNetworkDataService
{
    private readonly HttpClient _http;
    private readonly MacSettingsStore _store;
    private readonly MacKeychainService _keychain;

    public MacNetworkDataService(MacSettingsStore store, MacKeychainService keychain)
    {
        _store = store;
        _keychain = keychain;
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

    public async Task<IReadOnlyList<SatelliteEntry>> LoadSatellitesAsync(
        bool allowFetch,
        int intervalMinutes = AppSettings.DefaultRefreshIntervalMinutes,
        bool force = false)
    {
        const string file = "satellites_visual.tle";
        const string timeFile = "satellites_visual.time";
        int intervalSeconds = AppSettings.NormalizeRefreshInterval(
            intervalMinutes, AppSettings.MinSatelliteRefreshIntervalMinutes) * 60;
        var now = DateTimeOffset.UtcNow;
        string? body = _store.ReadText(file);
        DateTimeOffset? fetchedAt = ReadEpoch(timeFile);

        if (allowFetch && (force || body is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= intervalSeconds))
        {
            var (fresh, _) = await TryGetStringAsync(TlePropagator.VisualSatellitesTleUrl);
            if (fresh is not null && TlePropagator.ParseGroup(fresh).Count > 0)
            {
                body = fresh;
                _store.WriteText(file, fresh);
                _store.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
            }
        }
        return TlePropagator.ParseGroup(body);
    }

    public async Task<(IReadOnlyList<AircraftInfo>? List, DateTimeOffset? FetchedAt, string? Error)> FetchAircraftAsync(
        double latDeg, double lonDeg, bool allowFetch)
    {
        if (!allowFetch)
        {
            return (null, null, null);
        }

        var (json, err) = await TryGetStringAsync(AircraftFilter.BuildAdsbFiUrl(latDeg, lonDeg));
        if (json is null)
        {
            return (null, null, err ?? "航空機データの取得に失敗しました");
        }

        var list = AircraftFilter.ParseAdsbFiResponse(json, latDeg, lonDeg).ToList();
        var cache = AircraftFilter.ParseCache(_store.ReadText("adsbdb_cache.tsv"));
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
            _store.WriteText("adsbdb_cache.tsv", AircraftFilter.SerializeCache(cache));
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

        int intervalSeconds = AppSettings.NormalizeRefreshInterval(
            settings.CalendarRefreshIntervalMinutes, AppSettings.MinCalendarRefreshIntervalMinutes) * 60;
        var now = DateTimeOffset.UtcNow;
        var allEvents = new List<IcalEvent>();
        DateTimeOffset? lastFetched = null;
        var errors = new List<string>();

        foreach (var entry in settings.GoogleCalendars)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Key))
            {
                continue;
            }
            string safeKey = IcalParser.SanitizeCacheKey(entry.Key);
            string cacheFile = $"gcal_{safeKey}.ics";
            string timeFile = $"gcal_{safeKey}.time";
            string? ics = _store.ReadText(cacheFile);
            DateTimeOffset? fetchedAt = ReadEpoch(timeFile);

            bool shouldFetch = allowFetch
                && (force || ics is null || !fetchedAt.HasValue || (now - fetchedAt.Value).TotalSeconds >= intervalSeconds);
            if (shouldFetch)
            {
                string? rawUrl = _keychain.GetCalendarUrl(entry.Key);
                string? url = IcalParser.NormalizeCalendarSourceToUrl(rawUrl);
                if (!string.IsNullOrWhiteSpace(url))
                {
                    // 非公開 URL はログに残さない
                    var (fresh, err) = await TryGetStringAsync(url, logLabel: $"GoogleCalendar:{safeKey}");
                    if (fresh is not null)
                    {
                        ics = fresh;
                        fetchedAt = now;
                        _store.WriteText(cacheFile, fresh);
                        _store.WriteText(timeFile, now.ToUnixTimeSeconds().ToString());
                    }
                    else
                    {
                        errors.Add($"「{entry.Label}」: {err ?? "取得失敗"}");
                    }
                }
                else
                {
                    errors.Add($"「{entry.Label}」: キーチェーンに URL 未登録");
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
        if (!settings.SwitchBotEnabled || settings.SwitchBotDevices.Count == 0 || !allowFetch)
        {
            return Array.Empty<SwitchBotReading>();
        }

        var (token, secret) = _keychain.GetSwitchBotCredentials();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(secret))
        {
            return settings.SwitchBotDevices
                .Select(d => new SwitchBotReading(d.Id, d.Label, null, null, null, "キーチェーンにトークンまたはシークレットが未登録です"))
                .ToList();
        }

        var readings = new List<SwitchBotReading>();
        var samples = SwitchBotSigner.ParseHistoryCsv(_store.ReadText("temperature_history.csv")).ToList();
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nowLocal = DateTimeOffset.Now;

        foreach (var dev in settings.SwitchBotDevices)
        {
            if (string.IsNullOrWhiteSpace(dev.Id))
            {
                continue;
            }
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
                _store.AppendLog($"[SwitchBot取得失敗] {dev.Id}: {ex.Message}");
                readings.Add(new SwitchBotReading(dev.Id, dev.Label, null, null, null, "通信に失敗しました"));
            }
        }

        _store.WriteText("temperature_history.csv", SwitchBotSigner.FormatHistoryCsv(samples, nowUnix));
        return readings;
    }

    public async Task<(IReadOnlyList<SwitchBotDiscoveredDevice> Devices, string? Error)> FetchSwitchBotDevicesAsync(string token, string secret)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(secret))
        {
            return (Array.Empty<SwitchBotDiscoveredDevice>(), "トークンまたはシークレットが未入力です");
        }
        try
        {
            string t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            string nonce = Guid.NewGuid().ToString("N");
            string sign = SwitchBotSigner.ComputeSignature(token, secret, t, nonce);

            using var req = new HttpRequestMessage(HttpMethod.Get, SwitchBotSigner.DevicesUrl);
            req.Headers.TryAddWithoutValidation("Authorization", token);
            req.Headers.TryAddWithoutValidation("sign", sign);
            req.Headers.TryAddWithoutValidation("nonce", nonce);
            req.Headers.TryAddWithoutValidation("t", t);

            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                int status = (int)resp.StatusCode;
                string err = status switch
                {
                    401 => "認証エラー（トークンまたはシークレットを確認してください）",
                    429 => "API 利用回数制限に達しました（HTTP 429）",
                    _ => $"HTTP {status}",
                };
                return (Array.Empty<SwitchBotDiscoveredDevice>(), err);
            }

            string body = await resp.Content.ReadAsStringAsync();
            return SwitchBotSigner.ParseDevicesResponse(body);
        }
        catch (Exception ex)
        {
            _store.AppendLog($"[SwitchBotデバイス一覧取得エラー] {ex.Message}");
            return (Array.Empty<SwitchBotDiscoveredDevice>(), "通信に失敗しました（ネットワークまたはタイムアウト）");
        }
    }

    public async Task<(bool HasUpdate, ReleaseInfo? Release, string Message)> CheckForUpdateAsync()
    {
        string url = $"https://api.github.com/repos/{AppSettings.GitHubRepo}/releases/latest";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, null, $"リリース情報の取得に失敗しました（HTTP {(int)resp.StatusCode}）");
            }

            string json = await resp.Content.ReadAsStringAsync();
            var rel = ParseReleasePageInfo(json) ?? ScheduleLogic.ParseReleaseJson(json);
            if (rel is null)
            {
                return (false, null, "リリース情報を解釈できませんでした。");
            }

            int cmp = ScheduleLogic.CompareVersions(rel.Tag, AppSettings.CurrentVersion);
            if (cmp > 0)
            {
                return (true, rel, $"新しい版 {rel.Tag} があります（現在 v{AppSettings.CurrentVersion}）。自動更新は行わないため、リリースページから確認してください。");
            }
            return (false, rel, $"最新です（現在 v{AppSettings.CurrentVersion} / 公開 {rel.Tag}）");
        }
        catch (Exception ex)
        {
            _store.AppendLog($"[更新確認エラー] {ex.Message}");
            return (false, null, "リリース情報の取得に失敗しました（ネットワークまたはタイムアウト）。");
        }
    }

    /// <summary>
    /// GitHub Releases JSON から tag_name とリリースページ URL（html_url）を優先抽出する。
    /// Mac 版では .msix アセット URL へ誘導しないように html_url を優先する。
    /// </summary>
    private static ReleaseInfo? ParseReleasePageInfo(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            string? tag = tagEl.GetString();
            if (string.IsNullOrWhiteSpace(tag))
            {
                return null;
            }
            string? htmlUrl = root.TryGetProperty("html_url", out var htmlEl) && htmlEl.ValueKind == JsonValueKind.String
                ? htmlEl.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(htmlUrl))
            {
                return null;
            }
            return new ReleaseInfo(tag, htmlUrl);
        }
        catch
        {
            return null;
        }
    }

    private DateTimeOffset? ReadEpoch(string fileName)
    {
        string? raw = _store.ReadText(fileName);
        return long.TryParse(raw?.Trim(), out long epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : null;
    }

    private async Task<(string? Body, string? Error)> TryGetStringAsync(string url, string? logLabel = null)
    {
        var (body, status) = await TryGetStringWithStatusAsync(url, logLabel);
        if (body is not null)
        {
            return (body, null);
        }
        return (null, status.HasValue ? $"HTTP {status.Value}" : "通信に失敗しました");
    }

    private async Task<(string? Body, int? StatusCode)> TryGetStringWithStatusAsync(string url, string? logLabel = null)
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
            _store.AppendLog($"[通信失敗] {logLabel ?? url}: {ex.Message}");
            return (null, null);
        }
    }
}
