using CovertAction.Platform;

namespace CovertAction.Host.Sdl;

/// <summary>
/// The text of a frame at the window's resolution (the player's option display.hdFonts, D-690): the letters the graphics
/// driver says the picture shows (<see cref="HdGlyph"/>) drawn again from TrueType fonts as one picture of the size the 320x200
/// picture has in the window, to be shown over it. Each output pixel of a letter's cells takes its colour from the letter (the
/// palette as it is now, so a fade fades the text too) blended by the font's coverage over the background of its cell, which is
/// the nearest pixel of the row that is not a letter's. The letters' own 1x pixels are also taken out of the 320x200 picture
/// (<see cref="Erasures"/>: each gets the background the layer gives its cell), so that no window pixel the layer leaves clear can
/// show one: a graphics card stretches the picture by each window pixel's centre, the layer's cells are cut by their edges, and
/// the picture filters spread a pixel into its neighbours; at sizes that are not whole multiples of 320x200, or with a filter,
/// thin ticks of the 1x letters would show at the HD letters' edges.
/// </summary>
/// <remarks>
/// Not in the original: display only; it reads the picture and never changes the game's. Adapted from the Darklands
/// Restoration Project's TextLayer (src/Darklands.Rendering/TextLayer.cs; same author).
/// </remarks>
internal sealed class HdTextLayer
{
    private const int Width = PictureLayout.ScreenWidth;
    private const int Height = PictureLayout.ScreenHeight;

    private readonly Func<int, HdTtf?> _fonts;
    private readonly bool[] _ink = new bool[Width * Height];
    private readonly uint[] _paper = new uint[Width * Height];
    private readonly bool[] _paperKnown = new bool[Width * Height];

    /// <summary>Takes the game's font number to the TrueType font that draws it, or null when none does.</summary>
    /// <param name="fonts">The fonts.</param>
    public HdTextLayer(Func<int, HdTtf?> fonts) => _fonts = fonts;

    /// <summary>The pixels of the 320x200 picture to put in the background the layer gives them: the picture's index and the colour (0xAARRGGBB).</summary>
    public List<(int At, uint Colour)> Erasures { get; } = [];

    /// <summary>
    /// Draws the letters into <paramref name="layer"/>, a picture of <paramref name="width"/> x <paramref name="height"/> output pixels
    /// that stands for the whole 320x200 picture (0 where it draws nothing, else 0xFFRRGGBB).
    /// </summary>
    /// <param name="pixels">The 320x200 picture's palette indices.</param>
    /// <param name="palette">The 256 colours as 0xRRGGBB.</param>
    /// <param name="glyphs">The letters the picture shows.</param>
    /// <param name="width">The layer's width in pixels.</param>
    /// <param name="height">The layer's height in pixels.</param>
    /// <param name="layer">The layer's pixels, row by row.</param>
    /// <returns>Whether any letter is drawn (when not, <paramref name="layer"/> is untouched and <see cref="Erasures"/> empty).</returns>
    public bool Compose(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, ReadOnlySpan<HdGlyph> glyphs, int width, int height, uint[] layer)
    {
        Erasures.Clear();
        Array.Clear(_ink);
        Array.Clear(_paperKnown);
        var drawn = new List<(HdGlyph Glyph, HdTtf Font)>();
        foreach (var glyph in glyphs)
        {
            if (_fonts(glyph.Font) is { } font && font.Has(glyph.Character))
            {
                drawn.Add((glyph, font));
                foreach (var at in InkCells(glyph))
                {
                    _ink[at] = true;
                }
            }
        }
        if (drawn.Count == 0 || width <= 0 || height <= 0)
        {
            return false;
        }
        Array.Clear(layer, 0, width * height);
        double sx = (double)width / Width, sy = (double)height / Height;
        foreach (var (glyph, font) in drawn)
        {
            Draw(pixels, palette, glyph, font, width, height, sx, sy, layer);
            foreach (var at in InkCells(glyph))
            {
                Erasures.Add((at, Paper(pixels, palette, at % Width, at / Width)));
            }
        }
        return true;
    }

    /// <summary>The numbers of the picture's pixels a letter's ink is on.</summary>
    private static IEnumerable<int> InkCells(HdGlyph glyph)
    {
        for (var row = 0; row < glyph.Ink.Length; row++)
        {
            var bits = glyph.Ink[row];
            for (var column = 0; bits != 0 && column < glyph.Width; column++, bits <<= 1)
            {
                if ((bits & 0x8000) != 0)
                {
                    yield return (glyph.Y + row) * Width + glyph.X + column;
                }
            }
        }
    }

    private static bool IsInkOf(HdGlyph glyph, int x, int y)
    {
        int column = x - glyph.X, row = y - glyph.Y;
        return (uint)column < (uint)glyph.Width && (uint)row < (uint)glyph.Ink.Length && (glyph.Ink[row] >> (15 - column) & 1) != 0;
    }

    private static uint Colour(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, int at) => 0xFF000000u | palette[pixels[at]];

    private void Draw(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, HdGlyph glyph, HdTtf font, int width, int height, double sx, double sy, uint[] layer)
    {
        var raster = font.Raster(glyph.Character, glyph.Width, sx, sy);
        var ink = 0xFF000000u | palette[glyph.Foreground];
        int ox = (int)Math.Floor(glyph.X * sx), oy = (int)Math.Floor(glyph.Y * sy);
        // the output pixels of the letter's own cells and of its raster's box
        int x0 = ox + raster.Left, y0 = oy + raster.Top, x1 = x0 + raster.Width, y1 = y0 + raster.Height;
        x0 = Math.Min(x0, ox);
        y0 = Math.Min(y0, oy);
        x1 = Math.Max(x1, (int)Math.Ceiling((glyph.X + glyph.Width) * sx));
        y1 = Math.Max(y1, (int)Math.Ceiling((glyph.Y + glyph.Ink.Length) * sy));
        for (var py = Math.Max(0, y0); py < Math.Min(height, y1); py++)
        {
            for (var px = Math.Max(0, x0); px < Math.Min(width, x1); px++)
            {
                int cx = (int)(px / sx), cy = (int)(py / sy);
                if ((uint)cx >= Width || (uint)cy >= Height)
                {
                    continue;
                }
                int rx = px - ox - raster.Left, ry = py - oy - raster.Top;
                var cover = (uint)rx < (uint)raster.Width && (uint)ry < (uint)raster.Height ? raster.Coverage[ry * raster.Width + rx] : 0;
                var mine = IsInkOf(glyph, cx, cy);
                if (cover == 0 && !mine)
                {
                    continue;
                }
                var paper = Paper(pixels, palette, cx, cy);
                ref var target = ref layer[py * width + px];
                // over what is drawn already (a neighbour's box) the ink is blended with that, not with the paper
                var under = target == 0 ? paper : target;
                var colour = cover == 0 ? paper : Blend(ink, under, cover);
                // where two letters' boxes meet, the more inked pixel stays
                if (target == 0 || cover > 0)
                {
                    target = colour;
                }
            }
        }
    }

    /// <summary>
    /// The background at a game pixel: the pixel itself when it is not a letter's, else the nearest such pixel of its row (then of its
    /// column), up to 15 away. A pixel an odd step away is of a dither's other phase: the next one along, of the pixel's own phase, is
    /// taken when it is of a near colour, so a dithered background keeps its pattern instead of a flat patch beside the letters.
    /// </summary>
    private uint Paper(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, int cx, int cy)
    {
        var at = cy * Width + cx;
        if (_paperKnown[at])
        {
            return _paper[at];
        }
        var found = 0xFF000000u;
        if (!_ink[at])
        {
            found = Colour(pixels, palette, at);
        }
        else
        {
            bool Free(int x, int y) => (uint)x < Width && (uint)y < Height && !_ink[y * Width + x];
            (int Dx, int Dy)[] directions = [(-1, 0), (1, 0), (0, -1), (0, 1)];
            var done = false;
            for (var reach = 1; reach < 16 && !done; reach++)
            {
                foreach (var (dx, dy) in directions)
                {
                    int x = cx + dx * reach, y = cy + dy * reach;
                    if (Free(x, y))
                    {
                        var nearest = Colour(pixels, palette, y * Width + x);
                        found = reach % 2 == 1 && Free(x + dx, y + dy) && Colour(pixels, palette, (y + dy) * Width + x + dx) is var phase && Near(phase, nearest)
                            ? phase
                            : nearest;
                        done = true;
                        break;
                    }
                }
            }
        }
        _paperKnown[at] = true;
        return _paper[at] = found;
    }

    /// <summary>Two colours of one dither: no channel more than 0x30 apart.</summary>
    private static bool Near(uint a, uint b) =>
        Math.Abs((int)(a >> 16 & 0xFF) - (int)(b >> 16 & 0xFF)) <= 0x30 && Math.Abs((int)(a >> 8 & 0xFF) - (int)(b >> 8 & 0xFF)) <= 0x30
        && Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) <= 0x30;

    private static uint Blend(uint ink, uint paper, int cover)
    {
        uint Channel(int shift) => (uint)(((ink >> shift & 0xFF) * cover + (paper >> shift & 0xFF) * (255 - cover) + 127) / 255) << shift;
        return 0xFF000000u | Channel(16) | Channel(8) | Channel(0);
    }
}
