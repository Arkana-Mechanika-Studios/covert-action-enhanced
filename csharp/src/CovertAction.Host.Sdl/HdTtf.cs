using System.Runtime.InteropServices;
using StbTrueTypeSharp;

namespace CovertAction.Host.Sdl;

/// <summary>
/// A TrueType font that draws the letters of one of the game's bitmap fonts at the window's resolution (the player's option
/// display.hdFonts, D-690). Each letter is rasterised from the font at the size that gives its capitals the height of the
/// bitmap font's capitals, sits on the same baseline, and is made no wider than the bitmap letter's own columns (a wider letter
/// is narrowed, so the HD letter fits the cell it replaces) and centred in them. The box a letter has is the original's: the
/// advance and the rows stay the game's (csharp/docs/faithfulness/DIVERGENCES.md D-690).
/// </summary>
/// <remarks>
/// Not in the original: display only. No hinting and no shaping (stb_truetype): the game's text is Latin. Adapted from
/// the Darklands Restoration Project's TtfFont (src/Darklands.Rendering/TtfFont.cs; same author).
/// </remarks>
internal sealed unsafe class HdTtf : IDisposable
{
    private readonly StbTrueType.stbtt_fontinfo _info = new();
    private readonly GCHandle _data;
    private readonly int _capUnits;
    private readonly Dictionary<(byte Code, int Columns, double ScaleX, double ScaleY), HdRaster> _rasters = [];
    private readonly Dictionary<(byte Code, float ScaleX, float ScaleY), HdRaster> _bitmaps = [];

    /// <summary>Opens a font file's bytes.</summary>
    /// <param name="file">The TrueType file (kept: the font reads it as it draws).</param>
    /// <param name="capitalRows">The height, in game pixel rows, of the bitmap font's capitals.</param>
    /// <param name="baselineRow">The row of the bitmap font's cell its capitals stand on: the number of rows from the cell's top to their foot.</param>
    /// <param name="perCell">The letters of the bitmap font all have one width: each is placed in its own cell, not laid out as a word.</param>
    /// <param name="spaceColumns">How far the bitmap font's space moves the pen, in game pixel columns (0: unknown).</param>
    public HdTtf(byte[] file, int capitalRows, int baselineRow, bool perCell = false, int spaceColumns = 0)
    {
        PerCell = perCell;
        CapitalRows = capitalRows;
        SpaceColumns = spaceColumns;
        BaselineRow = baselineRow;
        _data = GCHandle.Alloc(file, GCHandleType.Pinned);
        var data = (byte*)_data.AddrOfPinnedObject();
        if (StbTrueType.stbtt_InitFont(_info, data, StbTrueType.stbtt_GetFontOffsetForIndex(data, 0)) == 0)
        {
            _data.Free();
            throw new InvalidDataException("not a TrueType font");
        }
        int x0, y0, x1, y1;
        StbTrueType.stbtt_GetCodepointBox(_info, 'H', &x0, &y0, &x1, &y1);
        _capUnits = Math.Max(1, y1);
    }

    /// <summary>Whether each letter is placed in its own cell (a bitmap font of one width) and not laid out in words with the TrueType font's own advances.</summary>
    public bool PerCell { get; }

    /// <summary>The height in game pixel rows of the bitmap font's capitals.</summary>
    public int CapitalRows { get; }

    /// <summary>How far the bitmap font's space moves the pen, in game pixel columns (0: unknown); the words of a line that are one or two of them apart are laid out as one run.</summary>
    public int SpaceColumns { get; }

    /// <summary>The number of rows from the top of a cell to the foot of the capitals.</summary>
    public int BaselineRow { get; }

    /// <summary>Whether the font has a letter for a character code of the game's text (a space has none to draw).</summary>
    public bool Has(int code) => code > ' ' && StbTrueType.stbtt_FindGlyphIndex(_info, code) != 0;

    /// <summary>
    /// A letter at <paramref name="scaleX"/> by <paramref name="scaleY"/> output pixels per game pixel: its coverage and where it lies,
    /// from the corner of its cell (the cell's top-left game pixel, scaled), in output pixels.
    /// </summary>
    /// <param name="code">The character's code.</param>
    /// <param name="columns">The width in game pixels of the bitmap letter's own columns: the most the letter may take.</param>
    /// <param name="scaleX">Output pixels across per game pixel.</param>
    /// <param name="scaleY">Output pixels down per game pixel.</param>
    public HdRaster Raster(byte code, int columns, double scaleX, double scaleY)
    {
        if (_rasters.TryGetValue((code, columns, scaleX, scaleY), out var kept))
        {
            return kept;
        }
        var scale = (float)(CapitalRows * scaleY / _capUnits);
        int x0, y0, x1, y1;
        StbTrueType.stbtt_GetCodepointBitmapBox(_info, code, scale, scale, &x0, &y0, &x1, &y1);
        var limit = columns * scaleX;
        var across = x1 - x0 > limit && x1 > x0 ? (float)(scale * limit / (x1 - x0)) : scale;
        int w, h, xoff, yoff;
        var bitmap = StbTrueType.stbtt_GetCodepointBitmap(_info, across, scale, code, &w, &h, &xoff, &yoff);
        var coverage = new byte[Math.Max(0, w * h)];
        if (bitmap != null)
        {
            new ReadOnlySpan<byte>(bitmap, coverage.Length).CopyTo(coverage);
            StbTrueType.stbtt_FreeBitmap(bitmap, null);
        }
        var raster = new HdRaster((int)Math.Round((limit - w) / 2), (int)Math.Round(BaselineRow * scaleY) + yoff, w, h, coverage);
        if (_rasters.Count > 8192)
        {
            _rasters.Clear();
        }
        return _rasters[(code, columns, scaleX, scaleY)] = raster;
    }

    /// <summary>Output pixels per font unit that give the capitals the bitmap capitals' height at <paramref name="scaleY"/> output pixels per game pixel row.</summary>
    /// <param name="scaleY">Output pixels down per game pixel.</param>
    public float UnitScale(double scaleY) => (float)(CapitalRows * scaleY / _capUnits);

    /// <summary>How far the letter moves the pen at <paramref name="scale"/> output pixels per font unit, with the kerning of the font's kern table (if it has one) before <paramref name="next"/> (0: none).</summary>
    /// <param name="code">The character's code.</param>
    /// <param name="next">The code of the character after it, or 0.</param>
    /// <param name="scale">Output pixels per font unit.</param>
    public double Advance(byte code, byte next, float scale)
    {
        int advance, bearing;
        StbTrueType.stbtt_GetCodepointHMetrics(_info, code, &advance, &bearing);
        var kern = next == 0 ? 0 : StbTrueType.stbtt_GetCodepointKernAdvance(_info, code, next);
        return (advance + kern) * (double)scale;
    }

    /// <summary>
    /// A letter's coverage at <paramref name="scaleX"/> by <paramref name="scaleY"/> output pixels per font unit, with its box as the
    /// font gives it: <c>Left</c> from the pen, <c>Top</c> from the baseline (negative above it).
    /// </summary>
    /// <param name="code">The character's code.</param>
    /// <param name="scaleX">Output pixels across per font unit.</param>
    /// <param name="scaleY">Output pixels down per font unit.</param>
    public HdRaster Bitmap(byte code, float scaleX, float scaleY)
    {
        if (_bitmaps.TryGetValue((code, scaleX, scaleY), out var kept))
        {
            return kept;
        }
        int w, h, xoff, yoff;
        var bitmap = StbTrueType.stbtt_GetCodepointBitmap(_info, scaleX, scaleY, code, &w, &h, &xoff, &yoff);
        var coverage = new byte[Math.Max(0, w * h)];
        if (bitmap != null)
        {
            new ReadOnlySpan<byte>(bitmap, coverage.Length).CopyTo(coverage);
            StbTrueType.stbtt_FreeBitmap(bitmap, null);
        }
        if (_bitmaps.Count > 8192)
        {
            _bitmaps.Clear();
        }
        return _bitmaps[(code, scaleX, scaleY)] = new HdRaster(xoff, yoff, w, h, coverage);
    }

    /// <summary>Frees the font's pinned file.</summary>
    public void Dispose()
    {
        if (_data.IsAllocated)
        {
            _data.Free();
        }
    }
}

/// <summary>A letter rasterised for the window: its coverage (0 to 255, row by row) in a box that lies <paramref name="Left"/> and <paramref name="Top"/> output pixels from its cell's corner.</summary>
internal readonly record struct HdRaster(int Left, int Top, int Width, int Height, byte[] Coverage);
