namespace Kestrel.Data;

/// <summary>
/// Where things live (STANDARDS.md, "Where things live"). The program sits in E:\Pictures\Kestrel\App; the root is the folder
/// above it, holding Cache. Small things (settings, the database, logs) are in %LOCALAPPDATA%\Kestrel, unless moved, in which
/// case a pointer file there says where. KESTREL_ROOT and KESTREL_DATA override both for tests.
/// </summary>
public static class AppPaths
{
    public const string AppName = "Kestrel";
    private static string? _root, _data;

    public static string DefaultData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
    public static string PointerFile => Path.Combine(DefaultData, "data-location.txt");

    public static string Root
    {
        get
        {
            if (_root is not null) return _root;
            string? env = Environment.GetEnvironmentVariable("KESTREL_ROOT");
            if (!string.IsNullOrWhiteSpace(env)) return _root = env;
            string exe = AppContext.BaseDirectory.TrimEnd('\\', '/');
            // run from source: a dev-root folder inside the repo, never the real folders
            for (var d = new DirectoryInfo(exe); d is not null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Kestrel.sln"))) return _root = Path.Combine(d.FullName, "dev-root");
            var dir = new DirectoryInfo(exe);
            return _root = string.Equals(dir.Name, "App", StringComparison.OrdinalIgnoreCase) && dir.Parent is not null ? dir.Parent.FullName : exe;
        }
    }

    public static string Data
    {
        get
        {
            if (_data is not null) return _data;
            string? env = Environment.GetEnvironmentVariable("KESTREL_DATA");
            if (!string.IsNullOrWhiteSpace(env)) return _data = env;
            try
            {
                if (File.Exists(PointerFile))
                {
                    string p = File.ReadAllText(PointerFile).Trim();
                    if (p.Length > 0) return _data = p;
                }
            }
            catch { }
            return _data = DefaultData;
        }
    }

    public static string DefaultCache => Path.Combine(Root, "Cache");
    public static string Logs => Path.Combine(Data, "logs");
    public static string Database => Path.Combine(Data, "kestrel.db");
    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string OperationsLog => Path.Combine(Data, "file-operations.log");

    /// <summary>Writes a file safely: a temporary file first, then renamed over the old one.</summary>
    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
