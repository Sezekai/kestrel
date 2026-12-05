namespace Kestrel.Data;

/// <summary>What to do when a file of the same name is already there.</summary>
public enum Clash { KeepBoth, Skip, Replace }

/// <summary>
/// Copying, moving and renaming files. Nothing is ever overwritten: a name clash keeps both (adding " (2)"), skips, or (Replace)
/// sends the file that was there to the Recycle Bin first. Copies are checked by size before a move removes the original.
/// Every operation is written to the file operations log.
/// </summary>
public static class Transfer
{
    /// <summary>"name (2).ext", "name (3).ext"… the first name not in use in that folder.</summary>
    public static string FreeName(string folder, string fileName)
    {
        string stem = Path.GetFileNameWithoutExtension(fileName), ext = Path.GetExtension(fileName);
        var m = System.Text.RegularExpressions.Regex.Match(stem, @"^(.*) \((\d+)\)$");
        int n = 2;
        if (m.Success) { stem = m.Groups[1].Value; n = int.Parse(m.Groups[2].Value) + 1; }
        for (; n < 100000; n++)
        {
            string p = Path.Combine(folder, $"{stem} ({n}){ext}");
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
        }
        throw new IOException("No free name for " + fileName);
    }

    /// <summary>Copies or moves one file into a folder. Returns where it ended up, or null when skipped.</summary>
    /// <param name="recycle">Sends a file to the Recycle Bin; true when it went (for Replace).</param>
    public static string? One(string source, string folder, bool move, Clash clash, Func<string, bool> recycle)
    {
        if (!File.Exists(source)) throw new FileNotFoundException("It isn't there any more", source);
        Directory.CreateDirectory(folder);
        string dest = Path.Combine(folder, Path.GetFileName(source));
        if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
        {
            if (move) return source;                   // moving into the folder it's already in: nothing to do
            dest = FreeName(folder, Path.GetFileName(source));     // a copy beside itself
        }
        else if (File.Exists(dest))
        {
            switch (clash)
            {
                case Clash.Skip:
                    OpLog.Write(move ? "Skipped move (name in use)" : "Skipped copy (name in use)", source, dest);
                    return null;
                case Clash.Replace:
                    if (!recycle(dest)) throw new IOException($"{Path.GetFileName(dest)} that was there couldn't go to the Recycle Bin, so it wasn't replaced");
                    OpLog.Write("Replaced (old file to the Recycle Bin)", dest);
                    break;
                default:
                    dest = FreeName(folder, Path.GetFileName(source));
                    break;
            }
        }
        long size = new FileInfo(source).Length;
        if (move)
        {
            File.Move(source, dest);
            OpLog.Write("Moved", source, dest);
        }
        else
        {
            File.Copy(source, dest);
            if (new FileInfo(dest).Length != size) { try { File.Delete(dest); } catch { } throw new IOException("The copy came out a different size, so it was removed"); }
            File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(source));
            OpLog.Write("Copied", source, dest);
        }
        return dest;
    }

    /// <summary>Renames a file in its folder. Returns the new path.</summary>
    public static string Rename(string path, string newName)
    {
        string? problem = NameProblem(newName);
        if (problem is not null) throw new IOException(problem);
        string dest = Path.Combine(Path.GetDirectoryName(path)!, newName);
        if (string.Equals(dest, path, StringComparison.Ordinal)) return path;
        if (!string.Equals(dest, path, StringComparison.OrdinalIgnoreCase) && (File.Exists(dest) || Directory.Exists(dest)))
            throw new IOException($"There's already something called {newName} in that folder");
        if (Directory.Exists(path)) Directory.Move(path, dest); else File.Move(path, dest);
        OpLog.Write("Renamed", path, dest);
        return dest;
    }

    /// <summary>Why a name can't be used for a file, or null.</summary>
    public static string? NameProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "The name can't be empty.";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }) >= 0)
            return "A name can't have any of these: < > : \" / \\ | ? *";
        if (name.EndsWith('.') || name.EndsWith(' ')) return "A name can't end with a full stop or a space.";
        string stem = Path.GetFileNameWithoutExtension(name).ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || System.Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[1-9]$")) return $"Windows doesn't allow {stem} as a name.";
        return null;
    }
}
