using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;

namespace AstroFrame.Core.Export;

public sealed record AppDataBackupData(
    AppSettings Settings,
    string TemperatureHistoryCsv,
    string BatteryHistoryCsv,
    DateTimeOffset? ExportedAtUtc,
    int TemperatureSampleCount,
    int BatterySampleCount);

/// <summary>
/// 設定および履歴（気温履歴・電池履歴）を1つの JSON ファイルへエクスポート／インポートする。
/// SwitchBot トークン／シークレット、Google カレンダー非公開 URL などの認証情報は含めない。
/// </summary>
public static class AppDataBackup
{
    public const string FormatId = "astroframe-windows-backup";
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private sealed class BackupEnvelope
    {
        public string Format { get; set; } = FormatId;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string AppVersion { get; set; } = AppSettings.CurrentVersion;
        public DateTimeOffset ExportedAtUtc { get; set; }
        public bool IncludesSecrets { get; set; }
        public AppSettings Settings { get; set; } = new();
        public BackupHistories Histories { get; set; } = new();
    }

    private sealed class BackupHistories
    {
        public string TemperatureCsv { get; set; } = string.Empty;
        public string BatteryCsv { get; set; } = string.Empty;
    }

    public static string Serialize(
        AppSettings settings,
        string? temperatureHistoryCsv,
        string? batteryHistoryCsv,
        DateTimeOffset? exportedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalizedSettings = AppSettings.FromJson(settings.ToJson());
        var envelope = new BackupEnvelope
        {
            Format = FormatId,
            SchemaVersion = CurrentSchemaVersion,
            AppVersion = AppSettings.CurrentVersion,
            ExportedAtUtc = (exportedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            IncludesSecrets = false,
            Settings = normalizedSettings,
            Histories = new BackupHistories
            {
                TemperatureCsv = NormalizeNewlines(temperatureHistoryCsv),
                BatteryCsv = NormalizeNewlines(batteryHistoryCsv),
            },
        };
        return JsonSerializer.Serialize(envelope, JsonOptions);
    }

    public static bool TryDeserialize(
        string? json,
        out AppDataBackupData? data,
        out string? error)
    {
        data = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "ファイルの内容が空です。";
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "バックアップファイルの形式が不正です（ルートが JSON オブジェクトではありません）。";
                return false;
            }

            if (!root.TryGetProperty("format", out var formatEl)
                || formatEl.ValueKind != JsonValueKind.String
                || !string.Equals(formatEl.GetString(), FormatId, StringComparison.Ordinal))
            {
                error = "AstroFrame for Windows のバックアップファイルではありません。";
                return false;
            }

            if (!root.TryGetProperty("schemaVersion", out var versionEl)
                || versionEl.ValueKind != JsonValueKind.Number
                || !versionEl.TryGetInt32(out int schemaVersion))
            {
                error = "バックアップの schemaVersion が見つからないか不正です。";
                return false;
            }
            if (schemaVersion != CurrentSchemaVersion)
            {
                error = $"未対応のバックアップ形式バージョンです（schemaVersion: {schemaVersion}）。";
                return false;
            }

            if (!root.TryGetProperty("settings", out var settingsEl)
                || settingsEl.ValueKind != JsonValueKind.Object)
            {
                error = "バックアップ内に settings セクションが見つからないか不正です。";
                return false;
            }

            AppSettings? loadedSettings;
            try
            {
                string settingsJson = settingsEl.GetRawText();
                loadedSettings = JsonSerializer.Deserialize<AppSettings>(settingsJson, JsonOptions);
                if (loadedSettings is null)
                {
                    error = "settings の読み込みに失敗しました。";
                    return false;
                }
                ApplyLegacyStarLabels(settingsEl, loadedSettings);
                loadedSettings.Normalize();
            }
            catch (JsonException)
            {
                error = "settings セクションの形式が不正です。";
                return false;
            }

            if (!root.TryGetProperty("histories", out var historiesEl)
                || historiesEl.ValueKind != JsonValueKind.Object)
            {
                error = "バックアップ内に histories セクションが見つからないか不正です。";
                return false;
            }

            if (!TryReadOptionalString(historiesEl, "temperatureCsv", out string tempCsv))
            {
                error = "histories.temperatureCsv の形式が不正です。";
                return false;
            }
            if (!TryReadOptionalString(historiesEl, "batteryCsv", out string batteryCsv))
            {
                error = "histories.batteryCsv の形式が不正です。";
                return false;
            }

            tempCsv = NormalizeNewlines(tempCsv);
            batteryCsv = NormalizeNewlines(batteryCsv);

            if (!ValidateTemperatureCsv(tempCsv, out int tempCount, out string? tempErr))
            {
                error = tempErr;
                return false;
            }
            if (!ValidateBatteryCsv(batteryCsv, out int batteryCount, out string? batErr))
            {
                error = batErr;
                return false;
            }

            DateTimeOffset? exportedAt = null;
            if (root.TryGetProperty("exportedAtUtc", out var expEl)
                && expEl.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(expEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedExp))
            {
                exportedAt = parsedExp.ToUniversalTime();
            }

            data = new AppDataBackupData(
                loadedSettings,
                tempCsv,
                batteryCsv,
                exportedAt,
                tempCount,
                batteryCount);
            return true;
        }
        catch (JsonException)
        {
            error = "JSON として解釈できませんでした。ファイルが破損している可能性があります。";
            return false;
        }
        catch (Exception)
        {
            error = "バックアップファイルの読み込み中にエラーが発生しました。";
            return false;
        }
    }

    private static void ApplyLegacyStarLabels(JsonElement root, AppSettings loaded)
    {
        if (!loaded.StarLabels.HasValue) return;
        bool legacyLabels = loaded.StarLabels.Value;
        if (!HasPropertyIgnoreCase(root, "starConstellationNames")) loaded.StarConstellationNames = legacyLabels;
        if (!HasPropertyIgnoreCase(root, "starNames")) loaded.StarNames = legacyLabels;
        if (!HasPropertyIgnoreCase(root, "starPlanetNames")) loaded.StarPlanetNames = legacyLabels;
        if (!HasPropertyIgnoreCase(root, "starSatelliteNames")) loaded.StarSatelliteNames = legacyLabels;
        if (!HasPropertyIgnoreCase(root, "starAircraftNames")) loaded.StarAircraftNames = legacyLabels;
        loaded.StarLabels = null;
    }

    private static bool HasPropertyIgnoreCase(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryReadOptionalString(JsonElement obj, string propertyName, out string value)
    {
        value = string.Empty;
        if (!obj.TryGetProperty(propertyName, out var el) || el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }
        if (el.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        value = el.GetString() ?? string.Empty;
        return true;
    }

    private static bool ValidateTemperatureCsv(string csv, out int count, out string? error)
    {
        count = 0;
        error = null;
        if (string.IsNullOrWhiteSpace(csv)) return true;

        foreach (var line in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',');
            if (parts.Length < 3)
            {
                error = "気温履歴（temperatureCsv）の列数が不正です。";
                return false;
            }
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                error = "気温履歴（temperatureCsv）の時刻が不正です。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(parts[1]))
            {
                error = "気温履歴（temperatureCsv）のデバイスIDが空です。";
                return false;
            }
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double temp)
                || double.IsNaN(temp) || double.IsInfinity(temp))
            {
                error = "気温履歴（temperatureCsv）の温度値が不正です。";
                return false;
            }
            if (parts.Length >= 4 && parts[3].Length > 0
                && (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double hum)
                    || double.IsNaN(hum) || double.IsInfinity(hum)))
            {
                error = "気温履歴（temperatureCsv）の湿度値が不正です。";
                return false;
            }
            count++;
        }

        // 既存パーサーと件数が一致することも確認
        _ = SwitchBotSigner.ParseHistoryCsv(csv);
        return true;
    }

    private static bool ValidateBatteryCsv(string csv, out int count, out string? error)
    {
        count = 0;
        error = null;
        if (string.IsNullOrWhiteSpace(csv)) return true;

        foreach (var line in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(',');
            if (parts.Length < 4)
            {
                error = "電池履歴（batteryCsv）の列数が不正です。";
                return false;
            }
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                error = "電池履歴（batteryCsv）の時刻が不正です。";
                return false;
            }
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct)
                || pct is < 0 or > 100)
            {
                error = "電池履歴（batteryCsv）の残量値が不正です。";
                return false;
            }
            if (parts[2] is not ("0" or "1") || parts[3] is not ("0" or "1"))
            {
                error = "電池履歴（batteryCsv）のフラグ値が不正です。";
                return false;
            }
            count++;
        }

        // 既存パーサーと整合することも確認
        _ = BatteryHistoryStore.ParseCsv(csv);
        return true;
    }

    private static string NormalizeNewlines(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}
