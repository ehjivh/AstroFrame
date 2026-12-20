using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AstroFrame.Core.Export;
using AstroFrame.Mac.Theme;

namespace AstroFrame.Mac.Services;

/// <summary>
/// Avalonia RenderTargetBitmap と AstroFrame.Core.Export.MinimalPdfWriter を用いて
/// PNG / PDF エクスポートを行う。保存先は StorageProvider の保存ダイアログで選択する。
/// </summary>
public static class MacExportService
{
    public static async Task<(bool Success, string? Message)> ExportVisualAsync(
        Control target,
        ThemePalette palette,
        string exportFormat,
        string suggestedBaseName,
        IReadOnlyList<Control>? controlsToHide = null)
    {
        var topLevel = TopLevel.GetTopLevel(target);
        if (topLevel?.StorageProvider is null || !topLevel.StorageProvider.CanSave)
        {
            return (false, "この環境では保存ダイアログを利用できません。");
        }

        var restoredVisibility = new List<(Control Control, bool WasVisible)>();
        Action? restoreBackground = null;

        try
        {
            if (controlsToHide is not null)
            {
                foreach (var c in controlsToHide)
                {
                    if (c.IsVisible)
                    {
                        restoredVisibility.Add((c, true));
                        c.IsVisible = false;
                    }
                }
            }

            // 透過背景の黒潰れを防ぐため背景未設定時のみ一時的にテーマ背景色を塗る
            var bgBrush = new SolidColorBrush(palette.Background);
            restoreBackground = EnsureOpaqueBackground(target, bgBrush);

            if (restoredVisibility.Count > 0 || restoreBackground is not null)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            }

            double logicalW = target.Bounds.Width > 1 ? target.Bounds.Width : 1200;
            double logicalH = target.Bounds.Height > 1 ? target.Bounds.Height : 760;
            double scale = Math.Clamp(topLevel.RenderScaling, 1.0, 2.0);
            int pixelW = Math.Max(1, (int)Math.Round(logicalW * scale));
            int pixelH = Math.Max(1, (int)Math.Round(logicalH * scale));

            using var pngStream = new MemoryStream();
            using (var rtb = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96.0 * scale, 96.0 * scale)))
            {
                rtb.Render(target);
                rtb.Save(pngStream);
            }

            bool isPdf = string.Equals(exportFormat, "pdf", StringComparison.OrdinalIgnoreCase);
            byte[] outputBytes;
            if (isPdf)
            {
                pngStream.Position = 0;
                outputBytes = ConvertPngStreamToPdf(pngStream, palette.Background);
            }
            else
            {
                outputBytes = pngStream.ToArray();
            }

            var options = new FilePickerSaveOptions
            {
                Title = isPdf ? "PDF として保存" : "PNG 画像として保存",
                SuggestedFileName = suggestedBaseName,
                DefaultExtension = isPdf ? "pdf" : "png",
                ShowOverwritePrompt = true,
                FileTypeChoices = new[]
                {
                    isPdf
                        ? new FilePickerFileType("PDF ファイル")
                        {
                            Patterns = new[] { "*.pdf" },
                            MimeTypes = new[] { "application/pdf" },
                            AppleUniformTypeIdentifiers = new[] { "com.adobe.pdf" },
                        }
                        : new FilePickerFileType("PNG 画像")
                        {
                            Patterns = new[] { "*.png" },
                            MimeTypes = new[] { "image/png" },
                            AppleUniformTypeIdentifiers = new[] { "public.png" },
                        },
                },
            };

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(options);
            if (file is null)
            {
                return (false, "保存をキャンセルしました。");
            }

            await using (var stream = await file.OpenWriteAsync())
            {
                await stream.WriteAsync(outputBytes);
                await stream.FlushAsync();
            }

            return (true, $"「{file.Name}」に保存しました。");
        }
        catch (Exception ex)
        {
            return (false, $"エクスポートに失敗しました: {ex.Message}");
        }
        finally
        {
            restoreBackground?.Invoke();
            foreach (var (control, wasVisible) in restoredVisibility)
            {
                control.IsVisible = wasVisible;
            }
        }
    }

    private static byte[] ConvertPngStreamToPdf(Stream pngStream, Color background)
    {
        using var wb = WriteableBitmap.Decode(pngStream);
        using var fb = wb.Lock();

        int width = fb.Size.Width;
        int height = fb.Size.Height;
        int rowBytes = fb.RowBytes;
        bool isRgba = fb.Format == PixelFormats.Rgba8888;
        bool isPremul = fb.AlphaFormat == AlphaFormat.Premul;

        byte[] rowBuf = new byte[rowBytes];
        byte[] bgra = new byte[checked(width * height * 4)];

        for (int y = 0; y < height; y++)
        {
            IntPtr srcRow = IntPtr.Add(fb.Address, y * rowBytes);
            Marshal.Copy(srcRow, rowBuf, 0, Math.Min(rowBytes, width * 4));

            int dstRow = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int src = x * 4;
                int dst = dstRow + src;

                byte c0 = rowBuf[src];
                byte c1 = rowBuf[src + 1];
                byte c2 = rowBuf[src + 2];
                byte a = rowBuf[src + 3];

                byte b = isRgba ? c2 : c0;
                byte g = c1;
                byte r = isRgba ? c0 : c2;

                if (a < 255)
                {
                    if (isPremul)
                    {
                        double inv = 1.0 - a / 255.0;
                        b = ClampByte(b + background.B * inv);
                        g = ClampByte(g + background.G * inv);
                        r = ClampByte(r + background.R * inv);
                    }
                    else
                    {
                        double af = a / 255.0;
                        double inv = 1.0 - af;
                        b = ClampByte(b * af + background.B * inv);
                        g = ClampByte(g * af + background.G * inv);
                        r = ClampByte(r * af + background.R * inv);
                    }
                }

                bgra[dst] = b;
                bgra[dst + 1] = g;
                bgra[dst + 2] = r;
                bgra[dst + 3] = 255;
            }
        }

        return MinimalPdfWriter.CreateFromBgra(bgra, width, height);
    }

    private static byte ClampByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static Action? EnsureOpaqueBackground(Control target, IBrush fallback)
    {
        if (target is Panel panel && IsTransparent(panel.Background))
        {
            var prev = panel.Background;
            panel.Background = fallback;
            return () => panel.Background = prev;
        }
        if (target is Border border && IsTransparent(border.Background))
        {
            var prev = border.Background;
            border.Background = fallback;
            return () => border.Background = prev;
        }
        if (target is TemplatedControl tc && IsTransparent(tc.Background))
        {
            var prev = tc.Background;
            tc.Background = fallback;
            return () => tc.Background = prev;
        }
        return null;
    }

    private static bool IsTransparent(IBrush? brush)
    {
        if (brush is null)
        {
            return true;
        }
        if (brush is ISolidColorBrush solid)
        {
            return solid.Color.A == 0 || solid.Opacity <= 0;
        }
        return false;
    }
}
