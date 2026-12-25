using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.BackgroundRemoval;

public interface IBackgroundReplacementService
{
    SKBitmap Compose(ImageDocument doc, ProjectBackgroundState bg, SKBitmap? backgroundImageOverride = null, IEdgeRefinementService? edgeService = null);
    SKBitmap ComposeForeground(SKBitmap foregroundRgba, ProjectBackgroundState bg, SKBitmap? backgroundImage = null);
}

/// <summary>
/// Composites transparent foreground cutouts over solid colors, linear/radial gradients,
/// custom blurred/fitted background images, or Product Photo Mode canvases with soft shadows.
/// </summary>
public sealed class BackgroundReplacementService : IBackgroundReplacementService
{
    public SKBitmap Compose(
        ImageDocument doc,
        ProjectBackgroundState bg,
        SKBitmap? backgroundImageOverride = null,
        IEdgeRefinementService? edgeService = null)
    {
        bool hasEdgeOpts = doc.EdgeRefinement.DecontaminateStrength > 0.01f ||
                           doc.EdgeRefinement.FringeRemovalStrength > 0.01f;
        using var fg = hasEdgeOpts && edgeService is not null
            ? edgeService.RenderRefinedForeground(doc, doc.EdgeRefinement)
            : doc.RenderForegroundBitmap(applyAdjustments: true);

        SKBitmap? loadedBg = null;
        try
        {
            if (bg.Mode == BackgroundMode.Image && backgroundImageOverride is null &&
                !string.IsNullOrWhiteSpace(bg.BackgroundImagePath) && File.Exists(bg.BackgroundImagePath))
            {
                loadedBg = SKBitmap.Decode(bg.BackgroundImagePath);
            }
            return ComposeForeground(fg, bg, backgroundImageOverride ?? loadedBg);
        }
        finally
        {
            loadedBg?.Dispose();
        }
    }

    public SKBitmap ComposeForeground(SKBitmap foregroundRgba, ProjectBackgroundState bg, SKBitmap? backgroundImage = null)
    {
        int outW = bg.ProductModeEnabled && bg.CustomCanvasWidth is > 0 ? bg.CustomCanvasWidth.Value : foregroundRgba.Width;
        int outH = bg.ProductModeEnabled && bg.CustomCanvasHeight is > 0 ? bg.CustomCanvasHeight.Value : foregroundRgba.Height;

        var surface = SKSurface.Create(new SKImageInfo(outW, outH, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Failed to create SkiaSharp composition surface.");
        using (surface)
        {
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            // 1. Draw replacement background
            DrawBackground(canvas, outW, outH, bg, backgroundImage);

            // 2. Determine foreground placement rectangle
            SKRect dstRect;
            if (bg.ProductModeEnabled)
            {
                var bounds = GetForegroundBounds(foregroundRgba) ?? new SKRectI(0, 0, foregroundRgba.Width, foregroundRgba.Height);
                int pad = Math.Clamp(bg.ProductPaddingPixels, 0, Math.Min(outW, outH) / 2 - 1);
                float availW = Math.Max(1, outW - pad * 2);
                float availH = Math.Max(1, outH - pad * 2);
                float fitScale = Math.Min(availW / Math.Max(1, bounds.Width), availH / Math.Max(1, bounds.Height));
                fitScale *= Math.Clamp(bg.ForegroundScale, 0.05f, 10f);

                float drawW = bounds.Width * fitScale;
                float drawH = bounds.Height * fitScale;

                float ox = bg.ProductAlignment switch
                {
                    ProductAlignment.CenterLeft => pad,
                    ProductAlignment.CenterRight => outW - pad - drawW,
                    _ => (outW - drawW) / 2f
                };
                float oy = bg.ProductAlignment switch
                {
                    ProductAlignment.TopCenter => pad,
                    ProductAlignment.BottomCenter => outH - pad - drawH,
                    _ => (outH - drawH) / 2f
                };

                dstRect = new SKRect(
                    ox + bg.ForegroundOffsetX,
                    oy + bg.ForegroundOffsetY,
                    ox + bg.ForegroundOffsetX + drawW,
                    oy + bg.ForegroundOffsetY + drawH);

                using var cropped = new SKBitmap(new SKImageInfo(bounds.Width, bounds.Height, foregroundRgba.ColorType, foregroundRgba.AlphaType));
                using (var cc = new SKCanvas(cropped))
                {
                    cc.Clear(SKColors.Transparent);
                    cc.DrawBitmap(foregroundRgba, new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), new SKRect(0, 0, bounds.Width, bounds.Height));
                }

                if (bg.SoftShadowEnabled && bg.ShadowIntensity > 0.005f)
                {
                    DrawSoftShadow(canvas, cropped, dstRect, bg.ShadowIntensity, bg.ShadowBlur);
                }

                using var fgPaint = new SKPaint { IsAntialias = true };
                canvas.DrawBitmap(cropped, dstRect, fgPaint);
            }
            else
            {
                float scale = Math.Clamp(bg.ForegroundScale, 0.05f, 10f);
                float drawW = foregroundRgba.Width * scale;
                float drawH = foregroundRgba.Height * scale;
                float ox = (outW - drawW) / 2f + bg.ForegroundOffsetX;
                float oy = (outH - drawH) / 2f + bg.ForegroundOffsetY;
                dstRect = new SKRect(ox, oy, ox + drawW, oy + drawH);

                if (bg.SoftShadowEnabled && bg.ShadowIntensity > 0.005f)
                {
                    DrawSoftShadow(canvas, foregroundRgba, dstRect, bg.ShadowIntensity, bg.ShadowBlur);
                }

                using var fgPaint = new SKPaint { IsAntialias = true };
                canvas.DrawBitmap(foregroundRgba, dstRect, fgPaint);
            }

            // Read back unpremultiplied RGBA8888 so downstream encoders preserve true alpha values
            var output = new SKBitmap(new SKImageInfo(outW, outH, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            using var snapshot = surface.Snapshot();
            snapshot.ReadPixels(output.Info, output.GetPixels(), output.RowBytes, 0, 0);
            return output;
        }
    }

    private static void DrawBackground(SKCanvas canvas, int w, int h, ProjectBackgroundState bg, SKBitmap? bgImage)
    {
        if (bg.Mode == BackgroundMode.Transparent)
            return;

        RgbColor.TryParseHex(bg.PrimaryColorHex, out var c1);
        RgbColor.TryParseHex(bg.SecondaryColorHex, out var c2);

        switch (bg.Mode)
        {
            case BackgroundMode.SolidColor:
                canvas.Clear(new SKColor(c1.R, c1.G, c1.B, c1.A));
                break;

            case BackgroundMode.LinearGradient:
            {
                float rad = bg.GradientAngleDegrees * MathF.PI / 180f;
                float dx = MathF.Cos(rad);
                float dy = MathF.Sin(rad);
                float halfDiag = MathF.Sqrt(w * w + h * h) * 0.5f;
                var start = new SKPoint(w / 2f - dx * halfDiag, h / 2f - dy * halfDiag);
                var end = new SKPoint(w / 2f + dx * halfDiag, h / 2f + dy * halfDiag);
                using var shader = SKShader.CreateLinearGradient(
                    start, end,
                    [new SKColor(c1.R, c1.G, c1.B, 255), new SKColor(c2.R, c2.G, c2.B, 255)],
                    SKShaderTileMode.Clamp);
                using var paint = new SKPaint { Shader = shader, IsAntialias = true };
                canvas.DrawRect(0, 0, w, h, paint);
                break;
            }

            case BackgroundMode.RadialGradient:
            {
                var center = new SKPoint(w / 2f, h / 2f);
                float radius = MathF.Max(w, h) * 0.65f;
                using var shader = SKShader.CreateRadialGradient(
                    center, radius,
                    [new SKColor(c1.R, c1.G, c1.B, 255), new SKColor(c2.R, c2.G, c2.B, 255)],
                    SKShaderTileMode.Clamp);
                using var paint = new SKPaint { Shader = shader, IsAntialias = true };
                canvas.DrawRect(0, 0, w, h, paint);
                break;
            }

            case BackgroundMode.Image:
            {
                canvas.Clear(new SKColor(c1.R, c1.G, c1.B, 255));
                if (bgImage is null) break;

                SKRect srcRect = new(0, 0, bgImage.Width, bgImage.Height);
                SKRect dstRect = ComputeImageFitRect(bgImage.Width, bgImage.Height, w, h, bg.ImageFit);
                using var paint = new SKPaint { IsAntialias = true };
                if (bg.BackgroundBlurRadius > 0.2f)
                {
                    paint.ImageFilter = SKImageFilter.CreateBlur(bg.BackgroundBlurRadius, bg.BackgroundBlurRadius);
                }
                canvas.DrawBitmap(bgImage, srcRect, dstRect, paint);
                break;
            }
        }
    }

    private static SKRect ComputeImageFitRect(int sw, int sh, int dw, int dh, BackgroundImageFit fit)
    {
        if (fit == BackgroundImageFit.Stretch)
            return new SKRect(0, 0, dw, dh);
        if (fit == BackgroundImageFit.Center)
            return new SKRect((dw - sw) / 2f, (dh - sh) / 2f, (dw + sw) / 2f, (dh + sh) / 2f);

        float scaleX = (float)dw / Math.Max(1, sw);
        float scaleY = (float)dh / Math.Max(1, sh);
        float scale = fit == BackgroundImageFit.Fill ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
        float rw = sw * scale;
        float rh = sh * scale;
        return new SKRect((dw - rw) / 2f, (dh - rh) / 2f, (dw + rw) / 2f, (dh + rh) / 2f);
    }

    private static void DrawSoftShadow(SKCanvas canvas, SKBitmap fg, SKRect dstRect, float intensity, float blur)
    {
        byte alpha = (byte)Math.Clamp((int)(intensity * 255f), 0, 255);
        float offsetY = Math.Max(4f, blur * 0.45f);
        var shadowRect = new SKRect(dstRect.Left, dstRect.Top + offsetY, dstRect.Right, dstRect.Bottom + offsetY);

        using var colorFilter = SKColorFilter.CreateBlendMode(new SKColor(0, 0, 0, alpha), SKBlendMode.SrcIn);
        using var blurFilter = SKImageFilter.CreateBlur(Math.Max(1f, blur), Math.Max(1f, blur));
        using var paint = new SKPaint
        {
            ColorFilter = colorFilter,
            ImageFilter = blurFilter,
            IsAntialias = true
        };
        canvas.DrawBitmap(fg, shadowRect, paint);
    }

    private static SKRectI? GetForegroundBounds(SKBitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var span = bmp.GetPixelSpan();
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                if (span[(row + x) * 4 + 3] >= 8)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY) return null;
        return new SKRectI(minX, minY, maxX + 1, maxY + 1);
    }
}
