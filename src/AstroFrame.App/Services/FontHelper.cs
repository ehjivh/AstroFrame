using AstroFrame.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AstroFrame.App.Services;

/// <summary>
/// 選択したフォントファミリーをアプリ全体（リソースおよびビジュアルツリー）へ適用する。
/// アイコン表示を壊さないよう IconElement 系はスキップする。
/// </summary>
public static class FontHelper
{
    public static void ApplyFontFamily(DependencyObject root, string? fontFamilyName)
    {
        try
        {
            string name = string.IsNullOrWhiteSpace(fontFamilyName)
                ? AppSettings.DefaultFontFamily
                : fontFamilyName.Trim();
            var font = new FontFamily(name);

            if (Application.Current is not null)
            {
                Application.Current.Resources["ContentControlThemeFontFamily"] = font;
            }

            ApplyRecursive(root, font);
        }
        catch
        {
            // 未導入フォント指定等で落ちないようにする
        }
    }

    private static void ApplyRecursive(DependencyObject obj, FontFamily font)
    {
        if (obj is IconElement)
        {
            return;
        }

        if (obj is TextBlock tb)
        {
            tb.FontFamily = font;
        }
        else if (obj is Control ctrl)
        {
            ctrl.FontFamily = font;
        }

        int count = VisualTreeHelper.GetChildrenCount(obj);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(obj, i);
            ApplyRecursive(child, font);
        }
    }
}
