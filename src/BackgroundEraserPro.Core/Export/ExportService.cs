using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.Export;

public sealed class ExportOptions
{
    public ExportImageFormat Format { get; set; } = ExportImageFormat.Png;
    public string OutputDirectory { get; set; } = string.Empty;
    public string FileNameWithoutExtension { get; set; } = "output";
    public int Quality { get; set; } = 92; // 1..100 for JPG/JPEG/WEBP
    public int? TargetWidth { get; set; }
    public int? TargetHeight { get; set; }
    public bool MaintainAspectRatio { get; set; } = true;
    public RgbColor? JpegMatteColor { get; set; }
    public bool AllowDefaultWhiteMatte { get; set; } = false;
    public bool StripMetadata { get; set; } = false;
    public ConflictResolution ConflictResolution { get; set; } = ConflictResolution.AutoRename;
    public bool ProtectSourceFile { get; set; } = true;
}

public sealed record ExportResult(
    bool Success,
    bool Skipped,
    string OutputPath,
    ExportImageFormat Format,
    int Width,
    int Height,
    long FileSizeBytes,
    bool PreservedTransparency,
    bool AppliedMatteForOpaqueFormat,
    RgbColor? MatteColorUsed,
    string? ErrorMessage = null);

public interface IExportService
{
    bool HasTransparency(SKBitmap bitmap);
    Task<ExportResult> ExportDocumentAsync(
        ImageDocument doc,
        ExportOptions options,
        ProjectBackgroundState? backgroundOverride = null,
        CancellationToken ct = default);
    Task<ExportResult> ExportBitmapAsync(
        SKBitmap bitmap,
        ExportOptions options,
        string? sourceFilePath = null,
        CancellationToken ct = default);
    byte[] EncodeToBytes(SKBitmap bitmap, ExportImageFormat format, int quality, RgbColor? matteColorIfOpaque, out bool appliedMatte);
}

public sealed class ExportService : IExportService
{
    private readonly IBackgroundReplacementService _bgService;
    private readonly IEdgeRefinementService _edgeService;

    public ExportService(IBackgroundReplacementService bgService, IEdgeRefinementService edgeService)
    {
        _bgService = bgService;
        _edgeService = edgeService;
    }

    public bool HasTransparency(SKBitmap bitmap)
    {
        var span = bitmap.GetPixelSpan();
        int total = bitmap.Width * bitmap.Height;
        for (int i = 0; i < total; i++)
            if (span[i * 4 + 3] < 255) return true;
        return false;
    }

    public async Task<ExportResult> ExportDocumentAsync(
        ImageDocument doc,
        ExportOptions options,
        ProjectBackgroundState? backgroundOverride = null,
        CancellationToken ct = default)
    {
        var bg = backgroundOverride ?? doc.Background;
        using var composed = _bgService.Compose(doc, bg, edgeService: _edgeService);
        return await ExportBitmapAsync(composed, options, doc.Metadata.FilePath, ct).ConfigureAwait(false);
    }

    public async Task<ExportResult> ExportBitmapAsync(
        SKBitmap bitmap,
        ExportOptions options,
        string? sourceFilePath = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() => ExportInternal(bitmap, options, sourceFilePath, ct), ct).ConfigureAwait(false);
    }

    private ExportResult ExportInternal(SKBitmap bitmap, ExportOptions options, string? sourceFilePath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(options.OutputDirectory))
            throw new AppErrorException(
                AppErrorCode.InvalidExportDirectory,
                "No output directory specified.",
                "Select a valid writable destination folder before exporting.");

        try
        {
            Directory.CreateDirectory(options.OutputDirectory);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new AppErrorException(
                AppErrorCode.AccessDenied,
                $"Cannot create output directory '{options.OutputDirectory}'.",
                "Choose a folder you have write permission for (e.g., Pictures or Desktop).",
                ex);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            throw new AppErrorException(
                AppErrorCode.InvalidExportDirectory,
                $"Invalid output directory: {ex.Message}",
                "Verify the destination path is valid and accessible.",
                ex);
        }

        // Disk space check (minimum 1 MB headroom)
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(options.OutputDirectory));
            if (!string.IsNullOrEmpty(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady && drive.AvailableFreeSpace < Math.Max(1_048_576L, bitmap.ByteCount))
                    throw new AppErrorException(
                        AppErrorCode.InsufficientDiskSpace,
                        $"Insufficient free disk space on {drive.Name}.",
                        "Free up space or choose an output folder on another drive.");
            }
        }
        catch (AppErrorException) { throw; }
        catch { /* ignore virtual/RAM drives where DriveInfo is unavailable */ }

        var ext = FormatHelper.GetExtension(options.Format);
        var safeStem = SanitizeFileName(options.FileNameWithoutExtension);
        if (string.IsNullOrWhiteSpace(safeStem)) safeStem = "output";
        var desiredPath = Path.Combine(options.OutputDirectory, safeStem + ext);

        if (options.ProtectSourceFile && !string.IsNullOrWhiteSpace(sourceFilePath) &&
            string.Equals(Path.GetFullPath(desiredPath), Path.GetFullPath(sourceFilePath), StringComparison.OrdinalIgnoreCase))
        {
            desiredPath = Path.Combine(options.OutputDirectory, $"{safeStem}_nobg{ext}");
        }

        var finalPath = PixelMath.EnsureUniqueOutputPath(desiredPath, options.ConflictResolution, out bool shouldSkip);
        if (shouldSkip)
        {
            return new ExportResult(true, true, finalPath, options.Format, bitmap.Width, bitmap.Height, 0,
                FormatHelper.SupportsTransparency(options.Format), false, null);
        }

        // Determine resize dimensions
        SKBitmap working = bitmap;
        SKBitmap? resized = null;
        try
        {
            if (options.TargetWidth is > 0 || options.TargetHeight is > 0)
            {
                var (tw, th) = ComputeTargetDimensions(bitmap.Width, bitmap.Height, options.TargetWidth, options.TargetHeight, options.MaintainAspectRatio);
                if (tw != bitmap.Width || th != bitmap.Height)
                {
                    resized = bitmap.Resize(new SKImageInfo(tw, th, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKCubicResampler.Mitchell));
                    if (resized is not null) working = resized;
                }
            }

            bool hasAlpha = HasTransparency(working);
            bool formatSupportsAlpha = FormatHelper.SupportsTransparency(options.Format);
            RgbColor? matteToUse = null;

            if (!formatSupportsAlpha && hasAlpha)
            {
                if (options.JpegMatteColor is not null)
                {
                    matteToUse = options.JpegMatteColor;
                }
                else if (options.AllowDefaultWhiteMatte)
                {
                    matteToUse = RgbColor.White;
                }
                else
                {
                    throw new AppErrorException(
                        AppErrorCode.TransparencyLossWarning,
                        $"{options.Format.ToString().ToUpperInvariant()} does not support transparency.",
                        "Select a background fill color for JPEG export, or choose PNG / WEBP / TIFF to preserve transparency.");
                }
            }

            ct.ThrowIfCancellationRequested();
            var encodedBytes = EncodeToBytes(working, options.Format, options.Quality, matteToUse, out bool appliedMatte);

            // Atomic temp write -> move prevents corrupted partial outputs
            var tempPath = finalPath + ".tmp";
            File.WriteAllBytes(tempPath, encodedBytes);
            File.Move(tempPath, finalPath, overwrite: true);

            return new ExportResult(
                Success: true,
                Skipped: false,
                OutputPath: finalPath,
                Format: options.Format,
                Width: working.Width,
                Height: working.Height,
                FileSizeBytes: encodedBytes.LongLength,
                PreservedTransparency: formatSupportsAlpha && hasAlpha,
                AppliedMatteForOpaqueFormat: appliedMatte,
                MatteColorUsed: matteToUse);
        }
        catch (AppErrorException) { throw; }
        catch (UnauthorizedAccessException ex)
        {
            throw new AppErrorException(
                AppErrorCode.AccessDenied,
                $"Permission denied writing to '{finalPath}'.",
                "Choose a different writable output folder.",
                ex);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            throw new AppErrorException(
                AppErrorCode.EncodingFailed,
                $"Failed to encode or save '{Path.GetFileName(finalPath)}': {ex.Message}",
                "Verify disk space, permissions, and selected image format.",
                ex);
        }
        finally
        {
            resized?.Dispose();
        }
    }

    public byte[] EncodeToBytes(SKBitmap bitmap, ExportImageFormat format, int quality, RgbColor? matteColorIfOpaque, out bool appliedMatte)
    {
        appliedMatte = false;
        int q = Math.Clamp(quality, 1, 100);
        bool hasAlpha = HasTransparency(bitmap);

        if (format == ExportImageFormat.Tiff)
        {
            using var ms = new MemoryStream();
            TiffCodec.Encode(bitmap, ms, preserveAlpha: true);
            return ms.ToArray();
        }

        if (format == ExportImageFormat.Bmp)
        {
            return EncodeBmp32(bitmap);
        }

        SKBitmap toEncode = bitmap;
        SKBitmap? flattened = null;
        try
        {
            if (format is ExportImageFormat.Jpg or ExportImageFormat.Jpeg && hasAlpha)
            {
                var matte = matteColorIfOpaque ?? RgbColor.White;
                flattened = FlattenOntoColor(bitmap, matte);
                toEncode = flattened;
                appliedMatte = true;
            }

            using var image = SKImage.FromBitmap(toEncode)
                ?? throw new InvalidOperationException("Failed to create SKImage for encoding.");

            var skFormat = format switch
            {
                ExportImageFormat.Png => SKEncodedImageFormat.Png,
                ExportImageFormat.Jpg or ExportImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
                ExportImageFormat.Webp => SKEncodedImageFormat.Webp,
                _ => throw new NotSupportedException($"Unsupported export format: {format}")
            };

            using var data = image.Encode(skFormat, format == ExportImageFormat.Png ? 100 : q)
                ?? throw new InvalidOperationException($"SkiaSharp encoder returned null for {format}.");
            return data.ToArray();
        }
        finally
        {
            flattened?.Dispose();
        }
    }

    private static SKBitmap FlattenOntoColor(SKBitmap src, RgbColor bg)
    {
        int w = src.Width, h = src.Height;
        var outBmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var sp = src.GetPixelSpan();
        var dp = outBmp.GetPixelSpan();
        int total = w * h;
        for (int i = 0; i < total; i++)
        {
            int o = i * 4;
            float a = sp[o + 3] / 255f;
            float inv = 1f - a;
            dp[o] = PixelMath.ClampByte(sp[o] * a + bg.R * inv);
            dp[o + 1] = PixelMath.ClampByte(sp[o + 1] * a + bg.G * inv);
            dp[o + 2] = PixelMath.ClampByte(sp[o + 2] * a + bg.B * inv);
            dp[o + 3] = 255;
        }
        return outBmp;
    }

    /// <summary>
    /// Writes a standard Windows BITMAPINFOHEADER 32-bit BGRA BMP file (top-down/bottom-up compliant).
    /// SkiaSharp doesn't include a BMP encoder out of the box, so we write exact BMP binary bytes.
    /// </summary>
    private static byte[] EncodeBmp32(SKBitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        int stride = w * 4;
        int pixelDataSize = stride * h;
        int fileSize = 54 + pixelDataSize;

        using var ms = new MemoryStream(fileSize);
        using var bw = new BinaryWriter(ms);

        // BITMAPFILEHEADER (14 bytes)
        bw.Write((byte)'B');
        bw.Write((byte)'M');
        bw.Write(fileSize);
        bw.Write((short)0);
        bw.Write((short)0);
        bw.Write(54);

        // BITMAPINFOHEADER (40 bytes)
        bw.Write(40);
        bw.Write(w);
        bw.Write(h); // positive = bottom-up standard BMP
        bw.Write((short)1);
        bw.Write((short)32);
        bw.Write(0); // BI_RGB
        bw.Write(pixelDataSize);
        bw.Write(2835); // ~72 DPI
        bw.Write(2835);
        bw.Write(0);
        bw.Write(0);

        var src = bitmap.GetPixelSpan();
        var rowBuf = new byte[stride];
        for (int y = h - 1; y >= 0; y--)
        {
            int srcOff = y * stride;
            for (int x = 0; x < w; x++)
            {
                int s = srcOff + x * 4;
                int d = x * 4;
                rowBuf[d] = src[s + 2];     // B
                rowBuf[d + 1] = src[s + 1]; // G
                rowBuf[d + 2] = src[s];     // R
                rowBuf[d + 3] = src[s + 3]; // A
            }
            bw.Write(rowBuf);
        }
        bw.Flush();
        return ms.ToArray();
    }

    private static (int Width, int Height) ComputeTargetDimensions(int sw, int sh, int? tw, int? th, bool keepAspect)
    {
        if (!keepAspect)
            return (Math.Max(1, tw ?? sw), Math.Max(1, th ?? sh));

        if (tw is > 0 && th is > 0)
        {
            float scale = Math.Min((float)tw.Value / sw, (float)th.Value / sh);
            return (Math.Max(1, (int)Math.Round(sw * scale)), Math.Max(1, (int)Math.Round(sh * scale)));
        }
        if (tw is > 0)
        {
            float scale = (float)tw.Value / sw;
            return (tw.Value, Math.Max(1, (int)Math.Round(sh * scale)));
        }
        if (th is > 0)
        {
            float scale = (float)th.Value / sh;
            return (Math.Max(1, (int)Math.Round(sw * scale)), th.Value);
        }
        return (sw, sh);
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }
}
