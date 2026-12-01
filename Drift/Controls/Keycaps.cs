using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Drift;

/// <summary>
/// A shortcut's keys as keycaps side by side ("Ctrl" "Shift" "T"): Settings › Shortcuts, and the page with no tab in front
/// (EmptyPageView). Large, they're the keys being set in a shortcut's dialog (ShortcutDialog): each a face on a darker
/// base, the face pressed in while the key itself is held, and red for keys that can't be used (as PowerToys' are).
/// </summary>
public sealed class Keycaps : StackPanel
{
    // A large key's face, and how far it sinks into its base while held: the base shows 3px below it, 1px pressed.
    private const double KeyHeight = 56;
    private const double BaseShows = 3;
    private const float PressDepth = 2;

    private readonly bool _large;

    public Keycaps(bool large = false)
    {
        _large = large;
        Orientation = Orientation.Horizontal;
        Spacing = large ? 8 : 4;
    }

    public Keycaps(IEnumerable<string> keys, bool large = false) : this(large) => Show(keys);

    /// <summary>
    /// These keys, in place of any shown before. Large: those in <paramref name="held"/> pressed in, and all of them red
    /// if they're <paramref name="refused"/>.
    /// </summary>
    public void Show(IEnumerable<string> keys, IEnumerable<string>? held = null, bool refused = false)
    {
        Children.Clear();
        var down = held?.ToHashSet() ?? [];
        foreach (var key in keys) Children.Add(_large ? LargeKeycap(key, down.Contains(key), refused) : Keycap(key));
    }

    /// <summary>
    /// A large key let go: its face comes back up, on the press feedback's spring (Spring.To; at once with animation
    /// effects off). Only the face moves; the base, and so the layout, stays where it is.
    /// </summary>
    public void Raise(string key)
    {
        if (Children.OfType<Grid>().FirstOrDefault(c => Equals(c.Tag, key)) is not { } cap) return;
        if (cap.Children[^1] is not Border face || face.Tag != Pressed) return;
        face.Tag = null;
        Spring.To(face, "Translation", Vector3.Zero, duration: 0.25, bounce: 0);
    }

    // Marks a large key's face that's pressed in.
    private static readonly object Pressed = new();

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

    private static Border Keycap(string key) => new()
    {
        MinWidth = 24,
        Padding = new Thickness(6, 1, 6, 2),
        CornerRadius = new CornerRadius(4),
        BorderThickness = new Thickness(1),
        BorderBrush = Resource("ControlStrokeColorDefaultBrush"),
        Background = Resource("ControlFillColorSecondaryBrush"),
        Child = new TextBlock { Text = key, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center },
    };

    private static Grid LargeKeycap(string key, bool pressed, bool refused)
    {
        // The base: the key's darker underside, showing below its face as the bottom edge WinUI's buttons have.
        var keyBase = new Border
        {
            Height = KeyHeight,
            CornerRadius = new CornerRadius(8),
            Background = Resource(refused ? "SystemFillColorCriticalBrush" : "ControlStrokeColorSecondaryBrush"),
        };
        // The face, opaque so the base doesn't show through it. Pressed, it's already down as it appears: the key was
        // down before it showed.
        var face = new Border
        {
            Tag = pressed ? Pressed : null,
            Height = KeyHeight - BaseShows,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(16, 0, 16, 0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Resource(refused ? "SystemFillColorCriticalBrush" : "ControlStrokeColorDefaultBrush"),
            Background = Resource(refused ? "SystemFillColorCriticalBackgroundBrush" : "ControlSolidFillColorDefaultBrush"),
            Translation = pressed ? new Vector3(0, PressDepth, 0) : Vector3.Zero,
        };
        var label = new TextBlock
        {
            Text = key,
            FontSize = 22,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (refused) label.Foreground = Resource("SystemFillColorCriticalBrush");
        face.Child = label;
        var cap = new Grid { Tag = key, MinWidth = 56, Height = KeyHeight };
        cap.Children.Add(keyBase);
        cap.Children.Add(face);
        return cap;
    }
}
