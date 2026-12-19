using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kestrel.Data;

namespace Kestrel.App.Phone;

/// <summary>A phone paired with this PC. Only a hash of its token is kept.</summary>
public sealed class PairedPhone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Phone";
    public string TokenHash { get; set; } = "";
    public long PairedAt { get; set; }
    public long LastSeen { get; set; }
    public string LastIp { get; set; } = "";
}

/// <summary>
/// Paired phones (phones.json in the data folder) and pairing codes. A code is 6 digits, works for 5 minutes, and is shown in
/// Settings → Phone. A phone that pairs gets its own long token; forgetting the phone (on the PC or the phone) ends it.
/// </summary>
public static class Phones
{
    private static readonly object Gate = new();
    private static List<PairedPhone> _list = new();
    private static string File_ => Path.Combine(AppPaths.Data, "phones.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string? Code { get; private set; }
    public static DateTime CodeUntil { get; private set; }
    private static int _wrongTries;

    public static event Action? Changed;

    public static void Load()
    {
        lock (Gate)
        {
            try { if (File.Exists(File_)) _list = JsonSerializer.Deserialize<List<PairedPhone>>(File.ReadAllText(File_)) ?? new(); }
            catch (Exception e)
            {
                AppLog.Warn($"phones.json couldn't be read ({e.Message}), so phones need pairing again. The old file was kept as phones.json.broken.");
                try { File.Copy(File_, File_ + ".broken", true); } catch { }
                _list = new();
            }
        }
    }

    public static List<PairedPhone> List() { lock (Gate) return _list.Select(p => new PairedPhone { Id = p.Id, Name = p.Name, PairedAt = p.PairedAt, LastSeen = p.LastSeen, LastIp = p.LastIp }).ToList(); }

    private static void Save() { lock (Gate) AppPaths.WriteAtomic(File_, JsonSerializer.Serialize(_list, Json)); }

    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>A new code, good for 5 minutes.</summary>
    public static string NewCode()
    {
        lock (Gate)
        {
            Code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            CodeUntil = DateTime.UtcNow.AddMinutes(5);
            _wrongTries = 0;
        }
        Changed?.Invoke();
        return Code!;
    }

    public static void StopPairing() { lock (Gate) { Code = null; } Changed?.Invoke(); }

    public static bool Pairing { get { lock (Gate) return Code is not null && DateTime.UtcNow < CodeUntil; } }

    /// <summary>Pairs a phone. Returns its token, or an error to show on the phone.</summary>
    public static (PairedPhone? phone, string token, string error) Pair(string code, string device, string ip)
    {
        PairedPhone phone; string token;
        lock (Gate)
        {
            if (Code is null || DateTime.UtcNow >= CodeUntil) return (null, "", "There's no pairing code on the PC right now. In Kestrel on the PC, open Settings → Phone and choose Make a pairing code.");
            if (code.Trim() != Code)
            {
                // a few wrong tries end the code, so it can't be guessed
                if (++_wrongTries >= 5) { Code = null; return (null, "", "That code was wrong too many times, so it was stopped. Make a new one on the PC."); }
                return (null, "", "That's not the code shown on the PC. Check it and try again.");
            }
            token = NewToken();
            phone = new PairedPhone
            {
                Id = Guid.NewGuid().ToString("N")[..12], Name = string.IsNullOrWhiteSpace(device) ? "Phone" : device.Trim(), TokenHash = Hash(token),
                PairedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), LastSeen = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), LastIp = ip,
            };
            _list.Add(phone);
            Code = null;
        }
        Save();
        AppLog.Info($"Paired the phone \"{phone.Name}\" ({ip}).");
        Changed?.Invoke();
        return (phone, token, "");
    }

    /// <summary>The phone a token belongs to, noting when it was last seen.</summary>
    public static PairedPhone? Find(string token, string ip)
    {
        if (string.IsNullOrEmpty(token)) return null;
        string h = Hash(token);
        bool save = false; PairedPhone? found;
        lock (Gate)
        {
            found = _list.FirstOrDefault(p => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(p.TokenHash), Encoding.ASCII.GetBytes(h)));
            if (found is null) return null;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool wasAway = now - found.LastSeen > 90_000;
            save = now - found.LastSeen > 60_000 || found.LastIp != ip;
            found.LastSeen = now; found.LastIp = ip;
            if (wasAway) AppLog.Info($"{found.Name} connected.");
        }
        if (save) { Save(); Changed?.Invoke(); }
        return found;
    }

    public static bool Forget(string id)
    {
        PairedPhone? p;
        lock (Gate)
        {
            p = _list.FirstOrDefault(x => x.Id == id);
            if (p is null) return false;
            _list.Remove(p);
        }
        Save();
        AppLog.Info($"Forgot the phone \"{p.Name}\".");
        Changed?.Invoke();
        return true;
    }

    public static bool Online(PairedPhone p) => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - p.LastSeen < 90_000;
}
