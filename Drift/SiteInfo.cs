using System;
using System.Linq;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.UI.ViewManagement;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace Drift;

/// <summary>
/// Site settings' popover (AddressBarView's SiteInfoTip), as Arc for Windows' own: Share and Copy link up top, the site's
/// switches and zoom, and the site, whose row goes in to its details (permissions, clearing its data). A TeachingTip, so
/// its tail, surface, shadow and open and close are WinUI's, and the tail stays on its button if the layout moves.
/// </summary>
public sealed partial class MainWindow
{
    // The button site settings was opened from in the sidebar: the padlock, or the pill's sliders (the default).
    private FrameworkElement? _siteInfoOpener;
    // When it last closed, and from which button: the press that light-dismisses it also lands on its button, which
    // shouldn't open it again.
    private DateTime _siteInfoClosedAt;
    private FrameworkElement? _siteInfoClosedFrom;

    private static bool AnimationsOn => new UISettings().AnimationsEnabled;

    /// <summary>Opens it under <paramref name="target"/>, its tail pointing at it, or closes it if it's open there already.</summary>
    private void OpenSiteInfo(FrameworkElement target)
    {
        var tip = AddressBar.SiteInfoTip;
        if (tip.IsOpen && tip.Target == target)
        {
            tip.IsOpen = false;
            return;
        }
        if (target == _siteInfoClosedFrom && DateTime.UtcNow - _siteInfoClosedAt < TimeSpan.FromMilliseconds(250)) return;
        if (ActiveSite is null || _active?.View.CoreWebView2 is null) return;
        SiteInfo_Opening(tip, EventArgs.Empty);
        // The window's light or dark, as Arc's popover is: it lives in the sidebar's pill, whose theme can be the page's.
        tip.RequestedTheme = Root.ActualTheme;
        tip.Target = target;
        tip.IsOpen = true;
        if (!_siteInfoOpen) SidebarMenu_Opened(tip, EventArgs.Empty);
        _siteInfoOpen = true;
        ShowSiteSettingsButton();
        ShowPageBars();
    }

    /// <summary>The pill's sliders.</summary>
    internal void SiteInfoButton_Click(object sender, RoutedEventArgs e)
    {
        _siteInfoBar = null;
        _siteInfoOpener = AddressBar.SiteInfoButton;
        OpenSiteInfo(AddressBar.SiteInfoButton);
    }

    internal void SiteInfo_Closed(TeachingTip sender, TeachingTipClosedEventArgs e)
    {
        _siteInfoClosedAt = DateTime.UtcNow;
        _siteInfoClosedFrom = sender.Target;
        _siteInfoOpen = false;
        _siteInfoBar = null;
        _siteInfoOpener = null;
        SidebarMenu_Closed(sender, EventArgs.Empty);
        ShowSiteSettingsButton();
        ShowPageBars();
    }

    /// <summary>
    /// The first view or the site's details: the one coming slides 24px in from the side it's on and fades in, 200ms,
    /// as a drill-in does; none of that as it opens.
    /// </summary>
    private void ShowSiteInfoView(bool details, bool animate)
    {
        var show = details ? (FrameworkElement)AddressBar.SiteInfoDetails : AddressBar.SiteInfoFirst;
        var hide = details ? (FrameworkElement)AddressBar.SiteInfoFirst : AddressBar.SiteInfoDetails;
        hide.Visibility = Visibility.Collapsed;
        show.Visibility = Visibility.Visible;
        ElementCompositionPreview.SetIsTranslationEnabled(show, true);
        var visual = ElementCompositionPreview.GetElementVisual(show);
        visual.StopAnimation("Translation");
        visual.StopAnimation("Opacity");
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
        visual.Opacity = 1;
        if (!animate || !AnimationsOn) return;
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.23f, 1), new Vector2(0.32f, 1));
        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0, new Vector3(details ? 24 : -24, 0, 0));
        slide.InsertKeyFrame(1, Vector3.Zero, ease);
        slide.Duration = TimeSpan.FromMilliseconds(200);
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, ease);
        fade.Duration = TimeSpan.FromMilliseconds(200);
        visual.StartAnimation("Translation", slide);
        visual.StartAnimation("Opacity", fade);
    }

    internal void SiteDetails_Click(object sender, RoutedEventArgs e)
    {
        ShowSiteInfoView(details: true, animate: true);
        AddressBar.SiteInfoBackButton.Focus(FocusState.Programmatic);
    }

    internal void SiteInfoBack_Click(object sender, RoutedEventArgs e)
    {
        ShowSiteInfoView(details: false, animate: true);
        AddressBar.SiteDetailsButton.Focus(FocusState.Programmatic);
    }

    /// <summary>Windows' share for the page, once the popover's out of its way.</summary>
    internal void SiteShare_Click(object sender, RoutedEventArgs e)
    {
        AddressBar.SiteInfoTip.IsOpen = false;
        AddressShare_Click(sender, e);
    }

    private DispatcherQueueTimer? _siteCopiedTimer;

    /// <summary>The page's address to the clipboard; the button says Copied, with a tick, for 1.5s.</summary>
    internal void SiteCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!CopyCurrentLink()) return;
        AddressBar.SiteCopyGlyph.Glyph = CopiedGlyph;
        AddressBar.SiteCopyText.Text = "Copied";
        if (_siteCopiedTimer is null)
        {
            _siteCopiedTimer = DispatcherQueue.CreateTimer();
            _siteCopiedTimer.Interval = TimeSpan.FromSeconds(1.5);
            _siteCopiedTimer.IsRepeating = false;
            _siteCopiedTimer.Tick += (_, _) =>
            {
                AddressBar.SiteCopyGlyph.Glyph = LinkGlyph;
                AddressBar.SiteCopyText.Text = "Copy link";
            };
        }
        _siteCopiedTimer.Stop();
        _siteCopiedTimer.Start();
    }

    // ── Automatic picture-in-picture, per site ──

    private string? _sitePipSite;
    private bool _showingSitePip;

    /// <summary>The switch for this site; only while automatic picture-in-picture is on in Settings, and for web pages.</summary>
    private void ShowSitePip(Uri page)
    {
        _sitePipSite = AutoPip.SiteOf(page.AbsoluteUri);
        var shows = Settings.Current.AutoPictureInPicture && _sitePipSite is not null;
        AddressBar.SitePipRow.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (!shows) return;
        _showingSitePip = true;
        AddressBar.SitePipSwitch.IsOn = !AutoPip.IsOffFor(Settings.Current.AutoPipOffSites, page.AbsoluteUri);
        _showingSitePip = false;
    }

    internal void SitePip_Toggled(object sender, RoutedEventArgs e)
    {
        if (_showingSitePip || _sitePipSite is not { } site) return;
        var on = AddressBar.SitePipSwitch.IsOn;
        Settings.Update(s =>
        {
            s.AutoPipOffSites.RemoveAll(h => string.Equals(h, site, StringComparison.OrdinalIgnoreCase));
            if (!on) s.AutoPipOffSites.Add(site);
        });
    }

    // ── Zoom ──

    /// <summary>The level, and what − + and the level can do at it.</summary>
    private void ShowSiteZoom()
    {
        var zoom = _active?.Zoom ?? 1;
        var zoomed = PageZoom.IsZoomed(zoom);
        var label = PageZoom.Label(zoom);
        AddressBar.SiteZoomText.Text = label;
        AddressBar.SiteZoomOutButton.IsEnabled = PageZoom.CanZoomOut(zoom);
        AddressBar.SiteZoomInButton.IsEnabled = PageZoom.CanZoomIn(zoom);
        AddressBar.SiteZoomLevel.IsEnabled = zoomed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AddressBar.SiteZoomLevel, zoomed ? $"Zoom {label}, reset to 100%" : $"Zoom {label}");
        ToolTipService.SetToolTip(AddressBar.SiteZoomLevel, zoomed ? "Reset to 100%" : null);
        if (!zoomed) ShowSiteZoomReset(false);
    }

    /// <summary>Hovered, the level says what a click does: Reset, in its place.</summary>
    private void ShowSiteZoomReset(bool reset)
    {
        AddressBar.SiteZoomText.Opacity = reset ? 0 : 1;
        AddressBar.SiteZoomResetText.Opacity = reset ? 1 : 0;
    }

    internal void SiteZoomLevel_PointerEntered(object sender, PointerRoutedEventArgs e) => ShowSiteZoomReset(AddressBar.SiteZoomLevel.IsEnabled);

    internal void SiteZoomLevel_PointerExited(object sender, PointerRoutedEventArgs e) => ShowSiteZoomReset(false);

    internal void SiteZoomIn_Click(object sender, RoutedEventArgs e) => ZoomFromSiteInfo(sender, () => SendPageKeys(VkControl, VkPlus));

    internal void SiteZoomOut_Click(object sender, RoutedEventArgs e) => ZoomFromSiteInfo(sender, () => SendPageKeys(VkControl, VkMinus));

    internal void SiteZoomReset_Click(object sender, RoutedEventArgs e) => ZoomFromSiteInfo(sender, ResetZoom);

    /// <summary>The window full screen (or back), as Edge's zoom row has it; the popover goes first.</summary>
    internal void SiteFullScreen_Click(object sender, RoutedEventArgs e)
    {
        AddressBar.SiteInfoTip.IsOpen = false;
        ToggleFullScreen();
    }

    /// <summary>
    /// Zooms the page by its own keys (SendPageKeys, which puts the keyboard in the page for them), then gives the keyboard
    /// back to the popover's button, so pressing again goes on zooming. The level updates as the page reports it.
    /// </summary>
    private void ZoomFromSiteInfo(object sender, Action zoom)
    {
        zoom();
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(150);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (!AddressBar.SiteInfoTip.IsOpen) return;
            var back = sender as Control;
            if (back is null || !back.IsEnabled) back = new Control[] { AddressBar.SiteZoomInButton, AddressBar.SiteZoomOutButton }.FirstOrDefault(c => c.IsEnabled);
            back?.Focus(FocusState.Programmatic);
        };
        timer.Start();
    }
}
