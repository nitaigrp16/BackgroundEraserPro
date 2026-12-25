using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.ImageProcessing;

public readonly record struct CropRect(int X, int Y, int Width, int Height);

public interface IImageEditingService
{
    void Rotate90Clockwise(ImageDocument doc);
    void Rotate90CounterClockwise(ImageDocument doc);
    void Rotate180(ImageDocument doc);
    void FlipHorizontal(ImageDocument doc);
    void FlipVertical(ImageDocument doc);
    void Crop(ImageDocument doc, CropRect rect);
    void Resize(ImageDocument doc, int newWidth, int newHeight);
    void ResizeCanvas(ImageDocument doc, int newWidth, int newHeight, ProductAlignment alignment = ProductAlignment.Center);
    void SetAdjustments(ImageDocument doc, ProjectAdjustmentState adjustments, bool recordHistory = true);
    void CommitAdjustmentsToSource(ImageDocument doc);
}

public sealed class ImageEditingService : IImageEditingService
{
    public void Rotate90Clockwise(ImageDocument doc)
    {
        var newBmp = SkiaImageLoader.ApplyExifOrientation(doc.SourceBitmap, SKEncodedOrigin.RightTop);
        var newMask = TransformMask(doc.Mask, SKEncodedOrigin.RightTop);
        doc.ReplaceGeometry(newBmp, newMask, "Rotate 90° CW");
    }

    public void Rotate90CounterClockwise(ImageDocument doc)
    {
        var newBmp = SkiaImageLoader.ApplyExifOrientation(doc.SourceBitmap, SKEncodedOrigin.LeftBottom);
        var newMask = TransformMask(doc.Mask, SKEncodedOrigin.LeftBottom);
        doc.ReplaceGeometry(newBmp, newMask, "Rotate 90° CCW");
    }

    public void Rotate180(ImageDocument doc)
    {
        var newBmp = SkiaImageLoader.ApplyExifOrientation(doc.SourceBitmap, SKEncodedOrigin.BottomRight);
        var newMask = TransformMask(doc.Mask, SKEncodedOrigin.BottomRight);
        doc.ReplaceGeometry(newBmp, newMask, "Rotate 180°");
    }

    public void FlipHorizontal(ImageDocument doc)
    {
        var newBmp = SkiaImageLoader.ApplyExifOrientation(doc.SourceBitmap, SKEncodedOrigin.TopRight);
        var newMask = TransformMask(doc.Mask, SKEncodedOrigin.TopRight);
        doc.ReplaceGeometry(newBmp, newMask, "Flip Horizontal");
    }

    public void FlipVertical(ImageDocument doc)
    {
        var newBmp = SkiaImageLoader.ApplyExifOrientation(doc.SourceBitmap, SKEncodedOrigin.BottomLeft);
        var newMask = TransformMask(doc.Mask, SKEncodedOrigin.BottomLeft);
        doc.ReplaceGeometry(newBmp, newMask, "Flip Vertical");
    }

    public void Crop(ImageDocument doc, CropRect rect)
    {
        int x = Math.Clamp(rect.X, 0, doc.Width - 1);
        int y = Math.Clamp(rect.Y, 0, doc.Height - 1);
        int w = Math.Clamp(rect.Width, 1, doc.Width - x);
        int h = Math.Clamp(rect.Height, 1, doc.Height - y);

        var newBmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var sp = doc.SourceBitmap.GetPixelSpan();
        var dp = newBmp.GetPixelSpan();
        var newMask = new AlphaMask(w, h, 0);

        for (int row = 0; row < h; row++)
        {
            int srcOff = ((y + row) * doc.Width + x) * 4;
            int dstOff = row * w * 4;
            sp.Slice(srcOff, w * 4).CopyTo(dp.Slice(dstOff, w * 4));
            Buffer.BlockCopy(doc.Mask.Data, (y + row) * doc.Width + x, newMask.Data, row * w, w);
        }

        doc.ReplaceGeometry(newBmp, newMask, $"Crop ({w}×{h})");
    }

    public void Resize(ImageDocument doc, int newWidth, int newHeight)
    {
        newWidth = Math.Clamp(newWidth, 1, 16384);
        newHeight = Math.Clamp(newHeight, 1, 16384);
        if (newWidth == doc.Width && newHeight == doc.Height) return;

        var info = new SKImageInfo(newWidth, newHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var newBmp = doc.SourceBitmap.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("Image resize failed.");
        var newMask = doc.Mask.ResizeBilinear(newWidth, newHeight);

        doc.ReplaceGeometry(newBmp, newMask, $"Resize ({newWidth}×{newHeight})");
    }

    public void ResizeCanvas(ImageDocument doc, int newWidth, int newHeight, ProductAlignment alignment = ProductAlignment.Center)
    {
        newWidth = Math.Clamp(newWidth, 1, 16384);
        newHeight = Math.Clamp(newHeight, 1, 16384);

        int ox = alignment switch
        {
            ProductAlignment.CenterLeft => 0,
            ProductAlignment.CenterRight => newWidth - doc.Width,
            _ => (newWidth - doc.Width) / 2
        };
        int oy = alignment switch
        {
            ProductAlignment.TopCenter => 0,
            ProductAlignment.BottomCenter => newHeight - doc.Height,
            _ => (newHeight - doc.Height) / 2
        };

        var newBmp = new SKBitmap(new SKImageInfo(newWidth, newHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        newBmp.Erase(SKColors.Transparent);
        var newMask = new AlphaMask(newWidth, newHeight, 0);

        var sp = doc.SourceBitmap.GetPixelSpan();
        var dp = newBmp.GetPixelSpan();

        for (int sy = 0; sy < doc.Height; sy++)
        {
            int dy = sy + oy;
            if (dy < 0 || dy >= newHeight) continue;
            for (int sx = 0; sx < doc.Width; sx++)
            {
                int dx = sx + ox;
                if (dx < 0 || dx >= newWidth) continue;
                int si = (sy * doc.Width + sx) * 4;
                int di = (dy * newWidth + dx) * 4;
                dp[di] = sp[si];
                dp[di + 1] = sp[si + 1];
                dp[di + 2] = sp[si + 2];
                dp[di + 3] = sp[si + 3];
                newMask.Data[dy * newWidth + dx] = doc.Mask.Data[sy * doc.Width + sx];
            }
        }

        doc.ReplaceGeometry(newBmp, newMask, $"Canvas Resize ({newWidth}×{newHeight})");
    }

    public void SetAdjustments(ImageDocument doc, ProjectAdjustmentState adjustments, bool recordHistory = true)
    {
        var oldState = Clone(doc.Adjustments);
        var nextState = Clone(adjustments);
        doc.Adjustments = nextState;
        doc.IsDirty = true;

        if (recordHistory)
        {
            doc.History.Record(new DelegateHistoryEntry(
                "Color Adjustments",
                128,
                undo: () => { doc.Adjustments = Clone(oldState); doc.IsDirty = true; },
                redo: () => { doc.Adjustments = Clone(nextState); doc.IsDirty = true; }));
        }
    }

    public void CommitAdjustmentsToSource(ImageDocument doc)
    {
        var rendered = doc.RenderForegroundBitmap(applyAdjustments: true);
        var maskClone = doc.Mask.Clone();
        doc.Adjustments = new ProjectAdjustmentState();
        doc.ReplaceGeometry(rendered, maskClone, "Apply Adjustments");
    }

    private static ProjectAdjustmentState Clone(ProjectAdjustmentState s) => new()
    {
        Brightness = s.Brightness,
        Contrast = s.Contrast,
        Saturation = s.Saturation,
        Exposure = s.Exposure
    };

    private static AlphaMask TransformMask(AlphaMask src, SKEncodedOrigin origin)
    {
        int sw = src.Width, sh = src.Height;
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int dw = swap ? sh : sw;
        int dh = swap ? sw : sh;
        var dst = new AlphaMask(dw, dh, 0);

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
                dst.Data[ny * dw + nx] = src.Data[y * sw + x];
            }
        }
        return dst;
    }
}
