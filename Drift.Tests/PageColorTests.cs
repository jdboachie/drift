using Drift;
using Xunit;

public class PageColorTests
{
    [Fact]
    public void The_pages_background_is_the_colour_most_of_its_edges_share()
    {
        // Corners and edge midpoints: a logo or a scroll bar in one of them doesn't win.
        Assert.Equal(0xFFFFFFFFu, PageColor.Pick([0xFFFFFFFFu, 0xFF3366CCu, 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFEEEEEEu]));
    }

    [Fact]
    public void With_no_colour_shared_the_first_is_taken()
    {
        Assert.Equal(0xFF000000u, PageColor.Pick([0xFF000000u, 0xFF111111u, 0xFF222222u]));
    }

    [Fact]
    public void Without_samples_there_is_no_colour()
    {
        Assert.Null(PageColor.Pick([]));
    }

    [Fact]
    public void Samples_are_taken_from_the_corners_and_edge_middles_just_inside()
    {
        Assert.Equal(
            [(2, 2), (97, 2), (2, 47), (97, 47), (49, 2), (49, 47), (2, 24), (97, 24)],
            PageColor.SamplePoints(100, 50));
    }

    [Fact]
    public void Along_the_top_a_word_or_icon_does_not_win()
    {
        // A grey bar with dark letters across part of it.
        var row = Enumerable.Repeat(0xF5F5F5u, 300).ToArray();
        for (var x = 100; x < 160; x++) row[x] = 0x202020;
        Assert.Equal(0xF5F5F5u, PageColor.AlongTop(row, 300));
    }

    [Fact]
    public void A_line_across_one_of_the_rows_does_not_win()
    {
        // Four rows of a light header, the last one a search box's grey edge (Outlook's, 2026-12-08).
        var pixels = Enumerable.Repeat(0xEEF6FBu, 4 * 300).ToArray();
        for (var x = 0; x < 300; x++) pixels[3 * 300 + x] = 0xD3D3D3;
        Assert.Equal(0xEEF6FBu, PageColor.AlongTop(pixels, 300));
    }

    [Fact]
    public void Along_a_gradient_the_middle_of_the_first_row_is_taken()
    {
        var row = Enumerable.Range(0, 300).Select(x => (uint)(0xE00000 + x / 10)).ToArray();
        var pixels = row.Concat(row.Select(c => c + 0x100)).ToArray();
        Assert.Equal(row[(PageColor.TopSamples / 2) * 299 / (PageColor.TopSamples - 1)], PageColor.AlongTop(pixels, 300));
    }

    [Fact]
    public void A_varicoloured_picture_gives_no_colour()
    {
        // A photo: neighbouring samples far apart, none shared (a slideshow's, Ecobank's, 2026-12-08).
        var random = new System.Random(7);
        var pixels = Enumerable.Range(0, 4 * 300).Select(_ => (uint)random.Next(0x1000000)).ToArray();
        Assert.Null(PageColor.AlongTop(pixels, 300));
    }

    [Fact]
    public void A_narrow_row_is_read_whole_and_no_pixels_give_nothing()
    {
        Assert.Equal(0x123456u, PageColor.AlongTop([0x123456u], 1));
        Assert.Equal(0xABCDEFu, PageColor.AlongTop([0xABCDEFu, 0xABCDEFu, 0x000000u], 3));
        Assert.Null(PageColor.AlongTop([], 0));
        Assert.Null(PageColor.AlongTop([1u], 2));
    }
}
