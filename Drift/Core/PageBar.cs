using System;
using System.Globalization;

namespace Drift;

/// <summary>
/// The bar on top of each page, as Dia's sidebar layout has it (Views/PageBarView.xaml): what its address says, and
/// which of Drift's themes its buttons and words take on over the page's own colour.
/// </summary>
public static class PageBar
{
    /// <summary>
    /// The address as Dia writes it: the site, then the page's title after a slash ("en.wikipedia.org / Aurora").
    /// Title is null when there's no title worth adding (none yet, or just the address again), and Site null for an
    /// address that isn't a website's (a file, a Drift page): the caller shows that as it is.
    /// </summary>
    public static (string? Site, string? Title) Address(string? url, string? title)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.Host.Length == 0)
            return (null, null);
        var site = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        if (!uri.IsDefaultPort) site += ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        var rest = title?.Trim();
        if (string.IsNullOrEmpty(rest)
            || string.Equals(rest, site, StringComparison.OrdinalIgnoreCase)
            || string.Equals(rest, uri.Host, StringComparison.OrdinalIgnoreCase)
            || string.Equals(rest.TrimEnd('/'), url!.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
            || string.Equals(rest, uri.Host + uri.AbsolutePath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            rest = null;
        return (site, rest);
    }

    /// <summary>
    /// A CSS colour as a page reports it ("rgb(13, 17, 23)", "rgba(255, 255, 255, 0.98)") as 0xRRGGBB, or null when it
    /// isn't one, or is too see-through to be the page's (what's under it would show).
    /// </summary>
    public static uint? ParseCssColor(string? css)
    {
        if (css is null) return null;
        var text = css.Trim();
        var open = text.IndexOf('(');
        if (open < 0 || !text.EndsWith(')')) return null;
        var name = text[..open].Trim().ToLowerInvariant();
        if (name != "rgb" && name != "rgba") return null;
        var parts = text[(open + 1)..^1].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4)) return null;
        var rgb = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return null;
            rgb[i] = (int)Math.Round(Math.Clamp(value, 0, 255));
        }
        if (parts.Length == 4)
        {
            var alphaText = parts[3];
            var percent = alphaText.EndsWith('%');
            if (!double.TryParse(percent ? alphaText[..^1] : alphaText, NumberStyles.Float, CultureInfo.InvariantCulture, out var alpha)) return null;
            if (percent) alpha /= 100;
            if (alpha < OpaqueEnough) return null;
        }
        return (uint)((rgb[0] << 16) | (rgb[1] << 8) | rgb[2]);
    }

    /// <summary>How solid a colour must be to count as the page's.</summary>
    public const double OpaqueEnough = 0.9;

    // Drift's text over a page, in each theme (TextFillColorPrimary, near enough).
    private const uint LightThemeText = 0x1A1A1A, DarkThemeText = 0xF2F2F2;

    /// <summary>
    /// Whether the bar takes Drift's dark theme over this colour: the one whose text stands out more, so a dark page gets
    /// light words and buttons whatever Windows' own mode is.
    /// </summary>
    public static bool WantsDarkTheme(uint rgb) => Contrast(DarkThemeText, rgb) > Contrast(LightThemeText, rgb);

    /// <summary>The bar's colours over a page: its theme, then its words, the title after the site, and its icons.</summary>
    public readonly record struct Inks(bool Dark, uint Text, uint Secondary, uint Icon);

    /// <summary>
    /// Drift's look over the page's colour. The theme's text, and greys made from it toward the page as Drift's own are
    /// (about #666 words and #474747 icons over white), but never paler than reads: words at 4.5:1, icons at 3:1, or as
    /// strong as the text itself where even that can't (a mid-grey page). Drift's fixed greys can't do this: over a
    /// coloured header they all but vanish.
    /// </summary>
    public static Inks InksFor(uint page)
    {
        var dark = WantsDarkTheme(page);
        var text = dark ? DarkThemeText : LightThemeText;
        return new(dark, text, Toward(text, page, SecondaryMix, 4.5), Toward(text, page, IconMix, 3));
    }

    // How far toward the page Drift's greys sit, over white: #666 words and #474747 icons from #1A1A1A.
    private const double SecondaryMix = 0.33, IconMix = 0.2;

    /// <summary>From <paramref name="ink"/> toward <paramref name="page"/> by up to <paramref name="most"/>, as far as still reads at <paramref name="floor"/>.</summary>
    private static uint Toward(uint ink, uint page, double most, double floor)
    {
        for (var step = (int)Math.Round(most * 100); step > 0; step--)
        {
            var mixed = Mix(ink, page, step / 100.0);
            if (Contrast(mixed, page) >= floor) return mixed;
        }
        return ink;
    }

    private static uint Mix(uint a, uint b, double t)
    {
        uint Channel(int shift)
        {
            var x = (a >> shift) & 0xFF;
            var y = (b >> shift) & 0xFF;
            return (uint)Math.Round(x + (y - (double)x) * t) << shift;
        }
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>The WCAG contrast ratio of two colours (0xRRGGBB), from 1 to 21.</summary>
    public static double Contrast(uint a, uint b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(uint rgb)
    {
        static double Channel(uint c)
        {
            var s = c / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel((rgb >> 16) & 0xFF) + 0.7152 * Channel((rgb >> 8) & 0xFF) + 0.0722 * Channel(rgb & 0xFF);
    }
}
