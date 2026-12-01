using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Drift;

/// <summary>
/// The window's acrylic, like the Start menu's (DesktopAcrylicBackdrop), but letting more of what's behind through: Windows'
/// own tint and luminosity for the theme, each scaled by <see cref="Clearness"/>. (Read from the controller, light: tint
/// #FCFCFC at 0, luminosity 0.85, so the luminosity is what makes it look solid.) Nothing is drawn over it: the window's
/// own brush is transparent. It follows light and dark, and turns
/// solid while the window isn't active, as Windows' does.
/// </summary>
internal sealed class ClearAcrylicBackdrop : SystemBackdrop
{
    /// <summary>
    /// How much of Windows' own tint and luminosity is kept: light, 0.85 → 0.75 (2026-11-27: "a bit more transparent";
    /// at 0.68, "take it up a bit.. 70 something").
    /// </summary>
    public const float Clearness = 0.88f;

    private DesktopAcrylicController? _acrylic;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        _acrylic = new DesktopAcrylicController();
        _acrylic.SetSystemBackdropConfiguration(GetDefaultSystemBackdropConfiguration(target, root));
        Thin();
        _acrylic.AddSystemBackdropTarget(target);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        _acrylic?.RemoveSystemBackdropTarget(target);
        _acrylic?.Dispose();
        _acrylic = null;
    }

    /// <summary>
    /// Light or dark changed: Windows' values for the new theme, thinned again. Not passed on to the base: it threw
    /// ("The parameter is incorrect: target"), and an exception out of here took the window down (2026-11-27).
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root) => Thin();

    private void Thin()
    {
        if (_acrylic is null) return;
        // Back to the theme's own values first, so they're never thinned twice.
        _acrylic.ResetProperties();
        _acrylic.TintOpacity *= Clearness;
        _acrylic.LuminosityOpacity *= Clearness;
    }
}
