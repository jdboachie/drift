using System.Collections.Generic;

namespace Drift;

/// <summary>
/// What the page says when a Profile has no tab in front (Views/EmptyPageView): what you can do, each with its keys, as
/// a quiet list you read rather than click. Opening a tab already has the sidebar's New Tab, + and the address box.
/// </summary>
public static class EmptyPage
{
    public readonly record struct Row(string Label, IReadOnlyList<string> Keys);

    /// <param name="newTabKeys">New tab's shortcut as Settings has it, key by key ("Ctrl", "T").</param>
    /// <param name="reopenKeys">Reopen closed tab's, likewise.</param>
    /// <param name="anyClosed">Whether there's a closed tab to bring back; without one the row would promise nothing.</param>
    /// <remarks>A shortcut removed in Settings (no keys) leaves its row out: the page is there to teach keys.</remarks>
    public static IReadOnlyList<Row> Rows(IReadOnlyList<string> newTabKeys, IReadOnlyList<string> reopenKeys, bool anyClosed)
    {
        var rows = new List<Row>();
        if (newTabKeys.Count > 0) rows.Add(new("Open a tab", newTabKeys));
        if (anyClosed && reopenKeys.Count > 0) rows.Add(new("Reopen closed tab", reopenKeys));
        return rows;
    }
}
