using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Drift.Models;
using Microsoft.UI.Dispatching;
using Microsoft.Web.WebView2.Core;

namespace Drift;

/// <summary>
/// The last couple of tabs closed stay asleep for a few minutes, page and all, so reopening one just now brings it back
/// exactly as it was: where it was scrolled, what was typed in it, its back and forward. Past that it comes back from
/// its saved list (TabHistory), as Chrome and Zen bring theirs back. Their engines can rebuild a page's state; the web
/// engine Drift is built on can't, which is why the page itself is kept a while.
/// </summary>
public sealed partial class MainWindow
{
    private const int SleepingPagesKept = 2;
    private static readonly TimeSpan SleepingPageKept = TimeSpan.FromMinutes(5);

    private sealed record SleepingPage(SessionTab Entry, BrowserTab Tab, DispatcherQueueTimer Timer);
    private readonly List<SleepingPage> _sleepingPages = new();

    /// <summary>A tab just closed (RemoveTab), kept asleep for its entry in the closed list. False if it can't be.</summary>
    private bool KeepAsleep(BrowserTab tab, SessionTab entry)
    {
        if (tab.IsUnloaded || tab.Crash != TabCrash.None || tab.View.CoreWebView2 is not { } core) return false;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = SleepingPageKept;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => ForgetSleepingPage(entry);
        _sleepingPages.Add(new SleepingPage(entry, tab, timer));
        timer.Start();
        while (_sleepingPages.Count > SleepingPagesKept) ForgetSleepingPage(_sleepingPages[0].Entry);
        _ = SleepAsync(tab, core);
        return true;
    }

    /// <summary>
    /// Quiet, and still: what was playing pauses, and the page stops running till it's back. The engine only suspends
    /// a page it knows isn't showing, which it hears a moment after the view's hidden (RemoveTab): a few tries.
    /// </summary>
    private async Task SleepAsync(BrowserTab tab, CoreWebView2 core)
    {
        try
        {
            await core.ExecuteScriptAsync("document.querySelectorAll('video,audio').forEach(function(m){m.pause()})");
        }
        catch
        {
            return;
        }
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Task.Delay(200);
            // Reopened, or forgotten, meanwhile.
            if (!_sleepingPages.Exists(s => s.Tab == tab)) return;
            try
            {
                if (await core.TrySuspendAsync()) return;
            }
            catch
            {
                // Not hidden to the engine yet ("not in the correct state"), or closed.
            }
        }
    }

    /// <summary>
    /// A closed tab reopened (ReopenClosedTab) whose page is still asleep: back where it was, as it was. False if it
    /// isn't asleep, or can't go there (another Profile's engine, or its place gone), and it's made afresh instead.
    /// </summary>
    private bool TryWakeSleepingPage(SessionTab entry, TabPlace place, TabFolder? folder, int? index)
    {
        var at = _sleepingPages.FindIndex(s => s.Entry == entry);
        if (at < 0) return false;
        var (_, tab, timer) = _sleepingPages[at];
        _sleepingPages.RemoveAt(at);
        timer.Stop();
        if (tab.View.CoreWebView2 is not { } core || EngineOf(tab) != _profile.Engine || place != tab.Place)
        {
            try { tab.View.Close(); } catch { }
            return false;
        }

        if (place == TabPlace.Folder && folder is not null)
        {
            TreeOf(folder).Add(tab, folder, index);
            RefreshFolderRows();
        }
        else
        {
            var list = CollectionFor(place);
            list.Insert(Math.Clamp(index ?? list.Count, 0, list.Count), tab);
        }
        WebHost.Children.Add(tab.View);
        try { core.Resume(); } catch { }
        Activate(tab);
        SaveSessionSoon();
        return true;
    }

    private void ForgetSleepingPage(SessionTab entry)
    {
        var at = _sleepingPages.FindIndex(s => s.Entry == entry);
        if (at < 0) return;
        var (_, tab, timer) = _sleepingPages[at];
        _sleepingPages.RemoveAt(at);
        timer.Stop();
        try { tab.View.Close(); } catch { }
    }

    /// <summary>The window's closing: nothing's kept asleep past it.</summary>
    private void ForgetSleepingPages()
    {
        foreach (var page in _sleepingPages.ToArray()) ForgetSleepingPage(page.Entry);
    }
}
