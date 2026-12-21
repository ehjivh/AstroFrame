using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AstroFrame.Core.SwitchBot;

public sealed record TemperatureSample(long TimestampUnix, string DeviceId, double TemperatureC, double? HumidityPercent);

public sealed record SwitchBotReading(string DeviceId, string Label, double? TemperatureC, double? HumidityPercent, DateTimeOffset? FetchedAt, string? ErrorMessage = null);

public sealed record SwitchBotDiscoveredDevice(string DeviceId, string DeviceName, string DeviceType, bool IsTemperatureCapable);

/// <summary>
/// SwitchBot Open API v1.1 の署名生成・応答解釈・7 日分履歴ログ管理。
/// </summary>
public static class SwitchBotSigner
{
    public const int SampleIntervalSeconds = 900; // 15分
    public const long RetentionSeconds = 7L * 86400; // 7日
    public const string DevicesUrl = "https://api.switch-bot.com/v1.1/devices";

    public static string BuildStatusUrl(string deviceId) =>
        $"https://api.switch-bot.com/v1.1/devices/{Uri.EscapeDataString(deviceId)}/status";

    public static bool IsLikelyTemperatureDevice(string? deviceType)
    {
        if (string.IsNullOrWhiteSpace(deviceType)) return false;
        string lower = deviceType.ToLowerInvariant();
        return lower.Contains("meter", StringComparison.Ordinal)
            || lower.Contains("iosensor", StringComparison.Ordinal)
            || lower.Contains("thermo", StringComparison.Ordinal)
            || lower.Contains("hub 2", StringComparison.Ordinal)
            || lower.Contains("hub 3", StringComparison.Ordinal)
            || lower.Contains("hub2", StringComparison.Ordinal)
            || lower.Contains("hub3", StringComparison.Ordinal)
            || lower.Contains("co2", StringComparison.Ordinal);
    }

    public static (IReadOnlyList<SwitchBotDiscoveredDevice> Devices, string? Error) ParseDevicesResponse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (Array.Empty<SwitchBotDiscoveredDevice>(), "応答が空です");
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (Array.Empty<SwitchBotDiscoveredDevice>(), "応答形式が不正です");
            }
            if (root.TryGetProperty("statusCode", out var codeEl) && codeEl.ValueKind == JsonValueKind.Number
                && codeEl.TryGetInt32(out int statusCode) && statusCode != 100)
            {
                string? msg = root.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String
                    ? msgEl.GetString()
                    : null;
                return (Array.Empty<SwitchBotDiscoveredDevice>(),
                    string.IsNullOrWhiteSpace(msg) ? $"API エラー ({statusCode})" : $"API エラー ({statusCode}): {msg}");
            }
            if (!root.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object
                || !body.TryGetProperty("deviceList", out var listEl) || listEl.ValueKind != JsonValueKind.Array)
            {
                return (Array.Empty<SwitchBotDiscoveredDevice>(), "デバイス一覧が応答にありません");
            }

            var devices = new List<SwitchBotDiscoveredDevice>();
            foreach (var item in listEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string? id = item.TryGetProperty("deviceId", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()?.Trim()
                    : null;
                if (string.IsNullOrEmpty(id)) continue;

                string? name = item.TryGetProperty("deviceName", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString()?.Trim()
                    : null;
                string? type = item.TryGetProperty("deviceType", out var typeEl) && typeEl.ValueKind == JsonValueKind.String
                    ? typeEl.GetString()?.Trim()
                    : null;
                devices.Add(new SwitchBotDiscoveredDevice(
                    id,
                    string.IsNullOrEmpty(name) ? id : name,
                    string.IsNullOrEmpty(type) ? "不明" : type,
                    IsLikelyTemperatureDevice(type)));
            }

            var sorted = devices
                .OrderByDescending(d => d.IsTemperatureCapable)
                .ThenBy(d => d.DeviceName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return (sorted, null);
        }
        catch
        {
            return (Array.Empty<SwitchBotDiscoveredDevice>(), "JSON 解釈に失敗しました");
        }
    }

    /// <summary>
    /// ホーム画面向け SwitchBot 表示文字列（先頭にデバイスの表示名を付け、「気温」「湿度」の表示名で示す）。
    /// </summary>
    public static string FormatHomeSummary(SwitchBotReading reading)
    {
        if (!reading.TemperatureC.HasValue)
        {
            return "取得不可";
        }
        string hum = reading.HumidityPercent.HasValue
            ? $" 湿度 {reading.HumidityPercent.Value:F0}%"
            : string.Empty;
        string label = string.IsNullOrWhiteSpace(reading.Label) ? string.Empty : $"{reading.Label} ";
        return $"{label}気温 {reading.TemperatureC.Value:F1}℃{hum}";
    }

    public static string ComputeSignature(string token, string secret, string timestampMs, string nonce)
    {
        string payload = token + timestampMs + nonce;
        byte[] keyBytes = Encoding.UTF8.GetBytes(secret);
        byte[] msgBytes = Encoding.UTF8.GetBytes(payload);
        byte[] hash = HMACSHA256.HashData(keyBytes, msgBytes);
        return Convert.ToBase64String(hash);
    }

    public static (double? TemperatureC, double? HumidityPercent, string? Error) ParseStatusResponse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, null, "応答が空です");
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object)
            {
                return (null, null, "応答形式が不正です");
            }

            double? temp = body.TryGetProperty("temperature", out var tEl) && tEl.TryGetDouble(out double t) ? t : null;
            double? hum = body.TryGetProperty("humidity", out var hEl) && hEl.TryGetDouble(out double h) ? h : null;
            if (!temp.HasValue)
            {
                return (null, null, "気温が応答にありません");
            }
            return (temp, hum, null);
        }
        catch
        {
            return (null, null, "JSON 解釈に失敗しました");
        }
    }

    public static IReadOnlyList<TemperatureSample> ParseHistoryCsv(string? text)
    {
        var entries = new List<TemperatureSample>();
        if (string.IsNullOrWhiteSpace(text)) return entries;
        foreach (var line in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',');
            if (parts.Length < 3) continue;
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ts)) continue;
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double temp)) continue;
            double? hum = parts.Length >= 4 && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double h)
                ? h
                : null;
            entries.Add(new TemperatureSample(ts, parts[1], temp, hum));
        }
        return entries;
    }

    public static string FormatHistoryCsv(IEnumerable<TemperatureSample> samples, long nowUnix)
    {
        long cutoff = nowUnix - RetentionSeconds;
        var sb = new StringBuilder();
        foreach (var s in samples.Where(s => s.TimestampUnix >= cutoff).OrderBy(s => s.TimestampUnix))
        {
            sb.Append(s.TimestampUnix.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(s.DeviceId).Append(',')
                .Append(s.TemperatureC.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(s.HumidityPercent.HasValue ? s.HumidityPercent.Value.ToString("F0", CultureInfo.InvariantCulture) : string.Empty)
                .Append('\n');
        }
        return sb.ToString();
    }
}
