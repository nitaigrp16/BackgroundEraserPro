using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.ImageProcessing;

public sealed class ImageMetadataInfo
{
    public string FilePath { get; init; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string FormatName { get; init; } = string.Empty;
    public int OriginalWidth { get; init; }
    public int OriginalHeight { get; init; }
    public long OriginalFileSizeBytes { get; init; }
    public bool OriginalHasAlpha { get; init; }
    public string ExifOrientation { get; init; } = "TopLeft";
    public bool WasDownscaledForMemory { get; init; }
    public string Sha256Hash { get; init; } = string.Empty;
    public bool HasEmbeddedMetadata { get; init; }
}

/// <summary>
/// Non-destructive editing document holding the normalized RGBA8888 unpremultiplied
/// base bitmap, independent 8-bit foreground AlphaMask, optional selection mask,
/// metadata, and Undo/Redo history. Never mutates source files on disk.
/// </summary>
public sealed class ImageDocument : IDisposable
{
    private SKBitmap _sourceBitmap;
    private bool _disposed;

    public ImageMetadataInfo Metadata { get; }
    public SKBitmap SourceBitmap
    {
        get => _sourceBitmap;
        set
        {
            if (ReferenceEquals(_sourceBitmap, value)) return;
            _sourceBitmap.Dispose();
            _sourceBitmap = value;
        }
    }

    public int Width => _sourceBitmap.Width;
    public int Height => _sourceBitmap.Height;
    public AlphaMask Mask { get; private set; }
    public AlphaMask? SelectionMask { get; set; }
    public UndoRedoHistory History { get; }
    public ProjectAdjustmentState Adjustments { get; set; } = new();
    public ProjectEdgeState EdgeRefinement { get; set; } = new();
    public ProjectBackgroundState Background { get; set; } = new();
    public bool IsDirty { get; set; }

    public ImageDocument(SKBitmap sourceBitmap, ImageMetadataInfo metadata, int maxUndoSteps = 30, long maxUndoBytes = 256L * 1024 * 1024)
    {
        _sourceBitmap = sourceBitmap;
        Metadata = metadata;
        History = new UndoRedoHistory(maxUndoSteps, maxUndoBytes);

        // Initialize alpha mask from source image's existing alpha channel
        Mask = ExtractAlphaMask(sourceBitmap);
    }

    public static AlphaMask ExtractAlphaMask(SKBitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        var mask = new AlphaMask(w, h, 255);
        var span = bitmap.GetPixelSpan();
        int total = w * h;
        for (int i = 0; i < total; i++)
            mask.Data[i] = span[i * 4 + 3];
        return mask;
    }

    public void ReplaceMask(AlphaMask newMask)
    {
        Mask = newMask;
        IsDirty = true;
    }

    public void ResetMaskToOriginalAlpha()
    {
        var before = Mask.Clone();
        var fresh = ExtractAlphaMask(_sourceBitmap);
        Mask.CopyFrom(fresh);
        var delta = AlphaMask.CreateDelta(before, Mask, "Reset Mask");
        if (delta is not null)
            History.Record(new MaskDeltaHistoryEntry(Mask, delta));
        IsDirty = true;
    }

    public void ReplaceGeometry(SKBitmap newBitmap, AlphaMask newMask, string description)
    {
        var oldBitmap = _sourceBitmap.Copy();
        var oldMask = Mask.Clone();
        var nextBitmap = newBitmap.Copy();
        var nextMask = newMask.Clone();

        long bytes = oldBitmap.ByteCount + nextBitmap.ByteCount + oldMask.Length + nextMask.Length;
        _sourceBitmap.Dispose();
        _sourceBitmap = newBitmap;
        Mask = newMask;
        SelectionMask = null;
        IsDirty = true;

        History.Record(new DelegateHistoryEntry(
            description,
            bytes,
            undo: () =>
            {
                _sourceBitmap.Dispose();
                _sourceBitmap = oldBitmap.Copy();
                Mask = oldMask.Clone();
                SelectionMask = null;
                IsDirty = true;
            },
            redo: () =>
            {
                _sourceBitmap.Dispose();
                _sourceBitmap = nextBitmap.Copy();
                Mask = nextMask.Clone();
                SelectionMask = null;
                IsDirty = true;
            }));
    }

    /// <summary>
    /// Combines the source RGB pixels with the current alpha mask (and optional adjustments)
    /// into a new unpremultiplied RGBA8888 SKBitmap with genuine transparency.
    /// Caller owns and must dispose the returned bitmap.
    /// </summary>
    public SKBitmap RenderForegroundBitmap(AlphaMask? overrideMask = null, bool applyAdjustments = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var activeMask = overrideMask ?? Mask;
        int w = Width, h = Height;
        var output = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var src = _sourceBitmap.GetPixelSpan();
        var dst = output.GetPixelSpan();
        var maskData = activeMask.Data;

        bool hasAdj = applyAdjustments &&
                      (Math.Abs(Adjustments.Brightness) > 0.001f ||
                       Math.Abs(Adjustments.Contrast) > 0.001f ||
                       Math.Abs(Adjustments.Saturation) > 0.001f ||
                       Math.Abs(Adjustments.Exposure) > 0.001f);

        float exposureMul = hasAdj ? MathF.Pow(2f, Adjustments.Exposure) : 1f;
        float contrastFactor = hasAdj ? MathF.Pow(1f + Adjustments.Contrast, 2f) : 1f;
        float brightOffset = hasAdj ? Adjustments.Brightness * 255f : 0f;
        float satFactor = hasAdj ? Math.Max(0f, 1f + Adjustments.Saturation) : 1f;

        int total = w * h;
        for (int i = 0; i < total; i++)
        {
            int o = i * 4;
            float r = src[o];
            float g = src[o + 1];
            float b = src[o + 2];
            if (hasAdj)
            {
                r = r * exposureMul;
                g = g * exposureMul;
                b = b * exposureMul;

                r = (r - 127.5f) * contrastFactor + 127.5f + brightOffset;
                g = (g - 127.5f) * contrastFactor + 127.5f + brightOffset;
                b = (b - 127.5f) * contrastFactor + 127.5f + brightOffset;

                if (Math.Abs(satFactor - 1f) > 0.001f)
                {
                    float lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    r = lum + (r - lum) * satFactor;
                    g = lum + (g - lum) * satFactor;
                    b = lum + (b - lum) * satFactor;
                }
            }
            dst[o] = Helpers.PixelMath.ClampByte(r);
            dst[o + 1] = Helpers.PixelMath.ClampByte(g);
            dst[o + 2] = Helpers.PixelMath.ClampByte(b);
            dst[o + 3] = maskData[i];
        }
        return output;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        History.Clear();
        _sourceBitmap.Dispose();
    }
}
