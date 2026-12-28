using System.Diagnostics;
using AstroFrame.Core.Calendar;

namespace AstroFrame.Mac.Services;

/// <summary>
/// macOS キーチェーン（/usr/bin/security の generic password）経由で認証情報を保存・取得・確認・削除する。
/// 設定 JSON・バックアップ・ログには平文を書き出さない。
/// </summary>
public sealed class MacKeychainService
{
    public const string ServiceName = "com.github.ehjivh.astroframe";

    private const string SecurityExecutable = "/usr/bin/security";
    private const string SwitchBotTokenAccount = "switchbot.token";
    private const string SwitchBotSecretAccount = "switchbot.secret";
    private const string CalendarAccountPrefix = "gcal.";
    private const int ExitItemNotFound = 44;
    private const int CommandTimeoutMs = 10_000;

    public bool IsSupported => OperatingSystem.IsMacOS() && File.Exists(SecurityExecutable);

    public bool SaveSwitchBotCredentials(string? token, string? secret)
    {
        bool ok = true;
        if (!string.IsNullOrWhiteSpace(token))
        {
            ok &= SaveGenericPassword(SwitchBotTokenAccount, token.Trim());
        }
        if (!string.IsNullOrWhiteSpace(secret))
        {
            ok &= SaveGenericPassword(SwitchBotSecretAccount, secret.Trim());
        }
        return ok;
    }

    public (string? Token, string? Secret) GetSwitchBotCredentials() =>
        (GetGenericPassword(SwitchBotTokenAccount), GetGenericPassword(SwitchBotSecretAccount));

    public (bool HasToken, bool HasSecret) HasSwitchBotCredentials() =>
        (HasGenericPassword(SwitchBotTokenAccount), HasGenericPassword(SwitchBotSecretAccount));

    public bool DeleteSwitchBotCredentials()
    {
        bool tokenOk = DeleteGenericPassword(SwitchBotTokenAccount);
        bool secretOk = DeleteGenericPassword(SwitchBotSecretAccount);
        return tokenOk && secretOk;
    }

    public bool SaveCalendarUrl(string key, string url)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(url))
        {
            return false;
        }
        return SaveGenericPassword(CalendarAccountPrefix + IcalParser.SanitizeCacheKey(key), url.Trim());
    }

    public string? GetCalendarUrl(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }
        return GetGenericPassword(CalendarAccountPrefix + IcalParser.SanitizeCacheKey(key));
    }

    public bool HasCalendarUrl(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }
        return HasGenericPassword(CalendarAccountPrefix + IcalParser.SanitizeCacheKey(key));
    }

    public bool DeleteCalendarUrl(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }
        return DeleteGenericPassword(CalendarAccountPrefix + IcalParser.SanitizeCacheKey(key));
    }

    private bool SaveGenericPassword(string account, string secret)
    {
        // -A: アクセス許可を特定アプリの署名に紐付けない。ad-hoc 署名の .app は
        // 更新のたびに署名ハッシュが変わり、既定ACLでは更新後にキーチェーン
        // プロンプト待ち（タイムアウト）となって認証情報が読めなくなるため。
        // 読み取りは従来どおり /usr/bin/security 経由であり、同一ユーザーの
        // プロセスから読める範囲は実質変わらない。
        var result = RunSecurity("add-generic-password", "-U", "-A", "-s", ServiceName, "-a", account, "-w", secret);
        if (!result.Success || result.ExitCode != 0)
        {
            return false;
        }
        // 保存直後に読み戻して検証する（保存できたつもりで消える事故の防止）。
        var verify = RunSecurity("find-generic-password", "-s", ServiceName, "-a", account, "-w");
        return verify.Success && verify.ExitCode == 0
            && string.Equals(verify.StdOut.TrimEnd('\r', '\n'), secret, StringComparison.Ordinal);
    }

    private string? GetGenericPassword(string account)
    {
        var result = RunSecurity("find-generic-password", "-s", ServiceName, "-a", account, "-w");
        if (!result.Success || result.ExitCode != 0)
        {
            return null;
        }
        string trimmed = result.StdOut.TrimEnd('\r', '\n');
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        // 旧ACL（-Aなし）で保存された項目は、読めた時点で -A 付きへ移行し、
        // 次回更新後もプロンプトなしで読めるようにする。
        _ = RunSecurity("add-generic-password", "-U", "-A", "-s", ServiceName, "-a", account, "-w", trimmed);
        return trimmed;
    }

    private bool HasGenericPassword(string account)
    {
        var result = RunSecurity("find-generic-password", "-s", ServiceName, "-a", account);
        return result.Success && result.ExitCode == 0;
    }

    private bool DeleteGenericPassword(string account)
    {
        var result = RunSecurity("delete-generic-password", "-s", ServiceName, "-a", account);
        return result.Success && (result.ExitCode == 0 || result.ExitCode == ExitItemNotFound);
    }

    private readonly record struct SecurityCommandResult(bool Success, int ExitCode, string StdOut);

    private SecurityCommandResult RunSecurity(params string[] args)
    {
        if (!IsSupported)
        {
            return new SecurityCommandResult(false, -1, string.Empty);
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SecurityExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (string arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var process = Process.Start(psi);
            if (process is null)
            {
                return new SecurityCommandResult(false, -1, string.Empty);
            }

            Task<string> outTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(CommandTimeoutMs))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // 終了処理失敗は無視
                }
                return new SecurityCommandResult(false, -1, string.Empty);
            }

            string stdOut = outTask.GetAwaiter().GetResult();
            _ = errTask.GetAwaiter().GetResult();
            return new SecurityCommandResult(true, process.ExitCode, stdOut);
        }
        catch
        {
            // 認証情報を含む可能性があるため詳細例外メッセージは出力しない
            return new SecurityCommandResult(false, -1, string.Empty);
        }
    }
}
