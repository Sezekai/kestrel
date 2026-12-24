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

    // General / NSFW / Very: the pills' colours
    public string[] LevelColours { get; set; } = { "#52d39a", "#f2b64c", "#f0616d" };

    // how a place starts out the first time it's opened in a session (and when Kestrel opens)
    public ViewQuery DefaultFolders { get; set; } = new();
    public ViewQuery DefaultAll { get; set; } = new();

    // GIFs and videos in the grid (Ginkgo's options)
    public bool GridGifs { get; set; } = true;
    public double GifCapSec { get; set; } = 5;
    public int GifLimit { get; set; } = 20;
    /// <summary>Off, Hover (a video plays where the mouse rests) or Click (the play button on a tile).</summary>
    public string GridVideos { get; set; } = "Hover";
    public bool PreviewSound { get; set; }
    public int HoverDelayMs { get; set; } = 0;

    // the viewer
    public bool ViewerAutoplay { get; set; } = true;
    public bool ViewerLoop { get; set; } = true;
    public bool ViewerMuted { get; set; }
    public int Volume { get; set; } = 80;
    public bool ViewerPanel { get; set; } = true;

    // Move to / Copy to: folders pinned by the owner, and the last few used (shared with the phone)
    public List<string> PinnedFolders { get; set; } = new();
    public List<string> RecentFolders { get; set; } = new();

    /// <summary>The version that ran last time, to say "Updated to X" once after an update.</summary>
    public string LastVersion { get; set; } = "";

    // the phone app
    public bool PhoneServer { get; set; } = true;
    public int PhonePort { get; set; } = 47831;

    /// <summary>Unclean exits in a row (safe mode after two).</summary>
    public int UncleanExits { get; set; }

    public string CacheDir => string.IsNullOrWhiteSpace(CacheFolder) ? AppPaths.DefaultCache : CacheFolder;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), Json) ?? new AppSettings();
                if (s.HoverDelayMs == 350) s.HoverDelayMs = 0;      // the old default: videos now play as soon as the mouse is on them
                return s;
            }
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
