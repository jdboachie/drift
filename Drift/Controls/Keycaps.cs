using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Drift;

/// <summary>
/// A shortcut's keys as keycaps side by side ("Ctrl" "Shift" "T"): Settings › Shortcuts, and the page with no tab in front
/// (EmptyPageView).
/// </summary>
public sealed class Keycaps : StackPanel
{
    public Keycaps()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
    }

    public Keycaps(IEnumerable<string> keys) : this() => Show(keys);

    /// <summary>These keys, in place of any shown before.</summary>
    public void Show(IEnumerable<string> keys)
    {
        Children.Clear();
        foreach (var key in keys) Children.Add(Keycap(key));
    }

    private static Border Keycap(string key) => new()
    {
        MinWidth = 24,
        Padding = new Thickness(6, 1, 6, 2),
        CornerRadius = new CornerRadius(4),
        BorderThickness = new Thickness(1),
        BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"],
        Background = (Brush)Application.Current.Resources["ControlFillColorSecondaryBrush"],
        Child = new TextBlock { Text = key, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center },
    };
}
