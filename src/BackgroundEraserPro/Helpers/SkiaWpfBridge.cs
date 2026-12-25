using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace BackgroundEraserPro.Helpers;

/// <summary>
/// Zero-disk-IO bridge converting SkiaSharp RGBA8888 unpremultiplied bitmaps to
/// WPF WriteableBitmap / BitmapSource (BGRA32 premultiplied) for crisp canvas rendering.
/// </summary>
public static class SkiaWpfBridge
{
    public static BitmapSource ToBitmapSource(SKBitmap skBitmap)
    {
        int w = skBitmap.Width;
        int h = skBitmap.Height;
        var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
        wb.Lock();
        try
        {
            var src = skBitmap.GetPixelSpan();
            unsafe
            {
                byte* dst = (byte*)wb.BackBuffer;
                int stride = wb.BackBufferStride;
                for (int y = 0; y < h; y++)
                {
                    int srcRow = y * w * 4;
                    byte* dstRow = dst + y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int s = srcRow + x * 4;
                        byte r = src[s];
                        byte g = src[s + 1];
                        byte b = src[s + 2];
                        byte a = src[s + 3];
                        int d = x * 4;
                        if (a == 255)
                        {
                            dstRow[d] = b;
                            dstRow[d + 1] = g;
                            dstRow[d + 2] = r;
                            dstRow[d + 3] = 255;
                        }
                        else if (a == 0)
                        {
                            dstRow[d] = 0;
                            dstRow[d + 1] = 0;
                            dstRow[d + 2] = 0;
                            dstRow[d + 3] = 0;
                        }
                        else
                        {
                            dstRow[d] = (byte)(b * a / 255);
                            dstRow[d + 1] = (byte)(g * a / 255);
                            dstRow[d + 2] = (byte)(r * a / 255);
                            dstRow[d + 3] = a;
                        }
                    }
                }
            }
            wb.AddDirtyRect(new Int32Rect(0, 0, w, h));
        }
        finally
        {
            wb.Unlock();
        }
        wb.Freeze();
        return wb;
    }
}
