using System.IO;
using Kestrel.Core;

namespace Kestrel.App.Phone;

/// <summary>Any folder on the PC, for choosing where files are moved or copied to (and the root folder) from the phone.</summary>
public static class Browse
{
    /// <summary>The folders in <paramref name="path"/>; with no path, the usual places and every drive.</summary>
    public static BrowseDto List(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            var top = new List<PlaceDto>();
            void Add(string name, string? p) { if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p) && !top.Any(t => string.Equals(t.Path, p, StringComparison.OrdinalIgnoreCase))) top.Add(new PlaceDto(name, p, "place")); }
            Add("Kestrel's folder (" + (Path.GetFileName(root.TrimEnd('\\')) is { Length: > 0 } n ? n : root) + ")", root);
            Add("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            Add("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            Add("Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            Add("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            Add("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB drive" : "Local disk") : d.VolumeLabel;
                    top.Add(new PlaceDto($"{label} ({d.Name.TrimEnd('\\')})", d.RootDirectory.FullName, "drive"));
                }
                catch { }
            }
            return new BrowseDto("", "This PC", null, top, true, null);
        }
        string full;
        try { full = Path.GetFullPath(path); } catch { return new BrowseDto(path, path, "", new(), false, "That isn't a folder path."); }
        string? parent = Path.GetDirectoryName(full.TrimEnd('\\')) is { Length: > 0 } pp && full.TrimEnd('\\').Length > 2 ? pp : "";
        if (parent is { Length: 2 } && parent[1] == ':') parent += "\\";
        string name = Path.GetFileName(full.TrimEnd('\\')) is { Length: > 0 } nm ? nm : full;
        if (!Directory.Exists(full)) return new BrowseDto(full, name, parent, new(), false, "That folder isn't there any more.");
        var list = new List<PlaceDto>();
        try
        {
            var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
            foreach (var d in Directory.EnumerateDirectories(full, "*", opts))
            {
                string n = Path.GetFileName(d);
                if (n.StartsWith('$') || n == "System Volume Information") continue;
                list.Add(new PlaceDto(n, d, "folder"));
            }
        }
        catch (Exception e) { return new BrowseDto(full, name, parent, new(), true, "Its folders couldn't be read: " + e.Message); }
        list.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));
        return new BrowseDto(full, name, parent, list, true, null);
    }
}
