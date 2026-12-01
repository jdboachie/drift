using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Drift;

/// <summary>The page with no tab in front (EmptyPageView.xaml): each thing you can do on the left, its keys on the right.</summary>
public sealed partial class EmptyPageView : UserControl
{
    public EmptyPageView() => InitializeComponent();

    internal void Show(IReadOnlyList<EmptyPage.Row> rows)
    {
        Rows.Children.Clear();
        foreach (var row in rows)
        {
            var line = new Grid { MinHeight = 32 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // The words give way before the keys do.
            line.Children.Add(new TextBlock
            {
                Text = row.Label,
                FontSize = 14,
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)Application.Current.Resources["DriftSecondaryTextBrush"],
            });
            var keys = new Keycaps(row.Keys) { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(keys, 1);
            line.Children.Add(keys);
            Rows.Children.Add(line);
        }
    }
}
