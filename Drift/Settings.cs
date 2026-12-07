using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Windows.System;

namespace Drift;

internal enum CloseBehavior
{
    /// <summary>Every tab comes back next time, where you left it.</summary>
    KeepTabs,
    /// <summary>Regular tabs close; Essentials and pinned tabs stay, back on their own pages.</summary>
    KeepPinned,
}

internal enum StartupBehavior
{
    /// <summary>The tab you were on when Drift closed (or the first pinned tab).</summary>
    LastTab,
    /// <summary>The command bar, ready for a new tab.</summary>
    NewTab,
    /// <summary>A page of your choosing, opened in a tab (or switched to, if it's open).</summary>
    Page,
}

/// <summary>A key with its modifiers. Needs Ctrl or Alt, except for the function keys.</summary>
internal readonly record struct Shortcut(VirtualKey Key, bool Ctrl, bool Shift, bool Alt)
{
    public IEnumerable<string> Parts()
    {
        if (Ctrl) yield return "Ctrl";
        if (Alt) yield return "Alt";
        if (Shift) yield return "Shift";
        yield return KeyName(Key) ?? Key.ToString();
    }

    public override string ToString() => string.Join("+", Parts());

    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+');
        // "Ctrl++" style names never arise: the plus key isn't offered.
        var keyName = parts[^1];
        var key = KeyFromName(keyName);
        if (key is null) return null;
        var mods = parts[..^1];
        return new Shortcut(key.Value, mods.Contains("Ctrl"), mods.Contains("Shift"), mods.Contains("Alt"));
    }

    // The keys a shortcut can use: letters, digits, function keys, Tab and some punctuation.
    private static readonly Dictionary<VirtualKey, string> Punctuation = new()
    {
        [(VirtualKey)188] = ",", [(VirtualKey)190] = ".", [(VirtualKey)191] = "/", [(VirtualKey)186] = ";",
        [(VirtualKey)222] = "'", [(VirtualKey)219] = "[", [(VirtualKey)221] = "]", [(VirtualKey)220] = "\\",
        [(VirtualKey)189] = "-", [(VirtualKey)187] = "=", [(VirtualKey)192] = "`",
    };

    public static string? KeyName(VirtualKey key)
    {
        var code = (int)key;
        if (code is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)code).ToString();
        if (key is >= VirtualKey.F1 and <= VirtualKey.F12) return "F" + (code - (int)VirtualKey.F1 + 1);
        if (key == VirtualKey.Tab) return "Tab";
        return Punctuation.TryGetValue(key, out var name) ? name : null;
    }

    private static VirtualKey? KeyFromName(string name)
    {
        if (name.Length == 1 && (char.IsAsciiLetterUpper(name[0]) || char.IsAsciiDigit(name[0]))) return (VirtualKey)name[0];
        if (name == "Tab") return VirtualKey.Tab;
        if (name.Length is 2 or 3 && name[0] == 'F' && int.TryParse(name[1..], out var f) && f is >= 1 and <= 12)
            return VirtualKey.F1 + (f - 1);
        foreach (var (key, text) in Punctuation) if (text == name) return key;
        return null;
    }

    public bool IsFunctionKey => Key is >= VirtualKey.F1 and <= VirtualKey.F12;
}

/// <summary>A command with a shortcut; <paramref name="Group"/> heads its section in Settings › Shortcuts.</summary>
internal sealed record ShortcutAction(string Id, string Name, Shortcut Default, string Group);

internal sealed class SettingsData
{
    public CloseBehavior OnClose { get; set; } = CloseBehavior.KeepTabs;
    /// <summary>Closing Drift takes a second click (or Alt+F4) soon after the first (Confirm.cs).</summary>
    public bool CloseTwice { get; set; } = true;
    /// <summary>Essentials load just after Drift starts, rather than when first opened (MainWindow.LoadEssentialsSoon).</summary>
    public bool LoadEssentialsAtStart { get; set; } = true;
    public StartupBehavior OnStartup { get; set; } = StartupBehavior.LastTab;
    public string StartupPage { get; set; } = "";
    /// <summary>Ad blocking, with uBlock Origin Lite (Extensions).</summary>
    public bool BlockAds { get; set; } = true;

    /// <summary>The previews hovering a pinned tab shows (Settings › General › Previews). A folder's is always on.</summary>
    public bool PreviewGmail { get; set; } = true;
    public bool PreviewGoogleCalendar { get; set; } = true;
    public bool PreviewOutlookMail { get; set; } = true;
    public bool PreviewOutlookCalendar { get; set; } = true;
    /// <summary>The card a minute before a meeting, with Join (GoogleCalendar.cs ShowMeetingNotice).</summary>
    public bool MeetingReminders { get; set; } = true;

    public bool Shows(PreviewKind kind) => kind switch
    {
        PreviewKind.Gmail => PreviewGmail,
        PreviewKind.GoogleCalendar => PreviewGoogleCalendar,
        PreviewKind.OutlookMail => PreviewOutlookMail,
        _ => PreviewOutlookCalendar,
    };

    public void Show(PreviewKind kind, bool on)
    {
        switch (kind)
        {
            case PreviewKind.Gmail: PreviewGmail = on; break;
            case PreviewKind.GoogleCalendar: PreviewGoogleCalendar = on; break;
            case PreviewKind.OutlookMail: PreviewOutlookMail = on; break;
            default: PreviewOutlookCalendar = on; break;
        }
    }

    /// <summary>Leaving a tab with a video playing floats it in its own window (Pip.cs).</summary>
    public bool AutoPictureInPicture { get; set; } = true;
    /// <summary>Sites (host, no www.) it's turned off for, from site settings' switch (SiteInfo.cs).</summary>
    public List<string> AutoPipOffSites { get; set; } = new();
    /// <summary>
    /// A link you open in a new tab (right-click › Open link in new tab, Ctrl+click, middle-click, a
    /// bookmark's Open in new tab) comes to the front; off, it opens behind (MainWindow.OpenLinkInNewTab).
    /// Links a page opens in a new tab itself always come to the front.
    /// </summary>
    public bool SwitchToNewTabs { get; set; }
    /// <summary>Ctrl+Tab goes by the tabs used last (TabSwitcher.cs); off, down the sidebar.</summary>
    public bool CtrlTabRecentOrder { get; set; } = true;
    /// <summary>
    /// Swiping back on a tab a link opened, from its first page (nowhere back to go), closes it and brings back the
    /// tab whose link opened it, as Safari and Arc do (Swipe.cs).
    /// </summary>
    public bool SwipeBackClosesOpened { get; set; }
    /// <summary>
    /// A split's pages side by side in one sidebar row, as they are on screen, instead of one under another
    /// (Split.cs LayOutSplitRow).
    /// </summary>
    public bool SplitPagesSideBySide { get; set; }
    /// <summary>
    /// Back, forward and the address in a bar on top of each page, as Dia's sidebar layout has them, instead of at the
    /// sidebar's top (PageBars.cs). The sidebar keeps its menu.
    /// </summary>
    public bool PageBars { get; set; }
    /// <summary>
    /// The Profile you're on named above its tabs, as Arc names its Spaces (Profiles.cs); hidden from its menu. Saved as
    /// "ShowSpaceHeader", as Profiles were once called.
    /// </summary>
    [JsonPropertyName("ShowSpaceHeader")]
    public bool ShowProfileHeader { get; set; } = true;
    /// <summary>Offer to save passwords, and fill them in (WebView2's password manager).</summary>
    public bool SavePasswords { get; set; } = true;
    /// <summary>Fill in addresses and other form data seen before.</summary>
    public bool Autofill { get; set; } = true;
    /// <summary>
    /// Sign in to Outlook, Office and other Microsoft sites with the Windows account (MicrosoftSignIn.cs).
    /// The web engine reads it as it starts, so a change applies after a restart.
    /// </summary>
    public bool MicrosoftSignIn { get; set; } = true;
    /// <summary>The first-run card about Microsoft sign-in has been answered.</summary>
    public bool MicrosoftSignInAsked { get; set; }
    /// <summary>The notice the first time a tab was signed in with the Windows account has been shown.</summary>
    public bool MicrosoftSignInNoticeShown { get; set; }
    /// <summary>
    /// The WebView2 runtime on which the GPU kept failing, so video decodes on the CPU (GpuFailures);
    /// a newer runtime tries the GPU again.
    /// </summary>
    public string? VideoOnCpuFor { get; set; }
    /// <summary>The installed uBlock Origin Lite, to find it again.</summary>
    public string? AdBlockExtensionId { get; set; }
    /// <summary>Tab in the command bar sends what's typed to AI (AskAiBar.cs); off, it takes the completion.</summary>
    public bool AskAiWithTab { get; set; } = true;
    /// <summary>Which is asked, if it's ready; the other if not.</summary>
    public AiProvider AskFirst { get; set; } = AiProvider.Claude;
    /// <summary>Claude Code's name for the model ("sonnet", "opus", "haiku").</summary>
    public string ClaudeModel { get; set; } = "sonnet";
    public string CodexModel { get; set; } = "gpt-6-luna";
    /// <summary>Where downloads are saved; empty, your Downloads folder.</summary>
    public string DownloadFolder { get; set; } = "";
    /// <summary>Finished downloads leave the list after this many days (DownloadArchive); 0 keeps them.</summary>
    public int KeepDownloadsDays { get; set; } = DownloadArchive.DefaultDays;
    /// <summary>The kinds of file the downloads peek leaves out (the Library button's right-click menu).</summary>
    public List<DownloadKind> PeekHides { get; set; } = new();
    /// <summary>Action id → shortcut, for the ones changed from their defaults.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new();
}

/// <summary>
/// Drift's settings, in %LOCALAPPDATA%\Drift\settings.json. Changes save straight away and raise
/// Changed, which the main window listens to (its shortcuts, for one, follow along).
/// </summary>
internal static class Settings
{
    public static readonly ShortcutAction[] Actions =
    {
        new("newtab", "New tab", new Shortcut(VirtualKey.T, true, false, false), "Tabs"),
        new("closetab", "Close tab", new Shortcut(VirtualKey.W, true, false, false), "Tabs"),
        new("reopen", "Reopen closed tab", new Shortcut(VirtualKey.T, true, true, false), "Tabs"),
        new("folder", "New tab group", new Shortcut(VirtualKey.N, true, false, true), "Tabs"),
        new("nexttab", "Next tab", new Shortcut(VirtualKey.Tab, true, false, false), "Tabs"),
        new("prevtab", "Previous tab", new Shortcut(VirtualKey.Tab, true, true, false), "Tabs"),
        new("address", "Edit address", new Shortcut(VirtualKey.L, true, false, false), "Page"),
        new("copyurl", "Copy link", new Shortcut(VirtualKey.C, true, true, false), "Page"),
        new("bookmark", "Bookmark page", new Shortcut(VirtualKey.D, true, false, false), "Page"),
        new("downloads", "Downloads", new Shortcut(VirtualKey.J, true, false, false), "Library"),
        new("history", "History", new Shortcut(VirtualKey.H, true, false, false), "Library"),
        new("bookmarks", "Bookmarks", new Shortcut(VirtualKey.O, true, true, false), "Library"),
        new("private", "New private window", new Shortcut(VirtualKey.N, true, true, false), "Window"),
        new("sidebar", "Show or hide sidebar", new Shortcut(VirtualKey.S, true, false, false), "Window"),
        new("settings", "Settings", new Shortcut((VirtualKey)188, true, false, false), "Window"),
    };

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Drift", "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static SettingsData Current { get; private set; } = Load();

    public static event Action? Changed;

    /// <summary>The keys for an action: its default, the ones it was given, or none (removed: saved as "").</summary>
    public static Shortcut? ShortcutFor(ShortcutAction action)
    {
        if (!Current.Shortcuts.TryGetValue(action.Id, out var text)) return action.Default;
        if (text.Length == 0) return null;
        return Shortcut.Parse(text) ?? action.Default;
    }

    /// <summary>The keys an action's shortcut shows as ("Ctrl", "T"); none for one that's been removed.</summary>
    public static string[] KeysFor(string id) => ShortcutFor(Actions.First(a => a.Id == id))?.Parts().ToArray() ?? [];

    public static ShortcutAction? ActionFor(Shortcut shortcut) => Actions.FirstOrDefault(a => ShortcutFor(a) == shortcut);

    public static void Update(Action<SettingsData> change)
    {
        change(Current);
        Save();
        Changed?.Invoke();
    }

    /// <summary>An action's keys from now on; null, it has none.</summary>
    public static void SetShortcut(ShortcutAction action, Shortcut? shortcut) => Update(s =>
    {
        if (shortcut == action.Default) s.Shortcuts.Remove(action.Id);
        else s.Shortcuts[action.Id] = shortcut?.ToString() ?? "";
    });

    private static SettingsData Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch
        {
            // A damaged file: back to the defaults.
        }
        return new();
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
        }
        catch { }
    }
}
