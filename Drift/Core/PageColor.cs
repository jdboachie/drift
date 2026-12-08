using System.Collections.Generic;
using System.Linq;

namespace Drift;

/// <summary>
/// A page's background colour, from a picture of it: what most of its edges share (corners and edge
/// middles, just inside), so the space around it can be filled to match. Colours are ARGB.
/// </summary>
public static class PageColor
{
    public static (int X, int Y)[] SamplePoints(int width, int height)
    {
        int left = 2, top = 2, right = width - 3, bottom = height - 3, middleX = (width - 1) / 2, middleY = (height - 1) / 2;
        return [(left, top), (right, top), (left, bottom), (right, bottom), (middleX, top), (middleX, bottom), (left, middleY), (right, middleY)];
    }

    public static uint? Pick(IReadOnlyList<uint> samples)
    {
        if (samples.Count == 0) return null;
        // The most shared; on a tie, the one sampled first.
        return samples.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key;
    }

    /// <summary>How many pixels across AlongTop looks at in each row.</summary>
    public const int TopSamples = 15;

    /// <summary>
    /// The colour along a page's top from a few rows of its pixels (the middle third of its width, read off the screen,
    /// row by row, <paramref name="width"/> each): of <see cref="TopSamples"/> evenly spread in each row, the one a third
    /// or more share, so a word, an icon or a line there (a search box's edge) doesn't win; none shared that much but
    /// changing smoothly (a gradient, Outlook's theme), the middle of the first row, nearest the bar. Varicoloured (a
    /// photo: a slideshow's, Ecobank's, "its a picture and the page bar is looking very active", 2026-12-08), or no
    /// pixels: null, no colour to take.
    /// </summary>
    public static uint? AlongTop(IReadOnlyList<uint> pixels, int width)
    {
        if (width <= 0 || pixels.Count < width) return null;
        var rows = pixels.Count / width;
        var count = System.Math.Min(TopSamples, width);
        var columns = Enumerable.Range(0, count).Select(i => count == 1 ? 0 : i * (width - 1) / (count - 1)).ToList();
        var samples = Enumerable.Range(0, rows).SelectMany(r => columns.Select(x => pixels[r * width + x])).ToList();
        var most = samples.GroupBy(c => c).OrderByDescending(g => g.Count()).First();
        if (most.Count() * 3 >= samples.Count) return most.Key;
        for (var r = 0; r < rows; r++)
            for (var i = 0; i < count; i++)
            {
                var here = samples[r * count + i];
                if (i > 0 && !Near(here, samples[r * count + i - 1])) return null;
                if (r > 0 && !Near(here, samples[(r - 1) * count + i])) return null;
            }
        return samples[count / 2];
    }

    /// <summary>How far apart neighbouring samples of a gradient can be, in each of red, green and blue.</summary>
    public const int SmoothStep = 12;

    private static bool Near(uint a, uint b) =>
        System.Math.Abs((int)(a >> 16 & 0xFF) - (int)(b >> 16 & 0xFF)) <= SmoothStep
        && System.Math.Abs((int)(a >> 8 & 0xFF) - (int)(b >> 8 & 0xFF)) <= SmoothStep
        && System.Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) <= SmoothStep;
}
