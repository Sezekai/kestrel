using System.IO;
using Kestrel.Data;
using SkiaSharp;

namespace Kestrel.App.Phone;

/// <summary>
/// Pictures sized for the phone's viewer: big photos are scaled down to the phone's screen (as JPEG) so they open quickly over
/// Wi-Fi; the original is still there to zoom into. The last few are kept in memory for swiping back and forth.
/// </summary>
public static class PhoneImages
{
    private static readonly object Gate = new();
    private static readonly LinkedList<(string key, byte[] data)> Recent = new();
    private const int Keep = 24;

    /// <summary>The picture at most <paramref name="max"/> pixels on its long side, or null to send the original (it's small
    /// enough already, or Skia can't read it).</summary>
    public static byte[]? Scaled(FileRec f, int max)
    {
        string key = $"{f.Id}:{max}:{f.Mtime}:{f.Size}";
        lock (Gate)
            for (var n = Recent.First; n is not null; n = n.Next)
                if (n.Value.key == key) { Recent.Remove(n); Recent.AddFirst(n); return n.Value.data; }
        byte[]? data = Make(f.Path, max);
        if (data is null) return null;
        lock (Gate)
        {
            Recent.AddFirst((key, data));
            while (Recent.Count > Keep) Recent.RemoveLast();
        }
        return data;
    }

    private static byte[]? Make(string path, int max)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            using var codec = SKCodec.Create(fs);
            if (codec is null) return null;
            int w = codec.Info.Width, h = codec.Info.Height;
            var origin = codec.EncodedOrigin;
            bool turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            if (Math.Max(w, h) <= max && origin == SKEncodedOrigin.TopLeft && new FileInfo(path).Length < 6_000_000) return null;
            float scale = Math.Min(1f, max / (float)Math.Max(w, h));
            var dim = codec.GetScaledDimensions(scale);
            var info = new SKImageInfo(dim.Width, dim.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var bmp = new SKBitmap(info);
            var res = codec.GetPixels(info, bmp.GetPixels());
            if (res is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;
            SKBitmap use = bmp; SKBitmap? sized = null, turnedBmp = null;
            try
            {
                int tw = (int)Math.Round(w * scale), th = (int)Math.Round(h * scale);
                if (tw > 0 && th > 0 && (tw != use.Width || th != use.Height) && Math.Max(use.Width, use.Height) > max)
                {
                    sized = use.Resize(new SKImageInfo(tw, th, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.High);
                    if (sized is not null) use = sized;
                }
                if (origin != SKEncodedOrigin.TopLeft)
                {
                    turnedBmp = Orient(use, origin, turned);
                    use = turnedBmp;
                }
                using var img = SKImage.FromBitmap(use);
                using var data = img.Encode(SKEncodedImageFormat.Jpeg, 88);
                return data?.ToArray();
            }
            finally { sized?.Dispose(); turnedBmp?.Dispose(); }
        }
        catch { return null; }
    }

    private static SKBitmap Orient(SKBitmap src, SKEncodedOrigin origin, bool turned)
    {
        int w = turned ? src.Height : src.Width, h = turned ? src.Width : src.Height;
        var dst = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(dst);
        // each orientation as the matrix that takes a source pixel (x, y) to where it belongs
        SKMatrix m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, w, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, w, -1, 0, h, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, h, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        c.SetMatrix(m);
        c.DrawBitmap(src, 0, 0);
        return dst;
    }
}
