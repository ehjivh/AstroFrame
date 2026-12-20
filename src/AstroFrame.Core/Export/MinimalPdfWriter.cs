using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AstroFrame.Core.Export;

/// <summary>
/// 外部 NuGet 非依存の最小 PDF 1.4 生成器。
/// BGRA8 ピクセル配列を RGB へ変換し FlateDecode 圧縮して 1 ページ画像 PDF として出力する。
/// </summary>
public static class MinimalPdfWriter
{
    public static byte[] CreateFromBgra(byte[] bgraPixels, int width, int height)
    {
        if (bgraPixels is null) throw new ArgumentNullException(nameof(bgraPixels));
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException("画像サイズ（width / height）は正の整数である必要があります。");
        }
        int pixelCount = checked(width * height);
        int expectedLen = checked(pixelCount * 4);
        if (bgraPixels.Length < expectedLen)
        {
            throw new ArgumentException($"BGRA ピクセル配列長が不足しています（必要: {expectedLen}, 実際: {bgraPixels.Length}）。");
        }

        // BGRA8 -> RGB8
        byte[] rgb = new byte[checked(pixelCount * 3)];
        for (int i = 0; i < pixelCount; i++)
        {
            int src = i * 4;
            int dst = i * 3;
            rgb[dst] = bgraPixels[src + 2];     // R
            rgb[dst + 1] = bgraPixels[src + 1]; // G
            rgb[dst + 2] = bgraPixels[src];     // B
        }

        // FlateDecode (zlib) 圧縮
        byte[] compressed;
        using (var zOut = new MemoryStream())
        {
            using (var zlib = new ZLibStream(zOut, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(rgb, 0, rgb.Length);
            }
            compressed = zOut.ToArray();
        }

        string wPt = Math.Round(width * 72.0 / 96.0, 2).ToString("0.##", CultureInfo.InvariantCulture);
        string hPt = Math.Round(height * 72.0 / 96.0, 2).ToString("0.##", CultureInfo.InvariantCulture);
        byte[] contentBytes = Encoding.ASCII.GetBytes($"q\n{wPt} 0 0 {hPt} 0 0 cm\n/Im0 Do\nQ\n");

        using var pdf = new MemoryStream();
        var offsets = new List<long>(6) { 0 };

        void WriteAscii(string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            pdf.Write(bytes, 0, bytes.Length);
        }

        WriteAscii("%PDF-1.4\n");
        byte[] binaryComment = { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' };
        pdf.Write(binaryComment, 0, binaryComment.Length);

        // 1: Catalog
        offsets.Add(pdf.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        // 2: Pages
        offsets.Add(pdf.Position);
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        // 3: Page
        offsets.Add(pdf.Position);
        WriteAscii(
            $"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {wPt} {hPt}] "
            + "/Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");

        // 4: Image XObject
        offsets.Add(pdf.Position);
        WriteAscii(
            $"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} "
            + $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {compressed.Length} >>\nstream\n");
        pdf.Write(compressed, 0, compressed.Length);
        WriteAscii("\nendstream\nendobj\n");

        // 5: Contents
        offsets.Add(pdf.Position);
        WriteAscii($"5 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
        pdf.Write(contentBytes, 0, contentBytes.Length);
        WriteAscii("endstream\nendobj\n");

        // xref
        long xrefOffset = pdf.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n");
        WriteAscii("0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
        {
            WriteAscii(offsets[i].ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        WriteAscii(
            $"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\n"
            + $"startxref\n{xrefOffset}\n%%EOF\n");

        return pdf.ToArray();
    }
}
