using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using AstroFrame.Core.Models;
using AstroFrame.Mac.Services;

namespace AstroFrame.Mac.Views;

public partial class SettingsView : UserControl
{
    private readonly AppStateController _state = AppStateController.Instance;
    private bool _isUpdatingUi;
    private bool _profilesInitialized;

    public SettingsView()
    {
        InitializeComponent();
        InitializeProfiles();
    }

    private void InitializeProfiles()
    {
        if (_profilesInitialized)
        {
            return;
        }
        _profilesInitialized = true;
        ProfileCombo.Items.Clear();
        foreach (var profile in LocationProfile.Defaults)
        {
            ProfileCombo.Items.Add(new ComboBoxItem
            {
                Content = profile.Label,
                Tag = profile.Id,
            });
        }
    }

    public void Refresh()
    {
        var palette = _state.GetPalette();
        var fgBrush = new SolidColorBrush(palette.Foreground);
        var subBrush = new SolidColorBrush(palette.Subtext);
        var faintBrush = new SolidColorBrush(palette.Faint);
        var lineBrush = new SolidColorBrush(palette.Line);
        var surfaceBrush = new SolidColorBrush(palette.Surface);

        TitleText.Foreground = fgBrush;
        TitleRule.Background = fgBrush;
        LocationSectionText.Foreground = fgBrush;
        LocationDetailText.Foreground = subBrush;
        ThemeSectionText.Foreground = fgBrush;
        WindowSectionText.Foreground = fgBrush;
        Phase2SectionText.Foreground = fgBrush;
        Phase2ListText.Foreground = subBrush;
        Rule1.Background = lineBrush;
        Rule2.Background = lineBrush;
        Rule3.Background = lineBrush;
        DividerRule.Background = lineBrush;
        DeviceHeaderText.Foreground = fgBrush;
        DeviceRule.Background = lineBrush;
        DeviceInfoText.Foreground = fgBrush;
        ShortcutHintText.Foreground = faintBrush;

        RedModeCheck.Foreground = fgBrush;
        StartFullScreenCheck.Foreground = fgBrush;
        RefreshAllBtn.Foreground = fgBrush;
        RefreshAllBtn.Background = surfaceBrush;
        RefreshAllBtn.BorderBrush = lineBrush;

        _isUpdatingUi = true;
        try
        {
            var currentProfile = _state.CurrentProfile;
            SelectComboByTag(ProfileCombo, currentProfile.Id);
            SelectComboByTag(ThemeCombo, _state.Settings.Theme);
            RedModeCheck.IsChecked = _state.Settings.RedMode;
            StartFullScreenCheck.IsChecked = _state.Settings.StartFullScreen;

            LocationDetailText.Text =
                $"緯度 {currentProfile.Latitude:F2}° ／ 経度 {currentProfile.Longitude:F2}°　予報区: {currentProfile.AreaLabel}（{currentProfile.Municipality}）";

            string appliedTheme = _state.IsRedMode
                ? "赤色表示モード"
                : (_state.IsDarkTheme ? "ダーク" : "ライト");

            DeviceInfoText.Text =
                $"アプリバージョン: {AppSettings.CurrentVersion}（Mac フェーズ1）\n" +
                $"OS: {RuntimeInformation.OSDescription}\n" +
                $"アーキテクチャ: {RuntimeInformation.OSArchitecture}\n" +
                $".NET ランタイム: {RuntimeInformation.FrameworkDescription}\n" +
                $"選択中の地点: {currentProfile.Label}\n" +
                $"適用テーマ: {appliedTheme}\n" +
                $"設定ファイル保存先:\n{_state.SettingsFilePath}";
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item &&
                item.Tag is string itemTag &&
                string.Equals(itemTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        if (ProfileCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            _state.Settings.ProfileId = id;
            _state.SaveSettings();
        }
    }

    private void OnThemeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        if (ThemeCombo.SelectedItem is ComboBoxItem item && item.Tag is string theme)
        {
            _state.Settings.Theme = theme;
            _state.SaveSettings();
        }
    }

    private void OnRedModeClick(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.RedMode = RedModeCheck.IsChecked ?? false;
        _state.SaveSettings();
    }

    private void OnStartFullScreenClick(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _state.Settings.StartFullScreen = StartFullScreenCheck.IsChecked ?? false;
        _state.SaveSettings();
    }

    private void OnRefreshAllClick(object? sender, RoutedEventArgs e)
    {
        _state.RefreshNow();
    }
}
