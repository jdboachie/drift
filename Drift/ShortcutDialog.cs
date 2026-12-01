using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace Drift;

/// <summary>
/// Changing a shortcut (Settings › Shortcuts): a dialog named for what it does, its keys large in the middle. Keys pressed
/// take their place as they're pressed, pressed in while they're held; keys that can't be used stay there in red, with
/// why, till the next try. ⌫ beside them leaves it with none. Nothing is kept until Done (or Enter); Esc leaves it as it
/// was. Reset to puts back the keys it came with.
/// </summary>
internal sealed class ShortcutDialog
{
    // Keys that already mean something everywhere text is edited, or close the window.
    private static readonly HashSet<Shortcut> Reserved = new()
    {
        new(VirtualKey.C, true, false, false), new(VirtualKey.V, true, false, false),
        new(VirtualKey.X, true, false, false), new(VirtualKey.A, true, false, false),
        new(VirtualKey.Z, true, false, false), new(VirtualKey.Y, true, false, false),
        new(VirtualKey.F4, false, false, true),
    };

    private const string Prompt = "Press a new key combination to replace the current one.";
    private const string PromptForNone = "Press the keys you’d like to use.";

    private readonly ShortcutAction _action;
    private readonly ContentDialog _dialog;
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    private readonly Keycaps _keys = new(large: true) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // The keys, made smaller if they don't fit; what shakes when keys are refused (Refuse).
    private readonly Viewbox _fit;
    private readonly TextBlock _none = new()
    {
        Text = "No shortcut",
        FontSize = 14,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Button _clear;
    private readonly Button _reset;
    private Button? _done;
    // The keys it'll have once Done is pressed.
    private Shortcut? _pending;
    // Keys just pressed that can't be used, shown in red in their place till the next try, and why.
    private Shortcut? _refused;
    private string? _problem;
    // Modifiers are being held, showing on their own till a key comes or they're let go.
    private bool _holding;
    private bool _changed;

    private ShortcutDialog(XamlRoot root, ShortcutAction action)
    {
        _action = action;
        _pending = Settings.ShortcutFor(action);
        var secondary = (Brush)Application.Current.Resources["DriftSecondaryTextBrush"];
        _message.Foreground = secondary;
        _none.Foreground = secondary;

        _clear = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 14 },
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(_clear, "Remove shortcut");
        AutomationProperties.SetName(_clear, "Remove shortcut");
        // Greyed out once there's nothing to remove, it hands focus on to Done, quietly.
        _clear.Click += (_, _) =>
        {
            Choose(null);
            _done?.Focus(FocusState.Pointer);
        };

        // "Reset to" quietly, the keys it'd go back to in the text's own colour.
        var resetText = new TextBlock();
        resetText.Inlines.Add(new Run { Text = "Reset to ", Foreground = secondary });
        resetText.Inlines.Add(new Run { Text = action.Default.ToString() });
        _reset = new Button { Content = resetText, HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 40 };
        AutomationProperties.SetName(_reset, $"Reset to {action.Default}");
        _reset.Click += (_, _) =>
        {
            Choose(action.Default);
            _done?.Focus(FocusState.Pointer);
        };

        var doneContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        doneContent.Children.Add(new TextBlock { Text = "Done" });
        doneContent.Children.Add(new FontIcon { Glyph = "", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var done = _done = new Button
        {
            Content = doneContent,
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 40,
        };
        AutomationProperties.SetName(done, "Done");
        done.Click += (_, _) => Finish();

        // The keys in the middle, ⌫ at the end of their row. Four keys at once (Ctrl+Alt+Shift+Tab) are made a little
        // smaller to fit beside it.
        var keysRow = new Grid { Height = 96, Margin = new Thickness(0, 8, 0, 8) };
        keysRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        keysRow.ColumnDefinitions.Add(new ColumnDefinition());
        keysRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        // Tall enough for a key pressed in (PressDepth) without its edge being cut off.
        _fit = new Viewbox { Child = _keys, StretchDirection = StretchDirection.DownOnly, Height = 62, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_fit, 1);
        Grid.SetColumn(_none, 1);
        Grid.SetColumn(_clear, 2);
        keysRow.Children.Add(_fit);
        keysRow.Children.Add(_none);
        keysRow.Children.Add(_clear);

        var buttons = new Grid { ColumnSpacing = 16 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(done, 1);
        buttons.Children.Add(_reset);
        buttons.Children.Add(done);

        var content = new StackPanel { Width = 340 };
        content.Children.Add(_message);
        content.Children.Add(keysRow);
        content.Children.Add(buttons);

        _dialog = new ContentDialog
        {
            XamlRoot = root,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = action.Name,
            Content = content,
        };
        _dialog.PreviewKeyDown += Dialog_PreviewKeyDown;
        _dialog.PreviewKeyUp += Dialog_PreviewKeyUp;
        // Focused without an outline (as a click leaves it), so keys pressed straight away are the shortcut's and Space is
        // Done. Tab brings the outline, as anywhere.
        _dialog.Opened += (_, _) => done.Focus(FocusState.Pointer);
        ShowPending();
    }

    /// <summary>Asks for <paramref name="action"/>'s new keys; true if they changed.</summary>
    public static async Task<bool> EditAsync(XamlRoot root, ShortcutAction action)
    {
        var editor = new ShortcutDialog(root, action);
        try
        {
            await editor._dialog.ShowAsync();
        }
        catch (Exception)
        {
            // Another dialog's already open: nothing is changed.
            return false;
        }
        return editor._changed;
    }

    /// <summary>
    /// The keys to be kept, shown, and the line above back to its prompt. <paramref name="pressed"/>: they've just been
    /// pressed, and show pressed in till each is let go (Dialog_PreviewKeyUp).
    /// </summary>
    private void Choose(Shortcut? shortcut, bool pressed = false)
    {
        _pending = shortcut;
        _refused = null;
        _problem = null;
        _holding = false;
        ShowPending(pressed);
    }

    /// <summary>
    /// What's to be kept, or keys just refused (in red, Done off till something that can be used is pressed); the line
    /// above, what to do or why not.
    /// </summary>
    private void ShowPending(bool pressed = false)
    {
        var shown = _refused ?? _pending;
        if (shown is { } keys) _keys.Show(keys.Parts(), pressed ? keys.Parts() : null, refused: _refused is not null);
        else _keys.Children.Clear();
        _keys.Visibility = Ui.Shown(shown is not null);
        _none.Visibility = Ui.Shown(shown is null);
        _clear.IsEnabled = shown is not null;
        _reset.IsEnabled = _refused is not null || _pending != _action.Default;
        AllowDone(_refused is null);
        Say(_problem);
    }

    /// <summary>
    /// Done on or off. Turned off while it has focus, focus would fall to ⌫, outlined, with its tooltip up over the dialog:
    /// it goes to Reset instead, quietly (Reset's always on while keys are refused), and comes back once Done's on again.
    /// </summary>
    private void AllowDone(bool on)
    {
        if (_done is null || _done.IsEnabled == on) return;
        if (!on && _done.FocusState != FocusState.Unfocused) _reset.Focus(FocusState.Pointer);
        _done.IsEnabled = on;
        if (on && _reset.FocusState != FocusState.Unfocused) _done.Focus(FocusState.Pointer);
    }

    /// <summary>
    /// Keys that can't be used stay where they are, in red, as PowerToys and Raycast leave them, with the line above
    /// saying why; and as they come up they shake their head once (a quick, fading side to side, about 300ms). With
    /// animation effects off, no shake (Spring.To): the red keys and the line say it.
    /// </summary>
    private void Refuse(Shortcut keys, string problem)
    {
        _refused = keys;
        _problem = problem;
        _holding = false;
        ShowPending(pressed: true);
        Spring.To(_fit, "Translation", Vector3.Zero, duration: 0.15, bounce: 0.8, velocity: new Vector3(400, 0, 0));
    }

    /// <summary>The line above the keys: what to do, or why those keys can't be used.</summary>
    private void Say(string? problem)
    {
        _message.Text = problem ?? (Settings.ShortcutFor(_action) is null ? PromptForNone : Prompt);
        _message.Foreground = (Brush)Application.Current.Resources[problem is null ? "DriftSecondaryTextBrush" : "SystemFillColorCriticalBrush"];
    }

    private void Finish()
    {
        if (_refused is not null) return;
        if (_pending != Settings.ShortcutFor(_action))
        {
            Settings.SetShortcut(_action, _pending);
            _changed = true;
        }
        _dialog.Hide();
    }

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>A modifier key's keycap name ("Ctrl", "Shift", "Alt"), or null for any other key.</summary>
    private static string? ModifierName(VirtualKey key) => key switch
    {
        VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl => "Ctrl",
        VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => "Shift",
        VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => "Alt",
        _ => null,
    };

    /// <summary>The modifiers held now, in a shortcut's order.</summary>
    private static List<string> HeldModifiers()
    {
        var held = new List<string>();
        if (Down(VirtualKey.Control)) held.Add("Ctrl");
        if (Down(VirtualKey.Menu)) held.Add("Alt");
        if (Down(VirtualKey.Shift)) held.Add("Shift");
        return held;
    }

    private void Dialog_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Esc is the dialog's own: it closes, keeping nothing.
        if (e.Key is VirtualKey.Escape or VirtualKey.LeftWindows or VirtualKey.RightWindows) return;
        var ctrl = Down(VirtualKey.Control);
        var shift = Down(VirtualKey.Shift);
        var alt = Down(VirtualKey.Menu);
        // Tab and Space by themselves move between the buttons and press them, as anywhere.
        if (e.Key is VirtualKey.Tab or VirtualKey.Space && !ctrl && !alt) return;
        e.Handled = true;
        // A key held down repeats: it was pressed once, and is answered once (one shake, not thirty a second).
        if (e.KeyStatus.WasKeyDown) return;
        if (e.Key == VirtualKey.Enter && !ctrl && !alt && !shift)
        {
            Finish();
            return;
        }

        // Modifiers on their own: a new try, shown pressed in as they're held, waiting for the key.
        if (ModifierName(e.Key) is not null)
        {
            _holding = true;
            _refused = null;
            _problem = null;
            AllowDone(true);
            var held = HeldModifiers();
            _keys.Show(held, held);
            _keys.Visibility = Visibility.Visible;
            _none.Visibility = Visibility.Collapsed;
            Say(null);
            return;
        }

        var shortcut = new Shortcut(e.Key, ctrl, shift, alt);
        if (Shortcut.KeyName(e.Key) is null)
        {
            Refuse(shortcut, "Use a letter, number, function key, Tab or punctuation key");
            return;
        }
        if (!ctrl && !alt && !shortcut.IsFunctionKey)
        {
            Refuse(shortcut, "Shortcuts need Ctrl or Alt");
            return;
        }
        if (Reserved.Contains(shortcut))
        {
            Refuse(shortcut, $"{shortcut} is already used everywhere in Windows");
            return;
        }
        if (Settings.ActionFor(shortcut) is { } other && other != _action)
        {
            Refuse(shortcut, $"{shortcut} is already used for {other.Name.ToLowerInvariant()}");
            return;
        }
        Choose(shortcut, pressed: true);
    }

    /// <summary>
    /// A key let go: its keycap comes back up. Modifiers let go with no key pressed with them: what's still held, or once
    /// nothing is, back to the keys it has.
    /// </summary>
    private void Dialog_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        var modifier = ModifierName(e.Key);
        if (modifier is not null && _holding)
        {
            e.Handled = true;
            var held = HeldModifiers();
            if (held.Count > 0)
            {
                _keys.Show(held, held);
                return;
            }
            _holding = false;
            ShowPending();
            return;
        }
        if ((modifier ?? Shortcut.KeyName(e.Key)) is { } name) _keys.Raise(name);
    }
}
