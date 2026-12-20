using Avalonia.Controls;
using Avalonia.Media;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class WeatherView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;

    public WeatherView()
    {
        InitializeComponent();
    }

    public void Refresh()
    {
        var profile = _state.CurrentProfile;
        var palette = _state.GetPalette();

        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var faintBrush = new SolidColorBrush(palette.Faint);
        var lineBrush = new SolidColorBrush(palette.Line);

        HeaderText.Text = $"天気　{profile.Label}（{profile.AreaLabel}）";
        HeaderText.Foreground = fgBrush;
        HeaderRule.Background = fgBrush;
        PlaceholderTitleText.Foreground = fgBrush;
        PlaceholderBodyText.Foreground = subBrush;
        PlaceholderBodyText.Text = "フェーズ1では外部通信を行わないため、予報・警報・時系列・週間予報は未取得です。";
        InfoRule.Background = lineBrush;
        AreaInfoText.Foreground = faintBrush;
        AreaInfoText.Text = $"選択中の予報区（オフライン設定値）: {profile.AreaLabel} ／ {profile.Municipality}（office {profile.JmaOffice}）";
    }
}
