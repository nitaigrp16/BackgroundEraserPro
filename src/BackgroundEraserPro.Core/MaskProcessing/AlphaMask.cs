namespace BackgroundEraserPro.Core.MaskProcessing;

/// <summary>
/// Single-channel 8-bit foreground alpha mask (0 = fully transparent, 255 = fully opaque).
/// Stored separately from the original RGB pixels so all masking edits are non-destructive
/// and consume only 1 byte per pixel (25% of an RGBA bitmap).
/// </summary>
public sealed class AlphaMask
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Data { get; }

    public int Length => Width * Height;

    public AlphaMask(int width, int height, byte initialValue = 255)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Mask dimensions must be positive.");
        Width = width;
        Height = height;
        Data = new byte[width * height];
        if (initialValue != 0)
            Array.Fill(Data, initialValue);
    }

    public AlphaMask(int width, int height, byte[] data)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Mask dimensions must be positive.");
        if (data.Length != width * height)
            throw new ArgumentException($"Expected {width * height} bytes, got {data.Length}.", nameof(data));
        Width = width;
        Height = height;
        Data = data;
    }

    public byte this[int x, int y]
    {
        get => Data[y * Width + x];
        set => Data[y * Width + x] = value;
    }

    public AlphaMask Clone()
    {
        var copy = new byte[Data.Length];
        Buffer.BlockCopy(Data, 0, copy, 0, Data.Length);
        return new AlphaMask(Width, Height, copy);
    }

    public void CopyFrom(AlphaMask other)
    {
        if (other.Width != Width || other.Height != Height)
            throw new ArgumentException("Mask dimensions must match.");
        Buffer.BlockCopy(other.Data, 0, Data, 0, Data.Length);
    }

    public void Fill(byte value) => Array.Fill(Data, value);

    public void Invert()
    {
        for (int i = 0; i < Data.Length; i++)
            Data[i] = (byte)(255 - Data[i]);
    }

    public bool HasAnyTransparency()
    {
        for (int i = 0; i < Data.Length; i++)
            if (Data[i] < 255) return true;
        return false;
    }

    public bool HasAnyOpaque()
    {
        for (int i = 0; i < Data.Length; i++)
            if (Data[i] > 0) return true;
        return false;
    }

    public double ComputeForegroundRatio()
    {
        long sum = 0;
        for (int i = 0; i < Data.Length; i++)
            sum += Data[i];
        return Data.Length == 0 ? 0 : sum / (255.0 * Data.Length);
    }

    /// <summary>
    /// Computes the tight bounding box of pixels where alpha &gt;= threshold.
    /// Returns null if the mask is completely empty below threshold.
    /// </summary>
    public (int X, int Y, int Width, int Height)? GetContentBounds(byte threshold = 1)
    {
        int minX = Width, minY = Height, maxX = -1, maxY = -1;
        for (int y = 0; y < Height; y++)
        {
            int row = y * Width;
            for (int x = 0; x < Width; x++)
            {
                if (Data[row + x] >= threshold)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY) return null;
        return (minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>
    /// Bilinear resize of an alpha mask (used for AI output upscaling and image resize).
    /// </summary>
    public AlphaMask ResizeBilinear(int newWidth, int newHeight)
    {
        if (newWidth == Width && newHeight == Height)
            return Clone();
        var dst = new AlphaMask(newWidth, newHeight, 0);
        float xScale = Width > 1 && newWidth > 1 ? (float)(Width - 1) / (newWidth - 1) : 0f;
        float yScale = Height > 1 && newHeight > 1 ? (float)(Height - 1) / (newHeight - 1) : 0f;

        for (int y = 0; y < newHeight; y++)
        {
            float sy = y * yScale;
            int y0 = (int)sy;
            int y1 = Math.Min(y0 + 1, Height - 1);
            float fy = sy - y0;
            int dstRow = y * newWidth;
            int srcRow0 = y0 * Width;
            int srcRow1 = y1 * Width;

            for (int x = 0; x < newWidth; x++)
            {
                float sx = x * xScale;
                int x0 = (int)sx;
                int x1 = Math.Min(x0 + 1, Width - 1);
                float fx = sx - x0;

                float top = Data[srcRow0 + x0] * (1f - fx) + Data[srcRow0 + x1] * fx;
                float bot = Data[srcRow1 + x0] * (1f - fx) + Data[srcRow1 + x1] * fx;
                float val = top * (1f - fy) + bot * fy;
                dst.Data[dstRow + x] = (byte)Math.Clamp((int)(val + 0.5f), 0, 255);
            }
        }
        return dst;
    }

    /// <summary>
    /// Encodes a byte slice with compact PackBits-style RLE (greatly shrinks sparse alpha masks).
    /// </summary>
    public static byte[] CompressRle(ReadOnlySpan<byte> raw)
    {
        using var ms = new MemoryStream(Math.Max(64, raw.Length / 4));
        int i = 0;
        while (i < raw.Length)
        {
            int runLen = 1;
            while (i + runLen < raw.Length && runLen < 128 && raw[i + runLen] == raw[i])
                runLen++;

            if (runLen >= 3)
            {
                ms.WriteByte((byte)(0x80 | (runLen - 1)));
                ms.WriteByte(raw[i]);
                i += runLen;
            }
            else
            {
                int litStart = i;
                int litLen = 0;
                while (i < raw.Length && litLen < 128)
                {
                    if (i + 2 < raw.Length && raw[i] == raw[i + 1] && raw[i] == raw[i + 2])
                        break;
                    i++;
                    litLen++;
                }
                ms.WriteByte((byte)(litLen - 1));
                ms.Write(raw.Slice(litStart, litLen));
            }
        }
        return ms.ToArray();
    }

    public static byte[] DecompressRle(ReadOnlySpan<byte> encoded, int expectedLength)
    {
        var output = new byte[expectedLength];
        int src = 0, dst = 0;
        while (src < encoded.Length && dst < expectedLength)
        {
            byte ctrl = encoded[src++];
            if ((ctrl & 0x80) != 0)
            {
                int count = (ctrl & 0x7F) + 1;
                if (src >= encoded.Length) break;
                byte val = encoded[src++];
                int end = Math.Min(dst + count, expectedLength);
                Array.Fill(output, val, dst, end - dst);
                dst = end;
            }
            else
            {
                int count = ctrl + 1;
                int toCopy = Math.Min(count, Math.Min(encoded.Length - src, expectedLength - dst));
                encoded.Slice(src, toCopy).CopyTo(output.AsSpan(dst, toCopy));
                src += toCopy;
                dst += toCopy;
            }
        }
        return output;
    }

    public static MaskDelta? CreateDelta(AlphaMask before, AlphaMask after, string description)
    {
        if (before.Width != after.Width || before.Height != after.Height)
            return null;

        int w = before.Width, h = before.Height;
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                if (before.Data[row + x] != after.Data[row + x])
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY)
            return null;

        int rw = maxX - minX + 1;
        int rh = maxY - minY + 1;
        var beforeRect = new byte[rw * rh];
        var afterRect = new byte[rw * rh];
        for (int y = 0; y < rh; y++)
        {
            int srcOff = (minY + y) * w + minX;
            int dstOff = y * rw;
            Buffer.BlockCopy(before.Data, srcOff, beforeRect, dstOff, rw);
            Buffer.BlockCopy(after.Data, srcOff, afterRect, dstOff, rw);
        }

        return new MaskDelta(
            description,
            minX, minY, rw, rh,
            CompressRle(beforeRect),
            CompressRle(afterRect));
    }

    public void ApplyRegion(int x, int y, int rw, int rh, byte[] rleBytes)
    {
        var raw = DecompressRle(rleBytes, rw * rh);
        for (int row = 0; row < rh; row++)
        {
            int targetY = y + row;
            if (targetY < 0 || targetY >= Height) continue;
            Buffer.BlockCopy(raw, row * rw, Data, targetY * Width + x, rw);
        }
    }
}

public sealed record MaskDelta(
    string Description,
    int X,
    int Y,
    int Width,
    int Height,
    byte[] BeforeRle,
    byte[] AfterRle)
{
    public long EstimatedBytes => BeforeRle.LongLength + AfterRle.LongLength + 64;
}
