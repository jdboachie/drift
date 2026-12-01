using System;
using System.Threading.Tasks;
using System.Globalization;
using System.Linq;
using Drift.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;

namespace Drift;

/// <summary>
/// Two-finger swipes on a touchpad: back and forward (Core/SwipeNav.cs). WinUI's WebView2 hands them to the page as
/// sideways scrolling, never as Chromium's own swipe, so each page reports them (SwipeScript): "swipe:dx" as the
/// fingers move, in screen pixels, and "swipe:end" when they stop ("swipe:cancel" if the page took them after all).
/// The arrow comes in from the edge of the page's card (SwipeArrowView), as in Chrome and Edge. The page itself never
/// slides with the fingers, as Safari's does: that's foreign on Windows.
/// </summary>
public sealed partial class MainWindow
{
    private SwipeNav? _swipe;
    private WebView2? _swipeView;
    private SwipeArrowView? _swipeArrow;
    private bool _swipeNowhere;         // this swipe's way has nowhere to go (no page back, or forward)
    private BrowserTab? _swipeTab;       // the tab swiped on (null in Peek)
    private BrowserTab? _swipeCloses;    // swiping back closes the tab, back to this one, the tab whose link opened it
    private DispatcherQueueTimer? _swipeLost;

    // A run of wheel events, until they stop for as long as the Library's swipe waits (SwipeEndMs), is a swipe if it
    // starts sideways, without Ctrl (zoom) or Shift (a mouse wheel scrolling sideways), and nothing under it would
    // take it: an element that could scroll that way, one with overscroll-behavior (as pages say "no swipes here"),
    // or a page that handles the wheel itself. Its movement goes once a frame.
    private static string SwipeScript() => $$"""
          {
            let run = 0, ax = 0, ay = 0, owed = 0, frame = 0, pause = 0;
            const keeps = (e, dx) => {
              const top = document.scrollingElement || document.documentElement;
              const path = e.composedPath().filter((n) => n instanceof Element);
              if (!path.includes(top)) path.push(top);
              for (const el of path) {
                const s = getComputedStyle(el);
                const isTop = el === top;
                if (!isTop && s.overflowX !== 'auto' && s.overflowX !== 'scroll') continue;
                if (s.overscrollBehaviorX !== 'auto') return true;
                const max = el.scrollWidth - el.clientWidth;
                if (max <= 1 || (isTop && (s.overflowX === 'hidden' || s.overflowX === 'clip'))) continue;
                const rtl = s.direction === 'rtl';
                if (dx < 0 ? el.scrollLeft > (rtl ? -max : 0) + 1 : el.scrollLeft < (rtl ? 0 : max) - 1) return true;
              }
              return false;
            };
            const flush = () => { frame = 0; if (owed) { post(token + ':swipe:' + owed); owed = 0; } };
            const finish = (how, next) => {
              if (run === 1) { if (frame) cancelAnimationFrame(frame); flush(); post(token + ':swipe:' + how); }
              run = next; ax = ay = owed = 0;
            };
            window.addEventListener('wheel', (e) => {
              if (!e.isTrusted || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey) return;
              clearTimeout(pause);
              pause = setTimeout(() => finish('end', 0), {{SwipeEndMs}});
              if (run === -1) return;
              const unit = (e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? innerWidth : 1) * devicePixelRatio;
              const dx = e.deltaX * unit;
              if (run === 0) {
                ax += dx; ay += e.deltaY * unit;
                if (Math.abs(ax) + Math.abs(ay) < 8) return;
                if (Math.abs(ax) <= Math.abs(ay) || e.defaultPrevented || keeps(e, ax)) { run = -1; return; }
                run = 1; owed = ax;
              } else owed += dx;
              setTimeout(() => { if (run === 1 && e.defaultPrevented) finish('cancel', -1); }, 0);
              if (!frame) frame = requestAnimationFrame(flush);
            }, { passive: true });
          }
        """;

    private void OnSwipeMessage(BrowserTab? source, string what)
    {
        // Peek's page reports with no tab.
        var view = source?.View ?? _peekView;
        if (view?.CoreWebView2 is null) return;
        if (what is "end" or "cancel")
        {
            if (view == _swipeView) EndSwipe(letGo: what == "end");
            return;
        }
        if (!double.TryParse(what, NumberStyles.Float, CultureInfo.InvariantCulture, out var pixels) || pixels == 0) return;

        if (_swipe is null || _swipeView != view)
        {
            EndSwipe(letGo: false);
            _swipeView = view;
            StartSwipe(source, view, way: pixels < 0 ? -1 : 1);
        }
        // In case "end" never comes (the page went away mid-swipe).
        if (_swipeLost is null)
        {
            _swipeLost = DispatcherQueue.CreateTimer();
            _swipeLost.Interval = TimeSpan.FromMilliseconds(600);
            _swipeLost.IsRepeating = false;
            _swipeLost.Tick += (_, _) => EndSwipe(letGo: false);
        }
        _swipeLost.Start();

        if (_swipeNowhere || _swipe is null) return;
        var ms = _libraryClock.Elapsed.TotalMilliseconds;
        _swipe.Move(pixels / (view.XamlRoot?.RasterizationScale ?? 1), ms);
        SwipeLog($"page swipe {pixels:0.#} moved {_swipe.Progress:0.###} speed {_swipe.Speed:0}");
        if (_swipe.Direction == 0) return;
        var closes = _swipe.Direction < 0 && !view.CanGoBack && _swipeCloses is not null;
        if (!(_swipe.Direction < 0 ? view.CanGoBack || closes : view.CanGoForward))
        {
            _swipeNowhere = true;
            return;
        }
        _swipeArrow?.Follow(_swipe.Direction, _swipe.Progress, _swipe.GoesThrough, closes);
    }

    /// <summary>A swipe's first movement: it brings in the arrow.</summary>
    private void StartSwipe(BrowserTab? tab, WebView2 view, int way)
    {
        _swipeTab = tab;
        _swipeCloses = way < 0 && !view.CanGoBack ? OpenerToSwipeBackTo(tab) : null;
        _swipe = new SwipeNav(ScreenLongSide());
        _swipeArrow = CardOf(view)?.Swipe;
    }

    /// <summary>
    /// With Settings › Tabs' "Swipe back closes a tab a link opened": the tab whose link opened <paramref name="tab"/>, if
    /// it's still open, for a back swipe from its first page to close it and go back to.
    /// </summary>
    private BrowserTab? OpenerToSwipeBackTo(BrowserTab? tab)
    {
        if (!Settings.Current.SwipeBackClosesOpened || tab is not { Place: TabPlace.Regular }) return null;
        if (tab.OpenedFrom is not { } weak || !weak.TryGetTarget(out var from)) return null;
        return AllTabs.Contains(from) ? from : null;
    }

    /// <summary>Closes a tab a link opened, and the tab whose link it was comes back (not if you keep its page's changes).</summary>
    private async void CloseToOpener(BrowserTab tab, BrowserTab opener)
    {
        if (!AllTabs.Contains(tab) || !await MayLeaveAsync([tab])) return;
        // First, so closing it doesn't bring its neighbour forward on the way.
        if (AllTabs.Contains(opener)) Activate(opener);
        RemoveTab(tab);
    }

    /// <summary>Let go far enough or flicked, the page goes back or forward; otherwise the arrow springs back out.</summary>
    private void EndSwipe(bool letGo)
    {
        _swipeLost?.Stop();
        var (swipe, view, arrow) = (_swipe, _swipeView, _swipeArrow);
        var nowhere = _swipeNowhere;
        var (tab, closesTo) = (_swipeTab, _swipeCloses);
        _swipeTab = _swipeCloses = null;
        _swipe = null;
        _swipeView = null;
        _swipeArrow = null;
        _swipeNowhere = false;
        if (swipe is null) return;
        var through = letGo && !nowhere && swipe.GoesThrough && view is not null;
        SwipeLog($"page swipe let go {letGo} at {swipe.Progress:0.###} speed {swipe.Speed:0}: {(through ? "through" : "back")}");
        FlushSwipeLog();
        if (through)
        {
            if (swipe.Direction < 0 && view!.CanGoBack) view.GoBack();
            else if (swipe.Direction < 0 && tab is not null && closesTo is not null) CloseToOpener(tab, closesTo);
            else if (swipe.Direction > 0 && view!.CanGoForward) view.GoForward();
            arrow?.GoThrough();
        }
        else arrow?.Retract(swipe.ArrowSpeed);
    }

    /// <summary>The longer side of the screen the window is on, in DIPs: a swipe goes through at a share of it.</summary>
    private double ScreenLongSide()
    {
        var bounds = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).OuterBounds;
        var scale = Content.XamlRoot?.RasterizationScale ?? 1;
        return Math.Max(bounds.Width, bounds.Height) / scale;
    }

    private static PageCardView? CardOf(DependencyObject element)
    {
        for (var at = VisualTreeHelper.GetParent(element); at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is PageCardView card) return card;
        return null;
    }
}
