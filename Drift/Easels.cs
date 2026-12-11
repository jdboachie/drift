using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Drift.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.ViewManagement;

namespace Drift;

/// <summary>
/// Easels, as Arc's are: a whiteboard in a pinned tab (Assets/Easel/index.html), here an infinite one, for text,
/// pictures, shapes, arrows, drawing and captures of pages. Each Profile keeps its own (Core/EaselStore.cs).
/// <list type="bullet">
/// <item>New Easel: the + menu, the command bar, Ctrl+Shift+E. It opens as a pinned tab named Untitled, an empty board.</item>
/// <item>Capture: the camera in the address (a web page's only), the command bar, Ctrl+Shift+2. The page dims and
/// what's under the pointer is picked out (a picture, a paragraph, a table…); click it, or drag over the page. A menu
/// beside it adds it to an Easel (the one used last on Enter) or a new one, copies it, or takes it again.</item>
/// <item>The Library's Easels: every Easel in the Profile, to open or delete, even with its tab closed.</item>
/// </list>
/// Nothing is shared or exported: Arc's share links need a server Drift doesn't have (ROADMAP › Later).
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The Easel tab's icon: Segoe Fluent's ink on a board.</summary>
    private const string EaselGlyph = "\uEE56";

    // The page's own copy, beside Drift.exe.
    private static readonly string EaselPageFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Easel");

    // Profiles' folders the page has been copied into this run.
    private static readonly HashSet<string> EaselRootsReady = new(StringComparer.OrdinalIgnoreCase);

    // Pages of an Easel that have said they're ready, and which Easel: captures go straight to them.
    private readonly Dictionary<CoreWebView2, string> _easelPages = new();

    // The Easel the last capture went to, offered first (Enter) next time.
    private string? _lastCaptureEasel;

    private static string EaselRoot(EngineProfile engine) => EaselStore.RootFor(engine.Id);

    private string EaselRootShown => EaselRoot(_profileShown.Engine);

    /// <summary>
    /// Every view of a Profile can open its Easels: its folder served at easel.drift.example, to Drift's page alone.
    /// Not in private windows, which keep nothing.
    /// </summary>
    private void ServeEasels(CoreWebView2 core, EngineProfile engine)
    {
        if (_private) return;
        var root = EaselRoot(engine);
        try
        {
            if (EaselRootsReady.Add(root))
            {
                Directory.CreateDirectory(root);
                if (Directory.Exists(EaselPageFolder)) EaselStore.CopyPage(root, EaselPageFolder);
            }
            core.SetVirtualHostNameToFolderMapping(EaselStore.Host, root, CoreWebView2HostResourceAccessKind.Deny);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            EaselRootsReady.Remove(root);
            App.LogCrash(e);
        }
    }

    private static bool IsEasel(BrowserTab tab) => EaselStore.IdOf(tab.Url) is not null;

    // ───────────────────────── New, open, delete ─────────────────────────

    internal void NewEasel_Click(object sender, RoutedEventArgs e) => NewEasel();

    private void NewEasel()
    {
        if (_private) return;
        var id = EaselStore.NewId();
        try
        {
            EaselStore.Create(EaselRoot(_profile.Engine), id, fresh: true);
        }
        catch (IOException error)
        {
            App.LogCrash(error);
            return;
        }
        _ = CreateTabAsync(EaselStore.UriFor(id), TabPlace.Pinned, activate: true, title: "Untitled", icon: EaselGlyph);
    }

    /// <summary>An Easel's tab in the Profile on screen, if it has one open.</summary>
    private BrowserTab? EaselTab(string id) => ShownTabs.FirstOrDefault(t => EaselStore.IdOf(t.Url) == id);

    /// <summary>Its tab, or a pinned tab for it if it has none.</summary>
    private void OpenEasel(string id, string title)
    {
        if (EaselTab(id) is { } tab)
        {
            Activate(tab);
            return;
        }
        _ = CreateTabAsync(EaselStore.UriFor(id), TabPlace.Pinned, activate: true, title: title, icon: EaselGlyph);
    }

    private async void DeleteEasel(EaselInfo easel)
    {
        if (!await AskAsync(new Warning($"Delete “{easel.Title}”?", "The Easel and everything on it will be deleted.", "Delete"))) return;
        foreach (var tab in ShownTabs.Where(t => EaselStore.IdOf(t.Url) == easel.Id).ToList()) RemoveTab(tab, remember: false);
        try
        {
            EaselStore.Delete(EaselRootShown, easel.Id);
        }
        catch (IOException error)
        {
            App.LogCrash(error);
        }
        if (_lastCaptureEasel == easel.Id) _lastCaptureEasel = null;
        if (_libraryOpen && _libraryPage == "easels") ShowLibraryEasels();
    }

    /// <summary>Rename… on an Easel's tab renames the Easel (nothing on the board is its title: that's just a text).</summary>
    private bool RenameEasel(BrowserTab tab, string name)
    {
        if (!IsEasel(tab) || tab.View.CoreWebView2 is not { } core) return false;
        if (!string.IsNullOrWhiteSpace(name))
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { t = "rename", title = name.Trim() }));
        tab.Name = null;
        return true;
    }

    // ───────────────────────── The page ─────────────────────────

    /// <summary>What an Easel's page asks of Drift: saving, its pictures, opening a capture's page.</summary>
    private void OnEaselMessage(CoreWebView2WebMessageReceivedEventArgs e, BrowserTab tab)
    {
        if (!EaselStore.IsEaselPage(e.Source)) return;
        var core = tab.View.CoreWebView2;
        if (core is null) return;
        JsonDocument json;
        try { json = JsonDocument.Parse(e.WebMessageAsJson); }
        catch (Exception) { return; }
        using (json)
        {
            var m = json.RootElement;
            if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("t", out var kind)) return;
            var id = m.TryGetProperty("id", out var said) && said.ValueKind == JsonValueKind.String ? said.GetString() : null;
            // A page speaks only for its own Easel.
            if (id is not null && id != EaselStore.IdOf(e.Source)) return;
            var root = EaselRoot(EngineOf(tab));
            try
            {
                switch (kind.GetString())
                {
                    case "ready" when id is not null:
                        _easelPages[core] = id;
                        // Easels made before 2026-12-10's icon change (the design tools, EB3C) take the new one.
                        if (tab.Icon == "\uEB3C") _ = SetTabIconAsync(tab, EaselGlyph);
                        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { t = "init", accent = AccentHex(UIColorType.AccentDark2), accentDark = AccentHex(UIColorType.AccentLight3), fill = AccentHex(UIColorType.Accent) }));
                        // Its captures' sites' icons, for their source on hover; the page shows each site's letter till then.
                        var copied = false;
                        foreach (var site in EaselStore.CaptureSites(root, id))
                            copied |= EaselStore.KeepIcon(root, id, site, History.IconFileOf(site));
                        if (copied) core.PostWebMessageAsJson("{\"t\":\"icons\"}");
                        var held = EaselStore.TakeHeld(root, id);
                        for (var i = 0; i < held.Count; i++)
                        {
                            held[i]["t"] = "capture";
                            held[i]["focus"] = i == held.Count - 1;
                            core.PostWebMessageAsJson(held[i].ToJsonString());
                        }
                        break;
                    case "save" when id is not null && m.TryGetProperty("board", out var board):
                        EaselStore.Save(root, id, board);
                        break;
                    case "image" when id is not null:
                        EaselStore.SavePicture(root, id, m.GetProperty("name").GetString() ?? "", m.GetProperty("data").GetString() ?? "");
                        break;
                    case "zoom" when id is not null && m.TryGetProperty("z", out var z) && z.TryGetDouble(out var level) && level > 0:
                        // The board's zoom shows where a page's does: the chip at the address's end, and in the page's bar.
                        tab.BoardZoom = level;
                        if (tab == _active) ShowZoomChip();
                        ShowPageBarOf(tab);
                        break;
                    case "title":
                        if (_libraryOpen && _libraryPage == "easels") ShowLibraryEasels();
                        break;
                    case "open":
                        if (Uri.TryCreate(m.GetProperty("url").GetString(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                        {
                            if (m.TryGetProperty("peek", out var peek) && peek.ValueKind == JsonValueKind.True) OpenPeek(uri, tab);
                            else OpenLinkInNewTab(uri, from: tab);
                        }
                        break;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException)
            {
                App.LogCrash(error);
            }
        }
    }

    private string AccentHex(UIColorType type)
    {
        var c = _uiSettings.GetColorValue(type);
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    // ───────────────────────── Capture ─────────────────────────

    // A capture under way: its tab, while you're choosing what to take.
    private BrowserTab? _capturing;

    /// <summary>A page that can be captured: a web page, not an Easel or a page of Drift's.</summary>
    private static bool CanCapture(string? url) =>
        Uri.TryCreate(TabHistory.Real(url), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file" && !EaselStore.IsEaselPage(url);

    /// <summary>The camera in the address: only on a page that can be captured.</summary>
    private void ShowCaptureButton()
    {
        // Choosing on a page you've left stops.
        if (_capturing is { } capturing && capturing != _active) EndCapture(capturing);
        var show = !_private && _active is { Crash: TabCrash.None } tab && CanCapture(tab.Url);
        AddressBar.CaptureButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void CaptureButton_Click(object sender, RoutedEventArgs e) => _ = CaptureAsync();

    /// <summary>Capture (the camera, Ctrl+Shift+2): again while choosing, it stops.</summary>
    private async Task CaptureAsync()
    {
        if (_capturing is { } capturing)
        {
            EndCapture(capturing);
            return;
        }
        if (_private || _active is not { } tab || tab.View.CoreWebView2 is not { } core || !CanCapture(core.Source)) return;
        _capturing = tab;
        JsonElement? picked;
        try
        {
            // Esc goes to the page, which takes it.
            tab.View.Focus(FocusState.Programmatic);
            picked = await EvaluateAsync(core, CaptureScript(AccentHex(UIColorType.Accent)), gesture: false);
        }
        catch (Exception)
        {
            // The page went, or its view closed.
            picked = null;
        }
        finally
        {
            _capturing = null;
        }
        if (picked is not { ValueKind: JsonValueKind.Object } box || !AllTabs.Contains(tab))
        {
            EndCapture(tab);
            return;
        }
        double Number(string name) => box.GetProperty(name).GetDouble();
        var (x, y, w, h, width) = (Number("x"), Number("y"), Number("w"), Number("h"), Number("vw"));
        var shot = await SnapshotAsync(core);
        var picture = shot is null ? null : await CropAsync(shot, x, y, w, h, width);
        if (picture is null || tab.View.CoreWebView2 != core)
        {
            EndCapture(tab);
            return;
        }
        // The box stays picked out on the page while the menu's up.
        _ = RunScriptAsync(core, $"window.__driftCapture && window.__driftCapture.hold({x},{y},{w},{h})");
        ShowCaptureMenu(tab, core, picture, x, y, w, h);
    }

    private static void EndCapture(BrowserTab tab)
    {
        if (tab.View.CoreWebView2 is { } core) _ = RunScriptAsync(core, "window.__driftCapture && window.__driftCapture.done()");
    }

    private static async Task RunScriptAsync(CoreWebView2 core, string script)
    {
        try { await core.ExecuteScriptAsync(script); }
        catch (Exception) { }
    }

    /// <summary>
    /// Add to Easel (each of the Profile's, the last used first, on Enter; then New Easel), Copy and Retake, beside what
    /// was captured.
    /// </summary>
    private void ShowCaptureMenu(BrowserTab tab, CoreWebView2 core, byte[] picture, double x, double y, double w, double h)
    {
        var url = TabHistory.Real(core.Source) ?? "";
        var title = core.DocumentTitle ?? "";
        var size = (W: w, H: h);
        // Where it sits in the window, for its flight into the Easel: the page's CSS pixels are the view's at its zoom.
        var scale = tab.Zoom > 0 ? tab.Zoom : 1;
        var corner = tab.View.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(x * scale, y * scale));
        var from = new Windows.Foundation.Rect(corner.X, corner.Y, w * scale, h * scale);
        var menu = new MenuFlyout();
        var chosen = false;
        // Once: Enter on the last-used Easel is both the menu's own Enter and that item's shortcut, and it added the
        // capture twice.
        void Choose(Action act)
        {
            if (chosen) return;
            chosen = true;
            act();
        }

        var label = new MenuFlyoutItem
        {
            Text = "Add to Easel",
            IsHitTestVisible = false,
            IsTabStop = false,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["DriftSecondaryTextBrush"],
        };
        menu.Items.Add(label);

        var easels = EaselStore.List(EaselRoot(EngineOf(tab)));
        if (_lastCaptureEasel is { } last && easels.FindIndex(e => e.Id == last) is > 0 and var at)
        {
            var first = easels[at];
            easels.RemoveAt(at);
            easels.Insert(0, first);
        }
        foreach (var easel in easels.Take(8))
        {
            var item = new MenuFlyoutItem { Text = easel.Title, Icon = new FontIcon { Glyph = EaselGlyph } };
            if (easel.Id == _lastCaptureEasel)
            {
                item.KeyboardAcceleratorTextOverride = "Enter";
                item.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = VirtualKey.Enter });
            }
            item.Click += (_, _) => Choose(() => AddCapture(tab, easel.Id, easel.Title, isNew: false, picture, size, url, title, from));
            menu.Items.Add(item);
        }
        var make = new MenuFlyoutItem { Text = "New Easel", Icon = new FontIcon { Glyph = "" } };
        make.Click += (_, _) => Choose(() =>
        {
            var id = EaselStore.NewId();
            EaselStore.Create(EaselRoot(EngineOf(tab)), id, fresh: false);
            AddCapture(tab, id, "Untitled", isNew: true, picture, size, url, title, from);
        });
        menu.Items.Add(make);
        menu.Items.Add(new MenuFlyoutSeparator());

        var copy = new MenuFlyoutItem { Text = "Copy", Icon = new FontIcon { Glyph = "" }, KeyboardAcceleratorTextOverride = "Ctrl+C" };
        copy.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = VirtualKey.C, Modifiers = VirtualKeyModifiers.Control });
        copy.Click += (_, _) => Choose(() => CopyCapture(picture));
        menu.Items.Add(copy);
        var retake = new MenuFlyoutItem { Text = "Retake", Icon = new FontIcon { Glyph = "" } };
        retake.Click += (_, _) => Choose(() => DispatcherQueue.TryEnqueue(() =>
        {
            EndCapture(tab);
            if (_active == tab) _ = CaptureAsync();
        }));
        menu.Items.Add(retake);

        menu.Closed += (_, _) => { if (!chosen || !AllTabs.Contains(tab)) EndCapture(tab); };
        // Beside the box, at its right, else its left; the page's CSS pixels are the view's at its zoom.
        var zoom = tab.Zoom > 0 ? tab.Zoom : 1;
        var right = (x + w) * zoom + 8;
        var room = tab.View.ActualWidth - right;
        var position = room >= 240 ? new Windows.Foundation.Point(right, y * zoom) : new Windows.Foundation.Point(Math.Max(0, x * zoom - 8), y * zoom);
        menu.ShowAt(tab.View, new FlyoutShowOptions
        {
            Position = position,
            Placement = room >= 240 ? FlyoutPlacementMode.RightEdgeAlignedTop : FlyoutPlacementMode.LeftEdgeAlignedTop,
            ShowMode = FlyoutShowMode.Standard,
        });
    }

    /// <summary>The capture into its Easel: to its page if it's open, else waiting in its folder till it is. Said with Open.</summary>
    private void AddCapture(BrowserTab from, string id, string easelTitle, bool isNew, byte[] picture, (double W, double H) size,
        string url, string title, Windows.Foundation.Rect box)
    {
        EndCapture(from);
        var engine = EngineOf(from);
        var root = EaselRoot(engine);
        string name;
        try
        {
            name = EaselStore.AddCapture(root, id, picture);
            if (Uri.TryCreate(url, UriKind.Absolute, out var site)) EaselStore.KeepIcon(root, id, site.Authority, History.IconFileOf(site.Authority));
            var capture = new JsonObject { ["src"] = name, ["w"] = size.W, ["h"] = size.H, ["url"] = url, ["title"] = title };
            var page = _easelPages.FirstOrDefault(p => p.Value == id && p.Key.Profile is not null).Key;
            if (page is not null && AllTabs.Any(t => t.View.CoreWebView2 == page))
            {
                capture["t"] = "capture";
                capture["focus"] = true;
                page.PostWebMessageAsJson(capture.ToJsonString());
            }
            else EaselStore.Hold(root, id, capture);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            App.LogCrash(error);
            return;
        }
        _lastCaptureEasel = id;
        // A new Easel is pinned as Arc's are, staying behind: you're still on the page you captured from.
        CaptureToast.Show(isNew ? "Added to a new Easel" : $"Added to {easelTitle}", TimeSpan.FromSeconds(4),
            [new ToastAction("Open", () => OpenEasel(id, easelTitle))]);
        if (_libraryOpen && _libraryPage == "easels") ShowLibraryEasels();
        // Last: it's only a flourish, and nothing above waits on it.
        if (isNew) _ = PinThenFlyAsync();
        else if (EaselTab(id) is { } easelTab) FlyCapture(picture, box, easelTab);

        async Task PinThenFlyAsync()
        {
            var pinned = await CreateTabAsync(EaselStore.UriFor(id), TabPlace.Pinned, activate: false, title: easelTitle, icon: EaselGlyph, engine: engine);
            FlyCapture(picture, box, pinned);
        }
    }

    /// <summary>
    /// The capture flies from where it was on the page into its Easel's row in the sidebar, shrinking to the row's icon
    /// and fading as it arrives; the row gives a small press as it lands. Only a row you can see: with the sidebar
    /// hidden, or the row scrolled away, the toast says it alone. With Windows' animation effects off, it fades where it is.
    /// </summary>
    private void FlyCapture(byte[] picture, Windows.Foundation.Rect from, BrowserTab easelTab)
    {
        if (_sidebarHidden || from.Width < 1 || from.Height < 1) return;
        ListViewBase? list = easelTab.Place switch
        {
            TabPlace.Essential => EssentialList,
            TabPlace.Pinned => PinnedList,
            TabPlace.Regular => TabList,
            _ => null,
        };
        if (list is null) return;
        list.UpdateLayout();
        if (list.ContainerFromItem(easelTab) is not FrameworkElement row || row.ActualHeight == 0) return;
        var rowBox = row.TransformToVisual(Root).TransformBounds(new Windows.Foundation.Rect(0, 0, row.ActualWidth, row.ActualHeight));
        // Scrolled out of the sidebar's view, it isn't there to land on.
        if (FindAncestor<ScrollViewer>(row) is { } scroller)
        {
            var view = scroller.TransformToVisual(Root).TransformBounds(new Windows.Foundation.Rect(0, 0, scroller.ActualWidth, scroller.ActualHeight));
            if (rowBox.Y + rowBox.Height / 2 < view.Y || rowBox.Y + rowBox.Height / 2 > view.Bottom) return;
        }

        var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
        var stream = new InMemoryRandomAccessStream();
        stream.WriteAsync(picture.AsBuffer()).AsTask().GetAwaiter().GetResult();
        stream.Seek(0);
        bitmap.SetSource(stream);
        var move = new CompositeTransform();
        var card = new Border
        {
            Width = from.Width,
            Height = from.Height,
            CornerRadius = new CornerRadius(8),
            Child = new Image { Source = bitmap, Stretch = Stretch.Fill },
            RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
            RenderTransform = move,
        };
        Canvas.SetLeft(card, from.X);
        Canvas.SetTop(card, from.Y);

        var story = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        // Its way across, on the ease-in-out, cubic-bezier(0.77, 0, 0.175, 1): something already on screen moving to
        // another place lifts off and settles, arriving as it fades. (On the ease-out it got there in half the time and
        // then sat on the row, shrunk, till its fade: it looked stuck.) Fades are linear.
        // A new curve for every keyframe: one shared between keyframes throws (ArgumentException from set_KeySpline),
        // which left the picture stuck where it started.
        static Microsoft.UI.Xaml.Media.Animation.KeySpline Across() => new() { ControlPoint1 = new(0.77, 0), ControlPoint2 = new(0.175, 1) };
        void Animate(DependencyObject target, string property, params (double Seconds, double Value)[] keys)
        {
            var frames = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimationUsingKeyFrames();
            foreach (var (seconds, value) in keys)
                frames.KeyFrames.Add(property == "Opacity"
                    ? new Microsoft.UI.Xaml.Media.Animation.LinearDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(seconds), Value = value }
                    : new Microsoft.UI.Xaml.Media.Animation.SplineDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(seconds), Value = value, KeySpline = Across() });
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(frames, target);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(frames, property);
            story.Children.Add(frames);
        }
        if (!_uiSettings.AnimationsEnabled)
            Animate(card, "Opacity", (FlyFade, 0));
        else
        {
            // To the row's icon, shrunk to about the icon's area whatever its shape (by its longer side, a strip of
            // text came down to a 2px line).
            var to = new Windows.Foundation.Point(rowBox.X + 20, rowBox.Y + rowBox.Height / 2);
            var shrink = Math.Min(1, 24 / Math.Sqrt(from.Width * from.Height));
            Animate(move, "TranslateX", (FlyTime, to.X - (from.X + from.Width / 2)));
            Animate(move, "TranslateY", (FlyTime, to.Y - (from.Y + from.Height / 2)));
            Animate(move, "ScaleX", (FlyTime, shrink));
            Animate(move, "ScaleY", (FlyTime, shrink));
            Animate(card, "Opacity", (FlyTime - FlyFade, 1), (FlyTime, 0));
        }
        FlyLayer.Children.Add(card);
        story.Completed += (_, _) =>
        {
            FlyLayer.Children.Remove(card);
            if (!_uiSettings.AnimationsEnabled || !row.IsLoaded) return;
            // It's landed: the row's press, as a click's.
            row.CenterPoint = new System.Numerics.Vector3((float)row.ActualWidth / 2, (float)row.ActualHeight / 2, 0);
            Spring.To(row, "Scale", System.Numerics.Vector3.One, duration: 0.16, bounce: 0, from: new System.Numerics.Vector3(0.97f, 0.97f, 1));
        };
        story.Begin();
    }

    // The flight's length, and the fade at its end (or, with animation effects off, in place of it).
    private const double FlyTime = 0.4;
    private const double FlyFade = 0.12;

    private static T? FindAncestor<T>(DependencyObject from) where T : DependencyObject
    {
        for (var at = VisualTreeHelper.GetParent(from); at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is T found) return found;
        return null;
    }

    private void CopyCapture(byte[] picture)
    {
        try
        {
            var stream = new InMemoryRandomAccessStream();
            stream.WriteAsync(picture.AsBuffer()).AsTask().GetAwaiter().GetResult();
            stream.Seek(0);
            var data = new DataPackage();
            data.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
            Clipboard.SetContent(data);
            Clipboard.Flush();
            CaptureToast.Show("Copied", TimeSpan.FromSeconds(1.5), glyph: "");
        }
        catch (Exception error)
        {
            App.LogCrash(error);
        }
    }

    /// <summary>The part of a picture of the page that was captured, as a PNG; null if there's none.</summary>
    /// <param name="viewportWidth">The page's width in CSS pixels, which the picture's own width is the page's scale of.</param>
    private static async Task<byte[]?> CropAsync(byte[] png, double x, double y, double w, double h, double viewportWidth)
    {
        try
        {
            using var input = new InMemoryRandomAccessStream();
            await input.WriteAsync(png.AsBuffer());
            input.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(input);
            var scale = viewportWidth > 0 ? decoder.PixelWidth / viewportWidth : 1;
            var left = (uint)Math.Clamp(Math.Round(x * scale), 0, decoder.PixelWidth - 1);
            var top = (uint)Math.Clamp(Math.Round(y * scale), 0, decoder.PixelHeight - 1);
            var width = (uint)Math.Clamp(Math.Round(w * scale), 1, decoder.PixelWidth - left);
            var height = (uint)Math.Clamp(Math.Round(h * scale), 1, decoder.PixelHeight - top);
            var transform = new BitmapTransform { Bounds = new BitmapBounds { X = left, Y = top, Width = width, Height = height } };
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            using var output = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, width, height, 96, 96, pixels.DetachPixelData());
            await encoder.FlushAsync();
            var bytes = new byte[output.Size];
            output.Seek(0);
            await output.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
            return bytes;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Choosing what to capture, in the page: it dims, and what's under the pointer (a picture or video, else the
    /// smallest button, card, badge, paragraph… holding it) is picked out; click to take it, or drag a box over anything. Esc or a
    /// right-click stops. Resolves to the box in CSS pixels of the viewport ({x,y,w,h,vw}), with nothing of its own left
    /// on screen to be in the picture; null if stopped. In a closed shadow root, so the page's styles can't reach it.
    /// window.__driftCapture: hold(x,y,w,h) shows the box again while Drift's menu is up; done() takes it all away.
    /// </summary>
    private static string CaptureScript(string accent) => """
        (() => new Promise((resolve) => {
          if (window.__driftCapture) window.__driftCapture.done();
          const host = document.createElement('div');
          host.style.cssText = 'all:initial;position:fixed;inset:0;z-index:2147483647;cursor:crosshair;touch-action:none';
          const shadow = host.attachShadow({ mode: 'closed' });
          // Made element by element, never as HTML text: Google's pages (Gmail, Calendar, YouTube) refuse HTML set
          // as a string (Trusted Types), and the capture would never start there.
          const make = (tag, cls, text) => { const el = document.createElement(tag); if (cls) el.className = cls; if (text) el.textContent = text; return el; };
          const style = make('style');
          style.textContent = `
            .dim{position:fixed;inset:0;background:rgba(0,0,0,.2);pointer-events:none}
            .box{position:fixed;border-radius:6px;box-shadow:0 0 0 100vmax rgba(0,0,0,.3);outline:2px solid __ACCENT__;pointer-events:none;display:none}
            .hint{position:fixed;left:50%;top:14px;transform:translateX(-50%);display:flex;align-items:center;gap:10px;padding:6px 8px 6px 14px;border-radius:8px;
              background:#f9f9f9;color:#1b1b1b;box-shadow:0 0 0 1px rgba(0,0,0,.1),0 8px 24px rgba(0,0,0,.12);font:13px/20px "Segoe UI Variable Display","Segoe UI",sans-serif;white-space:nowrap;pointer-events:none}
            kbd{font:12px/18px "Segoe UI Variable Display","Segoe UI",sans-serif;padding:0 6px;border-radius:4px;background:rgba(0,0,0,.055)}
            @media (prefers-color-scheme:dark){.hint{background:#2c2c2c;color:#ececec;box-shadow:0 0 0 1px rgba(255,255,255,.1),0 8px 24px rgba(0,0,0,.5)}kbd{background:rgba(255,255,255,.08)}}
          `;
          const dim = make('div', 'dim'), box = make('div', 'box'), hint = make('div', 'hint', 'Click something, or drag over the page');
          hint.append(make('kbd', null, 'Esc'));
          shadow.append(style, dim, box, hint);
          const show = (r) => {
            dim.style.display = r ? 'none' : 'block';
            box.style.display = r ? 'block' : 'none';
            if (r) Object.assign(box.style, { left: r.x + 'px', top: r.y + 'px', width: r.w + 'px', height: r.h + 'px' });
          };
          const clip = (r, least) => {
            const x = Math.max(0, r.left), y = Math.max(0, r.top), X = Math.min(innerWidth, r.right), Y = Math.min(innerHeight, r.bottom);
            return X - x >= least && Y - y >= least ? { x, y, w: X - x, h: Y - y } : null;
          };
          // What's under the pointer, as a thing on the page: a picture or video (even under a see-through layer, as
          // product pictures often are), else the smallest box that reads as one: a button, a card, a badge, a
          // swatch, a paragraph, a heading. Never most of the page, and never something smaller than 16px.
          const MEDIA = 'img,picture,video,canvas,svg,iframe';
          const BLOCKS = 'figure,table,pre,blockquote,h1,h2,h3,h4,h5,h6,p,li,ul,ol,dl,article,section,aside,form,button,a,label,input,select,textarea,[role=button],[role=link],[role=img]';
          const clear = (c) => !c || c === 'transparent' || /rgba\([^)]*,\s*0\)$/.test(c);
          const looks = (el, r) => {
            if (r.width < 24 || r.height < 16) return false;
            if (el.matches(BLOCKS)) return true;
            const st = getComputedStyle(el);
            return !clear(st.backgroundColor) || st.backgroundImage !== 'none' || st.boxShadow !== 'none'
              || (parseFloat(st.borderTopWidth) > 0 && !clear(st.borderTopColor)) || (parseFloat(st.borderBottomWidth) > 0 && !clear(st.borderBottomColor));
          };
          const huge = (r) => r.width * r.height > innerWidth * innerHeight * 0.9;
          const pickAt = (px, py) => {
            host.style.pointerEvents = 'none';
            const stack = document.elementsFromPoint(px, py);
            host.style.pointerEvents = '';
            const seen = stack.filter((el) => el !== host && el !== document.body && el !== document.documentElement);
            for (const el of seen.slice(0, 8)) {
              const media = el.ownerSVGElement ? el.ownerSVGElement : el.matches(MEDIA) ? el : null;
              if (!media) continue;
              const r = media.getBoundingClientRect(), st = getComputedStyle(media);
              if (huge(r) || st.visibility === 'hidden' || st.opacity === '0') continue;
              const c = clip(r, 16);
              if (c) return c;
            }
            for (let el = seen[0]; el && el !== document.body && el !== document.documentElement; el = el.parentElement) {
              if (el.ownerSVGElement) continue;
              const r = el.getBoundingClientRect();
              if (huge(r)) return null;
              if (looks(el, r)) {
                const c = clip(r, 16);
                if (c) return c;
              }
            }
            return null;
          };
          let hover = null, start = null, drawn = null, last = null, ended = false;
          const listeners = [];
          const on = (target, name, fn, options) => { target.addEventListener(name, fn, options); listeners.push([target, name, fn, options]); };
          const done = () => {
            for (const [target, name, fn, options] of listeners) target.removeEventListener(name, fn, options);
            host.remove();
            if (window.__driftCapture === api) delete window.__driftCapture;
          };
          const end = (picked) => {
            if (ended) return;
            ended = true;
            if (!picked) { done(); resolve(null); return; }
            host.style.visibility = 'hidden';
            host.style.pointerEvents = 'none';
            requestAnimationFrame(() => requestAnimationFrame(() => resolve({ x: picked.x, y: picked.y, w: picked.w, h: picked.h, vw: innerWidth })));
          };
          const api = {
            hold(x, y, w, h) { hint.style.display = 'none'; show({ x, y, w, h }); host.style.visibility = 'visible'; },
            done() { if (!ended) { ended = true; resolve(null); } done(); },
          };
          Object.defineProperty(window, '__driftCapture', { value: api, configurable: true, writable: false, enumerable: false });
          on(host, 'pointermove', (e) => {
            last = { x: e.clientX, y: e.clientY };
            if (start) {
              const r = { x: Math.min(start.x, e.clientX), y: Math.min(start.y, e.clientY), w: Math.abs(e.clientX - start.x), h: Math.abs(e.clientY - start.y) };
              if (drawn || r.w > 4 || r.h > 4) { drawn = r; show(r); }
            } else show(hover = pickAt(e.clientX, e.clientY));
          });
          on(host, 'pointerdown', (e) => {
            if (e.button !== 0) return;
            e.preventDefault();
            host.setPointerCapture(e.pointerId);
            start = { x: e.clientX, y: e.clientY };
            drawn = null;
          });
          on(host, 'pointerup', (e) => {
            if (!start) return;
            const r = drawn ? (drawn.w >= 8 && drawn.h >= 8 ? drawn : null) : hover;
            start = null; drawn = null;
            if (r) end(r);
            else show(hover = pickAt(e.clientX, e.clientY));
          });
          on(host, 'contextmenu', (e) => { e.preventDefault(); end(null); });
          on(window, 'keydown', (e) => {
            if (e.key !== 'Escape' || host.style.visibility === 'hidden') return;
            e.preventDefault(); e.stopImmediatePropagation();
            end(null);
          }, true);
          // The page scrolls under it; what's picked out follows.
          on(window, 'scroll', () => { if (!start && last && !ended) show(hover = pickAt(last.x, last.y)); }, true);
          on(window, 'pagehide', () => end(null));
          document.documentElement.appendChild(host);
          show(null);
          // It comes in rather than snapping on: the dim fades up, the hint drops 4px into place (only the fade with
          // reduced motion). Opacity and transform only, so it can be pointed at from the first frame.
          const easeOut = 'cubic-bezier(0.23, 1, 0.32, 1)';
          host.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 120, easing: easeOut });
          if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
            hint.animate([{ transform: 'translateX(-50%) translateY(-4px)' }, { transform: 'translateX(-50%)' }], { duration: 120, easing: easeOut });
        }))()
        """.Replace("__ACCENT__", accent);

    // ───────────────────────── The Library ─────────────────────────

    private void ShowLibraryEasels()
    {
        var query = Library.Search.Text.Trim();
        Library.EaselList.Children.Clear();
        var easels = _private ? [] : EaselStore.List(EaselRootShown);
        foreach (var easel in easels.Where(e => query.Length == 0 || e.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            Library.EaselList.Children.Add(EaselRow(easel));
        var any = Library.EaselList.Children.Count > 0;
        Library.EaselsEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Library.EaselsEmpty.Text = query.Length > 0 ? "No Easels match" : "No Easels yet. Press Ctrl+Shift+E to start one.";
    }

    /// <summary>An Easel: its name over when it last changed; click to open it, right-click to delete it.</summary>
    private Grid EaselRow(EaselInfo easel)
    {
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var row = new Grid { Padding = new Thickness(8, 6, 6, 6), ColumnSpacing = 10, CornerRadius = new CornerRadius(8), Background = transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new FontIcon { Glyph = EaselGlyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { FontSize = 13, Text = easel.Title, TextTrimming = TextTrimming.CharacterEllipsis });
        var changed = EaselChanged(easel.Changed);
        text.Children.Add(new TextBlock
        {
            FontSize = 11,
            Text = changed,
            Foreground = (Brush)Application.Current.Resources["DriftSecondaryTextBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, $"{easel.Title}, {changed}");

        // As a history row's: over the text's end while hovered, delete it and open it (the glyphs the
        // Library already uses for removing and for going to a tab).
        Button Action(string glyph, string name)
        {
            var button = new Button
            {
                Style = (Style)Application.Current.Resources["IconButtonStyle"],
                Width = 28,
                Height = 28,
                Content = new FontIcon { Glyph = glyph, FontSize = 13 },
            };
            ToolTipService.SetToolTip(button, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
            return button;
        }
        var delete = Action("\uE74D", "Delete");
        var open = Action("\uE8A7", "Open");
        delete.Click += (_, _) => DeleteEasel(easel);
        open.Click += (_, _) => OpenEasel(easel.Id, easel.Title);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        actions.Children.Add(delete);
        actions.Children.Add(open);
        Grid.SetColumn(actions, 1);
        row.Children.Add(actions);

        void Hover(bool over)
        {
            row.Background = over ? (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"] : transparent;
            actions.Visibility = over ? Visibility.Visible : Visibility.Collapsed;
            // The text makes way for the buttons only while they're there.
            text.Margin = new Thickness(0, 0, over ? HistoryActionsWidth : 0, 0);
        }
        row.Tapped += (_, e) =>
        {
            // Not a click on one of its buttons.
            for (var at = e.OriginalSource as DependencyObject; at is not null && at != row; at = VisualTreeHelper.GetParent(at))
                if (at == actions) return;
            OpenEasel(easel.Id, easel.Title);
        };
        row.PointerEntered += (_, _) => Hover(true);
        row.PointerExited += (_, _) => Hover(false);
        row.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            var menu = new MenuFlyout();
            menu.Items.Add(Command("Open", () => OpenEasel(easel.Id, easel.Title)));
            menu.Items.Add(Command("Delete…", () => DeleteEasel(easel)));
            var options = new FlyoutShowOptions();
            if (e.TryGetPosition(row, out var at)) options.Position = at;
            menu.ShowAt(row, options);
        };
        return row;
    }

    private static string EaselChanged(DateTime changed)
    {
        var today = DateTime.Today;
        if (changed.Date == today) return $"Today, {changed:t}";
        if (changed.Date == today.AddDays(-1)) return $"Yesterday, {changed:t}";
        return changed.Year == today.Year ? changed.ToString("d MMMM") : changed.ToString("d MMMM yyyy");
    }
}
