using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Drift.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Drift;

/// <summary>
/// An unloaded tab's last look (Core/LastLook.cs): its page as it last looked, taken with its switcher picture
/// (TabSwitcher.cs), shows faded while the tab loads it again, under the page until it's drawn.
/// </summary>
public sealed partial class MainWindow
{
    private readonly ConditionalWeakTable<BrowserTab, LastLook> _lastLooks = new();

    /// <summary>A picture's bytes made ready to draw, at full size.</summary>
    private static async Task<BitmapImage?> DrawableAsync(byte[] bytes)
    {
        try
        {
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var picture = new BitmapImage();
            await picture.SetSourceAsync(stream);
            return picture;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The shown pages that are loading again after being unloaded: each shows its page as it last looked, faded,
    /// under the page until it's drawn (RevealWhenLoaded fades the page in over it). Only if that's the page it's
    /// loading: a pinned tab unloaded goes back to its own page.
    /// </summary>
    private async void ShowLastLooks()
    {
        foreach (var pane in _panes) pane.Card.HideLastLook();
        // Now, before they start loading.
        var waiting = _shownPages
            .Where(p => p.View.Opacity <= 0 && p.IsUnloaded)
            .Select(p => (Page: p, Bytes: _lastLooks.TryGetValue(p, out var look) ? look.At(p.PendingUri?.AbsoluteUri) : null))
            .Where(w => w.Bytes is not null)
            .ToList();
        foreach (var (page, bytes) in waiting)
        {
            var view = page.View;
            if (await DrawableAsync(bytes!) is not { } picture) continue;
            // Since: shown already, or another tab in front.
            if (view.Opacity > 0 || !_shownPages.Contains(page) || CardOf(view) is not { } card) continue;
            card.ShowLastLook(picture);
            long watch = 0;
            watch = view.RegisterPropertyChangedCallback(UIElement.OpacityProperty, (_, _) =>
            {
                if (view.Opacity <= 0) return;
                view.UnregisterPropertyChangedCallback(UIElement.OpacityProperty, watch);
                // The page fades in over it (150ms), then it goes.
                card.HideLastLookSoon();
            });
        }
    }
}
