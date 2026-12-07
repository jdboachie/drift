using System;
using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Drift;

/// <summary>
/// A page's card (PageCardView.xaml): <see cref="Body"/>, what's written inside the tag, sits in its face. The card
/// itself is what moves (a split's springs, a drag), shadow and all. Inside the face, under the page, the page as it
/// last looked can show while it loads again (LastLooks.cs).
/// </summary>
[ContentProperty(Name = nameof(Body))]
public sealed partial class PageCardView : UserControl
{
    public PageCardView() => InitializeComponent();

    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(UIElement), typeof(PageCardView),
        new PropertyMetadata(null, (d, e) =>
        {
            // In the face, over its last look.
            var holder = ((PageCardView)d).BodyHolder;
            if (e.OldValue is UIElement old) holder.Children.Remove(old);
            if (e.NewValue is UIElement body) holder.Children.Insert(0, body);
        }));

    public UIElement? Body { get => (UIElement?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    /// <summary>The bar over the page (PageBarView), when Settings puts back, forward and the address there; null for none.</summary>
    public UIElement? Bar
    {
        get => BarHolder.Content as UIElement;
        set => BarHolder.Content = value;
    }

    public static readonly DependencyProperty LiftProperty = DependencyProperty.Register(
        nameof(Lift), typeof(double), typeof(PageCardView),
        new PropertyMetadata(10.0, (d, e) => ((PageCardView)d).Caster.Translation = new Vector3(0, 0, (float)(double)e.NewValue)));

    /// <summary>How high the card floats, so how far its shadow falls: 10 for a page in the window, more over a page.</summary>
    public double Lift { get => (double)GetValue(LiftProperty); set => SetValue(LiftProperty, value); }

    // ───────────────────────── A page's last look ─────────────────────────

    /// <summary>How much of the page's last look shows while it loads again: enough to know it, faded so it reads as not ready.</summary>
    private const double LastLookOpacity = 0.5;

    private DispatcherQueueTimer? _lastLookGone;

    /// <summary>The page as it last looked, faded, under the page while it loads again (LastLooks.cs).</summary>
    internal void ShowLastLook(ImageSource picture)
    {
        _lastLookGone?.Stop();
        Picture.Source = picture;
        Ui.StopFade(PictureLayer, LastLookOpacity);
        PictureLayer.Visibility = Visibility.Visible;
    }

    internal void HideLastLook()
    {
        _lastLookGone?.Stop();
        PictureLayer.Visibility = Visibility.Collapsed;
        Picture.Source = null;
        Ui.StopFade(PictureLayer, 1);
    }

    /// <summary>Once the page has faded in over it.</summary>
    internal void HideLastLookSoon()
    {
        if (_lastLookGone is null)
        {
            _lastLookGone = DispatcherQueue.CreateTimer();
            _lastLookGone.IsRepeating = false;
            _lastLookGone.Interval = TimeSpan.FromMilliseconds(200);
            _lastLookGone.Tick += (_, _) => HideLastLook();
        }
        _lastLookGone.Start();
    }
}
