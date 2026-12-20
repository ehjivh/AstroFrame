using System.Runtime.InteropServices.WindowsRuntime;
using AstroFrame.App.Rendering;
using AstroFrame.App.Views;
using AstroFrame.Core.Export;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace AstroFrame.App.Services;

/// <summary>
/// RenderTargetBitmap と既存 Win2D を使い、外部 NuGet なしで PNG / PDF へエクスポートする。
/// Win2D CanvasControl は RenderTargetBitmap に写らない場合があるため、必要に応じてオーバーレイ再描画で合成する。
/// </summary>
public static class ExportService
{
    public sealed record CanvasOverlay(CanvasControl Canvas, Action<CanvasDrawingSession, float, float> Draw);

    public static async Task<bool> ExportElementAsync(
        UIElement rootElement,
        IReadOnlyList<CanvasOverlay>? overlays,
        ThemePalette palette,
        string exportFormat,
        string suggestedBaseName,
        IReadOnlyList<UIElement>? elementsToHideDuringCapture = null)
    {
        var restored = new List<(UIElement Element, Visibility Original)>();
        try
        {
            if (elementsToHideDuringCapture is not null)
            {
                foreach (var el in elementsToHideDuringCapture)
                {
                    if (el.Visibility == Visibility.Visible)
                    {
                        restored.Add((el, el.Visibility));
                        el.Visibility = Visibility.Collapsed;
                    }
                }
                if (restored.Count > 0)
                {
                    await Task.Yield();
                }
            }

            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(rootElement);
            int pixelW = rtb.PixelWidth;
            int pixelH = rtb.PixelHeight;
            if (pixelW <= 0 || pixelH <= 0)
            {
                return false;
            }

            IBuffer buffer = await rtb.GetPixelsAsync();
            byte[] bgra = buffer.ToArray();

            var device = CanvasDevice.GetSharedDevice();
            using var target = new CanvasRenderTarget(device, pixelW, pixelH, 96f);
            using (var xamlBitmap = CanvasBitmap.CreateFromBytes(
                device, bgra, pixelW, pixelH, DirectXPixelFormat.B8G8R8A8UIntNormalized))
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(palette.Background);
                ds.DrawImage(xamlBitmap);

                if (overlays is not null && rootElement is FrameworkElement fe && fe.ActualWidth > 0 && fe.ActualHeight > 0)
                {
                    double scaleX = pixelW / fe.ActualWidth;
                    double scaleY = pixelH / fe.ActualHeight;
                    foreach (var ov in overlays)
                    {
                        if (ov.Canvas.Visibility != Visibility.Visible || ov.Canvas.ActualWidth <= 1 || ov.Canvas.ActualHeight <= 1)
                        {
                            continue;
                        }
                        try
                        {
                            var transform = ov.Canvas.TransformToVisual(fe);
                            var origin = transform.TransformPoint(new Point(0, 0));
                            float ox = (float)(origin.X * scaleX);
                            float oy = (float)(origin.Y * scaleY);
                            float cw = (float)ov.Canvas.ActualWidth;
                            float ch = (float)ov.Canvas.ActualHeight;
                            ds.Transform = System.Numerics.Matrix3x2.CreateScale((float)scaleX, (float)scaleY)
                                * System.Numerics.Matrix3x2.CreateTranslation(ox, oy);
                            ov.Draw(ds, cw, ch);
                            ds.Transform = System.Numerics.Matrix3x2.Identity;
                        }
                        catch
                        {
                            ds.Transform = System.Numerics.Matrix3x2.Identity;
                        }
                    }
                }
            }

            bool isPdf = string.Equals(exportFormat, "pdf", StringComparison.OrdinalIgnoreCase);
            byte[] bytes = isPdf
                ? MinimalPdfWriter.CreateFromBgra(target.GetPixelBytes(), pixelW, pixelH)
                : await EncodePngAsync(target);

            return await SaveWithPickerAsync(bytes, isPdf, suggestedBaseName);
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[エクスポート失敗] {ex}");
            return false;
        }
        finally
        {
            foreach (var (el, orig) in restored)
            {
                el.Visibility = orig;
            }
        }
    }

    public static async Task<bool> ExportCanvasAsync(
        float width,
        float height,
        Action<CanvasDrawingSession, float, float> draw,
        ThemePalette palette,
        string exportFormat,
        string suggestedBaseName)
    {
        try
        {
            float logicalW = Math.Max(width, 800f);
            float logicalH = Math.Max(height, 600f);
            float scale = Math.Clamp(1600f / logicalW, 1f, 2.5f);
            int pixelW = Math.Max(1, (int)Math.Round(logicalW * scale));
            int pixelH = Math.Max(1, (int)Math.Round(logicalH * scale));

            var device = CanvasDevice.GetSharedDevice();
            using var target = new CanvasRenderTarget(device, pixelW, pixelH, 96f);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(palette.Background);
                ds.Transform = System.Numerics.Matrix3x2.CreateScale(scale, scale);
                draw(ds, logicalW, logicalH);
                ds.Transform = System.Numerics.Matrix3x2.Identity;
            }

            bool isPdf = string.Equals(exportFormat, "pdf", StringComparison.OrdinalIgnoreCase);
            byte[] bytes = isPdf
                ? MinimalPdfWriter.CreateFromBgra(target.GetPixelBytes(), pixelW, pixelH)
                : await EncodePngAsync(target);

            return await SaveWithPickerAsync(bytes, isPdf, suggestedBaseName);
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[エクスポート失敗] {ex}");
            return false;
        }
    }

    private static async Task<byte[]> EncodePngAsync(CanvasRenderTarget target)
    {
        using var stream = new InMemoryRandomAccessStream();
        await target.SaveAsync(stream, CanvasBitmapFileFormat.Png);
        stream.Seek(0);
        uint size = (uint)stream.Size;
        byte[] bytes = new byte[size];
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync(size);
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static async Task<bool> SaveWithPickerAsync(byte[] bytes, bool isPdf, string suggestedBaseName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            SuggestedFileName = suggestedBaseName,
        };
        if (isPdf)
        {
            picker.FileTypeChoices.Add("PDF ファイル", new List<string> { ".pdf" });
        }
        else
        {
            picker.FileTypeChoices.Add("PNG 画像", new List<string> { ".png" });
        }

        if (MainWindow.MainWindowHandle != nint.Zero)
        {
            InitializeWithWindow.Initialize(picker, MainWindow.MainWindowHandle);
        }

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null) return false;

        await FileIO.WriteBytesAsync(file, bytes);
        return true;
    }
}
