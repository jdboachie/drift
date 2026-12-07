using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Drift;

/// <summary>The window buttons (CaptionButtonsView.xaml), wherever they sit; the window does what they ask.</summary>
public sealed partial class CaptionButtonsView : UserControl
{
    public CaptionButtonsView() => InitializeComponent();

    public static readonly DependencyProperty StartCornerProperty = DependencyProperty.Register(
        nameof(StartCorner), typeof(CornerRadius), typeof(CaptionButtonsView),
        new PropertyMetadata(default(CornerRadius), (d, e) => ((CaptionButtonsView)d).MinimizeButton.CornerRadius = (CornerRadius)e.NewValue));

    /// <summary>Minimize's corners, where the buttons meet a rounded corner of what they're in.</summary>
    public CornerRadius StartCorner { get => (CornerRadius)GetValue(StartCornerProperty); set => SetValue(StartCornerProperty, value); }

    public static readonly DependencyProperty EndCornerProperty = DependencyProperty.Register(
        nameof(EndCorner), typeof(CornerRadius), typeof(CaptionButtonsView),
        new PropertyMetadata(default(CornerRadius), (d, e) => ((CaptionButtonsView)d).CloseButton.CornerRadius = (CornerRadius)e.NewValue));

    /// <summary>Close's corners: the page's card is rounded where its bar's close button sits.</summary>
    public CornerRadius EndCorner { get => (CornerRadius)GetValue(EndCornerProperty); set => SetValue(EndCornerProperty, value); }

    public static readonly DependencyProperty ButtonWidthProperty = DependencyProperty.Register(
        nameof(ButtonWidth), typeof(double), typeof(CaptionButtonsView),
        new PropertyMetadata(46d, (d, e) =>
        {
            var view = (CaptionButtonsView)d;
            foreach (var button in new[] { view.MinimizeButton, view.MaximizeButton, view.CloseButton }) button.Width = (double)e.NewValue;
        }));

    /// <summary>Each button's width: Windows' 46 by default; on the page's bar, its height, so each is square.</summary>
    public double ButtonWidth { get => (double)GetValue(ButtonWidthProperty); set => SetValue(ButtonWidthProperty, value); }

    /// <summary>Maximize, or Restore while the window's maximized.</summary>
    internal void ShowMaximized(bool maximized)
    {
        MaximizeGlyph.Glyph = maximized ? "" : "";
        AutomationProperties.SetName(MaximizeButton, maximized ? "Restore" : "Maximize");
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => MainWindow.Of(this).Minimize_Click(sender, e);
    private void Maximize_Click(object sender, RoutedEventArgs e) => MainWindow.Of(this).Maximize_Click(sender, e);
    private void Close_Click(object sender, RoutedEventArgs e) => MainWindow.Of(this).CloseWindow_Click(sender, e);
}
