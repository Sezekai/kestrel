using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Kestrel.Data;

/// <summary>Gives a file or folder an identity that survives moves and renames (the NTFS file ID on Windows).</summary>
public interface IFileIdProvider
{
    /// <summary>The identity as text, or null if it can't be read (file gone, no permission, a drive that has no IDs).</summary>
    string? GetFileId(string fullPath, bool isDirectory);
}

public static class FileIdProviders
{
    /// <summary>The real NTFS IDs on Windows; nothing elsewhere (moves are then treated as delete + add).</summary>
    public static IFileIdProvider? Default { get; } = OperatingSystem.IsWindows() ? new WindowsFileIds() : null;
}

public sealed class WindowsFileIds : IFileIdProvider
{
    private const uint FILE_SHARE_ALL = 7;                  // read | write | delete: never get in anybody's way
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;   // needed to open a folder
    private const int FileIdInfoClass = 18;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ID_INFO { public ulong VolumeSerialNumber; public ulong IdLow; public ulong IdHigh; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BY_HANDLE_FILE_INFORMATION
    {
        public uint FileAttributes; public long CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int cls, out FILE_ID_INFO info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

    public string? GetFileId(string fullPath, bool isDirectory)
    {
        try
        {
            string p = fullPath.Length > 240 && !fullPath.StartsWith(@"\\?\") ? @"\\?\" + fullPath : fullPath;
            using var h = CreateFileW(p, 0, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            if (h.IsInvalid) return null;
            if (GetFileInformationByHandleEx(h, FileIdInfoClass, out var info, (uint)Marshal.SizeOf<FILE_ID_INFO>()))
                return $"{info.VolumeSerialNumber:x}-{info.IdHigh:x}{info.IdLow:x16}";
            if (GetFileInformationByHandle(h, out var old))
                return $"{old.VolumeSerialNumber:x}-{old.FileIndexHigh:x8}{old.FileIndexLow:x8}";
            return null;
        }
        catch { return null; }
    }
}

