using System.Globalization;
using System.Text;

namespace Kestrel.Data;

/// <summary>When a photo was taken: the EXIF DateTimeOriginal of a JPEG (or DateTime when that's missing). Reads only the start of the file.</summary>
public static class Exif
{
    /// <summary>Unix seconds (local time as written by the camera, read as UTC), or 0 when there's no date.</summary>
    public static long Taken(string path)
    {
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".jfif")) return 0;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            var head = new byte[Math.Min(fs.Length, 256 * 1024)];
            int n = fs.Read(head, 0, head.Length);
            return FromJpeg(head.AsSpan(0, n));
        }
        catch { return 0; }
    }

    internal static long FromJpeg(ReadOnlySpan<byte> b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return 0;
        int p = 2;
        while (p + 4 <= b.Length)
        {
            if (b[p] != 0xFF) return 0;
            byte marker = b[p + 1];
            if (marker == 0xDA || marker == 0xD9) return 0;          // the picture itself starts: no EXIF before it
            int len = (b[p + 2] << 8) | b[p + 3];
            if (marker == 0xE1 && p + 4 + len - 2 <= b.Length && len > 8 && b.Slice(p + 4, 6).SequenceEqual("Exif\0\0"u8))
                return FromTiff(b.Slice(p + 10, len - 8).ToArray());
            p += 2 + len;
        }
        return 0;
    }

    private static long FromTiff(byte[] t)
    {
        if (t.Length < 8) return 0;
        bool le = t[0] == 'I';
        int U16(int o) => o + 2 > t.Length ? 0 : le ? t[o] | (t[o + 1] << 8) : (t[o] << 8) | t[o + 1];
        long U32(int o) => o + 4 > t.Length ? 0 : le ? (uint)(t[o] | (t[o + 1] << 8) | (t[o + 2] << 16) | (t[o + 3] << 24)) : (uint)((t[o] << 24) | (t[o + 1] << 16) | (t[o + 2] << 8) | t[o + 3]);
        string? Str(int entry)
        {
            long count = U32(entry + 4);
            if (count < 19 || count > 64) return null;
            int off = (int)U32(entry + 8);
            if (off < 0 || off + 19 > t.Length) return null;
            return Encoding.ASCII.GetString(t, off, 19);
        }
        int ifd0 = (int)U32(4);
        string? dateTime = null, original = null;
        int exifIfd = 0;
        if (ifd0 <= 0 || ifd0 + 2 > t.Length) return 0;
        int n0 = U16(ifd0);
        for (int i = 0; i < n0; i++)
        {
            int e = ifd0 + 2 + i * 12;
            if (e + 12 > t.Length) break;
            int tag = U16(e);
            if (tag == 0x0132) dateTime = Str(e);
            else if (tag == 0x8769) exifIfd = (int)U32(e + 8);
        }
        if (exifIfd > 0 && exifIfd + 2 <= t.Length)
        {
            int n1 = U16(exifIfd);
            for (int i = 0; i < n1; i++)
            {
                int e = exifIfd + 2 + i * 12;
                if (e + 12 > t.Length) break;
                if (U16(e) == 0x9003) { original = Str(e); break; }
            }
        }
        return Parse(original) is long o and > 0 ? o : Parse(dateTime) ?? 0;
    }

    private static long? Parse(string? s)
    {
        if (s is null) return null;
        if (DateTime.TryParseExact(s.Trim('\0', ' '), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) && d.Year > 1900)
            return new DateTimeOffset(d, TimeSpan.Zero).ToUnixTimeSeconds();
        return null;
    }
}
