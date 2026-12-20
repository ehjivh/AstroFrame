using AstroFrame.App.Services;
using AstroFrame.App.Views;
using Microsoft.UI.Xaml;

namespace AstroFrame.App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            StorageService.Instance.AppendLog($"[未処理例外] {e.Message}\n{e.Exception}");
            PowerService.ReleaseKeepAwake();
        }
        catch
        {
            // ログ記録中の二次例外は無視する
        }
        e.Handled = true;
    }
}
