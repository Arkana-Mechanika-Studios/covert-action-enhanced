using System.Runtime.CompilerServices;
using CovertAction.Content;
using CovertAction.Core.Graphics;
using CovertAction.Platform;

namespace CovertAction.Drivers;

/// <summary>
/// The letters the driver has drawn into each page, for the player's option display.hdFonts (D-690): a host draws them
/// again at the window's resolution over the 320x200 picture, which is not changed by it. A record is kept for each
/// letter of <see cref="McgaGraphicsDriver.DrawString"/> and follows the operations that move pixels from one page to
/// another (copies, spans, images, cleared and filled areas); a write the records do not follow is caught when the screen
/// is shown, where a letter counts only if the pixels of its cell still are the letter's (<see cref="Shown"/>).
/// </summary>
/// <remarks>
/// Not in the original: display only. With the option off the driver has no such object and records nothing.
/// The records are kept by the page's pixel array, not by its number, so a page given another buffer
/// (<c>set_page_buffer</c>) keeps the letters of the buffer it points at.
/// </remarks>
internal sealed class HdGlyphRecords
{
    private const int Width = McgaGraphicsDriver.Width;
    private const int Height = McgaGraphicsDriver.Height;

    /// <summary>The most letters kept for one page: a text drawn over and over in place is pruned as it is drawn; this is the limit for a page that is not.</summary>
    private const int MostPerPage = 6000;

    private readonly Dictionary<byte[], List<HdGlyph>> _pages = new(ReferenceEqualityComparer.Instance);
    private readonly ConditionalWeakTable<Image, HdGlyph[]> _images = [];
    private readonly Dictionary<int, (ushort[] Ink, int Width)> _ink = [];

    /// <summary>The ink of a character of a font: its rows with the bits beyond its width cleared, and its width. Kept, so the records of one letter share it.</summary>
    public (ushort[] Ink, int Width) InkOf(int font, byte code, FontSet.Face face, int advance)
    {
        var key = font << 8 | code;
        if (_ink.TryGetValue(key, out var kept))
        {
            return kept;
        }
        var width = Math.Clamp(advance - face.PaddingColumns, 0, 16);
        var mask = width == 0 ? 0 : (ushort)(0xffff << (16 - width));
        var ink = new ushort[Math.Max(0, (int)face.Rows)];
        for (var row = 0; row < ink.Length; row++)
        {
            ink[row] = (ushort)(face.RowBits(code, row) & mask);
        }
        return _ink[key] = (ink, width);
    }

    /// <summary>
    /// The picture under the ink pixels of a letter about to be drawn at a place of a page, one palette index for each ink pixel in
    /// the order of the ink's bits. A pixel that is an ink pixel of a letter noted already (the game drawing a text over itself) has that
    /// letter's own value, so that taking the 1x ink out never brings back an older letter; an opaque letter has its background
    /// under all its ink, as its cell is filled before it.
    /// </summary>
    public byte[] UnderOf(byte[] page, int x, int y, ushort[] ink, int width, bool opaque, byte background)
    {
        var count = 0;
        foreach (var bits in ink)
        {
            count += System.Numerics.BitOperations.PopCount(bits);
        }
        var under = new byte[count];
        if (opaque)
        {
            Array.Fill(under, background);
            return under;
        }
        // the noted letters that the new one's box meets, the newest first
        var near = new List<HdGlyph>();
        if (_pages.TryGetValue(page, out var list))
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                var old = list[i];
                if (old.Under is not null && old.X < x + width && x < old.X + old.Width && old.Y < y + ink.Length && y < old.Y + old.Ink.Length)
                {
                    near.Add(old);
                }
            }
        }
        var n = 0;
        for (var row = 0; row < ink.Length; row++)
        {
            var bits = ink[row];
            for (var column = 0; bits != 0 && column < width; column++, bits <<= 1)
            {
                if ((bits & 0x8000) == 0)
                {
                    continue;
                }
                int px = x + column, py = y + row;
                var found = (uint)px < Width && (uint)py < Height ? page[py * Width + px] : (byte)0;
                foreach (var old in near)
                {
                    if (old.Foreground == found && UnderAt(old, px, py) is { } kept)
                    {
                        found = kept;
                        break;
                    }
                }
                under[n++] = found;
            }
        }
        return under;
    }

    /// <summary>The value a noted letter kept for a pixel of the screen, or null when the pixel is not one of its ink pixels.</summary>
    private static byte? UnderAt(HdGlyph g, int px, int py)
    {
        int column = px - g.X, row = py - g.Y;
        if ((uint)column >= (uint)g.Width || (uint)row >= (uint)g.Ink.Length || (g.Ink[row] >> (15 - column) & 1) == 0 || g.Under is null)
        {
            return null;
        }
        var index = 0;
        for (var r = 0; r < row; r++)
        {
            index += System.Numerics.BitOperations.PopCount(g.Ink[r]);
        }
        index += System.Numerics.BitOperations.PopCount((uint)g.Ink[row] >> (16 - column));
        return index < g.Under.Length ? g.Under[index] : null;
    }

    /// <summary>Notes a letter drawn into a page. A letter drawn again in the same place and colour replaces its record, and an opaque cell replaces the letters it covers.</summary>
    public void Add(byte[] page, HdGlyph glyph)
    {
        if (glyph.Ink.Length == 0 || glyph.Width == 0 || !glyph.Ink.Any(row => row != 0))
        {
            return;
        }
        if (!_pages.TryGetValue(page, out var list))
        {
            _pages[page] = list = [];
        }
        list.RemoveAll(old => IsSameDrawing(old, glyph) || (glyph.Opaque && CellHolds(glyph, old)));
        if (list.Count >= MostPerPage)
        {
            list.RemoveRange(0, MostPerPage / 4);
        }
        list.Add(glyph);
    }

    /// <summary>A page is filled with one colour: nothing is left of its letters.</summary>
    public void Clear(byte[] page)
    {
        if (_pages.TryGetValue(page, out var list))
        {
            list.Clear();
        }
    }

    /// <summary>The target page gets the source page's letters (a page shown, a page dissolved onto the screen).</summary>
    public void Replace(byte[] target, byte[] source)
    {
        if (ReferenceEquals(target, source))
        {
            return;
        }
        var copy = _pages.TryGetValue(source, out var list) ? new List<HdGlyph>(list) : [];
        if (copy.Count > 0 || _pages.ContainsKey(target))
        {
            _pages[target] = copy;
        }
    }

    /// <summary>A rectangle of a page is copied to another place (or page): the letters inside it come along, those it covers are gone.</summary>
    public void CopyRect(byte[] source, int x, int y, int width, int height, byte[] target, int targetX, int targetY)
    {
        if (!_pages.ContainsKey(source) && !_pages.ContainsKey(target))
        {
            return;
        }
        int dx = targetX - x, dy = targetY - y;
        var moved = Inside(source, g => x <= g.X && g.X + g.Width <= x + width && y <= g.Y && g.Y + g.Ink.Length <= y + height)
            .Select(g => g with { X = g.X + dx, Y = g.Y + dy }).ToList();
        Remove(target, g => targetX <= g.X && g.X + g.Width <= targetX + width && targetY <= g.Y && g.Y + g.Ink.Length <= targetY + height);
        AddAll(target, moved);
    }

    /// <summary>Rows of a page are copied from another page, each from its left edge to its right edge: the letters wholly inside the spans come along, those the spans cover are gone.</summary>
    public void CopySpans(byte[] source, byte[] target, int firstRow, int lastRow, ReadOnlySpan<ushort> leftEdges, ReadOnlySpan<ushort> rightEdges)
    {
        if (ReferenceEquals(source, target) || (!_pages.ContainsKey(source) && !_pages.ContainsKey(target)))
        {
            return;
        }
        var (left, right) = (leftEdges.ToArray(), rightEdges.ToArray());
        var moved = Inside(source, g => InSpans(g, firstRow, lastRow, left, right)).ToList();
        Remove(target, g => InSpans(g, firstRow, lastRow, left, right));
        AddAll(target, moved);
    }

    /// <summary>Rows of a page are filled, each from its left edge to its right edge: the letters wholly inside the spans are gone.</summary>
    public void FillSpans(byte[] page, int firstRow, int lastRow, ReadOnlySpan<ushort> leftEdges, ReadOnlySpan<ushort> rightEdges)
    {
        if (!_pages.TryGetValue(page, out var list) || list.Count == 0)
        {
            return;
        }
        var (left, right) = (leftEdges.ToArray(), rightEdges.ToArray());
        list.RemoveAll(g => InSpans(g, firstRow, lastRow, left, right));
    }

    /// <summary>
    /// A rectangle of a page has a colour replaced by another: the letters inside it of that colour take the new one, and the pixels
    /// under any letter's ink that lie in the rectangle and have the old colour take it too (a menu's highlight bar is painted behind
    /// its text this way: what is under the letters is the bar's colour now).
    /// </summary>
    public void Recolor(byte[] page, int x, int y, int width, int height, byte from, byte to)
    {
        if (!_pages.TryGetValue(page, out var list))
        {
            return;
        }
        for (var i = 0; i < list.Count; i++)
        {
            var g = list[i];
            var inside = x <= g.X && g.X + g.Width <= x + width && y <= g.Y && g.Y + g.Ink.Length <= y + height;
            if (g.Foreground == from && inside)
            {
                g = g with { Foreground = to };
            }
            if (g.Under is { } under && Array.IndexOf(under, from) >= 0 && x < g.X + g.Width && g.X < x + width && y < g.Y + g.Ink.Length && g.Y < y + height)
            {
                var changed = (byte[])under.Clone();
                var n = 0;
                for (var row = 0; row < g.Ink.Length; row++)
                {
                    var bits = g.Ink[row];
                    for (var column = 0; bits != 0 && column < g.Width; column++, bits <<= 1)
                    {
                        if ((bits & 0x8000) != 0)
                        {
                            if (changed[n] == from && x <= g.X + column && g.X + column < x + width && y <= g.Y + row && g.Y + row < y + height)
                            {
                                changed[n] = to;
                            }
                            n++;
                        }
                    }
                }
                g = g with { Under = changed };
            }
            list[i] = g;
        }
    }

    /// <summary>The letters of a rectangle of a page cut out as an image, from the image's own corner.</summary>
    public void Cut(Image image, byte[] page, int x, int y, int width, int height)
    {
        var cut = Inside(page, g => x <= g.X && g.X + g.Width <= x + width && y <= g.Y && g.Y + g.Ink.Length <= y + height)
            .Select(g => g with { X = g.X - x, Y = g.Y - y }).ToArray();
        if (cut.Length > 0)
        {
            _images.AddOrUpdate(image, cut);
        }
    }

    /// <summary>An image is drawn at a place of a page, without the given numbers of rows and columns at its sides: the letters it carries that are wholly drawn are on the page.</summary>
    public void Place(byte[] page, Image image, int x, int y, int top, int left, int bottom, int right)
    {
        if (!_images.TryGetValue(image, out var carried))
        {
            return;
        }
        foreach (var g in carried)
        {
            if (left <= g.X && g.X + g.Width <= image.Width - right && top <= g.Y && g.Y + g.Ink.Length <= image.Height - bottom)
            {
                Add(page, g with { X = g.X + x, Y = g.Y + y });
            }
        }
    }

    /// <summary>
    /// The letters of a page that its pixels still show: those whose own pixels all are in the letter's colour. A letter
    /// drawn over, wiped or moved by anything the records do not follow does not pass, so no letter is drawn again in a
    /// place where the picture no longer has it.
    /// </summary>
    public void Shown(byte[] page, List<HdGlyph> into)
    {
        if (!_pages.TryGetValue(page, out var list))
        {
            return;
        }
        // the letters that follow each other on one line in one font and colour are a word; a word with a letter that is not on the screen is not shown at all.
        // They are taken in the order of the line (font, row, column), not of the list: a letter drawn again goes to the end of the list, and must still join its word
        var order = Enumerable.Range(0, list.Count).OrderBy(i => list[i].Font).ThenBy(i => list[i].Y).ThenBy(i => list[i].X).ToArray();
        var open = new Dictionary<(int Font, int Y, byte Colour, int Next), int>();
        var word = new int[list.Count];
        var intact = new List<bool>();
        foreach (var i in order)
        {
            var g = list[i];
            if (open.Remove((g.Font, g.Y, g.Foreground, g.X), out var found))
            {
                word[i] = found;
            }
            else
            {
                word[i] = intact.Count;
                intact.Add(true);
            }
            open[(g.Font, g.Y, g.Foreground, g.X + g.Advance)] = word[i];
            intact[word[i]] &= IsOn(page, g);
        }
        foreach (var i in order)
        {
            if (intact[word[i]])
            {
                into.Add(list[i] with { Word = word[i] });
            }
        }
    }

    private static bool IsOn(byte[] page, HdGlyph g)
    {
        if (g.X < 0 || g.Y < 0 || g.X + g.Width > Width || g.Y + g.Ink.Length > Height)
        {
            return false;
        }
        for (var row = 0; row < g.Ink.Length; row++)
        {
            var bits = g.Ink[row];
            for (var column = 0; bits != 0 && column < g.Width; column++, bits <<= 1)
            {
                if ((bits & 0x8000) != 0 && page[(g.Y + row) * Width + g.X + column] != g.Foreground)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool IsSameDrawing(HdGlyph a, HdGlyph b) =>
        a.X == b.X && a.Y == b.Y && a.Font == b.Font && a.Character == b.Character && a.Foreground == b.Foreground;

    /// <summary>The own pixels of a letter lie within the cell of an opaque one (its advance wide, its rows high).</summary>
    private static bool CellHolds(HdGlyph cell, HdGlyph other) =>
        cell.X <= other.X && other.X + other.Width <= cell.X + cell.Advance && cell.Y <= other.Y && other.Y + other.Ink.Length <= cell.Y + cell.Ink.Length;

    /// <summary>Whether a letter's rows all lie in the spans: each row of it between the row's left and right edge.</summary>
    private static bool InSpans(HdGlyph g, int firstRow, int lastRow, ushort[] left, ushort[] right)
    {
        for (var row = g.Y; row < g.Y + g.Ink.Length; row++)
        {
            if (row < (ushort)firstRow || row > (ushort)lastRow || row >= left.Length || right[row] < left[row] || g.X < left[row] || g.X + g.Width - 1 > right[row])
            {
                return false;
            }
        }
        return (short)firstRow >= 0;
    }

    private IEnumerable<HdGlyph> Inside(byte[] page, Func<HdGlyph, bool> where) =>
        _pages.TryGetValue(page, out var list) ? list.Where(where).ToList() : [];

    private void Remove(byte[] page, Predicate<HdGlyph> where)
    {
        if (_pages.TryGetValue(page, out var list))
        {
            list.RemoveAll(where);
        }
    }

    private void AddAll(byte[] page, List<HdGlyph> glyphs)
    {
        foreach (var glyph in glyphs)
        {
            Add(page, glyph);
        }
    }
}
