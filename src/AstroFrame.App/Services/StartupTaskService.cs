using System.Diagnostics;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace AstroFrame.App.Services;

/// <summary>
/// スタートアップ起動を管理する。
/// MSIX パッケージ実行時はパッケージ宣言（AstroFrameStartup）の StartupTask を使用し、
/// 非パッケージ実行時は HKCU\Software\Microsoft\Windows\CurrentVersion\Run で代替する。
/// </summary>
public static class StartupTaskService
{
    public const string TaskId = "AstroFrameStartup";
    public const string RegistryValueName = "AstroFrameWindows";

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static async Task<(bool IsEnabled, string StatusText)> GetStateAsync()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return GetRegistryState();
        }

        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            return task.State switch
            {
                StartupTaskState.Enabled => (true, "有効"),
                StartupTaskState.EnabledByPolicy => (true, "ポリシーにより有効"),
                StartupTaskState.Disabled => (false, "無効"),
                StartupTaskState.DisabledByUser => (false, "Windows設定で無効化済み"),
                StartupTaskState.DisabledByPolicy => (false, "ポリシーにより無効"),
                _ => (false, "不明"),
            };
        }
        catch
        {
            return GetRegistryState();
        }
    }

    public static async Task<(bool Success, bool IsEnabled, string Message)> SetEnabledAsync(bool enable)
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return SetRegistryEnabled(enable);
        }

        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (enable)
            {
                var state = await task.RequestEnableAsync();
                return state switch
                {
                    StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy => (true, true, "起動時自動表示を有効にしました"),
                    StartupTaskState.DisabledByUser => (false, false, "Windows の「設定 → アプリ → スタートアップ」から有効にしてください"),
                    StartupTaskState.DisabledByPolicy => (false, false, "グループポリシーにより無効化されています"),
                    _ => (false, false, "有効化できませんでした"),
                };
            }
            task.Disable();
            return (true, false, "起動時自動表示を無効にしました");
        }
        catch
        {
            return SetRegistryEnabled(enable);
        }
    }

    private static (bool IsEnabled, string StatusText) GetRegistryState()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            string? rawValue = runKey?.GetValue(RegistryValueName) as string;
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return (false, "無効");
            }

            string exePath = UnquoteExecutablePath(rawValue);
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return (false, "無効（実行ファイルが見つかりません）");
            }

            if (IsDisabledInStartupApproved())
            {
                return (false, "Windows設定で無効化済み");
            }

            return (true, "有効");
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[スタートアップ状態取得エラー] {ex.GetType().Name}: {ex.Message}");
            return (false, "状態を確認できませんでした");
        }
    }

    private static (bool Success, bool IsEnabled, string Message) SetRegistryEnabled(bool enable)
    {
        try
        {
            if (enable)
            {
                string? exePath = GetCurrentExecutablePath();
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    return (false, false, "実行ファイルのパスを取得できませんでした");
                }

                using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                if (runKey is null)
                {
                    return (false, false, "スタートアップ登録用レジストリを開けませんでした");
                }

                runKey.SetValue(RegistryValueName, $"\"{exePath}\"", RegistryValueKind.String);

                if (IsDisabledInStartupApproved())
                {
                    return (false, false, "Windows の「設定 → アプリ → スタートアップ」から有効にしてください");
                }

                return (true, true, "起動時自動表示を有効にしました");
            }

            using (var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true))
            {
                runKey?.DeleteValue(RegistryValueName, throwOnMissingValue: false);
            }
            return (true, false, "起動時自動表示を無効にしました");
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[スタートアップ設定エラー] {ex.GetType().Name}: {ex.Message}");
            return (false, false, "スタートアップ設定の変更に失敗しました");
        }
    }

    private static bool IsDisabledInStartupApproved()
    {
        try
        {
            using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable: false);
            if (approvedKey?.GetValue(RegistryValueName) is byte[] bytes && bytes.Length > 0)
            {
                return (bytes[0] & 1) == 1;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static string? GetCurrentExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
        {
            return Environment.ProcessPath;
        }
        try
        {
            using var process = Process.GetCurrentProcess();
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static string UnquoteExecutablePath(string command)
    {
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
            {
                return trimmed[1..endQuote];
            }
        }
        return trimmed;
    }
}
