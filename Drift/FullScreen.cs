using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Drift;

/// <summary>
/// A page's own full screen (a video's full screen button, F11 on a game): the page fills the whole screen, as every
/// browser does, not just its card. Its view moves out of its card into a layer over the whole window
/// (FullScreenHost), square-cornered, and the window goes full screen. Back the same way when the page leaves full
/// screen (Esc, or its own button), or when you go to another tab, open the command bar or close the tab.
/// </summary>
public sealed partial class MainWindow
{
    private WebView2? _fullScreenView;
    // Where its view was, to go back to.
    private Panel? _fullScreenFrom;
    // The window was full screen already (Enter Full Screen): it stays so after.
    private bool _windowWasFullScreen;

    /// <summary>A page asks for full screen, or leaves it.</summary>
    private void WireFullScreen(WebView2 view, CoreWebView2 core)
    {
        core.ContainsFullScreenElementChanged += (_, _) =>
        {
            try
            {
                if (core.ContainsFullScreenElement) EnterPageFullScreen(view);
                else if (_fullScreenView == view) LeavePageFullScreen(askPage: false);
            }
            catch (System.Exception error)
            {
                App.LogCrash(error);
            }
        };
    }

    private void EnterPageFullScreen(WebView2 view)
    {
        if (_fullScreenView == view) return;
        if (_fullScreenView is not null) LeavePageFullScreen(askPage: true);
        if (view.Parent is not Panel from) return;
        _fullScreenView = view;
        _fullScreenFrom = from;
        _windowWasFullScreen = AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

        from.Children.Remove(view);
        FullScreenHost.Children.Add(view);
        FullScreenHost.Visibility = Visibility.Visible;
        SetCornerRadius(view, 0);
        if (!_windowWasFullScreen) AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        // Nothing of the window's own takes clicks over it: the title bar's drag strip runs along its top.
        UpdateDragRegions();
        view.Focus(FocusState.Programmatic);
    }

    /// <param name="askPage">
    /// Drift is ending it (another tab, the command bar): the page is told to leave full screen too, or it would still
    /// think it's in it, sized to the screen, back in its card.
    /// </param>
    private void LeavePageFullScreen(bool askPage)
    {
        if (_fullScreenView is not { } view) return;
        var from = _fullScreenFrom;
        _fullScreenView = null;
        _fullScreenFrom = null;

        FullScreenHost.Children.Remove(view);
        FullScreenHost.Visibility = Visibility.Collapsed;
        // Back to its card, unless it was closed meanwhile (its tab's gone, or Peek's).
        if (from is not null && from.XamlRoot is not null)
        {
            from.Children.Add(view);
            SetCornerRadius(view, 5);
        }
        if (!_windowWasFullScreen && AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen)
            AppWindow.SetPresenter(AppWindowPresenterKind.Default);
        UpdateDragRegions();

        if (askPage && view.CoreWebView2 is { } core)
        {
            try { _ = core.ExecuteScriptAsync("document.fullscreenElement && document.exitFullscreen()"); }
            catch { }
        }
    }

    /// <summary>A page going away (its tab closed, Peek dismissed): full screen ends with it.</summary>
    private void EndFullScreenOf(WebView2 view)
    {
        if (_fullScreenView != view) return;
        _fullScreenFrom = null;
        LeavePageFullScreen(askPage: false);
    }
}
