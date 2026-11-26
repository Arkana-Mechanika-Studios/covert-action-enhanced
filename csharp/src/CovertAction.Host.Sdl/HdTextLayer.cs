using CovertAction.Platform;

namespace CovertAction.Host.Sdl;

/// <summary>
/// The text of a frame at the window's resolution (the player's option display.hdFonts, D-690): the letters the graphics
/// driver says the picture shows (<see cref="HdGlyph"/>) drawn again from TrueType fonts as one picture of the size the 320x200
/// picture has in the window, to be shown over it. The layer holds only the letters: each output pixel has the letter's colour (the
/// palette as it is now, so a fade fades the text too) with the font's coverage as its alpha, and is clear elsewhere; where two
/// letters overlap the larger alpha stays. The letters' own 1x pixels are taken out of the 320x200 picture
/// (<see cref="Erasures"/>: each gets the colour the driver recorded under it, <see cref="HdGlyph.Under"/>, the true picture), so
/// that what shows around and between the letters is the real picture and no tick of a 1x letter can show at the HD letters' edges
/// (a graphics card stretches the picture by each window pixel's centre, and the picture filters spread a pixel into its neighbours).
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

    /// <summary>Takes the game's font number to the TrueType font that draws it, or null when none does.</summary>
    /// <param name="fonts">The fonts.</param>
    public HdTextLayer(Func<int, HdTtf?> fonts) => _fonts = fonts;

    /// <summary>The pixels of the 320x200 picture to put back to what was under the 1x letters: the picture's index and the colour (0xFFRRGGBB).</summary>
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
        // the letters that follow each other on a line (of one word as the driver says, one font) are a word; a font of one width has each letter alone
        var words = new List<(List<HdGlyph> Letters, HdTtf Font)>();
        var open = new Dictionary<(int Font, int Word, int Y, int Next), int>();
        var unusable = new HashSet<int>();
        // in the order of the line (font, row, column), not of the list the driver keeps, so that a letter drawn again still joins its word
        var ordered = glyphs.ToArray().OrderBy(g => g.Font).ThenBy(g => g.Y).ThenBy(g => g.X).ToArray();
        foreach (var glyph in ordered)
        {
            var font = _fonts(glyph.Font);
            int index;
            if (font is null || font.PerCell || !open.Remove((glyph.Font, glyph.Word, glyph.Y, glyph.X), out index))
            {
                index = words.Count;
                words.Add(([], font!));
            }
            words[index].Letters.Add(glyph);
            open[(glyph.Font, glyph.Word, glyph.Y, glyph.X + glyph.Advance)] = index;
            if (font is null || !font.Has(glyph.Character))
            {
                // a letter the TrueType font lacks: its whole word stays as the bitmap font drew it
                unusable.Add(index);
            }
        }
        var drawn = words.Where((w, i) => !unusable.Contains(i)).ToList();
        if (drawn.Count == 0 || width <= 0 || height <= 0)
        {
            return false;
        }
        Array.Clear(layer, 0, width * height);
        double sx = (double)width / Width, sy = (double)height / Height;
        foreach (var (letters, spaces, font) in Runs(drawn))
        {
            foreach (var (glyph, raster) in Place(letters, spaces, font, sx, sy))
            {
                Draw(palette, glyph, raster, width, height, sx, sy, layer);
                if (glyph.Under is { } under)
                {
                    var n = 0;
                    foreach (var at in InkCells(glyph))
                    {
                        if (n < under.Length)
                        {
                            Erasures.Add((at, 0xFF000000u | palette[under[n]]));
                        }
                        n++;
                    }
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Each letter of a word with its raster. A font of one width puts each letter in its own cell. Otherwise the word is laid out with
    /// the TrueType font's own advances (and its kerning), starting where the bitmap word's first letter starts; a word that comes out
    /// wider than the bitmap word is narrowed, letters and advances alike, to the bitmap word's width; never stretched.
    /// </summary>
    private static IEnumerable<(HdGlyph Glyph, HdRaster Raster)> Place(List<HdGlyph> letters, List<int> spaces, HdTtf font, double sx, double sy)
    {
        if (font.PerCell)
        {
            foreach (var glyph in letters)
            {
                yield return (glyph, font.Raster(glyph.Character, glyph.Width, sx, sy));
            }
            yield break;
        }
        var scale = font.UnitScale(sy);
        var span = (letters[^1].X + letters[^1].Width - letters[0].X) * sx;
        var advances = new double[letters.Count];
        var space = font.Advance((byte)' ', (byte)' ', scale);
        for (var i = 0; i < letters.Count - 1; i++)
        {
            advances[i] = spaces[i + 1] == 0
                ? font.Advance(letters[i].Character, letters[i + 1].Character, scale)
                : font.Advance(letters[i].Character, (byte)' ', scale) + (spaces[i + 1] - 1) * space + font.Advance((byte)' ', letters[i + 1].Character, scale);
        }
        var first = font.Bitmap(letters[0].Character, scale, scale);
        var last = font.Bitmap(letters[^1].Character, scale, scale);
        var natural = advances.Sum() + last.Left + last.Width - first.Left;
        // narrowed in steps of a sixtyfourth, so that the rasters are kept from one frame to the next
        var squeeze = natural > span && natural > 0 ? Math.Floor(span / natural * 64) / 64 : 1;
        var across = (float)(scale * squeeze);
        var pen = Math.Floor(letters[0].X * sx) - font.Bitmap(letters[0].Character, across, scale).Left;
        for (var i = 0; i < letters.Count; i++)
        {
            var glyph = letters[i];
            var bitmap = font.Bitmap(glyph.Character, across, scale);
            double ox = Math.Floor(glyph.X * sx), oy = Math.Floor(glyph.Y * sy);
            var left = (int)Math.Round(pen + bitmap.Left - ox);
            var top = (int)Math.Round(font.BaselineRow * sy) + bitmap.Top;
            yield return (glyph, new HdRaster(left, top, bitmap.Width, bitmap.Height, bitmap.Coverage));
            pen += advances[i] * squeeze;
        }
    }

    /// <summary>
    /// The words joined into runs: the words of one line, font and colour that are one or two of the bitmap font's spaces apart and were
    /// drawn by one call (<see cref="HdGlyph.Call"/>) are one run, laid out with the TrueType font's own spaces (<c>Spaces</c>: for each
    /// letter, the spaces before it); words that touch are one run whichever calls drew them (a string printed in pieces), but words of
    /// different calls with a space between them never are (two labels). A wider gap, as a column the game lines up with spaces, starts a
    /// new run where the bitmap word starts. A font of one width keeps each letter alone.
    /// </summary>
    private static List<(List<HdGlyph> Letters, List<int> Spaces, HdTtf Font)> Runs(List<(List<HdGlyph> Letters, HdTtf Font)> words)
    {
        var runs = new List<(List<HdGlyph> Letters, List<int> Spaces, HdTtf Font)>();
        foreach (var (letters, font) in words.OrderBy(w => w.Letters[0].Font).ThenBy(w => w.Letters[0].Y).ThenBy(w => w.Letters[0].X))
        {
            var spaces = 0;
            var joined = false;
            if (!font.PerCell && font.SpaceColumns > 0 && runs.Count > 0 && runs[^1].Font == font)
            {
                var last = runs[^1].Letters[^1];
                var gap = letters[0].X - (last.X + last.Advance);
                if (letters[0].Y == last.Y && letters[0].Foreground == last.Foreground && gap >= 0 && gap % font.SpaceColumns == 0)
                {
                    var apart = gap / font.SpaceColumns;
                    joined = apart == 0 || (apart <= 2 && letters[0].Call == last.Call);
                    spaces = joined ? apart : 0;
                }
            }
            if (!joined)
            {
                runs.Add(([], [], font));
            }
            for (var i = 0; i < letters.Count; i++)
            {
                runs[^1].Letters.Add(letters[i]);
                runs[^1].Spaces.Add(i == 0 ? spaces : 0);
            }
        }
        return runs;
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

    private static void Draw(ReadOnlySpan<uint> palette, HdGlyph glyph, HdRaster raster, int width, int height, double sx, double sy, uint[] layer)
    {
        var rgb = palette[glyph.Foreground] & 0xFFFFFFu;
        int ox = (int)Math.Floor(glyph.X * sx), oy = (int)Math.Floor(glyph.Y * sy);
        int x0 = ox + raster.Left, y0 = oy + raster.Top;
        for (var ry = 0; ry < raster.Height; ry++)
        {
            int py = y0 + ry;
            if ((uint)py >= (uint)height)
            {
                continue;
            }
            for (var rx = 0; rx < raster.Width; rx++)
            {
                int px = x0 + rx;
                uint cover = raster.Coverage[ry * raster.Width + rx];
                if (cover == 0 || (uint)px >= (uint)width)
                {
                    continue;
                }
                // where two letters meet the larger alpha stays
                ref var target = ref layer[py * width + px];
                if (cover > target >> 24)
                {
                    target = cover << 24 | rgb;
                }
            }
        }
    }
}
