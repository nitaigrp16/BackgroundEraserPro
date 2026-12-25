using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.ImageProcessing;

public interface IImageLoader
{
    Task<ImageDocument> LoadAsync(string path, int maxDimension = 8192, CancellationToken ct = default);
    ImageMetadataInfo Inspect(string path);
    SKBitmap CreateThumbnail(string path, int maxEdge = 256);
}

/// <summary>
/// Cross-platform image loader supporting JPG, JPEG, PNG, WEBP, BMP, TIFF, GIF (first frame), and ICO.
/// Honors EXIF orientation, detects corrupt/unsupported files, and never modifies source files.
/// </summary>
public sealed class SkiaImageLoader : IImageLoader
{
    public ImageMetadataInfo Inspect(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new AppErrorException(
                AppErrorCode.MissingSourceImage,
                $"Image file not found: {path}",
                "Verify the file still exists or relink it from a new location.");

        if (!FormatHelper.IsSupportedImportPath(path))
            throw new AppErrorException(
                AppErrorCode.UnsupportedFormat,
                $"Unsupported image format: {Path.GetExtension(path)}",
                "Supported formats: JPG, JPEG, PNG, WEBP, BMP, TIFF, GIF, ICO.");

        var fi = new FileInfo(path);
        if (fi.Length == 0)
            throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                $"Image file is empty: {fi.Name}",
                "Select a valid non-empty image file.");

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".tif" or ".tiff")
        {
            using var tiffBmp = TiffCodec.Decode(path);
            return new ImageMetadataInfo
            {
                FilePath = path,
                FormatName = "TIFF",
                OriginalWidth = tiffBmp.Width,
                OriginalHeight = tiffBmp.Height,
                OriginalFileSizeBytes = fi.Length,
                OriginalHasAlpha = HasAlphaTransparency(tiffBmp),
                ExifOrientation = "TopLeft",
                Sha256Hash = Sha256Helper.ComputeFileHash(path)
            };
        }

        using var codec = SKCodec.Create(path)
            ?? throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                $"Unable to decode image file: {fi.Name}",
                "The file may be corrupted or incorrectly named with an image extension.");

        var info = codec.Info;
        var origin = codec.EncodedOrigin;
        bool swapDims = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        return new ImageMetadataInfo
        {
            FilePath = path,
            FormatName = codec.EncodedFormat.ToString().ToUpperInvariant(),
            OriginalWidth = swapDims ? info.Height : info.Width,
            OriginalHeight = swapDims ? info.Width : info.Height,
            OriginalFileSizeBytes = fi.Length,
            OriginalHasAlpha = info.AlphaType != SKAlphaType.Opaque,
            ExifOrientation = origin.ToString(),
            Sha256Hash = Sha256Helper.ComputeFileHash(path)
        };
    }

    public async Task<ImageDocument> LoadAsync(string path, int maxDimension = 8192, CancellationToken ct = default)
    {
        return await Task.Run(() => LoadInternal(path, maxDimension, ct), ct).ConfigureAwait(false);
    }

    private static ImageDocument LoadInternal(string path, int maxDimension, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new AppErrorException(
                AppErrorCode.MissingSourceImage,
                $"Source image not found: {path}",
                "Check that the file has not been moved, renamed, or deleted.");

        if (!FormatHelper.IsSupportedImportPath(path))
            throw new AppErrorException(
                AppErrorCode.UnsupportedFormat,
                $"Unsupported format '{Path.GetExtension(path)}'.",
                "Import JPG, JPEG, PNG, WEBP, BMP, TIFF, GIF, or ICO files.");

        var fi = new FileInfo(path);
        if (fi.Length == 0)
            throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                $"File '{fi.Name}' is empty (0 bytes).",
                "Choose a valid image file.");

        try
        {
            var sha = Sha256Helper.ComputeFileHash(path);
            ct.ThrowIfCancellationRequested();
            var ext = Path.GetExtension(path).ToLowerInvariant();
            SKBitmap oriented;
            string formatName;
            int origW, origH;
            string originStr = "TopLeft";
            bool wasDownscaled = false;

            if (ext is ".tif" or ".tiff")
            {
                oriented = TiffCodec.Decode(path);
                formatName = "TIFF";
                origW = oriented.Width;
                origH = oriented.Height;
            }
            else
            {
                using var codec = SKCodec.Create(path)
                    ?? throw new AppErrorException(
                        AppErrorCode.CorruptedImage,
                        $"Could not decode '{fi.Name}'. The file may be corrupted.",
                        "Re-save the image in a standard viewer or choose another file.");

                formatName = codec.EncodedFormat.ToString().ToUpperInvariant();
                var rawInfo = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
                if (rawInfo.Width <= 0 || rawInfo.Height <= 0)
                    throw new AppErrorException(
                        AppErrorCode.CorruptedImage,
                        $"Invalid image dimensions ({rawInfo.Width}x{rawInfo.Height}) in '{fi.Name}'.",
                        "Choose a valid image file.");

                using var rawBitmap = new SKBitmap(rawInfo);
                var result = codec.GetPixels(rawInfo, rawBitmap.GetPixels());
                if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                    throw new AppErrorException(
                        AppErrorCode.CorruptedImage,
                        $"Image decoding failed ({result}) for '{fi.Name}'.",
                        "Ensure the file is complete and not truncated.");

                var origin = codec.EncodedOrigin;
                originStr = origin.ToString();
                oriented = ApplyExifOrientation(rawBitmap, origin);
                origW = oriented.Width;
                origH = oriented.Height;
            }

            // Safety cap for low-RAM PCs / giant images
            if (maxDimension > 0 && Math.Max(oriented.Width, oriented.Height) > maxDimension)
            {
                float scale = (float)maxDimension / Math.Max(oriented.Width, oriented.Height);
                int nw = Math.Max(1, (int)Math.Round(oriented.Width * scale));
                int nh = Math.Max(1, (int)Math.Round(oriented.Height * scale));
                var scaledInfo = new SKImageInfo(nw, nh, SKColorType.Rgba8888, SKAlphaType.Unpremul);
                var scaled = oriented.Resize(scaledInfo, new SKSamplingOptions(SKCubicResampler.Mitchell));
                if (scaled is not null)
                {
                    oriented.Dispose();
                    oriented = scaled;
                    wasDownscaled = true;
                }
            }

            var metadata = new ImageMetadataInfo
            {
                FilePath = path,
                FormatName = formatName,
                OriginalWidth = origW,
                OriginalHeight = origH,
                OriginalFileSizeBytes = fi.Length,
                OriginalHasAlpha = HasAlphaTransparency(oriented),
                ExifOrientation = originStr,
                WasDownscaledForMemory = wasDownscaled,
                Sha256Hash = sha
            };

            return new ImageDocument(oriented, metadata);
        }
        catch (AppErrorException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new AppErrorException(
                AppErrorCode.AccessDenied,
                $"Access denied reading '{fi.Name}'.",
                "Check file permissions or copy the image to a user folder.",
                ex);
        }
        catch (OutOfMemoryException ex)
        {
            throw new AppErrorException(
                AppErrorCode.InsufficientMemory,
                $"Insufficient memory to open '{fi.Name}'.",
                "Enable Low Memory Mode in Settings or close other applications.",
                ex);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                $"Failed to read '{fi.Name}': {ex.Message}",
                "Verify the file is a valid, undamaged image.",
                ex);
        }
    }

    public SKBitmap CreateThumbnail(string path, int maxEdge = 256)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".tif" or ".tiff")
        {
            using var full = TiffCodec.Decode(path);
            return ScaleBitmapToMaxEdge(full, maxEdge);
        }
        using var codec = SKCodec.Create(path)
            ?? throw new InvalidDataException($"Cannot open thumbnail for {path}");
        var origin = codec.EncodedOrigin;
        var scaledSize = codec.GetScaledDimensions(Math.Min(1f, (float)maxEdge / Math.Max(1, Math.Max(codec.Info.Width, codec.Info.Height))));
        var info = new SKImageInfo(scaledSize.Width, scaledSize.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var decoded = new SKBitmap(info);
        codec.GetPixels(info, decoded.GetPixels());
        using var oriented = ApplyExifOrientation(decoded, origin);
        return ScaleBitmapToMaxEdge(oriented, maxEdge);
    }

    private static SKBitmap ScaleBitmapToMaxEdge(SKBitmap source, int maxEdge)
    {
        int max = Math.Max(source.Width, source.Height);
        if (max <= maxEdge) return source.Copy();
        float s = (float)maxEdge / max;
        int w = Math.Max(1, (int)Math.Round(source.Width * s));
        int h = Math.Max(1, (int)Math.Round(source.Height * s));
        return source.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
               ?? source.Copy();
    }

    /// <summary>
    /// Applies all 8 EXIF orientation transforms accurately in unpremultiplied RGBA8888.
    /// </summary>
    public static SKBitmap ApplyExifOrientation(SKBitmap src, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default)
            return src.Copy();

        int sw = src.Width, sh = src.Height;
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int dw = swap ? sh : sw;
        int dh = swap ? sw : sh;

        var dst = new SKBitmap(new SKImageInfo(dw, dh, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var sp = src.GetPixelSpan();
        var dp = dst.GetPixelSpan();

        for (int y = 0; y < sh; y++)
        {
            for (int x = 0; x < sw; x++)
            {
                var (nx, ny) = origin switch
                {
                    SKEncodedOrigin.TopRight => (sw - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (sw - 1 - x, sh - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, sh - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (sh - 1 - y, x),
                    SKEncodedOrigin.RightBottom => (sh - 1 - y, sw - 1 - x),
                    SKEncodedOrigin.LeftBottom => (y, sw - 1 - x),
                    _ => (x, y)
                };
                int si = (y * sw + x) * 4;
                int di = (ny * dw + nx) * 4;
                dp[di] = sp[si];
                dp[di + 1] = sp[si + 1];
                dp[di + 2] = sp[si + 2];
                dp[di + 3] = sp[si + 3];
            }
        }
        return dst;
    }

    private static bool HasAlphaTransparency(SKBitmap bitmap)
    {
        var span = bitmap.GetPixelSpan();
        int total = bitmap.Width * bitmap.Height;
        for (int i = 0; i < total; i++)
        {
            if (span[i * 4 + 3] < 255) return true;
        }
        return false;
    }
}
