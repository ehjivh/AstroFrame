using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AstroFrame.Core.SwitchBot;

public sealed record TemperatureSample(long TimestampUnix, string DeviceId, double TemperatureC, double? HumidityPercent);

public sealed record SwitchBotReading(string DeviceId, string Label, double? TemperatureC, double? HumidityPercent, DateTimeOffset? FetchedAt, string? ErrorMessage = null);

/// <summary>
/// SwitchBot Open API v1.1 の署名生成・応答解釈・7 日分履歴ログ管理。
/// </summary>
public static class SwitchBotSigner
{
    public const int SampleIntervalSeconds = 900; // 15分
    public const long RetentionSeconds = 7L * 86400; // 7日

    public static string BuildStatusUrl(string deviceId) =>
        $"https://api.switch-bot.com/v1.1/devices/{Uri.EscapeDataString(deviceId)}/status";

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
