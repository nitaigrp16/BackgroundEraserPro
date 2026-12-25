using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;

namespace BackgroundEraserPro.Core.BackgroundRemoval;

public sealed record BrushSettings(
    float Size = 36f,
    float Hardness = 0.7f,   // 0..1
    float Opacity = 1.0f,    // 0..1
    float Feather = 0.2f);   // 0..1

public sealed record MagicEraserOptions(
    float Tolerance = 22f,     // 0..100 perceptual distance
    bool Contiguous = true,
    float FeatherRadius = 1.0f,
    bool SmoothEdges = true);

public sealed record ColorSelectionOptions(
    RgbColor TargetColor,
    float Tolerance = 22f,
    float FeatherRadius = 1.0f);

public interface IManualRemovalService
{
    void ApplyBrushDab(AlphaMask mask, float cx, float cy, BrushSettings settings, bool restore);
    void ApplyBrushStroke(ImageDocument doc, IReadOnlyList<(float X, float Y)> points, BrushSettings settings, bool restore);
    void ApplyMagicEraser(ImageDocument doc, int startX, int startY, MagicEraserOptions options);
    RgbColor SampleColor(ImageDocument doc, int x, int y);
    AlphaMask BuildColorSelectionMask(ImageDocument doc, ColorSelectionOptions options);
    void SelectColorRange(ImageDocument doc, ColorSelectionOptions options);
    void RemoveSelectedBackground(ImageDocument doc);
    void InvertSelection(ImageDocument doc);
    void ClearSelection(ImageDocument doc);
    void InvertMask(ImageDocument doc);
    void ApplyMaskPermanently(ImageDocument doc);
    void ResetMask(ImageDocument doc);
}

public sealed class ManualRemovalService : IManualRemovalService
{
    public void ApplyBrushDab(AlphaMask mask, float cx, float cy, BrushSettings settings, bool restore)
    {
        float radius = Math.Max(1f, settings.Size * 0.5f);
        float hardness = Math.Clamp(settings.Hardness, 0f, 1f);
        float feather = Math.Clamp(settings.Feather, 0f, 1f);
        float effectiveHardness = Math.Clamp(hardness * (1f - feather * 0.85f), 0f, 1f);
        float innerRadius = radius * effectiveHardness;
        float opacity = Math.Clamp(settings.Opacity, 0.01f, 1f);

        int x0 = Math.Max(0, (int)MathF.Floor(cx - radius));
        int x1 = Math.Min(mask.Width - 1, (int)MathF.Ceiling(cx + radius));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - radius));
        int y1 = Math.Min(mask.Height - 1, (int)MathF.Ceiling(cy + radius));
        float targetAlpha = restore ? 255f : 0f;

        for (int y = y0; y <= y1; y++)
        {
            float dy = y - cy;
            int row = y * mask.Width;
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - cx;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > radius) continue;

                float falloff;
                if (dist <= innerRadius || radius <= innerRadius)
                {
                    falloff = 1f;
                }
                else
                {
                    float t = (dist - innerRadius) / (radius - innerRadius);
                    // Smoothstep curve for natural feathered brushes
                    falloff = 1f - t * t * (3f - 2f * t);
                }

                float strength = falloff * opacity;
                byte current = mask.Data[row + x];
                float updated = restore
                    ? current + (targetAlpha - current) * strength
                    : current * (1f - strength);
                mask.Data[row + x] = PixelMath.ClampByte(updated);
            }
        }
    }

    public void ApplyBrushStroke(ImageDocument doc, IReadOnlyList<(float X, float Y)> points, BrushSettings settings, bool restore)
    {
        if (points.Count == 0) return;
        var before = doc.Mask.Clone();
        float spacing = Math.Max(1f, settings.Size * 0.15f);

        if (points.Count == 1)
        {
            ApplyBrushDab(doc.Mask, points[0].X, points[0].Y, settings, restore);
        }
        else
        {
            for (int i = 1; i < points.Count; i++)
            {
                var (x0, y0) = points[i - 1];
                var (x1, y1) = points[i];
                float dist = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                int steps = Math.Max(1, (int)MathF.Ceiling(dist / spacing));
                for (int s = 0; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    ApplyBrushDab(doc.Mask, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, settings, restore);
                }
            }
        }

        var delta = AlphaMask.CreateDelta(before, doc.Mask, restore ? "Restore Brush Stroke" : "Eraser Brush Stroke");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
    }

    public void ApplyMagicEraser(ImageDocument doc, int startX, int startY, MagicEraserOptions options)
    {
        if (startX < 0 || startX >= doc.Width || startY < 0 || startY >= doc.Height)
            return;

        var before = doc.Mask.Clone();
        int w = doc.Width, h = doc.Height;
        var pixels = doc.SourceBitmap.GetPixelSpan();
        int seedOff = (startY * w + startX) * 4;
        byte sr = pixels[seedOff], sg = pixels[seedOff + 1], sb = pixels[seedOff + 2];

        float tolerance = Math.Clamp(options.Tolerance, 0f, 100f);
        var matchMask = new AlphaMask(w, h, 0);

        if (options.Contiguous)
        {
            var visited = new bool[w * h];
            var queue = new Queue<int>();
            int seedIdx = startY * w + startX;
            visited[seedIdx] = true;
            queue.Enqueue(seedIdx);

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                int p = idx * 4;
                float dist = PixelMath.ColorDistanceRgb(pixels[p], pixels[p + 1], pixels[p + 2], sr, sg, sb);
                if (dist > tolerance) continue;

                matchMask.Data[idx] = 255;
                int x = idx % w;
                int y = idx / w;

                if (x > 0 && !visited[idx - 1]) { visited[idx - 1] = true; queue.Enqueue(idx - 1); }
                if (x + 1 < w && !visited[idx + 1]) { visited[idx + 1] = true; queue.Enqueue(idx + 1); }
                if (y > 0 && !visited[idx - w]) { visited[idx - w] = true; queue.Enqueue(idx - w); }
                if (y + 1 < h && !visited[idx + w]) { visited[idx + w] = true; queue.Enqueue(idx + w); }
            }
        }
        else
        {
            int total = w * h;
            for (int idx = 0; idx < total; idx++)
            {
                int p = idx * 4;
                float dist = PixelMath.ColorDistanceRgb(pixels[p], pixels[p + 1], pixels[p + 2], sr, sg, sb);
                if (dist <= tolerance)
                    matchMask.Data[idx] = 255;
            }
        }

        if (options.SmoothEdges)
            matchMask = MaskOperations.GaussianBlur(matchMask, 0.8f);
        if (options.FeatherRadius > 0.1f)
            matchMask = MaskOperations.GaussianBlur(matchMask, options.FeatherRadius);

        for (int i = 0; i < doc.Mask.Length; i++)
        {
            float eraseFactor = matchMask.Data[i] / 255f;
            doc.Mask.Data[i] = PixelMath.ClampByte(doc.Mask.Data[i] * (1f - eraseFactor));
        }

        var delta = AlphaMask.CreateDelta(before, doc.Mask, options.Contiguous ? "Magic Eraser (Contiguous)" : "Magic Eraser (Global)");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
    }

    public RgbColor SampleColor(ImageDocument doc, int x, int y)
    {
        x = Math.Clamp(x, 0, doc.Width - 1);
        y = Math.Clamp(y, 0, doc.Height - 1);
        var pixels = doc.SourceBitmap.GetPixelSpan();
        int off = (y * doc.Width + x) * 4;
        return new RgbColor(pixels[off], pixels[off + 1], pixels[off + 2], doc.Mask[x, y]);
    }

    public AlphaMask BuildColorSelectionMask(ImageDocument doc, ColorSelectionOptions options)
    {
        int w = doc.Width, h = doc.Height;
        var pixels = doc.SourceBitmap.GetPixelSpan();
        var sel = new AlphaMask(w, h, 0);
        float tol = Math.Clamp(options.Tolerance, 0f, 100f);
        float softBand = Math.Max(1f, options.FeatherRadius * 2.5f);

        int total = w * h;
        for (int i = 0; i < total; i++)
        {
            int p = i * 4;
            float dist = PixelMath.ColorDistanceRgb(
                pixels[p], pixels[p + 1], pixels[p + 2],
                options.TargetColor.R, options.TargetColor.G, options.TargetColor.B);
            if (dist <= tol)
            {
                sel.Data[i] = 255;
            }
            else if (dist < tol + softBand && options.FeatherRadius > 0.05f)
            {
                float t = 1f - (dist - tol) / softBand;
                sel.Data[i] = PixelMath.ClampByte(t * 255f);
            }
        }
        return sel;
    }

    public void SelectColorRange(ImageDocument doc, ColorSelectionOptions options)
    {
        doc.SelectionMask = BuildColorSelectionMask(doc, options);
    }

    public void RemoveSelectedBackground(ImageDocument doc)
    {
        if (doc.SelectionMask is null) return;
        var before = doc.Mask.Clone();
        for (int i = 0; i < doc.Mask.Length; i++)
        {
            float removeFrac = doc.SelectionMask.Data[i] / 255f;
            doc.Mask.Data[i] = PixelMath.ClampByte(doc.Mask.Data[i] * (1f - removeFrac));
        }
        var delta = AlphaMask.CreateDelta(before, doc.Mask, "Remove Selected Background");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
    }

    public void InvertSelection(ImageDocument doc)
    {
        if (doc.SelectionMask is null)
            doc.SelectionMask = new AlphaMask(doc.Width, doc.Height, 255);
        else
            doc.SelectionMask.Invert();
    }

    public void ClearSelection(ImageDocument doc) => doc.SelectionMask = null;

    public void InvertMask(ImageDocument doc)
    {
        var before = doc.Mask.Clone();
        doc.Mask.Invert();
        var delta = AlphaMask.CreateDelta(before, doc.Mask, "Invert Mask");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
    }

    public void ApplyMaskPermanently(ImageDocument doc)
    {
        var baked = doc.RenderForegroundBitmap(applyAdjustments: false);
        var fullMask = new AlphaMask(baked.Width, baked.Height, 255);
        for (int i = 0; i < fullMask.Length; i++)
            fullMask.Data[i] = doc.Mask.Data[i];
        doc.ReplaceGeometry(baked, fullMask, "Apply Mask");
    }

    public void ResetMask(ImageDocument doc) => doc.ResetMaskToOriginalAlpha();
}
