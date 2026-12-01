using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Drift;

/// <summary>A page in a tab's back and forward list.</summary>
public sealed class PageVisit
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
}

/// <summary>
/// A tab's back and forward list, kept so a tab comes back with it: reopened after closing, put back after a restart,
/// or loaded again after being unloaded, as Chrome and Firefox (so Zen) do. Their engines take a saved list back; the
/// web engine Drift is built on can't, so the list is rebuilt (Rebuild): each page but the one you're on is a small
/// stand-in page (StandIn), which, gone back or forward to, swaps itself for the real one. Like theirs, only the page
/// you're on loads; the others load when you go to them. Read from the engine (Page.getNavigationHistory) as you browse.
/// No UI here, so it can be tested.
/// </summary>
public sealed class TabHistory
{
    /// <summary>Back from the page you're on, kept in the session file, as Firefox keeps (browser.sessionstore.max_serialize_back).</summary>
    public const int SavedBack = 10;

    /// <summary>Each way, kept while Drift runs (Firefox keeps every one; this only stops a runaway list).</summary>
    public const int KeptEachWay = 50;

    public List<PageVisit> Pages { get; set; } = new();

    /// <summary>Where in <see cref="Pages"/> the tab is.</summary>
    public int Current { get; set; }

    /// <summary>The page the tab is on.</summary>
    public PageVisit? Page => Current >= 0 && Current < Pages.Count ? Pages[Current] : null;

    /// <summary>
    /// From the engine's list (DevTools' Page.getNavigationHistory). Stand-ins read as the pages they stand for; what
    /// isn't a web page (the blank page a new tab starts on) is left out. Null when there's nothing.
    /// </summary>
    public static TabHistory? Read(string reply)
    {
        try
        {
            using var document = JsonDocument.Parse(reply);
            var root = document.RootElement;
            var at = root.GetProperty("currentIndex").GetInt32();
            var history = new TabHistory { Current = -1 };
            var index = 0;
            foreach (var entry in root.GetProperty("entries").EnumerateArray())
            {
                var url = entry.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                var title = entry.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                var page = StandsFor(url) ?? new PageVisit { Url = url, Title = title };
                if (IsWebPage(page.Url))
                {
                    history.Pages.Add(page);
                    // The page you're on; or, if it isn't one that's kept, the last one before it that is.
                    if (index <= at) history.Current = history.Pages.Count - 1;
                }
                index++;
            }
            if (history.Pages.Count == 0) return null;
            if (history.Current < 0) history.Current = 0;
            return history.Trimmed(KeptEachWay, KeptEachWay);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool IsWebPage(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file";

    /// <summary>Whether the tab's page is <paramref name="uri"/>, written either way ("https://a.com" is "https://a.com/").</summary>
    public bool EndsOn(Uri uri) => Uri.TryCreate(Page?.Url, UriKind.Absolute, out var page) && page == uri;

    /// <summary>At most <paramref name="back"/> pages before the one you're on, and <paramref name="forward"/> after.</summary>
    public TabHistory Trimmed(int back, int forward)
    {
        var from = Math.Max(0, Current - back);
        var to = Math.Min(Pages.Count, Current + forward + 1);
        return new TabHistory { Pages = Pages.Skip(from).Take(to - from).ToList(), Current = Current - from };
    }

    /// <param name="StandIns">Loaded one after another, each once the last has.</param>
    /// <param name="ThenLoad">Then the page you were on, loaded for real; or null, and the tab goes back
    /// <paramref name="StepsBack"/> to its stand-in, which swaps itself for it, the pages after it left forward.</param>
    public sealed record Plan(IReadOnlyList<string> StandIns, string? ThenLoad, int StepsBack);

    /// <summary>How to build the list again in a new page: the way back as stand-ins, then the page itself.</summary>
    public Plan Rebuild()
    {
        var forward = Pages.Count - 1 - Current;
        if (forward <= 0) return new Plan(Pages.Take(Current).Select(StandIn).ToList(), Page?.Url, 0);
        return new Plan(Pages.Select(StandIn).ToList(), null, forward);
    }

    private const string StandInPrefix = "data:text/html;charset=utf-8,";
    private static readonly Regex StandInMark = new("<!--drift-page ([A-Za-z0-9_-]+)-->", RegexOptions.CultureInvariant);

    /// <summary>
    /// A page standing in for <paramref name="page"/> in the list: titled as it, and blank, it swaps itself for the
    /// real page (location.replace, so the list keeps its place) whenever it's gone back or forward to, or reloaded.
    /// Loaded as it's built, it stays. Dark in dark mode, so it doesn't flash white.
    /// </summary>
    public static string StandIn(PageVisit page)
    {
        var said = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { page.Url, page.Title })))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        // JsonSerializer writes <, > and & as \u escapes, so the address can't end the script early.
        var html = "<!doctype html><meta charset=\"utf-8\"><meta name=\"color-scheme\" content=\"light dark\">"
            + $"<title>{WebUtility.HtmlEncode(page.Title)}</title><!--drift-page {said}-->"
            + "<script>addEventListener(\"pageshow\",function(e){var n=performance.getEntriesByType(\"navigation\")[0];"
            + $"if(e.persisted||(n&&n.type!==\"navigate\"))location.replace({JsonSerializer.Serialize(page.Url)});}});</script>";
        return StandInPrefix + Uri.EscapeDataString(html);
    }

    /// <summary>The page a stand-in is standing in for; null for any other address.</summary>
    public static PageVisit? StandsFor(string? url)
    {
        if (url is null || !url.StartsWith(StandInPrefix, StringComparison.Ordinal)) return null;
        try
        {
            var match = StandInMark.Match(Uri.UnescapeDataString(url[StandInPrefix.Length..]));
            if (!match.Success) return null;
            var base64 = match.Groups[1].Value.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            var said = JsonSerializer.Deserialize<string[]>(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
            return said is [var address, var title] ? new PageVisit { Url = address, Title = title } : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or UriFormatException)
        {
            return null;
        }
    }

    /// <summary>A stand-in's address, or the address itself.</summary>
    public static string? Real(string? url) => StandsFor(url)?.Url ?? url;
}
