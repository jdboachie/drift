using System;

namespace Drift;

/// <summary>A rectangle on screen, in pixels.</summary>
public readonly record struct Box(int X, int Y, int Width, int Height);

/// <summary>
/// Where Drift's floating player goes, and how big: shaped like its video, in the bottom-right
/// corner the first time, then wherever it was last left (kept on screen). No UI here, so it can be tested.
/// </summary>
public static class PlayerPlacement
{
    public const int MaxWidth = 400, MaxHeight = 360, Margin = 16;

    /// <summary>The video's shape, as large as fits in MaxWidth × MaxHeight (16:9 when it isn't known).</summary>
    public static (int Width, int Height) Size(double videoWidth, double videoHeight)
    {
        var ratio = videoWidth > 0 && videoHeight > 0 ? videoWidth / videoHeight : 16.0 / 9;
        return ratio >= (double)MaxWidth / MaxHeight
            ? (MaxWidth, (int)Math.Round(MaxWidth / ratio, MidpointRounding.AwayFromZero))
            : ((int)Math.Round(MaxHeight * ratio, MidpointRounding.AwayFromZero), MaxHeight);
    }

    /// <param name="last">Where the last player was left, if one has been.</param>
    /// <param name="screen">The work area it opens on.</param>
    public static Box Place(Box? last, int width, int height, Box screen)
    {
        if (last is not { } was)
            return new(screen.X + screen.Width - Margin - width, screen.Y + screen.Height - Margin - height, width, height);
        // This one's shape, as big as the last one was (its area), from the corner of it nearest the screen's.
        var ratio = (double)width / height;
        var w = (int)Math.Round(Math.Sqrt((double)was.Width * was.Height * ratio), MidpointRounding.AwayFromZero);
        var h = (int)Math.Round(w / ratio, MidpointRounding.AwayFromZero);
        if (w > screen.Width || h > screen.Height)
        {
            var fit = Math.Min((double)screen.Width / w, (double)screen.Height / h);
            w = (int)(w * fit);
            h = (int)(h * fit);
        }
        var right = was.X + was.Width / 2 > screen.X + screen.Width / 2;
        var bottom = was.Y + was.Height / 2 > screen.Y + screen.Height / 2;
        var x = right ? was.X + was.Width - w : was.X;
        var y = bottom ? was.Y + was.Height - h : was.Y;
        return new(Math.Clamp(x, screen.X, screen.X + screen.Width - w), Math.Clamp(y, screen.Y, screen.Y + screen.Height - h), w, h);
    }

    /// <summary>The smallest a player's inside gets, in pixels: below it, its controls don't fit.</summary>
    public const int MinWidth = 200;

    /// <summary>
    /// A player being resized (Windows' WM_SIZING): the window as dragged, made the video's shape again.
    /// The edge dragged moves; the opposite ones stay. A corner follows whichever way it was dragged further.
    /// </summary>
    /// <param name="edge">Windows' WMSZ_* value: 1 left, 2 right, 3 top, 4 top-left, 5 top-right, 6 bottom, 7 bottom-left, 8 bottom-right.</param>
    /// <param name="frameWidth">What the window's frame adds to its inside, which is what's the video's shape.</param>
    public static Box Sizing(int edge, Box window, double ratio, int frameWidth, int frameHeight)
    {
        var width = Math.Max(MinWidth, window.Width - frameWidth);
        var height = window.Height - frameHeight;
        var fromWidth = edge switch
        {
            1 or 2 => true,
            3 or 6 => false,
            _ => width / ratio >= height,
        };
        if (fromWidth) height = (int)Math.Round(width / ratio, MidpointRounding.AwayFromZero);
        else width = (int)Math.Round(height * ratio, MidpointRounding.AwayFromZero);
        if (width < MinWidth)
        {
            width = MinWidth;
            height = (int)Math.Round(width / ratio, MidpointRounding.AwayFromZero);
        }
        width += frameWidth;
        height += frameHeight;
        var x = edge is 1 or 4 or 7 ? window.X + window.Width - width : window.X;
        var y = edge is 3 or 4 or 5 ? window.Y + window.Height - height : window.Y;
        return new(x, y, width, height);
    }
}
