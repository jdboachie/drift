using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Drift;

/// <summary>An Easel in the Library: its id, its name (its title), and when it last changed.</summary>
public sealed record EaselInfo(string Id, string Title, DateTime Changed);

/// <summary>
/// Where Easels are kept (Easels.cs), and their addresses. Each Profile's are in a folder of its own,
/// %LOCALAPPDATA%\Drift\Easels\&lt;engine profile&gt;: a folder per Easel (board.json, its pictures, and inbox.json, the
/// captures waiting for its page), and app\, a copy of the Easel's page. Drift serves that folder to its pages at
/// https://easel.drift.example/, and to no other site (CoreWebView2HostResourceAccessKind.Deny).
/// </summary>
public static partial class EaselStore
{
    public const string Host = "easel.drift.example";
    public const string Origin = "https://" + Host + "/";
    private const string PagePath = Origin + "app/index.html#";

    [GeneratedRegex("^[a-z0-9]{1,40}$")]
    private static partial Regex IdPattern();

    // A picture's file: a name the page made (letters and digits), or a capture's.
    [GeneratedRegex("^[a-z0-9-]{1,60}\\.(png|jpg|gif|webp)$")]
    private static partial Regex PicturePattern();

    public static bool IsId(string? id) => id is not null && IdPattern().IsMatch(id);

    public static bool IsPictureName(string? name) => name is not null && PicturePattern().IsMatch(name);

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>An Easel's address: Drift's page, the Easel in its fragment.</summary>
    public static Uri UriFor(string id) => new(PagePath + id);

    /// <summary>Any page of Drift's Easels.</summary>
    public static bool IsEaselPage(string? url) => url is not null && url.StartsWith(Origin, StringComparison.OrdinalIgnoreCase);

    /// <summary>The Easel an address is for; null for any other.</summary>
    public static string? IdOf(string? url)
    {
        if (url is null || !url.StartsWith(PagePath, StringComparison.OrdinalIgnoreCase)) return null;
        var id = url[PagePath.Length..];
        return IsId(id) ? id : null;
    }

    /// <summary>A Profile's Easels folder, for its engine profile's id.</summary>
    public static string RootFor(string engineId, string? baseFolder = null)
    {
        var safe = string.Concat(engineId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        baseFolder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Drift");
        return Path.Combine(baseFolder, "Easels", safe.Length > 0 ? safe : "_");
    }

    private static string FolderOf(string root, string id) =>
        IsId(id) ? Path.Combine(root, id) : throw new ArgumentException("Not an Easel's id", nameof(id));

    /// <summary>
    /// A new Easel, empty. <paramref name="fresh"/>: it has never been opened, so its page starts with its title selected
    /// to type over; otherwise (made by a capture) its title stays "Untitled" until it's changed.
    /// </summary>
    public static void Create(string root, string id, bool fresh)
    {
        var folder = FolderOf(root, id);
        Directory.CreateDirectory(folder);
        var board = new JsonObject { ["title"] = "Untitled" };
        if (!fresh) board["objs"] = new JsonArray();
        WriteAll(Path.Combine(folder, "board.json"), board.ToJsonString());
    }

    /// <summary>What the page sent, as it is: Drift reads only its title.</summary>
    public static void Save(string root, string id, JsonElement board)
    {
        if (board.ValueKind != JsonValueKind.Object) return;
        var folder = FolderOf(root, id);
        if (!Directory.Exists(folder)) return;
        WriteAll(Path.Combine(folder, "board.json"), board.GetRawText());
    }

    /// <summary>A picture pasted or dropped on the Easel, sent as a data: URL.</summary>
    public static bool SavePicture(string root, string id, string name, string dataUrl)
    {
        if (!IsPictureName(name)) return false;
        var comma = dataUrl.IndexOf(',');
        if (!dataUrl.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0 || !dataUrl[..comma].EndsWith(";base64", StringComparison.Ordinal))
            return false;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]); }
        catch (FormatException) { return false; }
        var folder = FolderOf(root, id);
        if (!Directory.Exists(folder)) return false;
        File.WriteAllBytes(Path.Combine(folder, name), bytes);
        return true;
    }

    /// <summary>A capture's picture, in its Easel's folder; its file's name.</summary>
    public static string AddCapture(string root, string id, byte[] png)
    {
        var folder = FolderOf(root, id);
        Directory.CreateDirectory(folder);
        var name = $"capture-{DateTime.UtcNow:yyyyMMddHHmmssfff}.png";
        File.WriteAllBytes(Path.Combine(folder, name), png);
        return name;
    }

    // A site's host as a file name: letters, digits, dots and hyphens, its port (if any) after '_'.
    [GeneratedRegex("^[a-z0-9.-]{1,253}(_[0-9]{1,5})?$")]
    private static partial Regex IconHostPattern();

    /// <summary>
    /// The file in an Easel's folder that holds a site's icon, for its captures' source on hover: "icon-" and the site
    /// (its address's authority, a port after '_'), as the page names it. Null for anything that isn't a plain host.
    /// </summary>
    public static string? IconName(string? authority)
    {
        var host = authority?.ToLowerInvariant().Replace(':', '_');
        return host is not null && IconHostPattern().IsMatch(host) ? "icon-" + host + ".png" : null;
    }

    /// <summary>
    /// A site's icon (Drift's own copy, <paramref name="iconFile"/>) into an Easel's folder, where its page may load it:
    /// the page sees only its own Easels' folder, never Drift's icons, which would tell any page the sites you've been to.
    /// True when it was copied (new, or newer than the one there).
    /// </summary>
    public static bool KeepIcon(string root, string id, string authority, string? iconFile)
    {
        if (IconName(authority) is not { } name || iconFile is null) return false;
        try
        {
            var folder = FolderOf(root, id);
            if (!Directory.Exists(folder) || !File.Exists(iconFile)) return false;
            var path = Path.Combine(folder, name);
            if (File.Exists(path) && File.GetLastWriteTimeUtc(path) >= File.GetLastWriteTimeUtc(iconFile)) return false;
            File.Copy(iconFile, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The sites an Easel's captures came from (their addresses' authorities), each once.</summary>
    public static List<string> CaptureSites(string root, string id)
    {
        var sites = new List<string>();
        try
        {
            var path = Path.Combine(FolderOf(root, id), "board.json");
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path))?["objs"] is not JsonArray objs) return sites;
            foreach (var o in objs.OfType<JsonObject>())
                if (o["t"]?.GetValueKind() == JsonValueKind.String && (string?)o["t"] == "capture"
                    && o["url"]?.GetValueKind() == JsonValueKind.String
                    && Uri.TryCreate((string?)o["url"], UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                    && !sites.Contains(uri.Authority, StringComparer.OrdinalIgnoreCase))
                    sites.Add(uri.Authority);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return sites;
    }

    /// <summary>A capture for an Easel whose page isn't open: it's handed over when the page next says it's ready.</summary>
    public static void Hold(string root, string id, JsonObject capture)
    {
        var path = Path.Combine(FolderOf(root, id), "inbox.json");
        var list = ReadInbox(path);
        list.Add(capture);
        WriteAll(path, list.ToJsonString());
    }

    /// <summary>The captures waiting for an Easel's page, oldest first, taken out of its inbox.</summary>
    public static List<JsonObject> TakeHeld(string root, string id)
    {
        var path = Path.Combine(FolderOf(root, id), "inbox.json");
        if (!File.Exists(path)) return [];
        var list = ReadInbox(path).OfType<JsonObject>().Select(o => (JsonObject)o.DeepClone()).ToList();
        File.Delete(path);
        return list;
    }

    private static JsonArray ReadInbox(string path)
    {
        try
        {
            if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonArray array) return array;
        }
        catch (JsonException) { }
        return [];
    }

    /// <summary>A Profile's Easels, the one changed last first.</summary>
    public static List<EaselInfo> List(string root)
    {
        var found = new List<EaselInfo>();
        if (!Directory.Exists(root)) return found;
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            var id = Path.GetFileName(folder);
            var board = Path.Combine(folder, "board.json");
            if (!IsId(id) || !File.Exists(board)) continue;
            found.Add(new EaselInfo(id, TitleIn(board), File.GetLastWriteTime(board)));
        }
        return found.OrderByDescending(e => e.Changed).ToList();
    }

    public static EaselInfo? Find(string root, string id) =>
        IsId(id) && File.Exists(Path.Combine(root, id, "board.json"))
            ? new EaselInfo(id, TitleIn(Path.Combine(root, id, "board.json")), File.GetLastWriteTime(Path.Combine(root, id, "board.json")))
            : null;

    private static string TitleIn(string board)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(board));
            if (json.RootElement.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } name) return name;
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidOperationException) { }
        return "Untitled";
    }

    public static void Delete(string root, string id)
    {
        var folder = FolderOf(root, id);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    /// <summary>The Easel's page (Assets\Easel, beside Drift.exe) copied into a Profile's folder, where it's served from.</summary>
    public static void CopyPage(string root, string from)
    {
        var to = Path.Combine(root, "app");
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
        {
            var target = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(target) || File.GetLastWriteTimeUtc(target) != File.GetLastWriteTimeUtc(file) || new FileInfo(target).Length != new FileInfo(file).Length)
            {
                File.Copy(file, target, overwrite: true);
                File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
            }
        }
    }

    /// <summary>Written whole or not at all: to a file beside it, then put in its place.</summary>
    private static void WriteAll(string path, string text)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}
