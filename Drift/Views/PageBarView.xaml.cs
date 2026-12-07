using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Drift;

/// <summary>The bar on top of a page (PageBarView.xaml); PageBars.cs fills it in and handles what's done in it.</summary>
public sealed partial class PageBarView : UserControl
{
    public PageBarView()
    {
        InitializeComponent();
        // Its colours, set from the page each time it's shown (PageBars.ShowPageBar).
        Row.Background = Fill;
        foreach (var button in new[] { SidebarToggleButton, BackButton, ForwardButton, ReloadButton, WarningButton, CopyLinkButton, SiteSettingsButton,
                     PeekSplitButton, PeekTabButton, PeekCloseButton })
            button.Foreground = IconBrush;
        TitleRun.Foreground = SecondaryBrush;
        ZoomText.Foreground = SecondaryBrush;
        Lane.Clearance = Clearance;
        // What it keeps clear of changed size: the lane doesn't hear of it otherwise, being a sibling.
        Tools.SizeChanged += (_, _) => Lane.InvalidateMeasure();
        WindowButtons.SizeChanged += (_, _) => Lane.InvalidateMeasure();
        PeekButtons.SizeChanged += (_, _) => Lane.InvalidateMeasure();
    }

    /// <summary>The window it's in, whose code handles what's done in it (set before it loads).</summary>
    internal MainWindow Owner { get; set; } = null!;

    /// <summary>Which of the window's pages it's on: 0 for the first (a page on its own), up to 3 in a split; -1 for Peek's.</summary>
    internal int Pane { get; set; }

    /// <summary>The page's colour, and its words, the title after the site and its icons over it (Core/PageBar.cs).</summary>
    internal SolidColorBrush Fill { get; } = new();
    internal SolidColorBrush TextBrush { get; } = new();
    internal SolidColorBrush SecondaryBrush { get; } = new();
    internal SolidColorBrush IconBrush { get; } = new();

    /// <summary>The pointer's on it: copy link and site settings show either side of the address.</summary>
    internal bool Hovered { get; set; }

    /// <summary>Its page is a website's, so it has those to show.</summary>
    internal bool HasSite { get; set; }

    // From the address to the buttons before it (the tools after it have their own margin).
    private const double Gap = 4;

    /// <summary>How much of the row's ends the address keeps clear of: the buttons before it, and the tools and window (or Peek's) buttons after it.</summary>
    private (double Before, double After) Clearance()
    {
        static double Width(UIElement e) => e.Visibility == Visibility.Visible ? e.DesiredSize.Width : 0;
        var before = Buttons.Padding.Left + Width(SidebarToggleButton) + Width(BackButton) + Width(ForwardButton) + Width(ReloadButton) + Gap;
        return (before, Width(Tools) + Width(PeekButtons) + Width(WindowButtons));
    }
}

/// <summary>
/// The page bar's address, laid over its whole row: centred on the row when there's room for it, else moved only as far
/// as it must to keep clear of the buttons on either side (<see cref="Clearance"/>), and no wider than the room between
/// them, where its words are cut. As Dia, Safari and Arc centre theirs.
/// </summary>
public sealed partial class AddressLane : Panel
{
    /// <summary>How much of the row's ends to keep clear of, from what's there as it's measured.</summary>
    internal Func<(double Before, double After)> Clearance { get; set; } = () => (0, 0);

    /// <summary>The widest the address can be: the room between the buttons on either side, when last laid out.</summary>
    internal double Room { get; private set; }

    /// <summary>The address moved or changed size: what's left of the row to drag the window by has changed.</summary>
    internal event EventHandler? Placed;

    private Rect _placed;

    protected override Size MeasureOverride(Size available)
    {
        var (before, after) = Clearance();
        var width = double.IsFinite(available.Width) ? available.Width : ActualWidth;
        Room = Math.Max(0, width - before - after);
        var height = 0.0;
        foreach (var child in Children)
        {
            child.Measure(new Size(Room, available.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        // It takes no width of its own: the row's buttons decide the row's.
        return new Size(0, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (before, after) = Clearance();
        var room = Math.Max(0, final.Width - before - after);
        foreach (var child in Children)
        {
            if (room != Room)
            {
                Room = room;
                child.Measure(new Size(room, final.Height));
            }
            var width = Math.Min(child.DesiredSize.Width, room);
            var left = Math.Max(before, Math.Min((final.Width - width) / 2, final.Width - after - width));
            var place = new Rect(left, 0, width, final.Height);
            child.Arrange(place);
            if (place != _placed)
            {
                _placed = place;
                Placed?.Invoke(this, EventArgs.Empty);
            }
        }
        return final;
    }
}
