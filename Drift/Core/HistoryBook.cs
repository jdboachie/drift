using System;
using System.Collections.Generic;
using System.Linq;

namespace Drift;

/// <summary>A page you've visited, in a Profile.</summary>
public sealed class HistoryEntry
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public int Visits { get; set; }
    public DateTime LastVisit { get; set; }

    /// <summary>The engine profile (ProfileIds) of the Profile it was visited in; none, from before Profiles: the default.</summary>
    public string Profile { get; set; } = ProfileIds.Default;
}

/// <summary>
/// The pages each Profile has visited, kept apart as Safari's and Arc's are: one Profile's history never shows in
/// another, and clearing one leaves the others (History.cs keeps it on disk). No UI here, so it can be tested.
/// </summary>
public sealed class HistoryBook
{
    /// <summary>How many pages each Profile keeps; past that, the least worth suggesting go.</summary>
    public const int MostEach = 5000;

    private readonly Dictionary<string, Dictionary<string, HistoryEntry>> _byProfile = new(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyCollection<HistoryEntry> None = Array.Empty<HistoryEntry>();

    /// <summary>A Profile's pages.</summary>
    public IEnumerable<HistoryEntry> In(string profile) =>
        _byProfile.TryGetValue(profile, out var pages) ? pages.Values : None;

    /// <summary>Every Profile's pages, for saving.</summary>
    public IEnumerable<HistoryEntry> Everything => _byProfile.Values.SelectMany(p => p.Values);

    /// <summary>As read from disk; entries from before Profiles are the default Profile's.</summary>
    public void Load(IEnumerable<HistoryEntry> entries)
    {
        foreach (var entry in entries.Where(e => !string.IsNullOrEmpty(e.Url)))
        {
            if (string.IsNullOrEmpty(entry.Profile)) entry.Profile = ProfileIds.Default;
            Pages(entry.Profile)[entry.Url] = entry;
        }
    }

    /// <summary>A page shown in a Profile. Reloads and the same page reported twice in a row count once.</summary>
    public void Record(string profile, string url, string? title, DateTime now)
    {
        var pages = Pages(profile);
        if (pages.TryGetValue(url, out var entry))
        {
            if ((now - entry.LastVisit).TotalSeconds > 2) entry.Visits++;
            entry.LastVisit = now;
            if (!string.IsNullOrWhiteSpace(title)) entry.Title = title!;
            return;
        }
        pages[url] = new HistoryEntry { Url = url, Title = title?.Trim() ?? "", Visits = 1, LastVisit = now, Profile = profile };
        if (pages.Count > MostEach)
            foreach (var old in pages.Values.OrderBy(e => Frecency(e, now)).ThenBy(e => e.LastVisit).Take(pages.Count - MostEach).ToList())
                pages.Remove(old.Url);
    }

    public bool Remove(string profile, string url) => _byProfile.TryGetValue(profile, out var pages) && pages.Remove(url);

    public bool SetTitle(string profile, string url, string title)
    {
        if (!_byProfile.TryGetValue(profile, out var pages) || !pages.TryGetValue(url, out var entry)) return false;
        title = title.Trim();
        if (entry.Title == title) return false;
        entry.Title = title;
        return true;
    }

    /// <summary>Forgets a Profile's pages last visited since then (UTC), or all of them.</summary>
    public void Clear(string profile, DateTime? since)
    {
        if (!_byProfile.TryGetValue(profile, out var pages)) return;
        foreach (var entry in pages.Values.Where(e => since is null || e.LastVisit >= since).ToList()) pages.Remove(entry.Url);
    }

    /// <summary>A Profile deleted: its history goes with it.</summary>
    public void Forget(string profile) => _byProfile.Remove(profile);

    /// <summary>
    /// How much a page is worth suggesting: visits, weighted down as they age (Firefox's "frecency", simplified to its
    /// recency buckets).
    /// </summary>
    public static double Frecency(HistoryEntry entry, DateTime now)
    {
        var days = (now - entry.LastVisit).TotalDays;
        var weight = days < 4 ? 1.0 : days < 14 ? 0.7 : days < 31 ? 0.5 : days < 90 ? 0.3 : 0.1;
        return entry.Visits * weight;
    }

    private Dictionary<string, HistoryEntry> Pages(string profile)
    {
        if (!_byProfile.TryGetValue(profile, out var pages)) _byProfile[profile] = pages = new(StringComparer.Ordinal);
        return pages;
    }
}
