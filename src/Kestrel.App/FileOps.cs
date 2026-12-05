using System.IO;
using System.Runtime.InteropServices;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>The Recycle Bin. Kestrel never deletes anything permanently.</summary>
public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint wFunc; public string pFrom; public string? pTo; public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string? lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
    [StructLayout(LayoutKind.Sequential)] private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO info);
    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400, FOF_WANTNUKEWARNING = 0x4000;

    /// <summary>Whether the drive holding <paramref name="path"/> has a Recycle Bin.</summary>
    public static bool Has(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return false;
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            return SHQueryRecycleBin(root, ref info) == 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// Sends a file (or folder) to the Recycle Bin. When it can't go there (a drive without one, or too big for it), Windows asks
    /// first, and saying no leaves it where it is. True when it went.
    /// </summary>
    public static bool Send(string path, out string error)
    {
        error = "";
        if (!File.Exists(path) && !Directory.Exists(path)) return true;
        if (!Has(path)) { error = "that drive has no Recycle Bin, and Kestrel never deletes permanently"; return false; }
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE, pFrom = path + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING,
        };
        int r = SHFileOperation(ref op);
        bool gone = r == 0 && !op.fAnyOperationsAborted && !File.Exists(path) && !Directory.Exists(path);
        if (!gone) error = op.fAnyOperationsAborted ? "it was kept (it couldn't go to the Recycle Bin)" : $"Windows said no (code {r}); it may be open in another program";
        return gone;
    }
}
