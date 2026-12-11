using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Drift;

/// <summary>
/// The pages you've visited, each Profile's apart (Core/HistoryBook.cs), and their sites' icons, for the command bar's
/// suggestions and the Library. Kept on this machine only, in %LOCALAPPDATA%\Drift: history.json and a Favicons folder
/// (one PNG per site, saved from what the page itself showed, so no favicon service is ever asked).
/// </summary>
internal static class History
{
    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Drift");
    private static readonly string FilePath = Path.Combine(Folder, "history.json");
    private static readonly string IconFolder = Path.Combine(Folder, "Favicons");

    private static readonly HistoryBook Book = new();
    private static readonly Dictionary<string, BitmapImage?> Icons = new(StringComparer.OrdinalIgnoreCase);
    private static DispatcherQueueTimer? _saveTimer;

    /// <summary>A Profile's pages (its engine profile's id, ProfileIds).</summary>
    public static IEnumerable<HistoryEntry> In(string profile) => Book.In(profile);

    private static bool _loaded;

    // history.json as Drift started, read on another thread while the window was being made (ReadSoon).
    private static Task<List<HistoryEntry>?>? _reading;

    /// <summary>Starts reading history.json on another thread, for Load to pick up.</summary>
    public static void ReadSoon() => _reading ??= Task.Run(Read);

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var list = _reading is { } reading ? reading.Result : Read();
        _reading = null;
        if (list is null) return;
        Book.Load(list);
    }

    private static List<HistoryEntry>? Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(FilePath)) : null;
        }
        catch
        {
            // A damaged file just means starting over.
            return null;
        }
    }

    /// <summary>A page was shown in a Profile. Reloads and the same page reported twice in a row count once.</summary>
    public static void Record(string profile, string? url, string? title)
    {
        if (!Worth(url)) return;
        Book.Record(profile, url!, title, DateTime.UtcNow);
        SaveSoon();
    }

    public static void Remove(string profile, string url)
    {
        if (Book.Remove(profile, url)) SaveSoon();
    }

    /// <summary>Forgets a Profile's pages last visited since then (UTC), or all of them.</summary>
    public static void Clear(string profile, DateTime? since)
    {
        Book.Clear(profile, since);
        SaveSoon();
    }

    /// <summary>A Profile deleted: its history goes too.</summary>
    public static void Forget(string profile)
    {
        Book.Forget(profile);
        SaveSoon();
    }

    public static void SetTitle(string profile, string? url, string? title)
    {
        if (url is null || string.IsNullOrWhiteSpace(title)) return;
        if (Book.SetTitle(profile, url, title!)) SaveSoon();
    }

    /// <summary>How much a page is worth suggesting (HistoryBook.Frecency).</summary>
    public static double Frecency(HistoryEntry entry) => HistoryBook.Frecency(entry, DateTime.UtcNow);

    /// <summary>The site's icon as last seen, if any: from memory, else from the Favicons folder.</summary>
    public static async Task<BitmapImage?> IconAsync(string? host)
    {
        if (string.IsNullOrEmpty(host)) return null;
        if (Icons.TryGetValue(host, out var cached)) return cached;
        Icons[host] = null;
        try
        {
            var path = IconPath(host);
            if (!File.Exists(path)) return null;
            var bytes = await File.ReadAllBytesAsync(path);
            var image = await DecodeAsync(bytes);
            Icons[host] = image;
            return image;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Keeps the icon a page just showed (as PNG bytes) for its site.</summary>
    public static void StoreIcon(string? host, byte[] png, BitmapImage image)
    {
        if (string.IsNullOrEmpty(host)) return;
        Icons[host] = image;
        _ = Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(IconFolder);
                File.WriteAllBytes(IconPath(host), png);
            }
            catch { }
        });
    }

    public static async Task<BitmapImage> DecodeAsync(byte[] png)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        return image;
    }

    private static bool Worth(string? url) =>
        url is not null
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        // Easels are in the Library's own section (Easels.cs), not history.
        && !EaselStore.IsEaselPage(url);

    // Host names are safe file names, apart from the port's colon.
    /// <summary>Where a site's icon is kept (it may not be there yet): its address's authority, as StoreIcon is given it.</summary>
    public static string IconFileOf(string host) => IconPath(host);

    private static string IconPath(string host) => Path.Combine(IconFolder, host.ToLowerInvariant().Replace(':', '_') + ".png");

    /// <summary>Goes up with every change, so a list built from history knows it's out of date.</summary>
    public static int Version { get; private set; }

    /// <summary>Writes the file a couple of seconds after the last change, off the UI thread.</summary>
    private static void SaveSoon()
    {
        Version++;
        if (_saveTimer is null)
        {
            var queue = DispatcherQueue.GetForCurrentThread();
            if (queue is null) return;
            _saveTimer = queue.CreateTimer();
            _saveTimer.Interval = TimeSpan.FromSeconds(2);
            _saveTimer.IsRepeating = false;
            _saveTimer.Tick += (_, _) => SaveNow();
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <param name="wait">True when the app is closing, so the write finishes before it exits.</param>
    public static void SaveNow(bool wait = false)
    {
        _saveTimer?.Stop();
        string json;
        try { json = JsonSerializer.Serialize(Book.Everything.ToList()); }
        catch { return; }
        void Write()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, FilePath, overwrite: true);
            }
            catch { }
        }
        if (wait) Write();
        else _ = Task.Run(Write);
    }
}
