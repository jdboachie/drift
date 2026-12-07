using Drift;
using Xunit;

public class PlayerPlacementTests
{
    private static readonly Box Screen = new(0, 0, 1920, 1040);   // the work area, above the taskbar

    [Fact]
    public void A_video_shapes_its_player_within_400_by_360()
    {
        Assert.Equal((400, 225), PlayerPlacement.Size(videoWidth: 1920, videoHeight: 1080));
        Assert.Equal((400, 300), PlayerPlacement.Size(640, 480));
        Assert.Equal((203, 360), PlayerPlacement.Size(1080, 1920));   // a phone video stands up
        Assert.Equal((400, 225), PlayerPlacement.Size(0, 0));         // not known yet: 16:9
    }

    [Fact]
    public void The_first_player_sits_in_the_bottom_right_corner()
    {
        Assert.Equal(new Box(1920 - 16 - 400, 1040 - 16 - 225, 400, 225), PlayerPlacement.Place(null, 400, 225, Screen));
    }

    [Fact]
    public void Later_ones_open_where_the_last_was_left_kept_on_screen()
    {
        Assert.Equal(new Box(100, 80, 480, 270), PlayerPlacement.Place(new Box(100, 80, 480, 270), 400, 225, Screen));
        // Left partly off a screen that's since got smaller: pulled back in.
        Assert.Equal(new Box(1920 - 480, 1040 - 270, 480, 270), PlayerPlacement.Place(new Box(2500, 1200, 480, 270), 400, 225, Screen));
    }

    [Fact]
    public void A_later_one_keeps_its_own_video_s_shape_at_the_last_one_s_size_in_the_same_corner()
    {
        // A 16:9 player left in the bottom-right corner, then a phone video: as big, standing up, same corner.
        Assert.Equal(new Box(1599, 625, 225, 399), PlayerPlacement.Place(new Box(1424, 799, 400, 225), 203, 360, Screen));
        // Left near the top-left: it grows from there.
        Assert.Equal(new Box(100, 80, 225, 399), PlayerPlacement.Place(new Box(100, 80, 400, 225), 203, 360, Screen));
    }

    // Windows' sizing edges (WMSZ_*).
    private const int Left = 1, Right = 2, Top = 3, TopLeft = 4, Bottom = 6, BottomRight = 8;

    [Fact]
    public void Dragging_a_side_keeps_the_video_s_shape()
    {
        // The window's frame adds 2 each way to its 16:9 inside.
        Assert.Equal(new Box(0, 0, 482, 272), PlayerPlacement.Sizing(Right, new Box(0, 0, 482, 227), 16.0 / 9, 2, 2));
        Assert.Equal(new Box(0, 0, 482, 272), PlayerPlacement.Sizing(Bottom, new Box(0, 0, 402, 272), 16.0 / 9, 2, 2));
    }

    [Fact]
    public void Dragging_the_left_or_top_keeps_the_opposite_edges_still()
    {
        // Dragged left: the right edge stays put, and the height follows down from the top.
        Assert.Equal(new Box(20, 50, 482, 272), PlayerPlacement.Sizing(Left, new Box(20, 50, 482, 227), 16.0 / 9, 2, 2));
        // Dragged up: the bottom stays where it was.
        Assert.Equal(new Box(100, 0, 482, 272), PlayerPlacement.Sizing(Top, new Box(100, 0, 402, 272), 16.0 / 9, 2, 2));
        Assert.Equal(new Box(-80, -45, 482, 272), PlayerPlacement.Sizing(TopLeft, new Box(-80, 0, 482, 227), 16.0 / 9, 2, 2));
    }

    [Fact]
    public void A_corner_follows_whichever_way_it_was_dragged_further()
    {
        Assert.Equal(new Box(0, 0, 642, 362), PlayerPlacement.Sizing(BottomRight, new Box(0, 0, 642, 300), 16.0 / 9, 2, 2));
        Assert.Equal(new Box(0, 0, 642, 362), PlayerPlacement.Sizing(BottomRight, new Box(0, 0, 500, 362), 16.0 / 9, 2, 2));
    }

    [Fact]
    public void It_never_gets_smaller_than_a_player_can_be_used_at()
    {
        Assert.Equal(new Box(0, 0, 202, 115), PlayerPlacement.Sizing(Right, new Box(0, 0, 60, 227), 16.0 / 9, 2, 2));
    }
}
