using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Kestrel.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Kestrel.App.Phone;

/// <summary>
/// Kestrel's server for the phone app, on the home network: HTTP on port 47831 and a UDP "KESTREL?" answer on 47830 so the
/// phone can find the PC by itself (the same way Shiori and Tether work). Everything except /api/hello and /api/pair needs the
/// token a phone got when it was paired. It runs while Kestrel is open (Settings → Phone can switch it off).
/// </summary>
public sealed class PhoneServer
{
    public const int DefaultPort = 47831, DiscoveryPort = 47830;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private readonly MainWindow _w;
    private WebApplication? _app;
    private UdpClient? _udp;
    public int Port { get; private set; }
    public string? Error { get; private set; }
    public bool Running => _app is not null;
    public static string PcId { get; private set; } = "";

    public PhoneServer(MainWindow w) { _w = w; }

    public HelloDto Hello(bool paired) => new("kestrel", PcId, Environment.MachineName, App.Version, Port, Phones.Pairing, paired);

    public async Task Start(int port)
    {
        if (Running) return;
        Error = null;
        PcId = LoadPcId();
        Port = port;
        try
        {
            var b = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
            b.Logging.ClearProviders();
            b.WebHost.ConfigureKestrel(o =>
            {
                o.ListenAnyIP(port);
                o.Limits.MaxRequestBodySize = 8 * 1024 * 1024;
                o.AddServerHeader = false;
            });
            var app = b.Build();
            Routes(app);
            await app.StartAsync();
            _app = app;
            AppLog.Info($"The phone server is listening on port {port}.");
        }
        catch (Exception e)
        {
            Error = e is IOException or System.Net.Sockets.SocketException || e.InnerException is SocketException
                ? $"Port {port} is in use by another program, so the phone can't connect. Change the port in Settings → Phone."
                : $"The phone server couldn't start: {e.Message}";
            AppLog.Warn(Error);
            _app = null;
            return;
        }
        try
        {
            _udp = new UdpClient(AddressFamily.InterNetwork);
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            _ = Task.Run(Discovery);
        }
        catch (Exception e) { AppLog.Warn($"The phone won't find this PC by itself (UDP {DiscoveryPort}: {e.Message}); it can still connect by the PC's address."); }
    }

    public async Task Stop()
    {
        try { _udp?.Dispose(); } catch { }
        _udp = null;
        if (_app is { } a) { _app = null; try { await a.StopAsync(); await a.DisposeAsync(); } catch { } }
    }

    private static string LoadPcId()
    {
        string f = Path.Combine(AppPaths.Data, "pc-id.txt");
        try { if (File.Exists(f)) { var s = File.ReadAllText(f).Trim(); if (s.Length > 0) return s; } } catch { }
        string id = Guid.NewGuid().ToString("N")[..12];
        try { AppPaths.WriteAtomic(f, id); } catch { }
        return id;
    }

    private async Task Discovery()
    {
        while (_udp is { } u)
        {
            try
            {
                var r = await u.ReceiveAsync();
                if (Encoding.UTF8.GetString(r.Buffer).Trim() != "KESTREL?") continue;
                var bytes = JsonSerializer.SerializeToUtf8Bytes(Hello(false), Json);
                await u.SendAsync(bytes, bytes.Length, r.RemoteEndPoint);
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception e) { if (_udp is null) return; AppLog.Warn($"Phone discovery: {e.Message}"); await Task.Delay(1000); }
        }
    }

    /// <summary>The PC's addresses on the home network, to type on the phone if it can't find the PC.</summary>
    public static List<string> Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                string d = (ni.Description + " " + ni.Name).ToLowerInvariant();
                if (d.Contains("virtual") || d.Contains("vmware") || d.Contains("hyper-v") || d.Contains("vethernet") || d.Contains("wsl")) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork) list.Add(a.Address.ToString());
            }
        }
        catch { }
        return list.Distinct().ToList();
    }

    // ---- helpers ----

    private static Task Send<T>(HttpContext c, T value, int status = 200)
    {
        c.Response.StatusCode = status;
        c.Response.ContentType = "application/json; charset=utf-8";
        c.Response.Headers.CacheControl = "no-store";
        return c.Response.WriteAsync(JsonSerializer.Serialize(value, Json));
    }

    private static Task Fail(HttpContext c, int status, string message) => Send(c, new ErrorDto(message), status);
    private static Task Result(HttpContext c, (bool ok, string message) r) => Send(c, new OkDto(r.ok, r.message), r.ok ? 200 : 400);

    private static async Task<T?> Body<T>(HttpContext c) where T : class
    {
        try { return await JsonSerializer.DeserializeAsync<T>(c.Request.Body, Json, c.RequestAborted); }
        catch { return null; }
    }

    private static string TokenOf(HttpContext c)
    {
        var auth = c.Request.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return auth[7..].Trim();
        return c.Request.Query["t"].ToString();
    }

    private static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "";
    private static long Id(HttpContext c) => long.TryParse(c.Request.RouteValues["id"]?.ToString(), out var v) ? v : -1;

    private static string? Mime(string ext) => ext switch
    {
        "jpg" or "jpeg" or "jfif" => "image/jpeg", "png" => "image/png", "webp" => "image/webp", "gif" => "image/gif", "bmp" => "image/bmp",
        "avif" => "image/avif", "mp4" or "m4v" => "video/mp4", "webm" => "video/webm", "mkv" => "video/x-matroska", "mov" => "video/quicktime",
        "avi" => "video/x-msvideo", "wmv" => "video/x-ms-wmv", "flv" => "video/x-flv", _ => "application/octet-stream",
    };

    // ---- the routes ----

    private void Routes(WebApplication app)
    {
        // who's calling: everything but hello and pair needs a paired phone's token
        app.Use(async (c, next) =>
        {
            string path = c.Request.Path.Value ?? "";
            if (path is "/api/hello" or "/api/pair") { await next(); return; }
            var phone = Phones.Find(TokenOf(c), Ip(c));
            if (phone is null) { await Fail(c, 401, "This phone isn't paired with Kestrel on the PC any more. Pair it again."); return; }
            c.Items["phone"] = phone;
            try { await next(); }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (Exception e)
            {
                AppLog.Warn($"Phone request {c.Request.Method} {path} failed: {e.Message}");
                if (!c.Response.HasStarted) await Fail(c, 500, "Something went wrong on the PC: " + e.Message);
            }
        });

        // hello and pairing
        app.MapGet("/api/hello", (HttpContext c) => Send(c, Hello(Phones.Find(TokenOf(c), Ip(c)) is not null)));
        app.MapPost("/api/pair", async (HttpContext c) =>
        {
            var r = await Body<PairRequest>(c);
            if (r is null) { await Fail(c, 400, "Pairing needs the code shown on the PC."); return; }
            var (phone, token, error) = Phones.Pair(r.Code ?? "", r.Device ?? "", Ip(c));
            if (phone is null) { await Fail(c, 403, error); return; }
            _w.PhoneToast($"Paired {phone.Name}.");
            await Send(c, new PairResult(token, phone.Id, PcId, Environment.MachineName, App.Version));
        });
        app.MapDelete("/api/devices/me", (HttpContext c) =>
        {
            var me = (PairedPhone)c.Items["phone"]!;
            Phones.Forget(me.Id);
            return Result(c, (true, "Forgotten."));
        });
        app.MapGet("/api/devices", (HttpContext c) =>
        {
            var me = (PairedPhone)c.Items["phone"]!;
            return Send(c, Phones.List().Select(p => new PhoneDto(p.Id, p.Name, p.PairedAt, p.LastSeen, p.LastIp, Phones.Online(p), p.Id == me.Id)).ToList());
        });

        // what Kestrel is doing
        app.MapGet("/api/state", async (HttpContext c) => await Send(c, await _w.PhoneState()));
        app.MapPost("/api/rescan", async (HttpContext c) => await Result(c, await _w.PhoneRescan()));

        // a place: its folders and its files, sorted and filtered
        app.MapPost("/api/list", async (HttpContext c) =>
        {
            var r = await Body<ListRequest>(c);
            if (r is null) { await Fail(c, 400, "Which place?"); return; }
            await Send(c, await _w.PhoneList(r));
        });

        // pictures
        app.MapGet("/api/thumb/{id}", async (HttpContext c) =>
        {
            string? path = await _w.PhoneThumb(Id(c), c.RequestAborted);
            if (path is null) { c.Response.StatusCode = 404; return; }
            c.Response.Headers.CacheControl = "no-cache";
            await c.Response.SendFileAsync(new Microsoft.Extensions.FileProviders.Physical.PhysicalFileInfo(new FileInfo(path)), c.RequestAborted);
        });
        app.MapGet("/api/view/{id}", async (HttpContext c) =>
        {
            var f = _w.PhoneFile(Id(c));
            if (f is null || !File.Exists(f.Path)) { await Fail(c, 404, "That file isn't there any more."); return; }
            int max = int.TryParse(c.Request.Query["max"], out var m) ? Math.Clamp(m, 256, 8192) : 2560;
            var bytes = f.Kind == Kestrel.Core.MediaKind.Image && f.Ext is not ("webp" or "gif" or "avif") ? await Task.Run(() => PhoneImages.Scaled(f, max)) : null;
            if (bytes is null) { await Raw(c, f); return; }
            c.Response.ContentType = "image/jpeg";
            c.Response.Headers.CacheControl = "no-cache";
            c.Response.ContentLength = bytes.Length;
            await c.Response.Body.WriteAsync(bytes, c.RequestAborted);
        });
        app.MapGet("/api/raw/{id}", async (HttpContext c) =>
        {
            var f = _w.PhoneFile(Id(c));
            if (f is null || !File.Exists(f.Path)) { await Fail(c, 404, "That file isn't there any more."); return; }
            await Raw(c, f);
        });

        // levels and tags on files
        app.MapPost("/api/level", async (HttpContext c) =>
        {
            var r = await Body<LevelRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "Which files?"); return; }
            await Result(c, await _w.PhoneSetLevel(r.Ids, r.Level));
        });
        app.MapPost("/api/tag", async (HttpContext c) =>
        {
            var r = await Body<TagRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "Which files?"); return; }
            await Result(c, await _w.PhoneSetTag(r.Ids, r.Tag, r.On));
        });

        // the tags themselves, and presets
        app.MapGet("/api/tags", async (HttpContext c) => await Send(c, await _w.PhoneTags(c.Request.Query["scope"].ToString())));
        app.MapPost("/api/tags", async (HttpContext c) =>
        {
            var r = await Body<TagEdit>(c);
            if (r is null) { await Fail(c, 400, "No tag was sent."); return; }
            await Result(c, await _w.PhoneAddTag(r));
        });
        app.MapPost("/api/tags/{id}", async (HttpContext c) =>
        {
            var r = await Body<TagEdit>(c);
            if (r is null) { await Fail(c, 400, "No change was sent."); return; }
            await Result(c, await _w.PhoneEditTag(Id(c), r));
        });
        app.MapDelete("/api/tags/{id}", async (HttpContext c) => await Result(c, await _w.PhoneDeleteTag(Id(c))));
        app.MapPost("/api/tags-order", async (HttpContext c) =>
        {
            var r = await Body<ReorderRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "No order was sent."); return; }
            await Result(c, await _w.PhoneReorderTags(r.Scope, r.Ids));
        });
        app.MapPost("/api/tags-from-presets", async (HttpContext c) =>
        {
            var r = await Body<FromPresetsRequest>(c);
            if (r is null) { await Fail(c, 400, "Which presets?"); return; }
            await Result(c, await _w.PhoneTagsFromPresets(r.Scope, r.Ids));
        });
        app.MapPost("/api/presets", async (HttpContext c) =>
        {
            var r = await Body<TagEdit>(c);
            if (r is null) { await Fail(c, 400, "No preset was sent."); return; }
            await Result(c, await _w.PhoneSavePreset(-1, r));
        });
        app.MapPost("/api/presets/{id}", async (HttpContext c) =>
        {
            var r = await Body<TagEdit>(c);
            if (r is null) { await Fail(c, 400, "No change was sent."); return; }
            await Result(c, await _w.PhoneSavePreset(Id(c), r));
        });
        app.MapDelete("/api/presets/{id}", async (HttpContext c) => await Result(c, await _w.PhoneDeletePreset(Id(c))));

        // file operations
        app.MapPost("/api/delete", async (HttpContext c) =>
        {
            var r = await Body<IdsRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "Which files?"); return; }
            await Result(c, await _w.PhoneDelete(r.Ids));
        });
        app.MapPost("/api/rename", async (HttpContext c) =>
        {
            var r = await Body<RenameRequest>(c);
            if (r is null) { await Fail(c, 400, "Which file?"); return; }
            await Result(c, await _w.PhoneRename(r.Id, r.Name ?? ""));
        });
        app.MapPost("/api/transfer/check", async (HttpContext c) =>
        {
            var r = await Body<TransferRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "Which files?"); return; }
            await Send(c, await _w.PhoneTransferCheck(r.Ids, r.Dest ?? ""));
        });
        app.MapPost("/api/transfer", async (HttpContext c) =>
        {
            var r = await Body<TransferRequest>(c);
            if (r?.Ids is null) { await Fail(c, 400, "Which files?"); return; }
            await Result(c, await _w.PhoneTransfer(r.Ids, r.Dest ?? "", r.Move, r.Clash));
        });
        app.MapPost("/api/open-on-pc", async (HttpContext c) =>
        {
            var r = await Body<IdsRequest>(c);
            if (r?.Ids is not { Count: > 0 }) { await Fail(c, 400, "Which file?"); return; }
            await Result(c, await _w.PhoneOpenOnPc(r.Ids[0]));
        });

        // folders
        app.MapPost("/api/folders/new", async (HttpContext c) =>
        {
            var r = await Body<FolderRequest>(c);
            if (r is null) { await Fail(c, 400, "Where?"); return; }
            await Result(c, await _w.PhoneNewFolder(r.Path ?? "", r.Name ?? ""));
        });
        app.MapPost("/api/folders/rename", async (HttpContext c) =>
        {
            var r = await Body<FolderRequest>(c);
            if (r is null) { await Fail(c, 400, "Which folder?"); return; }
            await Result(c, await _w.PhoneRenameFolder(r.Path ?? "", r.Name ?? ""));
        });
        app.MapPost("/api/folders/delete", async (HttpContext c) =>
        {
            var r = await Body<FolderRequest>(c);
            if (r is null) { await Fail(c, 400, "Which folder?"); return; }
            await Result(c, await _w.PhoneDeleteFolder(r.Path ?? ""));
        });

        // any folder on the PC, for Move to / Copy to and the root
        app.MapGet("/api/browse", async (HttpContext c) => await Send(c, await Task.Run(() => Browse.List(c.Request.Query["path"].ToString(), _w.PhoneRoot))));
        app.MapGet("/api/find-folders", async (HttpContext c) => await Send(c, await _w.PhoneFindFolders(c.Request.Query["q"].ToString())));
        app.MapPost("/api/destinations/pin", async (HttpContext c) =>
        {
            var r = await Body<PinRequest>(c);
            if (r is null) { await Fail(c, 400, "Which folder?"); return; }
            await Result(c, await _w.PhonePin(r.Path ?? "", r.Pinned));
        });

        // logs and settings
        app.MapGet("/api/oplog", async (HttpContext c) =>
        {
            int max = int.TryParse(c.Request.Query["max"], out var m) ? Math.Clamp(m, 10, 5000) : 400;
            await Send(c, await Task.Run(() => OpLogTail(max)));
        });
        app.MapGet("/api/log", (HttpContext c) => Send(c, AppLog.All.TakeLast(300).Select(l => l.ToString()).ToList()));
        app.MapPost("/api/settings", async (HttpContext c) =>
        {
            var r = await Body<SettingsPatch>(c);
            if (r is null) { await Fail(c, 400, "No settings were sent."); return; }
            await Result(c, await _w.PhoneSettings(r));
        });
    }

    private static async Task Raw(HttpContext c, FileRec f)
    {
        c.Response.Headers.CacheControl = "no-cache";
        c.Response.ContentType = Mime(f.Ext);
        c.Response.Headers.AcceptRanges = "bytes";
        var fi = new FileInfo(f.Path);
        long len = fi.Length, from = 0, to = len - 1;
        string range = c.Request.Headers.Range.ToString();
        if (range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) && len > 0)
        {
            var parts = range[6..].Split(',')[0].Split('-');
            if (parts.Length == 2)
            {
                if (parts[0].Length == 0 && long.TryParse(parts[1], out var suffix)) { from = Math.Max(0, len - suffix); }
                else
                {
                    long.TryParse(parts[0], out from);
                    if (parts[1].Length > 0 && long.TryParse(parts[1], out var e)) to = Math.Min(e, len - 1);
                }
                if (from >= len || from > to) { c.Response.StatusCode = 416; c.Response.Headers.ContentRange = $"bytes */{len}"; return; }
                c.Response.StatusCode = 206;
                c.Response.Headers.ContentRange = $"bytes {from}-{to}/{len}";
            }
        }
        c.Response.ContentLength = to - from + 1;
        if (HttpMethods.IsHead(c.Request.Method)) return;
        await using var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
        fs.Seek(from, SeekOrigin.Begin);
        long left = to - from + 1;
        var buf = new byte[1 << 16];
        while (left > 0)
        {
            int n = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)), c.RequestAborted);
            if (n <= 0) break;
            await c.Response.Body.WriteAsync(buf.AsMemory(0, n), c.RequestAborted);
            left -= n;
        }
    }

    /// <summary>The last lines of file-operations.log, newest first.</summary>
    private static List<string> OpLogTail(int max)
    {
        try
        {
            if (!File.Exists(AppPaths.OperationsLog)) return new();
            using var fs = new FileStream(AppPaths.OperationsLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long start = Math.Max(0, fs.Length - 512 * 1024);
            fs.Seek(start, SeekOrigin.Begin);
            using var sr = new StreamReader(fs);
            var lines = sr.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
            if (start > 0 && lines.Count > 0) lines.RemoveAt(0);
            lines.Reverse();
            return lines.Take(max).ToList();
        }
        catch (Exception e) { return new() { "The log couldn't be read: " + e.Message }; }
    }
}
