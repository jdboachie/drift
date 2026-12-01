using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics;

namespace Drift;

/// <summary>
/// The window a page floating itself lives in (a meeting's call, Pip.cs). The page asks for a
/// Document Picture-in-Picture window, which WebView2 turns into an ordinary new-window request
/// (left to itself, it opens a full browser window with an address bar); Drift hands it this
/// instead: small, always on top, out of Alt+Tab, in the bottom-right corner the first time and
/// wherever it was left after that (PlayerPlacement). It opens without taking focus from Drift.
/// It's dragged by its top strip and resized from its edges; the page draws everything inside.
/// A video Drift floats lives here too, in Drift's own player (Pip.cs, PlayerScript); only one it
/// can't draw (DRM, or a page without Document Picture-in-Picture) floats in Chromium's window.
/// </summary>
internal sealed class PlayerWindow : Window
{
    private static readonly List<PlayerWindow> Open = new();
    private static Box? _lastPlace;

    private const int DragStripHeight = 40;   // the top strip, where the site's name is
    private const int ButtonsWidth = 80;      // Back to tab and Close, at its right end (Drift's player's, 10px in)

    private readonly WebView2 _view = new() { DefaultBackgroundColor = Colors.Black };

    private PlayerWindow()
    {
        Title = "Picture in picture";
        Content = new Grid { Background = new SolidColorBrush(Colors.Black), Children = { _view } };
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
            presenter.IsAlwaysOnTop = true;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }
        AppWindow.IsShownInSwitchers = false;
        Taskbar.Hide(Win32Interop.GetWindowFromWindowId(AppWindow.Id));
        AppWindow.Changed += (_, change) =>
        {
            if (change.DidSizeChange) SetDragStrip();
        };
        RoundCorners();
        // The top strip drags the window, so the page never sees the pointer over it: Drift's player
        // (Pip.cs) is told, to keep its controls showing there. A page's own window just ignores it.
        try
        {
            var strip = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            strip.PointerEntered += (_, _) => TellHover(true);
            strip.PointerExited += (_, _) => TellHover(false);
        }
        catch
        {
            // Its controls just hide over the strip, then.
        }
        Closed += (_, _) =>
        {
            if (_revealed) _lastPlace = new Box(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
            Open.Remove(this);
            foreach (var (key, spare) in Spares.ToArray())
                if (spare.IsCompletedSuccessfully && spare.Result == this) Spares.Remove(key);
            _view.Close();
        };
    }

    /// <summary>
    /// A window made ready ahead, per Profile: making one (its own web view) takes most of half a
    /// second, which the page's window used to spend on screen, empty and black. Ready from when a
    /// tab of that Profile starts playing sound, and again after each one's used.
    /// </summary>
    private static readonly Dictionary<(string Profile, bool Private), Task<PlayerWindow>> Spares = new();

    /// <summary>On screen: kept hidden (cloaked) till the page in it has drawn, so it never shows empty.</summary>
    private bool _revealed;

    /// <summary>Gets a window ready for this Profile's next floating video, if there isn't one.</summary>
    public static void Prepare(bool isPrivate, string profile)
    {
        var key = (profile, isPrivate);
        if (Spares.ContainsKey(key)) return;
        var making = MakeAsync(isPrivate, profile);
        Spares[key] = making;
        _ = ForgetIfFailedAsync(key, making);
    }

    /// <summary>One that failed isn't kept: the next try makes another.</summary>
    private static async Task ForgetIfFailedAsync((string, bool) key, Task<PlayerWindow> making)
    {
        try { await making; }
        catch { if (Spares.TryGetValue(key, out var kept) && kept == making) Spares.Remove(key); }
    }

    /// <summary>A hidden window with its web view started, not yet navigated, as a new-window request needs.</summary>
    private static async Task<PlayerWindow> MakeAsync(bool isPrivate, string profile)
    {
        var player = new PlayerWindow();
        player.Cloak(true);
        // A player's size while it waits, not a full window's (Place sizes it when it's used).
        player.AppWindow.Resize(new SizeInt32(400, 225));
        player.AppWindow.Show(activateWindow: false);
        Taskbar.Hide(Win32Interop.GetWindowFromWindowId(player.AppWindow.Id));
        try
        {
            var environment = await MainWindow.EnvironmentAsync();
            await MainWindow.EnsureEngineAsync(player._view, environment, isPrivate, profile);
            var core = player._view.CoreWebView2;
            // The player's Back to tab and Close, Drift coming back to the tab, or the page going.
            core.WindowCloseRequested += (_, _) => player.Close();
            core.ProcessFailed += (_, _) => player.Close();
            return player;
        }
        catch
        {
            player.Close();
            throw;
        }
    }

    /// <param name="videoWidth">The video's shown size on the page, in CSS pixels, for the window's shape.</param>
    /// <param name="profile">The tab's profile (ProfileData.cs), which the handover needs.</param>
    /// <param name="revealWhenDrawn">
    /// Drift's player, which says when it's drawn (RevealDrawn); a page's own window shows straight away.
    /// </param>
    public static async void Show(CoreWebView2NewWindowRequestedEventArgs e, Window owner, double videoWidth, double videoHeight,
        bool isPrivate, string profile, bool revealWhenDrawn)
    {
        // The page waits for its window until the deferral completes.
        var deferral = e.GetDeferral();
        var key = (profile, isPrivate);
        PlayerWindow? player = null;
        try
        {
            var making = Spares.Remove(key, out var spare) ? spare : MakeAsync(isPrivate, profile);
            player = await making;
            Open.Add(player);
            player.Place(owner, videoWidth, videoHeight);
            e.NewWindow = player._view.CoreWebView2;
            e.Handled = true;
            if (revealWhenDrawn) player.RevealLater(TimeSpan.FromSeconds(1.5));
            else player.Reveal();
        }
        catch
        {
            player?.Close();
        }
        finally
        {
            deferral.Complete();
        }
        // The next one, made once this one's open, so it doesn't slow this one down.
        _next ??= owner.DispatcherQueue.CreateTimer();
        _next.Stop();
        _next.Interval = TimeSpan.FromSeconds(3);
        _next.IsRepeating = false;
        _nextFor = (isPrivate, profile);
        if (!_nextWired)
        {
            _nextWired = true;
            _next.Tick += (_, _) => Prepare(_nextFor.Private, _nextFor.Profile);
        }
        _next.Start();
    }

    // Kept here: a timer nothing holds can be collected before it fires.
    private static Microsoft.UI.Dispatching.DispatcherQueueTimer? _next;
    private static (bool Private, string Profile) _nextFor;
    private static bool _nextWired;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _revealTimer;

    /// <summary>Drift's player has drawn its first picture: its window comes on screen.</summary>
    public static void RevealDrawn()
    {
        foreach (var player in Open.ToArray()) player.Reveal();
    }

    private void Reveal()
    {
        if (_revealed) return;
        _revealed = true;
        Cloak(false);
    }

    /// <summary>Shown anyway after a while, should the player never say it's drawn.</summary>
    private void RevealLater(TimeSpan after)
    {
        _revealTimer = DispatcherQueue.CreateTimer();
        _revealTimer.Interval = after;
        _revealTimer.IsRepeating = false;
        _revealTimer.Tick += (_, _) => Reveal();
        _revealTimer.Start();
    }

    /// <summary>Hidden from view (cloaked), but still drawn, so it shows ready.</summary>
    private void Cloak(bool hidden)
    {
        const int DWMWA_CLOAK = 13;
        var value = hidden ? 1 : 0;
        _ = DwmSetWindowAttribute(Win32Interop.GetWindowFromWindowId(AppWindow.Id), DWMWA_CLOAK, ref value, sizeof(int));
    }

    private void TellHover(bool over)
    {
        try { _ = _view.CoreWebView2?.ExecuteScriptAsync($"window.__driftHover && window.__driftHover({(over ? "true" : "false")})"); }
        catch { }
    }

    public static void CloseAll()
    {
        foreach (var player in Open.ToArray()) player.Close();
        foreach (var spare in Spares.Values.ToArray())
            if (spare.IsCompletedSuccessfully) spare.Result.Close();
        Spares.Clear();
    }

    private void Place(Window owner, double videoWidth, double videoHeight)
    {
        var scale = owner.Content?.XamlRoot?.RasterizationScale ?? 1;
        var (width, height) = PlayerPlacement.Size(videoWidth, videoHeight);
        var area = DisplayArea.GetFromWindowId(owner.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var place = PlayerPlacement.Place(_lastPlace, (int)Math.Round(width * scale), (int)Math.Round(height * scale),
            new Box(area.X, area.Y, area.Width, area.Height));
        AppWindow.MoveAndResize(new RectInt32(place.X, place.Y, place.Width, place.Height));
        SetDragStrip();
    }

    /// <summary>The top strip drags the window, apart from the buttons at its right end.</summary>
    private void SetDragStrip()
    {
        try
        {
            var scale = Content?.XamlRoot?.RasterizationScale ?? 1;
            var width = AppWindow.ClientSize.Width;
            var strip = new RectInt32(0, 0, Math.Max(0, width - (int)(ButtonsWidth * scale)), (int)(DragStripHeight * scale));
            InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Caption, [strip]);
        }
        catch
        {
            // Not draggable, then; it still works.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Windows 11's rounded corners, which a window without a title bar doesn't always get.</summary>
    private void RoundCorners()
    {
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
        var round = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(Win32Interop.GetWindowFromWindowId(AppWindow.Id), DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }
}
