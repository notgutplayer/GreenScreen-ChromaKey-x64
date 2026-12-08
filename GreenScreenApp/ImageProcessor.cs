using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GreenScreenApp;

internal sealed class RawBgrImage
{
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public byte[] Data { get; }

    public RawBgrImage(int width, int height)
    {
        Width = width;
        Height = height;
        Stride = ((width * 3 + 3) / 4) * 4;
        Data = new byte[Stride * height];
    }

    public RawBgrImage(int width, int height, int stride, byte[] data)
    {
        Width = width;
        Height = height;
        Stride = stride;
        Data = data;
    }

    public static RawBgrImage FromBitmap(Bitmap source)
    {
        using Bitmap bgr24 = ConvertTo24BppRgb(source);
        int width = bgr24.Width;
        int height = bgr24.Height;
        int stride = ((width * 3 + 3) / 4) * 4;
        byte[] buffer = new byte[stride * height];

        var rect = new Rectangle(0, 0, width, height);
        BitmapData bmpData = bgr24.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            int srcStride = bmpData.Stride;
            int rowBytes = width * 3;
            for (int y = 0; y < height; y++)
            {
                IntPtr srcRow = IntPtr.Add(bmpData.Scan0, y * srcStride);
                Marshal.Copy(srcRow, buffer, y * stride, rowBytes);
            }
        }
        finally
        {
            bgr24.UnlockBits(bmpData);
        }

        return new RawBgrImage(width, height, stride, buffer);
    }

    public static Bitmap ConvertTo24BppRgb(Image source)
    {
        var bmp = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, 0, 0, source.Width, source.Height);
        return bmp;
    }

    public static Bitmap ResizeTo24BppRgb(Image source, int targetWidth, int targetHeight)
    {
        var bmp = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(source, 0, 0, targetWidth, targetHeight);
        return bmp;
    }

    public Bitmap ToBitmap()
    {
        var bmp = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
        var rect = new Rectangle(0, 0, Width, Height);
        BitmapData bmpData = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            int dstStride = bmpData.Stride;
            int rowBytes = Width * 3;
            for (int y = 0; y < Height; y++)
            {
                IntPtr dstRow = IntPtr.Add(bmpData.Scan0, y * dstStride);
                Marshal.Copy(Data, y * Stride, dstRow, rowBytes);
            }
        }
        finally
        {
            bmp.UnlockBits(bmpData);
        }

        return bmp;
    }
}

internal static class ImageProcessor
{
    public static unsafe double Process(
        RawBgrImage fg,
        RawBgrImage bg,
        RawBgrImage output,
        LibraryMode mode,
        int threshold,
        int tolerance,
        int threadCount)
    {
        if (fg.Width != bg.Width || fg.Height != bg.Height ||
            fg.Width != output.Width || fg.Height != output.Height)
        {
            throw new ArgumentException("All images must have identical dimensions.");
        }

        int width = fg.Width;
        int height = fg.Height;
        int stride = fg.Stride;
        int actualThreads = Math.Clamp(threadCount, 1, Math.Min(64, Math.Max(1, height)));

        int baseRows = height / actualThreads;
        int remainder = height % actualThreads;

        var sw = new Stopwatch();

        fixed (byte* fgBase = fg.Data)
        fixed (byte* bgBase = bg.Data)
        fixed (byte* outBase = output.Data)
        {
            nint fgPtr = (nint)fgBase;
            nint bgPtr = (nint)bgBase;
            nint outPtr = (nint)outBase;

            sw.Start();

            if (actualThreads == 1)
            {
                InvokeDll(mode, fgBase, bgBase, outBase, width, height, stride, threshold, tolerance);
            }
            else
            {
                var options = new ParallelOptions { MaxDegreeOfParallelism = actualThreads };
                Parallel.For(0, actualThreads, options, t =>
                {
                    int startRow = t * baseRows + Math.Min(t, remainder);
                    int rowsForThread = baseRows + (t < remainder ? 1 : 0);
                    long byteOffset = (long)startRow * stride;

                    byte* fgSlice = (byte*)(fgPtr + (nint)byteOffset);
                    byte* bgSlice = (byte*)(bgPtr + (nint)byteOffset);
                    byte* outSlice = (byte*)(outPtr + (nint)byteOffset);

                    InvokeDll(mode, fgSlice, bgSlice, outSlice, width, rowsForThread, stride, threshold, tolerance);
                });
            }

            sw.Stop();
        }

        return sw.Elapsed.TotalMilliseconds;
    }

    private static unsafe void InvokeDll(
        LibraryMode mode,
        byte* fg,
        byte* bg,
        byte* output,
        int width,
        int rows,
        int stride,
        int threshold,
        int tolerance)
    {
        if (mode == LibraryMode.Cpp)
        {
            NativeMethods.ProcessGreenScreenCpp(fg, bg, output, width, rows, stride, threshold, tolerance);
        }
        else
        {
            NativeMethods.ProcessGreenScreenAsm(fg, bg, output, width, rows, stride, threshold, tolerance);
        }
    }

    public static (bool IsIdentical, int DiffBytes, int FirstDiffIndex) CompareBitExact(
        RawBgrImage fg,
        RawBgrImage bg,
        int threshold,
        int tolerance,
        int threadCount)
    {
        var outCpp = new RawBgrImage(fg.Width, fg.Height);
        var outAsm = new RawBgrImage(fg.Width, fg.Height);

        Process(fg, bg, outCpp, LibraryMode.Cpp, threshold, tolerance, threadCount);
        Process(fg, bg, outAsm, LibraryMode.Asm, threshold, tolerance, threadCount);

        int diffCount = 0;
        int firstDiff = -1;
        for (int i = 0; i < outCpp.Data.Length; i++)
        {
            if (outCpp.Data[i] != outAsm.Data[i])
            {
                if (firstDiff < 0) firstDiff = i;
                diffCount++;
            }
        }

        return (diffCount == 0, diffCount, firstDiff);
    }
}
