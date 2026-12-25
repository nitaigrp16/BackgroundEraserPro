using BitMiracle.LibTiff.Classic;
using SkiaSharp;

namespace BackgroundEraserPro.Core.Export;

/// <summary>
/// Full TIFF decoder and RGBA/RGB encoder backed by BitMiracle.LibTiff.NET (BSD-3-Clause).
/// </summary>
public static class TiffCodec
{
    public static SKBitmap Decode(string path)
    {
        using var tiff = Tiff.Open(path, "r")
            ?? throw new InvalidDataException($"Unable to open TIFF image: {path}");

        var widthField = tiff.GetField(TiffTag.IMAGEWIDTH);
        var heightField = tiff.GetField(TiffTag.IMAGELENGTH);
        if (widthField is null || heightField is null)
            throw new InvalidDataException("TIFF header is missing image dimensions.");

        int width = widthField[0].ToInt();
        int height = heightField[0].ToInt();
        if (width <= 0 || height <= 0)
            throw new InvalidDataException($"Invalid TIFF dimensions: {width}x{height}.");

        var raster = new int[width * height];
        if (!tiff.ReadRGBAImageOriented(width, height, raster, Orientation.TOPLEFT))
            throw new InvalidDataException("Failed to decode TIFF raster data.");

        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var dstSpan = bitmap.GetPixelSpan();
        int offset = 0;
        for (int i = 0; i < raster.Length; i++)
        {
            int abgr = raster[i];
            dstSpan[offset++] = (byte)Tiff.GetR(abgr);
            dstSpan[offset++] = (byte)Tiff.GetG(abgr);
            dstSpan[offset++] = (byte)Tiff.GetB(abgr);
            dstSpan[offset++] = (byte)Tiff.GetA(abgr);
        }
        return bitmap;
    }

    public static void Encode(SKBitmap bitmap, Stream outputStream, bool preserveAlpha = true)
    {
        using var rgba = bitmap.ColorType == SKColorType.Rgba8888 && bitmap.AlphaType == SKAlphaType.Unpremul
            ? null
            : ConvertToUnpremulRgba(bitmap);
        var src = rgba ?? bitmap;

        int width = src.Width;
        int height = src.Height;
        int samplesPerPixel = preserveAlpha ? 4 : 3;

        using var tiff = Tiff.ClientOpen("memory", "w", outputStream, new TiffStream());
        if (tiff is null)
            throw new InvalidOperationException("Failed to initialize TIFF encoder stream.");

        tiff.SetField(TiffTag.IMAGEWIDTH, width);
        tiff.SetField(TiffTag.IMAGELENGTH, height);
        tiff.SetField(TiffTag.SAMPLESPERPIXEL, samplesPerPixel);
        tiff.SetField(TiffTag.BITSPERSAMPLE, 8);
        tiff.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
        tiff.SetField(TiffTag.ROWSPERSTRIP, tiff.DefaultStripSize(0));
        tiff.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
        tiff.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
        tiff.SetField(TiffTag.COMPRESSION, Compression.LZW);
        tiff.SetField(TiffTag.PREDICTOR, Predictor.HORIZONTAL);

        if (preserveAlpha)
        {
            tiff.SetField(TiffTag.EXTRASAMPLES, 1, new[] { (short)ExtraSample.UNASSALPHA });
        }

        var pixels = src.GetPixelSpan();
        var scanline = new byte[width * samplesPerPixel];
        int srcStride = width * 4;

        for (int y = 0; y < height; y++)
        {
            int rowStart = y * srcStride;
            if (preserveAlpha)
            {
                pixels.Slice(rowStart, srcStride).CopyTo(scanline);
            }
            else
            {
                int dst = 0;
                for (int x = 0; x < width; x++)
                {
                    int p = rowStart + x * 4;
                    scanline[dst++] = pixels[p];
                    scanline[dst++] = pixels[p + 1];
                    scanline[dst++] = pixels[p + 2];
                }
            }
            if (!tiff.WriteScanline(scanline, y))
                throw new IOException($"Failed writing TIFF scanline {y}.");
        }

        tiff.WriteDirectory();
    }

    private static SKBitmap ConvertToUnpremulRgba(SKBitmap source)
    {
        var info = new SKImageInfo(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var copy = new SKBitmap(info);
        if (!source.CopyTo(copy, SKColorType.Rgba8888))
        {
            using var canvas = new SKCanvas(copy);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(source, 0, 0);
        }
        return copy;
    }
}
