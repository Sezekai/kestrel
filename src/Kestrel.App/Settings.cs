using System.IO;
using System.Text.Json;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>Kestrel's settings (settings.json in the data folder). Changes apply straight away and are saved at once.</summary>
public sealed class AppSettings
{
    public string RootFolder { get; set; } = @"E:\Pictures\IMGs\Sort";
    public string CacheFolder { get; set; } = "";

    // how the grid looks
    public string Layout { get; set; } = "Masonry";       // Masonry, Rows, Grid
    public double TileSize { get; set; } = 240;
    public double Gap { get; set; } = 6;
    public double FolderSize { get; set; } = 170;

    // the window
    public double? WinLeft { get; set; }
    public double? WinTop { get; set; }
    public double WinWidth { get; set; } = 1440;
    public double WinHeight { get; set; } = 900;
    public bool WinMax { get; set; } = true;

    /// <summary>Unclean exits in a row (safe mode after two).</summary>
    public int UncleanExits { get; set; }

    public string CacheDir => string.IsNullOrWhiteSpace(CacheFolder) ? AppPaths.DefaultCache : CacheFolder;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), Json) ?? new AppSettings();
        }
        catch (Exception e) { AppLog.Warn("Settings couldn't be read, so the defaults are used: " + e.Message); }
        return new AppSettings();
    }

    public void Save()
    {
        try { AppPaths.WriteAtomic(AppPaths.SettingsFile, JsonSerializer.Serialize(this, Json)); }
        catch (Exception e) { AppLog.Error("Settings couldn't be saved: " + e.Message); }
    }
}
