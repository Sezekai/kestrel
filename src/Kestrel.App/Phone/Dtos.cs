using Kestrel.Data;

namespace Kestrel.App.Phone;

// What goes between Kestrel and the phone. Sent as JSON with camelCase names.

public sealed record HelloDto(string App, string Id, string Name, string Version, int Port, bool Pairing, bool Paired);
public sealed record PairRequest(string Code, string Device);
public sealed record PairResult(string Token, string PhoneId, string PcId, string Name, string Version);
public sealed record OkDto(bool Ok, string Message);
public sealed record ErrorDto(string Error);

public sealed record JobDto(string Name, string Current, int Done, int Total, double Fraction, double Elapsed, double? Left, bool Stalled);

public sealed record StateDto(
    long Gen, string Version, string PcName, string Root, bool RootOk, JobDto? Scan, JobDto? Op, JobDto? Thumbs,
    string[] LevelColours, ViewQuery DefaultFolders, ViewQuery DefaultAll, List<string> Pinned, List<string> Recent,
    long Files, string[] ReservedKeys, string? LastOpError);

public sealed record FolderDto(string Path, string Name, int Files, int Subfolders, long Size, long Cover);

public sealed record FileDto(
    long Id, string Name, string Folder, string Ext, int Kind, long Size, int W, int H, double Dur,
    long Mtime, long Ctime, long Taken, long Added, int? Level, long[] Tags, int Thumb);

public sealed record TagDto(long Id, string Scope, string Name, string Key, string Colour, int Order, int Count);

public sealed record CrumbDto(string Name, string Path);

public sealed record ListRequest(string Section, string? Folder, ViewQuery? Query);

public sealed record ListDto(
    string Section, string Folder, string Name, bool Exists, List<CrumbDto> Crumbs, List<FolderDto> Folders, List<FileDto> Files,
    int Total, List<TagDto> Tags, int[] LevelCounts, long Gen);

public sealed record IdsRequest(List<long> Ids);
public sealed record LevelRequest(List<long> Ids, int? Level);
public sealed record TagRequest(List<long> Ids, long Tag, bool On);
public sealed record TagEdit(string? Scope, string? Name, string? Key, string? Colour, int? Order);
public sealed record ReorderRequest(string Scope, List<long> Ids);
public sealed record FromPresetsRequest(string Scope, List<long>? Ids);
public sealed record RenameRequest(long Id, string Name);
public sealed record TransferRequest(List<long> Ids, string Dest, bool Move, string? Clash);
public sealed record TransferCheck(List<string> Clashes, int Same, bool DestExists, string? Problem);
public sealed record FolderRequest(string Path, string? Name);
public sealed record PinRequest(string Path, bool Pinned);
public sealed record SettingsPatch(string? Root, string[]? LevelColours, ViewQuery? DefaultFolders, ViewQuery? DefaultAll);

public sealed record PlaceDto(string Name, string Path, string Kind);
public sealed record BrowseDto(string Path, string Name, string? Parent, List<PlaceDto> Folders, bool Exists, string? Problem);

public sealed record PhoneDto(string Id, string Name, long PairedAt, long LastSeen, string LastIp, bool Online, bool Me);
