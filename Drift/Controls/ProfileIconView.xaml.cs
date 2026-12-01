using System.Numerics;
using Drift.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Drift;

/// <summary>A Profile in the sidebar's switcher (ProfileIconView.xaml).</summary>
public sealed partial class ProfileIconView : UserControl
{
    public static readonly DependencyProperty ProfileProperty = DependencyProperty.Register(
        nameof(Profile), typeof(Profile), typeof(ProfileIconView), new PropertyMetadata(null));

    public ProfileIconView() => InitializeComponent();

    /// <summary>The Profile it's the icon of.</summary>
    public Profile? Profile
    {
        get => (Profile?)GetValue(ProfileProperty);
        set => SetValue(ProfileProperty, value);
    }

    /// <summary>The Profile you're on full, the others faded (ProfileOrder.IconStrength).</summary>
    public static double Strength(bool current) => ProfileOrder.IconStrength(current);

    /// <summary>Its symbol: one chosen for it.</summary>
    public static Visibility ShowsGlyph(string? icon) => Ui.Shown(icon is not null && CustomIcon.IsSymbol(icon));
    /// <summary>A dot of its own: it has no icon (two globes side by side can't be told apart).</summary>
    public static Visibility ShowsOwnDot(string? icon) => Ui.Shown(icon is null);

    // Among the switcher's dots: the icon shrinks into the dot as the dot comes in.
    public static double FaceOpacity(bool dot) => dot ? 0 : 1;
    public static Vector3 FaceScale(bool dot) => dot ? new Vector3(0.3f, 0.3f, 1) : Vector3.One;
    public static double DotOpacity(bool dot) => dot ? 1 : 0;

    /// <summary>Among dots, no fill on hover: the icon coming forward is its hover, as in Zen.</summary>
    public static Style ButtonStyle(double slot) =>
        (Style)Application.Current.Resources[slot < ProfileOrder.IconWidth / 2 ? "BareButtonStyle" : "IconButtonStyle"];

    // What's done in it, handled by the window it's in.
    private void Profile_PointerEntered(object sender, PointerRoutedEventArgs e) { if (Profile is { } p) MainWindow.Of(this).ProfileIcon_Hover(p, over: true); }
    private void Profile_PointerExited(object sender, PointerRoutedEventArgs e) { if (Profile is { } p) MainWindow.Of(this).ProfileIcon_Hover(p, over: false); }
    private void Profile_Click(object sender, RoutedEventArgs e) => MainWindow.Of(this).ProfileIcon_Click(sender, e);
    private void ProfileMenu_Opening(object? sender, object e) => MainWindow.Of(this).ProfileMenu_Opening(sender, e);
    private void SidebarMenu_Closed(object? sender, object e) => MainWindow.Of(this).SidebarMenu_Closed(sender, e);
    private void SidebarMenu_Opened(object? sender, object e) => MainWindow.Of(this).SidebarMenu_Opened(sender, e);
}
