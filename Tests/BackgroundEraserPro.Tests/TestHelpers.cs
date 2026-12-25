using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Tests;

internal static class TestHelpers
{
    public static string CreateTempDir(string prefix = "bep_test_")
    {
        var dir = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// Generates a crisp 160x160 synthetic test image: solid blue background with a
    /// centered red rounded subject box and a disconnected blue pocket inside the corner.
    /// </summary>
    public static SKBitmap CreateSubjectOnSolidBg(int width = 160, int height = 160)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(new SKColor(20, 110, 220, 255)); // bright blue background

        using var subjectPaint = new SKPaint { Color = new SKColor(230, 45, 50, 255), IsAntialias = false };
        canvas.DrawRect(new SKRect(width * 0.28f, height * 0.22f, width * 0.72f, height * 0.78f), subjectPaint);

        // Small non-contiguous blue island inside subject
        using var islandPaint = new SKPaint { Color = new SKColor(20, 110, 220, 255), IsAntialias = false };
        canvas.DrawRect(new SKRect(width * 0.45f, height * 0.45f, width * 0.55f, height * 0.55f), islandPaint);

        return bmp;
    }

    public static ImageDocument CreateTestDocument(int width = 160, int height = 160, string filePath = "test.png")
    {
        var bmp = CreateSubjectOnSolidBg(width, height);
        return new ImageDocument(bmp, new ImageMetadataInfo
        {
            FilePath = filePath,
            FormatName = "PNG",
            OriginalWidth = width,
            OriginalHeight = height,
            OriginalFileSizeBytes = width * height * 4
        });
    }

    public static string SavePng(SKBitmap bmp, string path)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }
}
