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
        // the letters that follow each other on a line (of one word as the driver says, one font) are a word; a font of one width has each letter alone
        var words = new List<(List<HdGlyph> Letters, HdTtf Font)>();
        var open = new Dictionary<(int Font, int Word, int Y, int Next), int>();
        var unusable = new HashSet<int>();
        foreach (var glyph in glyphs)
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
        foreach (var (letters, _) in drawn)
        {
            foreach (var glyph in letters)
            {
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
        foreach (var (letters, spaces, font) in Runs(drawn))
        {
            foreach (var (glyph, raster) in Place(letters, spaces, font, sx, sy))
            {
                Draw(pixels, palette, glyph, raster, width, height, sx, sy, layer);
                foreach (var at in InkCells(glyph))
                {
                    Erasures.Add((at, Paper(pixels, palette, at % Width, at / Width)));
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
    /// The words joined into runs: the words of one line, font and colour that are one or two of the bitmap font's spaces apart are one
    /// run, laid out with the TrueType font's own spaces (<c>Spaces</c>: for each letter, the spaces before it); a wider gap, as a
    /// column the game lines up with spaces, starts a new run where the bitmap word starts. A font of one width keeps each letter alone.
    /// </summary>
    private static List<(List<HdGlyph> Letters, List<int> Spaces, HdTtf Font)> Runs(List<(List<HdGlyph> Letters, HdTtf Font)> words)
    {
        var runs = new List<(List<HdGlyph> Letters, List<int> Spaces, HdTtf Font)>();
        foreach (var (letters, font) in words.OrderBy(w => w.Letters[0].Font).ThenBy(w => w.Letters[0].Y).ThenBy(w => w.Letters[0].X))
        {
            var spaces = 0;
            if (!font.PerCell && font.SpaceColumns > 0 && runs.Count > 0 && runs[^1].Font == font)
            {
                var last = runs[^1].Letters[^1];
                var gap = letters[0].X - (last.X + last.Advance);
                if (letters[0].Y == last.Y && letters[0].Foreground == last.Foreground && gap > 0 && gap % font.SpaceColumns == 0 && gap / font.SpaceColumns <= 2)
                {
                    spaces = gap / font.SpaceColumns;
                }
            }
            if (spaces == 0)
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

    private static bool IsInkOf(HdGlyph glyph, int x, int y)
    {
        int column = x - glyph.X, row = y - glyph.Y;
        return (uint)column < (uint)glyph.Width && (uint)row < (uint)glyph.Ink.Length && (glyph.Ink[row] >> (15 - column) & 1) != 0;
    }

    private static uint Colour(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, int at) => 0xFF000000u | palette[pixels[at]];

    private void Draw(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, HdGlyph glyph, HdRaster raster, int width, int height, double sx, double sy, uint[] layer)
    {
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
            // along the row first, as far as 15 pixels each way, and only then up and down: a stroke of a letter at the edge of a
            // highlighted line has the line's own background to its sides, not the colour of the row above or below
            found = Look(pixels, palette, cx, cy, [(-1, 0), (1, 0)]) ?? Look(pixels, palette, cx, cy, [(0, -1), (0, 1)]) ?? found;
        }
        _paperKnown[at] = true;
        return _paper[at] = found;
    }

    private uint? Look(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, int cx, int cy, (int Dx, int Dy)[] directions)
    {
        for (var reach = 1; reach < 16; reach++)
        {
            foreach (var (dx, dy) in directions)
            {
                int x = cx + dx * reach, y = cy + dy * reach;
                if (IsFree(x, y))
                {
                    var nearest = Colour(pixels, palette, y * Width + x);
                    return reach % 2 == 1 && IsFree(x + dx, y + dy) && Colour(pixels, palette, (y + dy) * Width + x + dx) is var phase && Near(phase, nearest)
                        ? phase
                        : nearest;
                }
            }
        }
        return null;
    }

    private bool IsFree(int x, int y) => (uint)x < Width && (uint)y < Height && !_ink[y * Width + x];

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
