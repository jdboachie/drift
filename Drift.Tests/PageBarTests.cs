using Xunit;

namespace Drift.Tests;

public class PageBarTests
{
    [Theory]
    [InlineData("https://en.wikipedia.org/wiki/Aurora", "Aurora - Wikipedia", "en.wikipedia.org", "Aurora - Wikipedia")]
    [InlineData("https://www.github.com/pulls", "Pull requests", "github.com", "Pull requests")]
    [InlineData("http://localhost:4200/", "My app", "localhost:4200", "My app")]
    public void The_address_is_the_site_then_the_page_s_title(string url, string title, string site, string shown) =>
        Assert.Equal((site, shown), PageBar.Address(url, title));

    [Theory]
    [InlineData("https://example.com/", "")]
    [InlineData("https://example.com/", null)]
    [InlineData("https://example.com/", "example.com")]
    [InlineData("https://www.example.com/", "www.example.com")]
    [InlineData("https://example.com/docs/", "https://example.com/docs")]
    [InlineData("https://example.com/docs", "example.com/docs")]
    public void A_title_that_only_repeats_the_address_is_left_off(string url, string? title) =>
        Assert.Null(PageBar.Address(url, title).Title);

    [Theory]
    [InlineData("file:///C:/Users/me/notes.pdf")]
    [InlineData("about:blank")]
    [InlineData("")]
    [InlineData(null)]
    public void An_address_that_isn_t_a_website_s_is_shown_as_it_is(string? url) =>
        Assert.Equal((null, null), PageBar.Address(url, "Anything"));

    [Theory]
    [InlineData("rgb(13, 17, 23)", 0x0D1117u)]
    [InlineData("rgba(255, 255, 255, 1)", 0xFFFFFFu)]
    [InlineData("rgba(246, 246, 239, 0.95)", 0xF6F6EFu)]
    [InlineData("rgb(255 102 0)", 0xFF6600u)]
    [InlineData("rgb(255 102 0 / 100%)", 0xFF6600u)]
    public void A_page_s_colour_is_read_from_css(string css, uint rgb) =>
        Assert.Equal(rgb, PageBar.ParseCssColor(css));

    [Theory]
    [InlineData("rgba(0, 0, 0, 0)")]
    [InlineData("rgba(255, 255, 255, 0.5)")]
    [InlineData("transparent")]
    [InlineData("#ffffff")]
    [InlineData("")]
    [InlineData(null)]
    public void A_see_through_or_unreadable_colour_isn_t_the_page_s(string? css) =>
        Assert.Null(PageBar.ParseCssColor(css));

    [Theory]
    [InlineData(0xFFFFFFu, false)]
    [InlineData(0xF6F6EFu, false)]
    [InlineData(0xFF6600u, false)]
    [InlineData(0x0D1117u, true)]
    [InlineData(0x1C1C1Cu, true)]
    [InlineData(0x3366CCu, true)]
    public void A_dark_page_gets_the_dark_theme(uint rgb, bool dark) =>
        Assert.Equal(dark, PageBar.WantsDarkTheme(rgb));

    [Theory]
    [InlineData(0xFFFFFFu)]
    [InlineData(0xF6F6EFu)]
    [InlineData(0x0D1117u)]
    [InlineData(0x1C1C1Cu)]
    public void Over_an_ordinary_page_the_greys_are_Drift_s_own(uint page)
    {
        var inks = PageBar.InksFor(page);
        Assert.True(PageBar.Contrast(inks.Secondary, page) >= 4.5);
        Assert.True(PageBar.Contrast(inks.Icon, page) >= 3);
        // Lighter than the words, so the title reads as second to the site.
        Assert.True(PageBar.Contrast(inks.Secondary, page) < PageBar.Contrast(inks.Text, page));
    }

    [Fact]
    public void Over_white_the_greys_are_close_to_the_sidebar_s()
    {
        var inks = PageBar.InksFor(0xFFFFFF);
        Assert.InRange((int)(inks.Secondary & 0xFF), 0x5C, 0x70);
        Assert.InRange((int)(inks.Icon & 0xFF), 0x40, 0x50);
    }

    [Fact]
    public void Whatever_the_page_s_colour_the_bar_reads_as_well_as_it_can()
    {
        // Every grey, and a spread of colours. The theme gives the stronger of its two texts (no pair of inks reaches
        // 4.5:1 on every grey: mid-grey is the worst, near 4:1), and the greys never fall below 4.5:1 (words) and 3:1
        // (icons), or below the text where the text itself can't reach that.
        for (uint v = 0; v <= 0xFF; v += 5)
            foreach (var page in new[] { v << 16 | v << 8 | v, v << 16, v << 8, v, v << 16 | v << 8, 0x3366CCu, 0xFF6600u })
            {
                var inks = PageBar.InksFor(page);
                var other = inks.Dark ? 0x1A1A1Au : 0xF2F2F2u;
                var text = PageBar.Contrast(inks.Text, page);
                Assert.True(text >= PageBar.Contrast(other, page), $"#{page:X6}");
                Assert.True(text >= 3.9, $"#{page:X6}: {text:N2}");
                Assert.True(PageBar.Contrast(inks.Secondary, page) >= System.Math.Min(4.5, text) - 0.01, $"#{page:X6} secondary");
                Assert.True(PageBar.Contrast(inks.Icon, page) >= System.Math.Min(3, text) - 0.01, $"#{page:X6} icon");
            }
    }
}
