using System;
using System.Collections.Generic;
using System.Linq;
using Drift.Models;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Drift;

/// <summary>
/// Back, forward and the address on top of each page, as Dia's sidebar layout has them (Settings › General): a bar
/// (Views/PageBarView.xaml) at the top of each page's card, a split's pages each with their own. The bar takes the page's
/// own colour, which the page reports as it draws and scrolls (PageColorScript), a sticky header's included, or, where
/// the page draws its top rather than colouring it, read off the screen (ScreenPixels), and the
/// theme and greys that read over it (Core/PageBar.cs). The sidebar keeps only its menu at its top. The first page's bar
/// has the sidebar toggle; the last page's, the window buttons, which then don't slide down from the top edge
/// (CaptionBar.cs). Pressing anything on a split page's bar makes that page the one you're on first, as clicking into it
/// does, so the address, Back and site settings are always the page's own.
/// </summary>
public sealed partial class MainWindow
{
    private PageBarView[] _pageBars = [];
    // Peek's own bar, in its card (Dia's Peek has one), with its buttons at the end; its page's colour, and loading.
    private PageBarView? _peekBar;
    private uint? _peekColor;
    private bool _peekLoading;
    private const int PeekPane = -1;
    // Which layout the window has now, so Settings changing something else doesn't lay it out again.
    private bool _pageBarsApplied;
    // The bar site settings was opened from, which keeps its buttons showing while it's open.
    private PageBarView? _siteInfoBar;

    private static bool PageBarsShown => Settings.Current.PageBars;

    /// <summary>How far the page sits in from the window's edges: 4 with the bars, as Dia's page all but fills its window; else 8.</summary>
    private static double PageInset => PageBarsShown ? 4 : 8;

    /// <summary>Windows rounds the window's corners by 8.</summary>
    private const double WindowCorner = 8;

    /// <summary>
    /// A page's card's corner radius: 6, or with the bars the window's corner less the inset (4), so a card's corner
    /// that sits in the window's runs parallel to it ("the corner radii are not concentric", 2026-12-07). Peek's card,
    /// floating over the page, keeps 6.
    /// </summary>
    private static double PageCorner => PageBarsShown ? WindowCorner - PageInset : 6;

    /// <summary>The page's margin in the window, beside the sidebar or (hidden) on its own.</summary>
    private void ApplyPageInset()
    {
        var inset = PageInset;
        PageArea.Margin = _sidebarHidden ? new Thickness(inset) : new Thickness(0, inset, inset, inset);
    }

    /// <summary>One bar for each place a page can be (Split.cs's panes), each in its card when they're shown.</summary>
    private void SetUpPageBars()
    {
        _pageBars = _panes.Select((_, i) => new PageBarView { Owner = this, Pane = i }).ToArray();
        _peekBar = new PageBarView { Owner = this, Pane = PeekPane };
        // Only its words and buttons: it isn't a tab, so its address opens nothing.
        _peekBar.Address.IsHitTestVisible = false;
        // The address moving moves what's left of the row to drag by.
        foreach (var bar in _pageBars.Append(_peekBar!))
            bar.Lane.Placed += (_, _) => DispatcherQueue.TryEnqueue(UpdateDragRegions);
        // Maximize turns to Restore and back.
        AppWindow.Changed += (_, change) =>
        {
            if (change.DidPresenterChange || change.DidSizeChange) ShowPageBars();
        };
        // Another window may have covered a page's drawn top meanwhile (PageColor read off the screen).
        Activated += (_, e) => { if (e.WindowActivationState != WindowActivationState.Deactivated) RereadShownTops(); };
        // The page's own colour stays; a page with none takes the card's, which follows light and dark mode.
        Root.ActualThemeChanged += (_, _) => ShowPageBars();
        ApplyPageBarLayout();
    }

    /// <summary>The bars in their cards and the sidebar's top row down to its menu, or both as they were.</summary>
    private void ApplyPageBarLayout()
    {
        var shown = PageBarsShown;
        _pageBarsApplied = shown;
        for (var i = 0; i < _panes.Length && i < _pageBars.Length; i++)
            _panes[i].Card.Bar = shown ? _pageBars[i] : null;
        var sidebarRow = shown ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in new[] { Toolbar.SidebarToggleButton, Toolbar.BackButton, Toolbar.ForwardButton, Toolbar.ReloadButton })
            button.Visibility = sidebarRow;
        AddressBar.Visibility = sidebarRow;
        // The top row's right end, which the address no longer takes, is the account's (Account.cs).
        ShowAccount();
        ApplyPageInset();
        // The menu on the line of the bar's buttons: the bar 40 high from the page's top (the inset down), the row 32
        // from the sidebar's (6 down). Below it, the room the address's margins gave the Essentials in the sidebar layout.
        Toolbar.Margin = new Thickness(0, shown ? PageInset + 20 - 6 - 16 : 0, 0, shown ? 10 : 0);
        // The gap above the page is too narrow for a split page's dots to hang in, so they sit on the bar's top; the
        // loading bar stays in the gap, centred in it.
        foreach (var pane in _panes) pane.Handle.Margin = new Thickness(0, shown ? -4 : -12, 0, 0);
        LoadingBar.Margin = new Thickness(0, shown ? -4 : -6, 0, 0);
        // Peek: its bar, or the round buttons beside it; its page's top corners square under the bar.
        PeekCard.Bar = shown ? _peekBar : null;
        PeekControls.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        var peekCorners = shown ? new CornerRadius(0, 0, 5, 5) : new CornerRadius(5);
        PeekCardTint.CornerRadius = PeekCover.CornerRadius = PeekStill.CornerRadius = peekCorners;
        // The cards' corners, and inside their border the bars' top corners: a square bar would paint over the card's.
        var corner = PageCorner;
        foreach (var pane in _panes) pane.Card.Face.CornerRadius = pane.Card.Caster.CornerRadius = new CornerRadius(corner);
        foreach (var bar in _pageBars)
        {
            bar.Row.CornerRadius = new CornerRadius(corner - 1, corner - 1, 0, 0);
            bar.WindowButtons.EndCorner = new CornerRadius(0, corner - 1, 0, 0);
        }
        if (_peekBar is not null) _peekBar.Row.CornerRadius = new CornerRadius(5, 5, 0, 0);
        ReshapePageClips();
        ShowPageBars();
        UpdateDragRegions();
    }

    /// <summary>The tab whose page is in the <paramref name="pane"/>th place: a split's, or the tab in front.</summary>
    private BrowserTab? PageTabAt(int pane) =>
        pane < 0 ? null : _shownSplit is { } split ? (pane < split.Count ? split.Pages[pane] : null) : pane == 0 ? _active : null;

    /// <summary>A shown page's bar, when something of its own changes (its title, loading) but it isn't the one you're on.</summary>
    private void ShowPageBarOf(BrowserTab tab)
    {
        if (PageBarsShown && (tab == _active || _shownPages.Contains(tab))) ShowPageBars();
    }

    /// <summary>Every shown page's bar, from its own tab.</summary>
    private void ShowPageBars()
    {
        if (!PageBarsShown || _pageBars.Length == 0) return;
        var count = Math.Min(_shownSplit?.Count ?? 1, _pageBars.Length);
        var maximized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
        for (var i = 0; i < count; i++)
            ShowPageBar(_pageBars[i], PageTabAt(i), first: i == 0, last: i == count - 1, maximized);
        // What's left of each row to drag by moves with the address's length and the window buttons.
        DispatcherQueue.TryEnqueue(UpdateDragRegions);
    }

    private void ShowPageBar(PageBarView bar, BrowserTab? tab, bool first, bool last, bool maximized)
    {
        var core = tab?.Crash == TabCrash.None ? tab.View.CoreWebView2 : null;

        bar.SidebarToggleButton.Visibility = first ? Visibility.Visible : Visibility.Collapsed;
        bar.WindowButtons.Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        if (last) bar.WindowButtons.ShowMaximized(maximized);

        var security = SecurityOf(tab?.Crash == TabCrash.None && Uri.TryCreate(tab.Url, UriKind.Absolute, out var uri) ? uri : null, tab);
        FillPageBar(bar, core, core?.Source ?? tab?.Url, tab?.Title, tab?.Load.IsLoading == true, tab?.PageColor, tab?.ShownZoom ?? 1, security);
        bar.PrivateBadge.Visibility = _private ? Visibility.Visible : Visibility.Collapsed;
        bar.CaptureButton.Visibility = !_private && core is not null && CanCapture(tab!.Url) ? Visibility.Visible : Visibility.Collapsed;
        ShowPageBarTools(bar);
        bar.Lane.InvalidateMeasure();
    }

    /// <summary>Capture on a page's bar: that page, brought forward.</summary>
    internal void PageBarCapture_Click(object sender, RoutedEventArgs e)
    {
        if (BringForward(sender) is not null) _ = CaptureAsync();
    }

    /// <summary>Peek's bar, from its page: as a page's, with its own buttons at the end instead of the window's.</summary>
    private void ShowPeekBar()
    {
        if (!PageBarsShown || _peekBar is not { } bar) return;
        var core = _peekView?.CoreWebView2;
        bar.SidebarToggleButton.Visibility = Visibility.Collapsed;
        bar.WindowButtons.Visibility = Visibility.Collapsed;
        bar.PeekButtons.Visibility = Visibility.Visible;
        bar.PeekSplitButton.Visibility = CanSplitWithPeek(_peekOwner) ? Visibility.Visible : Visibility.Collapsed;
        var url = core?.Source is { Length: > 0 } source ? source : _peekPending?.AbsoluteUri;
        var security = SecurityOf(Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null);
        var title = core?.DocumentTitle is { Length: > 0 } t ? t : null;
        FillPageBar(bar, core, url, title, _peekLoading, _peekColor, _peekZoom, security);
        // Private shows on the page's own bar; copy link and site settings are a tab's.
        bar.PrivateBadge.Visibility = Visibility.Collapsed;
        bar.CaptureButton.Visibility = Visibility.Collapsed;
        bar.HasSite = false;
        ShowPageBarTools(bar);
        bar.Lane.InvalidateMeasure();
    }

    /// <summary>What a page's bar and Peek's share: Back and Forward, reload or stop, the colours, the address, zoom.</summary>
    private void FillPageBar(PageBarView bar, Microsoft.Web.WebView2.Core.CoreWebView2? core, string? url, string? pageTitle,
        bool loading, uint? color, double zoom, SiteSecurity security)
    {
        bar.BackButton.IsEnabled = core?.CanGoBack ?? false;
        bar.ForwardButton.IsEnabled = core?.CanGoForward ?? false;
        bar.ReloadButton.IsEnabled = core is not null;
        bar.ReloadGlyph.Glyph = loading ? StopGlyphText : ReloadGlyphText;
        var reload = loading ? "Stop loading" : "Reload";
        ToolTipService.SetToolTip(bar.ReloadButton, reload);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar.ReloadButton, reload);

        // Its colours: the page's, or till the page says, black in dark mode and white in light.
        var page = color ?? DefaultBarColor();
        var inks = PageBar.InksFor(page);
        bar.RequestedTheme = inks.Dark ? ElementTheme.Dark : ElementTheme.Light;
        // At once, never faded: it changes as often as the page scrolls past a header, and the page under it changes at
        // once, so a fade would show as a seam between the two.
        bar.Fill.Color = ColorOf(page);
        bar.TextBrush.Color = ColorOf(inks.Text);
        bar.SecondaryBrush.Color = ColorOf(inks.Secondary);
        bar.IconBrush.Color = ColorOf(inks.Icon);

        // "site / title", as Dia has it; anything else as the sidebar's pill would show it. The whole URL shows only in
        // the command bar, once the address is clicked, as Arc has it (a tooltip with it, then the URL in the bar's place
        // on hover, were tried 2026-12-07).
        var (site, title) = PageBar.Address(url, pageTitle);
        // An Easel (Easels.cs): its name alone, as its tab shows it.
        if (EaselStore.IdOf(url) is not null) (site, title) = (string.IsNullOrWhiteSpace(pageTitle) ? "Untitled" : pageTitle, null);
        if (site is not null)
        {
            bar.SiteRun.Text = site;
            bar.SiteRun.Foreground = bar.TextBrush;
            bar.TitleRun.Text = title is null ? "" : " / " + title;
        }
        else
        {
            var shown = DisplayUrl(url);
            bar.SiteRun.Text = shown.Length > 0 ? shown : "Search or Enter URL";
            bar.SiteRun.Foreground = shown.Length > 0 ? bar.TextBrush : bar.SecondaryBrush;
            bar.TitleRun.Text = "";
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar.Address, site ?? "Address");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(bar.Address, url is { Length: > 0 } && url != "about:blank" ? url : "");

        // A warning before it, for a site that isn't secure; nothing for one that is, as Dia has it.
        var warn = security is SiteSecurity.NotSecure or SiteSecurity.BadCertificate;
        bar.WarningButton.Visibility = warn ? Visibility.Visible : Visibility.Collapsed;
        if (warn)
        {
            var tip = SecurityText(security) ?? "Site settings";
            ToolTipService.SetToolTip(bar.WarningButton, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar.WarningButton, tip + ", site settings");
        }
        bar.HasSite = security != SiteSecurity.None;

        bar.ZoomChip.Visibility = PageZoom.IsZoomed(zoom) ? Visibility.Visible : Visibility.Collapsed;
        if (!PageZoom.IsZoomed(zoom)) ShowZoomChipReset(bar.ZoomChip, false); // gone under the pointer, it gets no exit
        if (PageZoom.IsZoomed(zoom))
        {
            var label = PageZoom.Label(zoom);
            bar.ZoomText.Text = label;
            ToolTipService.SetToolTip(bar.ZoomChip, "Reset zoom to 100%");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar.ZoomChip, $"Zoom {label}, reset to 100%");
        }
    }

    /// <summary>
    /// Copy link and site settings, either side of the address: for a site, while the pointer's on the bar or its site
    /// settings are open. Hidden, they keep their place (a site's page) so the address doesn't move as they come and go.
    /// </summary>
    private void ShowPageBarTools(PageBarView bar)
    {
        var shows = bar.HasSite && (bar.Hovered || (_siteInfoOpen && _siteInfoBar == bar));
        foreach (var button in new[] { bar.CopyLinkButton, bar.SiteSettingsButton })
        {
            button.Visibility = bar.HasSite ? Visibility.Visible : Visibility.Collapsed;
            button.Opacity = shows ? 1 : 0;
            button.IsHitTestVisible = button.IsTabStop = shows;
        }
    }

    /// <summary>The card's own colour (DriftPageBrush), for a page that hasn't said what its is.</summary>
    private uint DefaultBarColor() => Root.ActualTheme == ElementTheme.Dark ? 0x000000u : 0xFFFFFFu;

    private static Windows.UI.Color ColorOf(uint rgb) =>
        Windows.UI.Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Peek's page says what colour its top is.</summary>
    private void OnPeekColor(string css, bool unsure)
    {
        if (_peekView is not { } view) return;
        if (TopFromPage(_peekTop, css, unsure) is { } rgb) SetPeekColor(rgb);
        if (unsure) AskTopRead(_peekTop, view, () => _peekZoom, () => _peekLoading, () => PeekLayer.Visibility == Visibility.Visible, SetPeekColor);
    }

    private void SetPeekColor(uint rgb)
    {
        if (rgb == _peekColor) return;
        _peekColor = rgb;
        ShowPeekBar();
    }

    /// <summary>The page says what colour its top is (PageColorScript), or, unsure, what it guesses.</summary>
    private void OnPageColor(BrowserTab tab, string css, bool unsure)
    {
        var top = _topReads.GetOrCreateValue(tab);
        if (TopFromPage(top, css, unsure) is { } rgb) SetPageColor(tab, rgb);
        if (unsure)
            AskTopRead(top, tab.View, () => tab.Zoom, () => tab.Load.IsLoading,
                () => PageBarsShown && PeekLayer.Visibility != Visibility.Visible && (tab == _active || _shownPages.Contains(tab)),
                rgb => SetPageColor(tab, rgb));
    }

    private void SetPageColor(BrowserTab tab, uint rgb)
    {
        if (rgb == tab.PageColor) return;
        tab.PageColor = rgb;
        ShowPageBarOf(tab);
    }

    // ── A page's top read off the screen ──
    // When the page can't say its top's colour (it's drawn: a gradient, a picture, a canvas, a frame, a filter), Drift
    // reads the pixels just under the bar (below where a loading bar draws, while it loads), across the middle third
    // (PageColor.AlongTop: one colour or a smooth gradient's; a photo gives none, and the bar keeps the page's own
    // guess), off the screen (ScreenPixels, off the UI thread). One read at a time per page; asks meanwhile make one more
    // read after it, and one more 40ms after the last ask, so the bar ends on the frame the page settled on. Only when
    // Drift's own window is what's on screen there: covered or minimised, the bar keeps its colour till it isn't (looked
    // at each second, and at once when Drift comes to the front).

    /// <summary>A page's screen reading: whether its colour is from the screen, and the read under way.</summary>
    private sealed class TopRead
    {
        public bool Unsure, FromScreen, Busy, Again;
        // The page's own guess, which the bar keeps when the screen shows a photo.
        public uint? Guess;
        // A read started before the page became sure again (or for an older ask) is dropped.
        public int Generation;
        public Microsoft.UI.Dispatching.DispatcherQueueTimer? Settle, Retry;
        public Action? SettledRead;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BrowserTab, TopRead> _topReads = new();
    private readonly TopRead _peekTop = new();

    // As the script's: a loading bar is under 8px tall. The rows read are the 4 just under the bar, or, while the page
    // loads, the 4 below where its loading bar would be. 9 down only, the read met Outlook's search box's grey edge.
    private const double LoadingBarHeight = 8;
    private const double TopRows = 4;

    /// <summary>The colour the page's message gives, if the bar should take it: a sure colour always; a guess only till the screen's been read.</summary>
    private static uint? TopFromPage(TopRead top, string css, bool unsure)
    {
        if (!unsure)
        {
            top.Unsure = top.FromScreen = false;
            top.Generation++;
            top.Settle?.Stop();
            top.Retry?.Stop();
        }
        else
        {
            top.Unsure = true;
            top.Guess = PageBar.ParseCssColor(css);
        }
        return unsure && top.FromScreen ? null : PageBar.ParseCssColor(css);
    }

    private void AskTopRead(TopRead top, WebView2 view, Func<double> zoom, Func<bool> loading, Func<bool> shown, Action<uint> apply)
    {
        ReadTop(top, view, zoom, loading, shown, apply);
        top.SettledRead = () => { if (top.Unsure) ReadTop(top, view, zoom, loading, shown, apply); };
        if (top.Settle is null)
        {
            top.Settle = DispatcherQueue.CreateTimer();
            top.Settle.Interval = TimeSpan.FromMilliseconds(40);
            top.Settle.IsRepeating = false;
            top.Settle.Tick += (_, _) => top.SettledRead?.Invoke();
        }
        top.Settle.Stop();
        top.Settle.Start();
    }

    /// <summary>
    /// Another window over the page's top (or Drift minimised): tried again in a second, till it's Drift's own pixels
    /// there, as the page asks again only when it changes. Just the window check each time, no read.
    /// </summary>
    private void RetryTopRead(TopRead top)
    {
        if (top.Retry is null)
        {
            top.Retry = DispatcherQueue.CreateTimer();
            top.Retry.Interval = TimeSpan.FromSeconds(1);
            top.Retry.IsRepeating = false;
            top.Retry.Tick += (_, _) => top.SettledRead?.Invoke();
        }
        if (!top.Retry.IsRunning) top.Retry.Start();
    }

    /// <summary>Drift brought to the front: each shown page whose top is drawn is read again at once.</summary>
    private void RereadShownTops()
    {
        foreach (var tab in _shownPages.Append(_active))
            if (tab is not null && _topReads.TryGetValue(tab, out var top) && top.Unsure) top.SettledRead?.Invoke();
        if (_peekTop.Unsure) _peekTop.SettledRead?.Invoke();
    }

    /// <summary>A new page in Peek: what was read for the last one is dropped.</summary>
    private void ForgetPeekTop()
    {
        _peekTop.Unsure = _peekTop.FromScreen = false;
        _peekTop.Generation++;
        _peekTop.Settle?.Stop();
        _peekTop.Retry?.Stop();
    }

    private void ReadTop(TopRead top, WebView2 view, Func<double> zoom, Func<bool> loading, Func<bool> shown, Action<uint> apply)
    {
        if (top.Busy)
        {
            top.Again = true;
            return;
        }
        if (!shown() || view.XamlRoot is not { } root || view.ActualWidth < 30 || view.ActualHeight < 30) return;
        var scale = root.RasterizationScale;
        Point origin;
        try { origin = view.TransformToVisual(null).TransformPoint(default); }
        catch { return; }
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var start = new NativePoint
        {
            X = (int)Math.Round((origin.X + view.ActualWidth / 3) * scale),
            Y = (int)Math.Round((origin.Y + (loading() ? LoadingBarHeight + 1 : 1) * zoom()) * scale),
        };
        var height = Math.Max(1, (int)Math.Round(TopRows * zoom() * scale));
        if (!ClientToScreen(hwnd, ref start)) return;
        var width = (int)Math.Round(view.ActualWidth / 3 * scale);
        foreach (var x in new[] { start.X, start.X + width / 2, start.X + width - 1 })
        {
            var under = WindowFromPoint(new NativePoint { X = x, Y = start.Y });
            if (under == IntPtr.Zero || GetAncestor(under, GetAncestorRoot) != hwnd)
            {
                RetryTopRead(top);
                return;
            }
        }
        top.Busy = true;
        var generation = top.Generation;
        _ = System.Threading.Tasks.Task.Run(() => ScreenPixels.Block(start.X, start.Y, width, height)).ContinueWith(read =>
            DispatcherQueue.TryEnqueue(() =>
            {
                top.Busy = false;
                if (generation == top.Generation && top.Unsure && read.IsCompletedSuccessfully && read.Result is { } pixels)
                {
                    if (PageColor.AlongTop(pixels, width) is { } rgb)
                    {
                        top.FromScreen = true;
                        apply(rgb);
                    }
                    // A photo: the page's own guess, which holds still.
                    else if (top.FromScreen)
                    {
                        top.FromScreen = false;
                        if (top.Guess is { } guess) apply(guess);
                    }
                }
                if (top.Again)
                {
                    top.Again = false;
                    if (top.Unsure) ReadTop(top, view, zoom, loading, shown, apply);
                }
            }));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);

    /// <summary>
    /// The parts of each shown bar the window drags by: either side of the address, from the buttons before it, and to
    /// the tools or window buttons after it (or the bar's end). Empty without the bars.
    /// </summary>
    private IEnumerable<Rect> PageBarDragAreas()
    {
        // Not under Peek's card, whose bar is all buttons and words; the page behind it is shrunk away meanwhile.
        if (!PageBarsShown || _pageBars.Length == 0 || PeekLayer.Visibility == Visibility.Visible) yield break;
        var count = Math.Min(_shownSplit?.Count ?? 1, _pageBars.Length);
        for (var i = 0; i < count; i++)
        {
            var bar = _pageBars[i];
            if (bar.XamlRoot is null || bar.ActualWidth <= 0) continue;
            var row = BoundsOf(bar.Row);
            var address = BoundsOf(bar.AddressGroup);
            // Before it: from the reload button.
            var reload = BoundsOf(bar.ReloadButton).Right;
            if (address.Left > reload) yield return new Rect(reload, row.Top, address.Left - reload, row.Height);
            // After it: to the tools at the end (or the window buttons, or the row's end, with no tools showing).
            var start = address.Right;
            var end = bar.WindowButtons.Visibility == Visibility.Visible ? BoundsOf(bar.WindowButtons).Left : row.Right;
            if (bar.Tools.ActualWidth > 0) end = Math.Min(end, BoundsOf(bar.Tools).Left);
            if (end > start) yield return new Rect(start, row.Top, end - start, row.Height);
        }
    }

    // ── What's done in a bar ──

    /// <summary>The bar something's in: walking up from a button, or from a menu to what it was opened on.</summary>
    private static PageBarView? BarOf(object? sender)
    {
        var at = sender is FlyoutBase { Target: { } target } ? target : sender as DependencyObject;
        while (at is not null and not PageBarView) at = VisualTreeHelper.GetParent(at);
        return at as PageBarView;
    }

    /// <summary>The bar's page, made the one you're on, for what's done in its bar to act on it.</summary>
    private BrowserTab? BringForward(object? sender)
    {
        if (BarOf(sender) is not { } bar || PageTabAt(bar.Pane) is not { } tab) return null;
        if (tab != _active) Activate(tab);
        return tab;
    }

    /// <summary>The bar is Peek's.</summary>
    private static bool OnPeekBar(object? sender) => BarOf(sender) is { Pane: PeekPane };

    internal void PageBarBack_Click(object sender, RoutedEventArgs e)
    {
        if (OnPeekBar(sender))
        {
            if (_peekView?.CoreWebView2 is { CanGoBack: true } peek) peek.GoBack();
            return;
        }
        if (BringForward(sender) is not null) Back_Click(sender, e);
    }

    internal void PageBarForward_Click(object sender, RoutedEventArgs e)
    {
        if (OnPeekBar(sender))
        {
            if (_peekView?.CoreWebView2 is { CanGoForward: true } peek) peek.GoForward();
            return;
        }
        if (BringForward(sender) is not null) Forward_Click(sender, e);
    }

    internal void PageBarReload_Click(object sender, RoutedEventArgs e)
    {
        if (OnPeekBar(sender))
        {
            if (_peekView?.CoreWebView2 is not { } peek) return;
            if (_peekLoading) peek.Stop();
            else peek.Reload();
            return;
        }
        if (BringForward(sender) is not null) Reload_Click(sender, e);
    }

    // Peek's history isn't a tab's, so its Back and Forward have no list to hold open.
    internal void PageBarBack_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (OnPeekBar(sender))
        {
            e.Handled = true;
            return;
        }
        BringForward(sender);
        Back_ContextRequested(sender, e);
    }

    internal void PageBarForward_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (OnPeekBar(sender))
        {
            e.Handled = true;
            return;
        }
        BringForward(sender);
        Forward_ContextRequested(sender, e);
    }

    /// <summary>The command bar on the page's address, as the sidebar's pill opens it; on a new tab, with no page.</summary>
    internal void PageBarAddress_Click(object sender, RoutedEventArgs e)
    {
        BringForward(sender);
        AddressPill_Click(sender, e);
    }

    internal void PageBarAddressMenu_Opening(object? sender, object e)
    {
        BringForward(sender);
        var page = _active?.View.CoreWebView2?.Source;
        var has = !string.IsNullOrEmpty(page) && page != "about:blank";
        if (sender is MenuFlyout menu)
            foreach (var item in menu.Items) item.IsEnabled = has;
    }

    internal void PageBarZoom_Click(object sender, RoutedEventArgs e)
    {
        if (OnPeekBar(sender)) return;
        if (BringForward(sender) is not null) ResetZoom();
    }

    /// <summary>The page's address to the clipboard; the button shows a tick for a moment, as the pill's does.</summary>
    internal void PageBarCopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (BarOf(sender) is not { } bar || BringForward(sender) is null || !CopyCurrentLink()) return;
        bar.CopyLinkGlyph.Glyph = CopiedGlyph;
        ToolTipService.SetToolTip(bar.CopyLinkButton, "Copied");
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1.5);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            bar.CopyLinkGlyph.Glyph = LinkGlyph;
            ToolTipService.SetToolTip(bar.CopyLinkButton, "Copy link");
        };
        timer.Start();
    }

    /// <summary>Site settings, the sidebar pill's own popover, its tail on the button pressed, as Arc's is.</summary>
    internal void PageBarSiteSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button || BarOf(sender) is not { } bar || BringForward(sender) is null) return;
        _siteInfoBar = bar;
        OpenSiteInfo(button);
    }

    /// <summary>
    /// Which bar the pointer's on, from where it is (CaptionWatch_Tick, every 25ms): over the part of a bar that drags the
    /// window, the bar gets no pointer events, and its tools showing and hiding moved that part under the pointer and back,
    /// so they flickered (2026-12-07). The page's own bars only; Peek's has no tools.
    /// </summary>
    private void PageBarsPointerAt(Point? pointer)
    {
        if (!PageBarsShown || _pageBars.Length == 0) return;
        var count = Math.Min(_shownSplit?.Count ?? 1, _pageBars.Length);
        for (var i = 0; i < _pageBars.Length; i++)
        {
            var bar = _pageBars[i];
            var on = false;
            if (i < count && pointer is { } p && bar.XamlRoot is not null && bar.ActualWidth > 0 && PeekLayer.Visibility != Visibility.Visible)
            {
                var row = BoundsOf(bar.Row);
                on = p.X >= row.Left && p.X < row.Right && p.Y >= row.Top && p.Y < row.Bottom;
            }
            if (on == bar.Hovered) continue;
            bar.Hovered = on;
            ShowPageBarTools(bar);
        }
    }

    /// <summary>
    /// Reports the colour along the page's top to the bar over it: what's drawn at the top edge's middle (a sticky
    /// header's, once it's stuck there), else the page's own background: from its first paint, then whenever anything
    /// could have changed it (the page changing, scrolling, resizing, an app's own navigation, coming back from the
    /// back/forward cache), at most once a frame, and once a second while it's seen. Sent only when it changes, and
    /// changes coming fast are held back till they settle (look). Until 2026-12-07 it looked only for 4 seconds after loading and on scrolling,
    /// so a page that changed its colour later kept the old one till scrolled ("sometimes requires me to scroll first").
    /// </summary>
    private static string PageColorScript() => """
        (() => {
          // Any CSS colour (rgb, hex, oklch, lab, color()…) painted on a pixel, over another if given, and read back:
          // [r, g, b, a]; null if it isn't one.
          const pixel = document.createElement('canvas');
          pixel.width = pixel.height = 1;
          const paint = pixel.getContext('2d', { willReadFrequently: true });
          const painted = (c, under) => {
            if (!c || c === 'transparent' || !paint) return null;
            paint.fillStyle = '#010203';
            paint.fillStyle = c;
            if (paint.fillStyle === '#010203' && !/^#010203$/i.test(c)) return null;
            paint.clearRect(0, 0, 1, 1);
            if (under) {
              paint.fillStyle = under;
              paint.fillRect(0, 0, 1, 1);
              paint.fillStyle = c;
            }
            paint.fillRect(0, 0, 1, 1);
            return paint.getImageData(0, 0, 1, 1).data;
          };
          const rgb = (d) => 'rgb(' + d[0] + ', ' + d[1] + ', ' + d[2] + ')';
          // A colour as rgb, null unless it's all but opaque (0.9).
          const solid = (c) => {
            const d = painted(c);
            return d && d[3] >= 230 ? rgb(d) : null;
          };
          // The page's own background, under everything; with none, black in dark mode and white in light ("it should
          // be black by default in dark mode and whtie by default in light mode", 2026-12-08).
          const pageColour = () => {
            for (const el of [document.body, document.documentElement]) {
              const c = el && solid(getComputedStyle(el).backgroundColor);
              if (c) return c;
            }
            return matchMedia('(prefers-color-scheme: dark)').matches ? 'rgb(0, 0, 0)' : 'rgb(255, 255, 255)';
          };
          // Everything stacked at the point, top first, not just the top one and what it's in: a see-through overlay
          // there (GitHub's loading bar, fixed across the top) isn't inside the header under it ("the web page doesn't
          // always report its theme color", 2026-12-07). Each with the layers it draws over its own background: a
          // ::before or ::after covering it, as X's header has its white, which elementsFromPoint never returns (missed,
          // the bar took the colour of each video going by under the header: "scrolling x i see the page bar switching
          // black and white", 2026-12-07). A frosted one (half opaque or more) is the colour over the page's background,
          // never over what scrolls under it. A strip under 8px tall (a loading bar, GitHub's blue one or YouTube's red
          // one, growing across the top as a page loads) is looked past: the bar took its colour while it showed ("the
          // loading bar under a pagebar will make the page bar accept the loading bar's color", 2026-12-07).
          const thin = 8;
          const layers = (el) => {
            const box = el.getBoundingClientRect();
            if (box.height < thin) return [];
            const own = getComputedStyle(el);
            const covering = ['::after', '::before'].map(p => getComputedStyle(el, p)).filter(p => p.content !== 'none'
              && (p.position === 'absolute' || p.position === 'fixed') && !(parseFloat(p.width) < box.width / 2)
              && !(parseFloat(p.height) < thin));
            return [...covering, own];
          };
          // The page's CSS colour comes first ("if the page's css reports a background color we should use that first
          // (not something we've calculated)", 2026-12-08): pictures and videos scrolling past under the top are
          // content, looked through to the colour behind them, as words are (devouringdetails.com's videos turned the bar
          // black and its pictures orange). Only where the page's surface itself is drawn is the colour unsure: a
          // canvas, picture, frame, PDF viewer or background image across a third of the page or more, on a page that
          // doesn't scroll and in nothing in it that does (an app: Figma's WebGL canvas, Outlook's theme), or fixed in
          // place over one. Its CSS colour
          // is then one nobody sees ("why?", Outlook's blue under its theme; "see figma", black under its canvas,
          // 2026-12-07): it's a first guess, and Drift reads the pixels off the screen (ScreenPixels). So is a colour
          // a filter changes (inverted, hue-turned: a dark mode made by filter) or that blends with what's under it.
          const drawnTags = /^(canvas|img|svg|iframe|embed|object)$/;
          const recolours = (s) => /invert|hue-rotate|sepia|grayscale|saturate|brightness|contrast/.test(s.filter)
            || s.mixBlendMode !== 'normal';
          const filtered = (el) => {
            for (let e = el; e; e = e.parentElement) if (recolours(getComputedStyle(e))) return true;
            return false;
          };
          // Fixed in place, itself or by what it's in.
          const pinned = (el) => {
            for (let e = el; e; e = e.parentElement) if (getComputedStyle(e).position === 'fixed') return true;
            return false;
          };
          // In something that scrolls, inside the page: content going by, as on a page that scrolls itself. Apps scroll
          // their content in a box of their own, the page staying put (Gemini's chat: an answer's picture passing under
          // the top was read off the screen and turned the bar white over its dark page, "whyyy", 2026-12-08).
          const scrolled = (el, seen) => {
            for (let e = el.parentElement; e && e !== document.body && e !== document.documentElement; e = e.parentElement) {
              if (seen.has(e)) return seen.get(e);
              const y = getComputedStyle(e).overflowY;
              if ((y === 'auto' || y === 'scroll') && e.scrollHeight > e.clientHeight + 1) { seen.set(e, true); return true; }
            }
            return false;
          };
          // The bar runs the page's whole width, so its colour is only ever taken from something that does too (90% of
          // it or more): a header, a full-width section, the page. A button, a card or a centred column passing under the
          // top is looked through ("shouldnt be orange": devouringdetails.com's Register Now, 2026-12-08).
          const across = 0.9;
          // [colour, unsure].
          const colourAt = (x) => {
            const scroller = document.scrollingElement || document.documentElement;
            const app = scroller.scrollHeight <= innerHeight + 1;
            const pageWidth = document.documentElement.clientWidth || innerWidth;
            let unsure = false;
            const seen = new Map();
            for (const el of document.elementsFromPoint(x, 1)) {
              const box = el.getBoundingClientRect();
              const surface = box.width >= innerWidth / 3 && box.height >= thin
                && (pinned(el) || (app && !scrolled(el, seen)));
              if (surface && drawnTags.test(el.localName)) unsure = true;
              if (box.width < pageWidth * across) continue;
              for (const style of layers(el)) {
                if (surface && style.backgroundImage !== 'none') unsure = true;
                const c = style.backgroundColor;
                const d = painted(c);
                const alpha = d ? d[3] * (parseFloat(style.opacity) || 0) : 0;
                if (alpha < 128) continue;
                unsure = unsure || filtered(el);
                if (alpha >= 230) return [rgb(d), unsure];
                return [rgb(painted(c, pageColour())), unsure];
              }
            }
            return [pageColour(), unsure || filtered(document.body)];
          };
          // Not before the page first paints (or, hidden and so never painting, has parsed): till then its stylesheets
          // may not have loaded, and a dark page would read as white for a moment.
          let ready = false;
          // The colour last sent, and the one last seen (they differ while a change is held back).
          // Each is ':' and the colour, or '?:' and the guess when it's unsure.
          let sent = '', seen = '', changedAt = -1000, held = 0;
          const send = (c) => { if (c !== sent) { sent = c; post(token + ':color' + c); } };
          // A change shows at once, in the same frame as the page's, unless it comes within 50ms of the last one (fast
          // scrolling past a page's coloured sections): then it waits for 50ms with no change and shows the latest, so
          // the bar doesn't flash through each ("if two changes happen consecutively within 100ms, it should wait till
          // there's been no change after 100ms and then reflect the latest change", 2026-12-07; then 50ms, "a bit more
          // reactive"). Slower scrolling updates as it goes.
          // Unsure, the same guess goes to Drift again for it to read the screen again, but only after something you did
          // (scrolling past a picture, panning a canvas, clicking, resizing, coming back to the page): never for the
          // page's own changes (a slideshow moving on, an animated background, Stripe's), or the bar changed with each
          // ("its a slideshow", Ecobank's, 2026-12-08).
          let poked = false;
          const look = () => {
            if (!ready || !document.documentElement || !document.body) return;
            const [colour, unsure] = colourAt(Math.round(innerWidth / 2));
            const c = (unsure ? '?:' : ':') + colour;
            const yours = poked;
            poked = false;
            if (c === seen) {
              if (unsure && yours && !held) post(token + ':color' + c);
              return;
            }
            const now = performance.now(), quick = now - changedAt < 50;
            seen = c;
            changedAt = now;
            if (quick || held) {
              clearTimeout(held);
              held = setTimeout(() => { held = 0; send(seen); }, 50);
            } else send(c);
          };
          // A look in the next frame, before it's drawn, once however many things ask for one; a hidden page, which
          // draws no frames, at once.
          let queued = false;
          const soon = () => {
            if (queued) return;
            if (document.visibilityState !== 'visible') { look(); return; }
            queued = true;
            requestAnimationFrame(() => { queued = false; look(); });
          };
          // A look after something you did (or the page arriving).
          const poke = () => { poked = true; soon(); };
          const go = () => { ready = true; poke(); };
          // Its first paint, often well before a heavy page's DOMContentLoaded.
          try { new PerformanceObserver(go).observe({ type: 'paint', buffered: true }); } catch { }
          addEventListener('DOMContentLoaded', go);
          addEventListener('load', go);
          addEventListener('scroll', poke, { passive: true, capture: true });
          addEventListener('resize', poke);
          matchMedia('(prefers-color-scheme: dark)').addEventListener('change', poke);
          // A page come back from the back/forward cache: the bar has had another page's colour since.
          addEventListener('pageshow', (e) => { if (e.persisted) { sent = seen = ''; poke(); } });
          // A tab shown again; an app's own navigation (no new document), which can change the whole page.
          document.addEventListener('visibilitychange', poke);
          addEventListener('popstate', poke);
          try { navigation.addEventListener('navigatesuccess', poke); } catch { }
          // A theme switched by a class or attribute on <html> or <body>, a stylesheet arriving, a header drawn in
          // later: what changes in the page.
          const watch = () => new MutationObserver(soon).observe(document.documentElement, { attributes: true, childList: true, subtree: true });
          if (document.documentElement) watch(); else addEventListener('DOMContentLoaded', watch, { once: true });
          // A colour that changes with nothing in the page changing (a CSS transition, a canvas): a look every second
          // while the page is seen.
          setInterval(() => { if (document.visibilityState === 'visible') look(); }, 1000);
          // A canvas panned or zoomed (Figma's, a map's), which neither scrolls nor changes the page.
          addEventListener('wheel', poke, { passive: true, capture: true });
          addEventListener('pointerup', poke, { capture: true });
        })();
        """;
}
