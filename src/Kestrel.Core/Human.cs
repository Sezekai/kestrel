using System.Globalization;

namespace Kestrel.Core;

/// <summary>Sizes, times and counts written the way people say them ("1.2 GB", "about 3 min left").</summary>
public static class Human
{
    public static string Size(long bytes)
    {
        if (bytes < 1024) return bytes + " bytes";
        double v = bytes; string[] units = { "KB", "MB", "GB", "TB" }; int u = -1;
        do { v /= 1024; u++; } while (v >= 1024 && u < units.Length - 1);
        return v.ToString(v < 10 ? "0.##" : v < 100 ? "0.#" : "0", CultureInfo.InvariantCulture) + " " + units[u];
    }

    /// <summary>m:ss, or h:mm:ss past an hour.</summary>
    public static string Clock(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>"about 3 min left", "about 40 s left", "less than a second left".</summary>
    public static string Left(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "working out time left…";
        if (seconds < 1) return "less than a second left";
        if (seconds < 60) return $"about {Math.Ceiling(seconds):0} s left";
        if (seconds < 3600) return $"about {Math.Ceiling(seconds / 60):0} min left";
        return $"about {seconds / 3600:0.#} h left";
    }

    public static string Count(int n, string one, string many) => n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

    public static string Date(DateTime local) => local.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
}
