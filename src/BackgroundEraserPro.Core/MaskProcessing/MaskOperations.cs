using BackgroundEraserPro.Core.Helpers;
using SkiaSharp;

namespace BackgroundEraserPro.Core.MaskProcessing;

public static class MaskOperations
{
    /// <summary>
    /// Fast separable box-approximated Gaussian blur (3 passes approximates Gaussian tightly in O(W*H) time).
    /// </summary>
    public static AlphaMask GaussianBlur(AlphaMask src, float radius)
    {
        if (radius <= 0.1f) return src.Clone();
        int r = Math.Clamp((int)MathF.Ceiling(radius), 1, 64);
        var current = src.Data.ToArray();
        var temp = new byte[current.Length];
        int w = src.Width, h = src.Height;

        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlurHorizontal(current, temp, w, h, r);
            BoxBlurVertical(temp, current, w, h, r);
        }
        return new AlphaMask(w, h, current);
    }

    private static void BoxBlurHorizontal(byte[] src, byte[] dst, int w, int h, int radius)
    {
        int window = radius * 2 + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            int sum = 0;
            for (int x = -radius; x <= radius; x++)
                sum += src[row + Math.Clamp(x, 0, w - 1)];

            for (int x = 0; x < w; x++)
            {
                dst[row + x] = (byte)(sum / window);
                int removeIdx = Math.Clamp(x - radius, 0, w - 1);
                int addIdx = Math.Clamp(x + radius + 1, 0, w - 1);
                sum += src[row + addIdx] - src[row + removeIdx];
            }
        }
    }

    private static void BoxBlurVertical(byte[] src, byte[] dst, int w, int h, int radius)
    {
        int window = radius * 2 + 1;
        for (int x = 0; x < w; x++)
        {
            int sum = 0;
            for (int y = -radius; y <= radius; y++)
                sum += src[Math.Clamp(y, 0, h - 1) * w + x];

            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = (byte)(sum / window);
                int removeIdx = Math.Clamp(y - radius, 0, h - 1);
                int addIdx = Math.Clamp(y + radius + 1, 0, h - 1);
                sum += src[addIdx * w + x] - src[removeIdx * w + x];
            }
        }
    }

    /// <summary>
    /// Morphological expand (pixels &gt; 0 = dilate) or contract (pixels &lt; 0 = erode).
    /// Implemented separably for fast CPU performance on large images.
    /// </summary>
    public static AlphaMask ExpandOrContract(AlphaMask src, int pixels)
    {
        if (pixels == 0) return src.Clone();
        int radius = Math.Clamp(Math.Abs(pixels), 1, 48);
        bool dilate = pixels > 0;
        int w = src.Width, h = src.Height;
        var temp = new byte[src.Length];
        var dst = new byte[src.Length];

        // Horizontal pass
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - radius);
                int x1 = Math.Min(w - 1, x + radius);
                byte extreme = dilate ? (byte)0 : (byte)255;
                for (int k = x0; k <= x1; k++)
                {
                    byte v = src.Data[row + k];
                    if (dilate ? v > extreme : v < extreme) extreme = v;
                }
                temp[row + x] = extreme;
            }
        }

        // Vertical pass
        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - radius);
            int y1 = Math.Min(h - 1, y + radius);
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                byte extreme = dilate ? (byte)0 : (byte)255;
                for (int k = y0; k <= y1; k++)
                {
                    byte v = temp[k * w + x];
                    if (dilate ? v > extreme : v < extreme) extreme = v;
                }
                dst[row + x] = extreme;
            }
        }

        return new AlphaMask(w, h, dst);
    }

    public static AlphaMask ApplyContrastAndThreshold(AlphaMask src, float contrast, float threshold)
    {
        var dst = src.Clone();
        bool useContrast = Math.Abs(contrast) > 0.001f;
        bool useThreshold = threshold > 0.001f;
        if (!useContrast && !useThreshold) return dst;

        float factor = MathF.Pow(1f + Math.Clamp(contrast, -0.95f, 3f), 2f);
        byte threshByte = PixelMath.ClampByte(threshold * 255f);

        for (int i = 0; i < dst.Data.Length; i++)
        {
            float v = dst.Data[i];
            if (useContrast)
                v = (v - 127.5f) * factor + 127.5f;
            byte b = PixelMath.ClampByte(v);
            if (useThreshold)
                b = b >= threshByte ? (byte)255 : (byte)0;
            dst.Data[i] = b;
        }
        return dst;
    }

    /// <summary>
    /// Guided-style local contrast hair/fine-detail refinement using the luminance edge map
    /// of the source image to sharpen fuzzy semi-transparent boundary halos.
    /// </summary>
    public static AlphaMask RefineFineDetails(SKBitmap sourceRgb, AlphaMask mask)
    {
        int w = mask.Width, h = mask.Height;
        var outData = mask.Data.ToArray();
        var src = sourceRgb.GetPixelSpan();
        int r = 2;

        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - r), y1 = Math.Min(h - 1, y + r);
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                byte a = mask.Data[idx];
                // Only refine semi-transparent transition band (hair/fur/lace boundary)
                if (a <= 4 || a >= 250) continue;

                int p = idx * 4;
                float lumC = 0.2126f * src[p] + 0.7152f * src[p + 1] + 0.0722f * src[p + 2];
                int x0 = Math.Max(0, x - r), x1 = Math.Min(w - 1, x + r);

                float fgWeight = 0f, fgLum = 0f;
                float bgWeight = 0f, bgLum = 0f;
                for (int ny = y0; ny <= y1; ny++)
                {
                    for (int nx = x0; nx <= x1; nx++)
                    {
                        int nIdx = ny * w + nx;
                        byte na = mask.Data[nIdx];
                        int np = nIdx * 4;
                        float nLum = 0.2126f * src[np] + 0.7152f * src[np + 1] + 0.0722f * src[np + 2];
                        if (na > 200)
                        {
                            fgWeight += 1f;
                            fgLum += nLum;
                        }
                        else if (na < 55)
                        {
                            bgWeight += 1f;
                            bgLum += nLum;
                        }
                    }
                }

                if (fgWeight > 0 && bgWeight > 0)
                {
                    float fMean = fgLum / fgWeight;
                    float bMean = bgLum / bgWeight;
                    float span = fMean - bMean;
                    if (MathF.Abs(span) > 12f)
                    {
                        float estAlpha = Math.Clamp((lumC - bMean) / span, 0f, 1f);
                        float blended = 0.55f * (a / 255f) + 0.45f * estAlpha;
                        outData[idx] = PixelMath.ClampByte(blended * 255f);
                    }
                }
            }
        }
        return new AlphaMask(w, h, outData);
    }

    /// <summary>
    /// Removes color spill/fringe on semi-transparent boundary pixels by pulling their RGB
    /// toward the nearest opaque interior foreground color (edge decontamination).
    /// </summary>
    public static SKBitmap DecontaminateEdges(SKBitmap foregroundRgba, AlphaMask mask, float decontaminateStrength, float fringeRemovalStrength)
    {
        var result = foregroundRgba.Copy();
        float totalStrength = Math.Clamp(Math.Max(decontaminateStrength, fringeRemovalStrength), 0f, 1f);
        if (totalStrength <= 0.001f) return result;

        int w = mask.Width, h = mask.Height;
        var src = foregroundRgba.GetPixelSpan();
        var dst = result.GetPixelSpan();
        int searchRadius = fringeRemovalStrength > 0.05f ? 4 : 3;

        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - searchRadius);
            int y1 = Math.Min(h - 1, y + searchRadius);
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                byte a = mask.Data[idx];
                if (a == 0 || a >= 252) continue;

                // Gather weighted mean of strongly opaque neighboring foreground pixels
                float sr = 0, sg = 0, sb = 0, wSum = 0;
                int x0 = Math.Max(0, x - searchRadius);
                int x1 = Math.Min(w - 1, x + searchRadius);
                for (int ny = y0; ny <= y1; ny++)
                {
                    for (int nx = x0; nx <= x1; nx++)
                    {
                        int nIdx = ny * w + nx;
                        byte na = mask.Data[nIdx];
                        if (na < 215) continue;
                        int np = nIdx * 4;
                        float dist2 = (nx - x) * (nx - x) + (ny - y) * (ny - y);
                        float wt = 1f / (1f + dist2);
                        sr += src[np] * wt;
                        sg += src[np + 1] * wt;
                        sb += src[np + 2] * wt;
                        wSum += wt;
                    }
                }

                if (wSum > 0f)
                {
                    float fr = sr / wSum, fg = sg / wSum, fb = sb / wSum;
                    float edgeFactor = 1f - (a / 255f);
                    float mix = Math.Clamp(totalStrength * (0.45f + 0.55f * edgeFactor), 0f, 1f);
                    int p = idx * 4;
                    dst[p] = PixelMath.ClampByte(src[p] * (1f - mix) + fr * mix);
                    dst[p + 1] = PixelMath.ClampByte(src[p + 1] * (1f - mix) + fg * mix);
                    dst[p + 2] = PixelMath.ClampByte(src[p + 2] * (1f - mix) + fb * mix);
                    if (fringeRemovalStrength > 0.05f && a < 80)
                    {
                        // Slightly tighten faint fringe halo alpha
                        dst[p + 3] = PixelMath.ClampByte(a * (1f - 0.5f * fringeRemovalStrength));
                    }
                }
            }
        }
        return result;
    }
}
