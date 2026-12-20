using Windows.ApplicationModel;

namespace AstroFrame.App.Services;

/// <summary>
/// MSIX パッケージ宣言（AstroFrameStartup）のスタートアップタスクを管理する。
/// </summary>
public static class StartupTaskService
{
    public const string TaskId = "AstroFrameStartup";

    public static async Task<(bool IsEnabled, string StatusText)> GetStateAsync()
    {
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
            return (false, "未対応（非パッケージ実行）");
        }
    }

    public static async Task<(bool Success, bool IsEnabled, string Message)> SetEnabledAsync(bool enable)
    {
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
            return (false, false, "MSIX インストール時のみ変更できます");
        }
    }
}
