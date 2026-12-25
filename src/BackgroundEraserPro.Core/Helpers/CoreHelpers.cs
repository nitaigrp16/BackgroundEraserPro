using System.Security.Cryptography;
using BackgroundEraserPro.Core.Models;

namespace BackgroundEraserPro.Core.Helpers;

public static class FormatHelper
{
    public static readonly string[] ImportExtensions =
    [
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".gif", ".ico"
    ];

    public static readonly string[] ExportExtensions =
    [
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff"
    ];

    public static bool IsSupportedImportPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ImportExtensions.Contains(ext);
    }

    public static SupportedImageFormat? DetectFormatFromExtension(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => SupportedImageFormat.Png,
            ".jpg" => SupportedImageFormat.Jpg,
            ".jpeg" => SupportedImageFormat.Jpeg,
            ".webp" => SupportedImageFormat.Webp,
            ".bmp" => SupportedImageFormat.Bmp,
            ".tif" or ".tiff" => SupportedImageFormat.Tiff,
            ".gif" => SupportedImageFormat.Gif,
            ".ico" => SupportedImageFormat.Ico,
            _ => null
        };

    public static string GetExtension(ExportImageFormat format) => format switch
    {
        ExportImageFormat.Png => ".png",
        ExportImageFormat.Jpg => ".jpg",
        ExportImageFormat.Jpeg => ".jpeg",
        ExportImageFormat.Webp => ".webp",
        ExportImageFormat.Bmp => ".bmp",
        ExportImageFormat.Tiff => ".tiff",
        _ => ".png"
    };

    public static bool SupportsTransparency(ExportImageFormat format) => format switch
    {
        ExportImageFormat.Png => true,
        ExportImageFormat.Webp => true,
        ExportImageFormat.Tiff => true,
        ExportImageFormat.Bmp => true, // 32-bit BGRA BMP supports alpha, though some viewers ignore it
        ExportImageFormat.Jpg => false,
        ExportImageFormat.Jpeg => false,
        _ => false
    };

    public static string GetDisplayName(ExportImageFormat format) => format switch
    {
        ExportImageFormat.Png => "PNG (Lossless, Transparent)",
        ExportImageFormat.Jpg => "JPG (Compact, No Alpha)",
        ExportImageFormat.Jpeg => "JPEG (Compact, No Alpha)",
        ExportImageFormat.Webp => "WEBP (Modern, Transparent)",
        ExportImageFormat.Bmp => "BMP (Uncompressed)",
        ExportImageFormat.Tiff => "TIFF (Archive, Transparent)",
        _ => format.ToString()
    };
}

public static class FileSizeHelper
{
    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "0 B";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : $"{value:0.##} {units[unit]}";
    }
}

public static class Sha256Helper
{
    public static string ComputeFileHash(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexStringLower(hash);
    }

    public static async Task<string> ComputeFileHashAsync(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }
}

public static class PixelMath
{
    public static byte ClampByte(float v) => v <= 0f ? (byte)0 : v >= 255f ? (byte)255 : (byte)(v + 0.5f);
    public static byte ClampByte(int v) => v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)v;

    public static float ColorDistanceRgb(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
    {
        // Perceptually weighted Euclidean distance normalized to 0..100
        float rMean = 0.5f * (r1 + r2);
        float dr = r1 - r2;
        float dg = g1 - g2;
        float db = b1 - b2;
        float dist = MathF.Sqrt((2f + rMean / 256f) * dr * dr + 4f * dg * dg + (2f + (255f - rMean) / 256f) * db * db);
        return dist / 765f * 100f;
    }

    public static string EnsureUniqueOutputPath(string desiredPath, ConflictResolution resolution, out bool shouldSkip)
    {
        shouldSkip = false;
        if (!File.Exists(desiredPath) || resolution == ConflictResolution.Overwrite)
            return desiredPath;

        if (resolution == ConflictResolution.Skip)
        {
            shouldSkip = true;
            return desiredPath;
        }

        var dir = Path.GetDirectoryName(desiredPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(desiredPath);
        var ext = Path.GetExtension(desiredPath);
        int i = 1;
        string candidate;
        do
        {
            candidate = Path.Combine(dir, $"{stem}_{i}{ext}");
            i++;
        } while (File.Exists(candidate) && i < 10000);

        return candidate;
    }
}
